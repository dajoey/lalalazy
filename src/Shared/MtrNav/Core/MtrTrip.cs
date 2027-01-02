using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace Lalalazy.MtrNav;

// Pure-BCL core of the shared Mapping the Realm (MTR) navigation helper. No Dalamud types live here, so the
// offline harness (tests/MtrNav.Harness) compiles this folder directly and proves the fallback logic.
// Dalamud-facing glue is ../MtrNav.cs; MTR's own IPC client is ../MappingTheRealmIpc.cs (verbatim upstream).

/// <summary>What to travel to. One of the three shapes the plugins need.</summary>
public abstract record MtrRequest
{
    /// <summary>Short human label for status lines and logs.</summary>
    public abstract string Describe();
}

/// <summary>A world position in a territory (MTR <c>PathTo</c>). Cross-zone allowed.</summary>
public sealed record MtrPositionRequest(uint Territory, Vector3 Position) : MtrRequest
{
    public override string Describe() => $"T{Territory} ({Position.X:0},{Position.Y:0},{Position.Z:0})";
}

/// <summary>An area in a territory (MTR <c>PathToArea</c>), optionally asking MTR 2.0+ to land and dismount on arrival.</summary>
public sealed record MtrAreaRequest(uint Territory, Vector3 Center, float Radius, bool IncludeHeight = false, bool LandAndDismount = false) : MtrRequest
{
    public override string Describe() => $"T{Territory} ({Center.X:0},{Center.Y:0},{Center.Z:0}) r={Radius:0.#}";
}

/// <summary>An indexed NPC (MTR <c>PathToInteractableById</c> when a territory is given, else <c>PathToEnpc</c>).</summary>
public sealed record MtrNpcRequest(uint Territory, uint NpcId, string Label = "", float Range = 0f) : MtrRequest
{
    public override string Describe() => string.IsNullOrEmpty(Label) ? $"NPC {NpcId}" : Label;
}

/// <summary>Enter a territory, arriving anywhere inside it (MTR <c>PathToTerritory</c>). Cross-zone.</summary>
public sealed record MtrTerritoryRequest(uint Territory, string Label = "") : MtrRequest
{
    public override string Describe() => string.IsNullOrEmpty(Label) ? $"T{Territory}" : Label;
}

/// <summary>The cheapest-to-reach of several EObjs across territories (MTR <c>PathToNearestEobj</c>).</summary>
public sealed record MtrNearestEobjRequest(uint[] EobjIds, string Label) : MtrRequest
{
    public override string Describe() => Label;
}

/// <summary>The IPC surface the trip needs. The Dalamud glue implements it over MappingTheRealmIpc.</summary>
public interface IMtrBackend
{
    /// <summary>
    /// True when MTR's call gates answer; <paramref name="apiVersion"/> is its reported IPC version and
    /// <paramref name="hasV2Endpoint"/> is true when MTR 2.0+ endpoints (<c>IsReady</c> / <c>StopAsync</c>) exist.
    /// </summary>
    bool TryProbe(out int apiVersion, out bool hasV2Endpoint);

    /// <summary>MTR reports an active route (any plugin's).</summary>
    bool IsPathing { get; }

    /// <summary>Start a route. May throw synchronously; the task completes on arrival or faults.</summary>
    Task Start(MtrRequest request, CancellationToken token);

    /// <summary>Cancel the route this plugin started.</summary>
    void Stop();

    /// <summary>
    /// Cancel the route this plugin started and return MTR's completion task when available (MTR 2.0+
    /// <c>StopAsync</c>, which completes once MTR releases the route from its queue). Defaults to
    /// calling <see cref="Stop"/> for MTR 1.x backends and simple test doubles.
    /// </summary>
    Task StopAsync() { Stop(); return Task.CompletedTask; }
}

public enum MtrPhase
{
    Idle,
    /// <summary>Route asked for; MTR is planning (it can pause 3-4 s, sometimes longer) and has not moved the character yet.</summary>
    Planning,
    Travelling,
    Arrived,
    Failed,
    Cancelled,
}

