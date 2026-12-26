namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     Upstream RotationSolverReborn eac3a8889f..595a796091 port (c0ee3c120 "Update RBMT, fix for animation lock
///     tweaks"), the engine code the fork has matching code for in Basic/Helpers/ActionManagerEx.cs. The fork calls
///     its tweaks from UseActionWithTweaks instead of hooking ActionManager, so the hook-only hunks have no target:
///     ported are the two that do - the frame delta the cooldown-delay tweak reads is scaled by the game's speed
///     multiplier, and the remaining-cooldown read uses the adjusted id for the recast groups and reads the wait for
///     the next charge as the recast total over the level-100 charge count (no charge-counter and modulo walk).
///     T2 (source shape, replayable via PVPROT_SRC): the new lines are present and the superseded ones are gone.
/// </summary>
internal static class CooldownSourceCases
{
    public static void Run()
    {
        Console.WriteLine("-- engine cooldown-delay read follows upstream 595a796091 (T2 source) --");
        SourceShape();
    }

    private static string Read(params string[] rel)
    {
        var path = Path.Combine([Program.SrcRoot, "PvPSolver", .. rel]);
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    private static void SourceShape()
    {
        var src = Read("Basic", "Helpers", "ActionManagerEx.cs");

        var groups = src.Contains("GetRecastGroup((int)actionType, adjustedId)")
                     && src.Contains("GetAdditionalRecastGroup(actionType, adjustedId)");
        var oldGroups = src.Contains("GetRecastGroup((int)actionType, actionId)")
                        || src.Contains("GetAdditionalRecastGroup(actionType, actionId)");
        Harness.Case("ActionManagerEx: the recast groups are looked up by the adjusted id (source)",
            groups && !oldGroups, $"new={groups} old={oldGroups}");

        var level100 = src.Contains("GetMaxCharges(adjustedId, 100)");
        var oldLevel = src.Contains("GetMaxCharges(adjustedId, (uint)DataCenter.PlayerSyncedLevel())");
        Harness.Case("ActionManagerEx: the charge count for the one-charge recast time is read at level 100 (source)",
            level100 && !oldLevel, $"new={level100} old={oldLevel}");

        var simple = src.Contains("primaryRemain = Math.Max(0f, (detail->Total / fullCharges) - detail->Elapsed);");
        var oldWalk = src.Contains("GetCurrentCharges(adjustedId) == 0") || src.Contains("totalRem % oneCharge");
        Harness.Case("ActionManagerEx: the wait for the next charge is the recast total over the full charge count minus elapsed, without the charge-counter and modulo walk (source)",
            simple && !oldWalk, $"new={simple} old={oldWalk}");

        var speed = src.Contains("Framework.Instance()->GameSpeedMultiplier")
                    && src.Contains("_stopwatch.Elapsed.TotalSeconds * (gameSpeed > 0f ? gameSpeed : 1f)");
        var oldSpeed = src.Contains("var dt = (float)_stopwatch.Elapsed.TotalSeconds;");
        Harness.Case("ActionManagerEx: the frame delta the cooldown-delay tweak reads is scaled by the game speed multiplier (source)",
            speed && !oldSpeed, $"new={speed} old={oldSpeed}");

        Harness.Case("ActionManagerEx: the fork's call-site shape is kept and the hook-only PvE hunks are not carried (source)",
            src.Contains("public bool UseActionWithTweaks(") && src.Contains("namespace RotationSolver.Basic.Helpers;")
            && !src.Contains("KeepsRequestLock") && !src.Contains("ReceiveActionEffect"));

        var tweak = Read("Basic", "Tweaks", "AnimationLockTweak.cs");
        Harness.Case("AnimationLockTweak: the sanity check already compares against the game's current animation lock (source)",
            tweak.Contains("packetOriginalAnimLock == gameCurrAnimLock"));

        Harness.Canary("CooldownSource canary: the pre-port modulo walk is still present", oldWalk);
    }
}
