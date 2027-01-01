using System.Numerics;
using Lalalazy.MtrNav;

// Offline harness for the shared MtrNav core: MTR-or-legacy decision, planning/travelling phases, one-shot
// onFailed, cancel, timeout. Exit code 0 = all pass.
var pass = 0; var fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) pass++; else { fail++; Console.WriteLine($"FAIL {name} {detail}"); }
}

var pos = new MtrPositionRequest(130, new Vector3(1, 2, 3));

// 1. MTR not loaded -> refused, nothing started, trip stays idle (caller runs the legacy path).
{
    var b = new FakeBackend { Loaded = false };
    var t = new MtrTrip(b);
    var r = t.Begin(pos);
    Check("absent: refused", !r.Started && r.Reason!.Contains("not loaded"), r.Reason ?? "");
    Check("absent: idle", t.Phase == MtrPhase.Idle && !t.IsActive);
    Check("absent: nothing started", b.Starts == 0);
}
// 2. API older than 6 -> refused with the version in the reason.
{
    var b = new FakeBackend { Api = 5 };
    var t = new MtrTrip(b);
    var r = t.Begin(pos);
    Check("old api: refused", !r.Started && r.Reason!.Contains("5") && r.Reason.Contains("6"), r.Reason ?? "");
    Check("old api: nothing started", b.Starts == 0);
}
// 3. Probe throws -> treated as unavailable, never propagates.
{
    var b = new FakeBackend { ProbeThrows = true };
    var t = new MtrTrip(b);
    var r = t.Begin(pos);
    Check("probe throws: refused, no exception", !r.Started && r.Reason!.Contains("probe failed"), r.Reason ?? "");
}
// 4. Another plugin's route in flight -> refused (never stomp it), no Stop issued.
{
    var b = new FakeBackend { Pathing = true };
    var t = new MtrTrip(b);
    var r = t.Begin(pos);
    Check("busy: refused", !r.Started && r.Reason!.Contains("busy"), r.Reason ?? "");
    Check("busy: no stop sent", b.Stops == 0);
}
// 5. Start throws synchronously -> refused, idle, no half-state.
{
    var b = new FakeBackend { StartThrows = true };
    var t = new MtrTrip(b);
    var r = t.Begin(pos);
    Check("start throws: refused", !r.Started && r.Reason!.Contains("refused the route"), r.Reason ?? "");
    Check("start throws: idle", t.Phase == MtrPhase.Idle && !t.IsActive);
}
// 6. Happy path: Planning -> Travelling on progress -> Arrived; onArrived once, onFailed never.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    int arrived = 0, failed = 0;
    var r = t.Begin(pos, _ => failed++, () => arrived++);
    Check("happy: started", r.Started && t.Phase == MtrPhase.Planning && t.IsActive);
    Check("happy: status says planning", t.StatusLine.Contains("planning"), t.StatusLine);
    t.Poll(false);
    Check("happy: still planning without progress", t.Phase == MtrPhase.Planning);
    t.Poll(true);
    Check("happy: travelling on progress", t.Phase == MtrPhase.Travelling && t.StatusLine.Contains("travelling"), t.StatusLine);
    b.Complete();
    t.Poll(true); t.Poll(true);
    Check("happy: arrived", t.Phase == MtrPhase.Arrived && !t.IsActive);
    Check("happy: onArrived exactly once", arrived == 1 && failed == 0, $"arrived={arrived} failed={failed}");
}
// 7. Planning window by clock, no movement at all (MTR planning pause) -> flips to Travelling at the window, not before.
{
    var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    var b = new FakeBackend();
    var t = new MtrTrip(b, () => now, planningWindow: TimeSpan.FromSeconds(8));
    t.Begin(pos);
    now = now.AddSeconds(7); t.Poll(false);
    Check("planning: still planning at 7 s", t.Phase == MtrPhase.Planning);
    now = now.AddSeconds(2); t.Poll(false);
    Check("planning: travelling after window", t.Phase == MtrPhase.Travelling);
}
// 8. Route faults mid-trip -> Failed, onFailed once with MTR's message (caller runs legacy path), repeated polls do not repeat it.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    var msgs = new List<string>();
    t.Begin(pos, msgs.Add);
    t.Poll(true);
    b.Fault(new InvalidOperationException("no route to destination"));
    t.Poll(true); t.Poll(true); t.Poll(true);
    Check("fault: failed", t.Phase == MtrPhase.Failed && !t.IsActive);
    Check("fault: onFailed once with message", msgs.Count == 1 && msgs[0].Contains("no route to destination"), string.Join("|", msgs));
    Check("fault: status names fallback", t.StatusLine.Contains("legacy"), t.StatusLine);
}
// 9. MTR cancels its own route (task cancelled) -> Failed (not silently Arrived), onFailed once.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    int failed = 0;
    t.Begin(pos, _ => failed++);
    b.Cancel();
    t.Poll(true);
    Check("mtr-cancelled: failed + onFailed", t.Phase == MtrPhase.Failed && failed == 1, $"{t.Phase} {failed}");
}
// 10. Stop: backend stopped, Cancelled, NO fallback callback (a user stop must not start the legacy teleport).
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    int failed = 0, arrived = 0;
    t.Begin(pos, _ => failed++, () => arrived++);
    t.Poll(true);
    t.Stop();
    Check("stop: backend stopped once", b.Stops == 1, b.Stops.ToString());
    Check("stop: cancelled, inactive", t.Phase == MtrPhase.Cancelled && !t.IsActive);
    Check("stop: no fallback or arrival callbacks", failed == 0 && arrived == 0);
    t.Stop();
    Check("stop: idempotent", b.Stops == 1);
}
// 11. Timeout -> backend stopped, Failed("timed out"), onFailed once.
{
    var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    var b = new FakeBackend();
    var t = new MtrTrip(b, () => now, timeout: TimeSpan.FromMinutes(10));
    string? msg = null;
    t.Begin(pos, m => msg = m);
    now = now.AddMinutes(11); t.Poll(true);
    Check("timeout: stopped + failed", b.Stops == 1 && t.Phase == MtrPhase.Failed && msg == "timed out", $"{b.Stops} {t.Phase} {msg}");
}
// 12. Second Begin while one is active is refused and leaves the first untouched.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    t.Begin(pos);
    var r2 = t.Begin(new MtrNpcRequest(129, 1001, "vendor"));
    Check("double begin: refused", !r2.Started && r2.Reason!.Contains("already running"));
    Check("double begin: first still active, one start", t.IsActive && b.Starts == 1);
}
// 13. After a finished trip a new Begin works again (state fully reset).
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    t.Begin(pos); b.Complete(); t.Poll(true);
    var r = t.Begin(new MtrNearestEobjRequest([2000442], "market board"));
    Check("reuse: second trip starts", r.Started && t.Phase == MtrPhase.Planning && t.Request is MtrNearestEobjRequest);
}
// 14. Request labels feed the status line.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    t.Begin(new MtrNpcRequest(129, 1001, "Material Supplier"));
    Check("label in status", t.StatusLine.Contains("Material Supplier"), t.StatusLine);
}