/// <summary>Result of <see cref="MtrTrip.Begin"/>. <c>Started == false</c> means the caller runs its legacy path now.</summary>
public readonly record struct MtrBegin(bool Started, string? Reason)
{
    public static MtrBegin Ok() => new(true, null);
    public static MtrBegin Refused(string why) => new(false, why);
}

/// <summary>
/// One MTR trip's state machine: refuses cleanly when MTR is absent, too old or busy (the caller falls back to
/// the legacy path), reports Planning vs Travelling so stuck detectors can stand down, and calls
/// <c>onFailed</c> exactly once if the route dies after it started (the caller then runs the legacy path).
/// Everything runs on the framework thread: <see cref="Begin"/> and <see cref="Poll"/> are not thread-safe.
/// </summary>
public sealed class MtrTrip
{
    /// <summary>First MTR 1.x IPC version that carries every route call the shared client uses.</summary>
    public const int MinApiVersion = 6;

    /// <summary>First MTR 2.0+ IPC version (PunishXIV/MappingTheRealm 2.0 reset ApiVersion to 1).</summary>
    public const int MinV2ApiVersion = 1;

    /// <summary>
    /// Returns true when the reported MTR IPC surface is compatible: MTR 2.0+ (ApiVersion &gt;= 1 with v2
    /// endpoints <c>IsReady</c> / <c>StopAsync</c>) or MTR 1.x (ApiVersion &gt;= 6).
    /// </summary>
    public static bool IsCompatibleApi(int apiVersion, bool hasV2Endpoint) =>
        apiVersion >= MinApiVersion || (apiVersion >= MinV2ApiVersion && hasV2Endpoint);

