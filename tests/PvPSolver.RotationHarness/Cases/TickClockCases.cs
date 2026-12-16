using RotationSolver.Basic.Data;

namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     Upstream 5c0ae7580 ("Caching fixes and RBMT text and color QOL") ports: the engine clocks move from
///     DateTime.Now to a monotonic tick/Stopwatch clock, the VFX detour probes the path prefix before it reads
///     memory or allocates an object reference, and auto-on-only cycles throttle the target refresh.
///     T1 (behavior, current build): RandomDelay resets its state even when the delay range reads invalid, and
///     VfxNewData.TimeDuration is a monotonic elapsed time.
///     T2 (source shape, replayable via PVPROT_SRC): the renamed clock members are used everywhere and the old
///     wall-clock members are gone; the detour probes before it reads; the throttle is wired into MajorUpdater.
/// </summary>
internal static class TickClockCases
{
    public static void Run()
    {
        Console.WriteLine("-- engine clock + VFX gate + auto-on throttle (T1 behavior, T2 source) --");
        RandomDelayReset();
        VfxDuration();
        SourceShape();
    }

    private static void RandomDelayReset()
    {
        var range = (min: 0.05f, max: 0.05f);
        var rd = new RandomDelay(() => range);

        var first = rd.Delay(true);          // starts the delay: still false
        Thread.Sleep(150);
        range = (0f, 0f);                    // the range reads invalid (setting cleared)
        var off = rd.Delay(false);           // upstream order: the reset runs before the range check
        range = (0.05f, 0.05f);
        var again = rd.Delay(true);          // must start a NEW delay (false); the old order kept the stale one (true)
        Thread.Sleep(150);
        var later = rd.Delay(true);          // delay elapsed

        Harness.Case("RandomDelay: the first true is held back", first == false);
        Harness.Case("RandomDelay: a false input resets the state even when the range reads invalid", off == false && again == false,
            $"off={off} again={again} (again must be false: a fresh delay, not the stale expired one)");
        Harness.Case("RandomDelay: the delay still elapses and releases", later == true);

        var plain = new RandomDelay(() => (0f, 0f));
        Harness.Case("RandomDelay: an invalid range passes the input straight through", plain.Delay(true) && !plain.Delay(false));

        Harness.Canary("RandomDelay canary: a stale expired delay would have released at once",
            again == true);
    }

    private static void VfxDuration()
    {
        var v = new VfxNewData(1UL, "vfx/lockon/eff/tank_lockon", 1.0f);
        var t0 = v.TimeDuration;
        Thread.Sleep(60);
        var t1 = v.TimeDuration;
        Harness.Case("VfxNewData.TimeDuration starts near zero and grows", t0 < TimeSpan.FromSeconds(2) && t1 > t0 && t1 >= TimeSpan.FromMilliseconds(40),
            $"t0={t0.TotalMilliseconds:F1} ms t1={t1.TotalMilliseconds:F1} ms");
    }

    private static string Read(params string[] rel)
    {
        var path = Path.Combine([Program.SrcRoot, "PvPSolver", .. rel]);
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    private static void SourceShape()
    {
        var vfx = Read("Basic", "Data", "VfxNewData.cs");
        Harness.Case("VfxNewData reads elapsed time from the monotonic stamp (source)",
            vfx.Contains("Stopwatch.GetElapsedTime(_createdTimestamp)") && !vfx.Contains("DateTime.Now - Time"));

        var service = Read("Basic", "Service.cs");
        var probe = service.IndexOf("IsTrackedVfxPrefix(a1)", StringComparison.Ordinal);
        var read = service.IndexOf("MemoryHelper.ReadString", StringComparison.Ordinal);
        Harness.Case("VFX detour probes the path prefix before reading memory (source)",
            probe > 0 && read > probe && service.Contains("\"vfx/lockon/\"u8"),
            $"probe at {probe}, ReadString at {read}");

        var au = Read("Updaters", "ActionUpdater.cs");
        var rc = Read("Commands", "RSCommands_Actions.cs");
        var rs = Read("Commands", "RSCommands_StateSpecialCommand.cs");
        var mu = Read("Updaters", "MovingUpdater.cs");
        Harness.Case("auto-cancel and last-used clocks are tick based, the DateTime members are gone (source)",
            au.Contains("long AutoCancelTick") && rc.Contains("_lastUsedTick") && rs.Contains("AutoCancelTick")
            && !au.Contains("AutoCancelTime") && !rc.Contains("AutoCancelTime") && !rs.Contains("AutoCancelTime") && !rc.Contains("_lastUsedTime"));
        Harness.Case("MovingUpdater guards the unset last-used stamp before comparing ticks (source)",
            mu.Contains("RSCommands._lastUsedTick != long.MinValue && Environment.TickCount64 - RSCommands._lastUsedTick < 100"));

        var dc = Read("Basic", "DataCenter.cs");
        Harness.Case("special state reports EndSpecial when it was never started or was ended (source)",
            dc.Contains("get => _specialType == SpecialCommandType.EndSpecial || SpecialTimeLeft < 0 ? SpecialCommandType.EndSpecial : _specialType;")
            && dc.Contains("_specialStateStartTimestamp == 0 ? double.MaxValue"));

        var tu = Read("Updaters", "TargetUpdater.cs");
        var mj = Read("Updaters", "MajorUpdater.cs");
        Harness.Case("auto-on-only cycles use the throttled target refresh, the activated path the full one (source)",
            tu.Contains("internal static void UpdateTargetsForAutoOn()") && tu.Contains("AutoOnTargetIntervalMs = 200")
            && mj.Contains("if (_isActivatedThisCycle)") && mj.Contains("TargetUpdater.UpdateTargetsForAutoOn();"));
    }
}