// 12. Territory request (zone swap): same decision logic, describes by label, falls back through onFailed once.
{
    var b = new FakeBackend();
    var t = new MtrTrip(b);
    int failed = 0;
    var r = t.Begin(new MtrTerritoryRequest(399, "The Dravanian Hinterlands"), _ => failed++);
    Check("territory: started, planning", r.Started && t.Phase == MtrPhase.Planning && b.Starts == 1);
    Check("territory: describes by label", t.Request!.Describe() == "The Dravanian Hinterlands" && t.StatusLine.Contains("The Dravanian Hinterlands"), t.StatusLine);
    Check("territory: unlabeled describes by id", new MtrTerritoryRequest(399).Describe() == "T399");
    b.Fault(new InvalidOperationException("no route"));
    t.Poll(false);
    Check("territory: route fault -> Failed, onFailed once (caller teleports)", t.Phase == MtrPhase.Failed && failed == 1, $"{t.Phase} {failed}");
}
var absent = new MtrTrip(new FakeBackend { Loaded = false });
Check("territory: MTR absent -> refused (legacy path)", !absent.Begin(new MtrTerritoryRequest(399)).Started);

// 15. MTR 2.0+ (ApiVersion reset to 1) compatibility matrix + source contracts.
{
    var b = new FakeBackend { Api = 1, HasV2Endpoint = true };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("mtr2 api1 + v2: available and started", avail && r.Started && b.Starts == 1, why);
}
{
    var b = new FakeBackend { Api = 2, HasV2Endpoint = true };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("mtr2.x api2 + v2: available and started", avail && r.Started && b.Starts == 1, why);
}
{
    var b = new FakeBackend { Api = 6, HasV2Endpoint = false };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("mtr1.x api6 without v2: available and started", avail && r.Started && b.Starts == 1, why);
}
{
    var b = new FakeBackend { Api = 5, HasV2Endpoint = false };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("old mtr1.x api5 without v2: refused", !avail && !r.Started && b.Starts == 0 && why.Contains("5") && why.Contains("6"), why);
}
{
    var b = new FakeBackend { Api = 1, HasV2Endpoint = false };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("old mtr1.x api1 without v2: refused", !avail && !r.Started && b.Starts == 0, why);
}
{
    var b = new FakeBackend { Api = 0, HasV2Endpoint = true };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("invalid api0 with v2: refused", !avail && !r.Started && b.Starts == 0, why);
}
{
    var b = new FakeBackend { Api = 0, HasV2Endpoint = false };
    var t = new MtrTrip(b);
    var avail = t.IsAvailable(out var why);
    var r = t.Begin(pos);
    Check("invalid api0 without v2: refused", !avail && !r.Started && b.Starts == 0, why);
}
{
    string? FindRepoFile(params string[] segs)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            {
                var c = Path.Combine(new[] { d.FullName }.Concat(segs).ToArray());
                if (File.Exists(c)) return c;
            }
        return null;
    }
    var ipcPath = FindRepoFile("src", "Shared", "MtrNav", "MappingTheRealmIpc.cs");
    var ipcText = ipcPath != null ? File.ReadAllText(ipcPath) : "";
    Check("source: shared MappingTheRealmIpc.cs has no RequireVersion(6) and checks ApiVersion < 1",
        ipcPath != null && !ipcText.Contains("RequireVersion(6)", StringComparison.Ordinal)
        && ipcText.Contains("ApiVersion < 1", StringComparison.Ordinal),
        ipcPath == null ? "MappingTheRealmIpc.cs not found" : "still enforces RequireVersion(6) or missing ApiVersion < 1");

    var navPath = FindRepoFile("src", "Shared", "MtrNav", "MtrNav.cs");
    var navText = navPath != null ? File.ReadAllText(navPath) : "";
    Check("source: MtrNav.cs probes MappingTheRealm.IsReady and MappingTheRealm.StopAsync",
        navPath != null && navText.Contains("\"MappingTheRealm.IsReady\"", StringComparison.Ordinal)
        && navText.Contains("\"MappingTheRealm.StopAsync\"", StringComparison.Ordinal),
        navPath == null ? "MtrNav.cs not found" : "missing v2 endpoint probe");
}