    public static readonly TimeSpan DefaultPlanningWindow = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);

    private readonly IMtrBackend _backend;
    private readonly Func<DateTime> _now;
    private readonly TimeSpan _planningWindow;
    private readonly TimeSpan _timeout;

    private Task? _route;
    private CancellationTokenSource? _cts;
    private DateTime _startedAt;
    private Action<string>? _onFailed;
    private Action? _onArrived;
    private MtrRequest? _request;

    public MtrTrip(IMtrBackend backend, Func<DateTime>? now = null, TimeSpan? planningWindow = null, TimeSpan? timeout = null)
    {
        _backend = backend;
        _now = now ?? (() => DateTime.UtcNow);
        _planningWindow = planningWindow ?? DefaultPlanningWindow;
        _timeout = timeout ?? DefaultTimeout;
    }

    public MtrPhase Phase { get; private set; } = MtrPhase.Idle;

    /// <summary>Last failure / refusal text; empty when none.</summary>
    public string Detail { get; private set; } = "";

    /// <summary>True from Begin until the route ends: planning or travelling. Stuck detectors must not fire while true.</summary>
    public bool IsActive => Phase is MtrPhase.Planning or MtrPhase.Travelling;

    /// <summary>
    /// True while MappingTheRealm itself still reports an active route, including the brief (~1-2 frame)
    /// teardown after <see cref="Stop"/> / <see cref="StopAsync"/> before MTR releases its route queue and
    /// re-enables legacy vnavmesh IPC movement. Safe when MTR is absent or throws.
    /// </summary>
    public bool IsBackendPathing
    {
        get
        {
            try { return _backend.IsPathing; }
            catch { return false; }
        }
    }

    public MtrRequest? Request => _request;

    /// <summary>True when MTR answers and exposes MTR 2.0+ endpoints (required for <c>LandAndDismount</c>).</summary>
    public bool SupportsV2()
    {
        try
        {
            return _backend.TryProbe(out var api, out var hasV2Endpoint) && api >= MinV2ApiVersion && hasV2Endpoint;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>True when MTR answers and speaks an API this client can use.</summary>
    public bool IsAvailable(out string reason)
    {
        try
        {
            if (!_backend.TryProbe(out var api, out var hasV2Endpoint)) { reason = "MappingTheRealm is not loaded"; return false; }
            if (!IsCompatibleApi(api, hasV2Endpoint))
            {
                reason = $"MappingTheRealm IPC API {api} is older than the required 2.0+ (API {MinV2ApiVersion}+) or 1.x API {MinApiVersion}+";
                return false;
            }
            reason = "";
            return true;
        }
        catch (Exception ex)
        {
            reason = $"MappingTheRealm probe failed: {ex.Message}";
            return false;
        }
    }

    public MtrBegin Begin(MtrRequest request, Action<string>? onFailed = null, Action? onArrived = null)
    {
        if (IsActive) return MtrBegin.Refused("an MTR trip is already running");
        if (!IsAvailable(out var why)) { Detail = why; return MtrBegin.Refused(why); }
        try
        {
            // MTR runs one route at a time. Another plugin's route in flight is theirs: do not stomp it.
            if (_backend.IsPathing)
            {
                const string busy = "MappingTheRealm is busy with another route";
                Detail = busy;
                return MtrBegin.Refused(busy);
            }
            _cts = new CancellationTokenSource();
            _route = _backend.Start(request, _cts.Token);
        }
        catch (Exception ex)
        {
            _cts?.Dispose(); _cts = null; _route = null;
            Detail = $"MappingTheRealm refused the route: {ex.Message}";
            return MtrBegin.Refused(Detail);
        }
        _request = request;
        _onFailed = onFailed;
        _onArrived = onArrived;
        _startedAt = _now();
        Phase = MtrPhase.Planning;
        Detail = "";
        return MtrBegin.Ok();
    }

    /// <summary>Framework-thread tick. <paramref name="progressed"/> = the character moved or changed zone since Begin.</summary>
    public void Poll(bool progressed)
    {
        if (!IsActive || _route is null) return;
        var route = _route;
        if (route.IsCompleted)
        {
            if (route.IsCompletedSuccessfully) End(MtrPhase.Arrived, "");
            else End(MtrPhase.Failed, route.Exception?.GetBaseException().Message ?? "the route was cancelled");
            return;
        }
        if (Phase == MtrPhase.Planning && (progressed || _now() - _startedAt >= _planningWindow))
            Phase = MtrPhase.Travelling;
        if (_now() - _startedAt >= _timeout)
        {
            try { _backend.Stop(); } catch { /* the failure below is the report */ }
            End(MtrPhase.Failed, "timed out");
        }
    }

    /// <summary>Plugin- or user-initiated cancel. Never runs the legacy fallback.</summary>
    public void Stop()
    {
        if (!IsActive) return;
        try { _backend.Stop(); } catch { /* best effort */ }
        _onFailed = null; _onArrived = null;
        End(MtrPhase.Cancelled, "stopped");
    }

    /// <summary>
    /// Plugin- or user-initiated cancel returning MTR's cancellation task when available (MTR 2.0+
    /// <c>StopAsync</c>) or <see cref="Task.CompletedTask"/> on 1.x. Framework-thread callers should poll
    /// <c>!stopTask.IsCompleted || IsBackendPathing</c> across framework ticks rather than awaiting the
    /// external task directly so continuations stay on the framework thread and remain bounded.
    /// </summary>
    public Task StopAsync()
    {
        if (!IsActive) return Task.CompletedTask;
        var stopTask = Task.CompletedTask;
        try { stopTask = _backend.StopAsync() ?? Task.CompletedTask; }
        catch
        {
            try { _backend.Stop(); } catch { /* best effort */ }
        }
        _onFailed = null; _onArrived = null;
        End(MtrPhase.Cancelled, "stopped");
        return stopTask;
    }

    /// <summary>One-line status for chat / UI; empty when idle.</summary>
    public string StatusLine => Phase switch
    {
        MtrPhase.Planning => $"MappingTheRealm: planning route to {_request?.Describe()} (can take several seconds)...",
        MtrPhase.Travelling => $"MappingTheRealm: travelling to {_request?.Describe()}",
        MtrPhase.Failed => $"MappingTheRealm failed ({Detail}); legacy path used",
        _ => "",
    };

    private void End(MtrPhase phase, string detail)
    {
        Phase = phase;
        Detail = detail;
        var failed = _onFailed;
        var arrived = _onArrived;
        _onFailed = null; _onArrived = null;
        _route = null;
        _cts?.Dispose(); _cts = null;
        if (phase == MtrPhase.Arrived) arrived?.Invoke();
        else if (phase == MtrPhase.Failed) failed?.Invoke(detail);
    }
}