{
    var b2 = new FakeBackend { Api = 1, HasV2Endpoint = true };
    var t2 = new MtrTrip(b2);
    Check("SupportsV2: true for MTR 2.0+ (Api=1 + v2 endpoint)", t2.SupportsV2());

    var b1 = new FakeBackend { Api = 6, HasV2Endpoint = false };
    var t1 = new MtrTrip(b1);
    Check("SupportsV2: false for MTR 1.x (Api=6 without v2 endpoint)", !t1.SupportsV2());

    var bOff = new FakeBackend { Loaded = false };
    Check("SupportsV2: false when unloaded", !new MtrTrip(bOff).SupportsV2());

    var bErr = new FakeBackend { ProbeThrows = true };
    Check("SupportsV2: false when probe throws", !new MtrTrip(bErr).SupportsV2());

    var areaReq = new MtrAreaRequest(1188, new Vector3(10, 20, 30), 3f, IncludeHeight: false, LandAndDismount: true);
    var began = t2.Begin(areaReq);
    Check("MtrAreaRequest with LandAndDismount starts cleanly and forwards request",
        began.Started && t2.Phase == MtrPhase.Planning && b2.LastRequest is MtrAreaRequest { LandAndDismount: true, Radius: 3f });
    t2.Poll(progressed: true);
    Check("MtrAreaRequest moves Planning -> Travelling", t2.Phase == MtrPhase.Travelling);
    b2.Complete();
    t2.Poll(progressed: true);
    Check("MtrAreaRequest completes as Arrived", t2.Phase == MtrPhase.Arrived);
}

Console.WriteLine($"MtrNav.Harness: {pass} pass, {fail} fail");
return fail == 0 ? 0 : 1;

sealed class FakeBackend : IMtrBackend
{
    public bool Loaded = true;
    public int Api = 6;
    public bool HasV2Endpoint;
    public bool Pathing;
    public bool ProbeThrows;
    public bool StartThrows;
    public int Starts;
    public MtrRequest? LastRequest;
    public int Stops;
    private TaskCompletionSource? _tcs;

    public bool TryProbe(out int apiVersion, out bool hasV2Endpoint)
    {
        if (ProbeThrows) throw new InvalidOperationException("ipc blew up");
        apiVersion = Loaded ? Api : 0;
        hasV2Endpoint = Loaded && HasV2Endpoint;
        return Loaded;
    }

    public bool IsPathing => Pathing;

    public Task Start(MtrRequest request, CancellationToken token)
    {
        if (StartThrows) throw new InvalidOperationException("nope");
        Starts++;
        LastRequest = request;
        _tcs = new TaskCompletionSource();
        return _tcs.Task;
    }

    public void Stop() => Stops++;
    public void Complete() => _tcs!.SetResult();
    public void Fault(Exception ex) => _tcs!.SetException(ex);
    public void Cancel() => _tcs!.SetCanceled();
}
