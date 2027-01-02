using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using MappingTheRealm.Ipc;

namespace Lalalazy.MtrNav;

/// <summary>
/// Shared soft-dependency wrapper over Mapping the Realm (MTR), the cross-zone route planner that sits above
/// vnavmesh. Shared SOURCE (src/Shared/MtrNav), never a shared DLL: each plugin lives in its own
/// AssemblyLoadContext. MTR absent, too old, switched off in the plugin's own settings, busy with another
/// plugin's route, or failing mid-route: <see cref="NavigateTo"/> and friends say so and the caller runs its
/// legacy Lifestream + vnavmesh path unchanged.
/// <para>
/// IPC surface (PunishXIV/MappingTheRealm 2.0+ API 1+ with IsReady/StopAsync, and 1.x API 6+): ApiVersion, IsPathing, PathTo,
/// PathToInteractableById, PathToEnpc, PathToNearestEobj, Stop. All route calls complete on arrival or fault; one
/// route runs at a time. MTR plans every route before moving (3-4 s typical), shown by <see cref="StatusLine"/>.
/// </para>
/// Framework thread only: call <see cref="Tick"/> from IFramework.Update.
/// </summary>
public sealed class MtrNav : IDisposable
{
    private readonly MtrTrip _trip;
    private readonly Func<bool> _enabled;
    private readonly IPluginLog _log;
    private readonly IClientState _clientState;
    private readonly IObjectTable _objects;
    private uint _startTerritory;
    private Vector3 _startPos;

    public MtrNav(IDalamudPluginInterface pi, IPluginLog log, IClientState clientState, IObjectTable objects, Func<bool> enabled)
    {
        _log = log;
        _clientState = clientState;
        _objects = objects;
        _enabled = enabled;
        _trip = new MtrTrip(new Backend(pi, new MappingTheRealmIpc(pi)));
    }

    /// <summary>The plugin's own "use MappingTheRealm" setting is on AND MTR answers with a usable API.</summary>
    public bool IsAvailable => _enabled() && _trip.IsAvailable(out _);

    /// <summary>True when MTR is enabled, loaded, and exposes MTR 2.0+ endpoints (supports LandAndDismount).</summary>
    public bool SupportsV2 => _enabled() && _trip.SupportsV2();

    /// <summary>Why <see cref="IsAvailable"/> is false (setting off / MTR missing / too old); empty when available.</summary>
    public string UnavailableReason
    {
        get
        {
            if (!_enabled()) return "MappingTheRealm is switched off in this plugin's settings";
            return _trip.IsAvailable(out var why) ? "" : why;
        }
    }

    /// <summary>A trip is planning or travelling. Stuck detectors and hold gates treat this as "navigation in flight".</summary>
    public bool IsBusy => _trip.IsActive;

    /// <summary>
    /// True while MappingTheRealm still reports an active route, including the brief cancellation teardown
    /// after <see cref="Stop"/> / <see cref="StopAsync"/> before MTR re-enables legacy vnavmesh IPC movement.
    /// </summary>
    public bool IsBackendPathing => _trip.IsBackendPathing;

    public MtrPhase Phase => _trip.Phase;

    /// <summary>Last failure / refusal text of the trip; empty when none.</summary>
    public string Detail => _trip.Detail;

    /// <summary>One-line status (planning / travelling); empty when idle.</summary>
    public string StatusLine => _trip.StatusLine;

    public MtrBegin NavigateTo(uint territory, Vector3 position, Action<string>? onFailed = null, Action? onArrived = null) =>
        Begin(new MtrPositionRequest(territory, position), onFailed, onArrived);

    /// <summary>Travel to an area (MTR <c>PathToArea</c>); on MTR 2.0+, <paramref name="landAndDismount"/> lands and dismounts on arrival.</summary>
    public MtrBegin NavigateToArea(uint territory, Vector3 center, float radius, bool includeHeight = false, bool landAndDismount = false, Action<string>? onFailed = null, Action? onArrived = null) =>
        Begin(new MtrAreaRequest(territory, center, radius, includeHeight, landAndDismount), onFailed, onArrived);

    /// <summary>Enter a whole territory (MTR <c>PathToTerritory</c>); arrives anywhere inside it.</summary>
    public MtrBegin NavigateToTerritory(uint territory, string label = "", Action<string>? onFailed = null, Action? onArrived = null) =>
        Begin(new MtrTerritoryRequest(territory, label), onFailed, onArrived);

    public MtrBegin NavigateToNpc(uint territory, uint npcId, string label, Action<string>? onFailed = null, Action? onArrived = null) =>
        Begin(new MtrNpcRequest(territory, npcId, label), onFailed, onArrived);

    public MtrBegin NavigateToNearestEobj(uint[] eobjIds, string label, Action<string>? onFailed = null, Action? onArrived = null) =>
        Begin(new MtrNearestEobjRequest(eobjIds, label), onFailed, onArrived);

    public void Stop() => _trip.Stop();

    /// <summary>Cancel the active trip and return MTR 2.0+'s StopAsync task when available.</summary>
    public Task StopAsync() => _trip.StopAsync();

    private MtrBegin Begin(MtrRequest request, Action<string>? onFailed, Action? onArrived)
    {
        if (!_enabled()) return MtrBegin.Refused("MappingTheRealm is switched off in this plugin's settings");
        var r = _trip.Begin(request, onFailed, onArrived);
        if (r.Started)
        {
            (_startTerritory, _startPos) = PlayerNow();
            _log.Information("[MtrNav] route started: {Dest}", request.Describe());
        }
        else _log.Information("[MtrNav] not used ({Why}); legacy path", r.Reason ?? "");
        return r;
    }

    /// <summary>Framework-update tick: advances the trip and logs phase changes.</summary>
    public void Tick()
    {
        if (!_trip.IsActive) return;
        var (terr, pos) = PlayerNow();
        var progressed = terr != _startTerritory || Vector3.Distance(pos, _startPos) > 2f;
        var before = _trip.Phase;
        _trip.Poll(progressed);
        if (_trip.Phase != before)
            _log.Information("[MtrNav] {From} -> {To} {Detail}", before, _trip.Phase, _trip.Detail);
    }

    private (uint, Vector3) PlayerNow()
    {
        var p = _objects.LocalPlayer;
        return (_clientState.TerritoryType, p?.Position ?? Vector3.Zero);
    }

    public void Dispose() => _trip.Stop();

    private sealed class Backend : IMtrBackend
    {
        private readonly MappingTheRealmIpc _ipc;
        private readonly ICallGateSubscriber<bool> _isReady;
        private readonly ICallGateSubscriber<Task> _stopAsync;

        public Backend(IDalamudPluginInterface pi, MappingTheRealmIpc ipc)
        {
            _ipc = ipc;
            _isReady = pi.GetIpcSubscriber<bool>("MappingTheRealm.IsReady");
            _stopAsync = pi.GetIpcSubscriber<Task>("MappingTheRealm.StopAsync");
        }

        public bool TryProbe(out int apiVersion, out bool hasV2Endpoint)
        {
            apiVersion = 0;
            hasV2Endpoint = false;
            try
            {
                if (!_ipc.IsAvailable) return false;
                apiVersion = _ipc.ApiVersion;
                hasV2Endpoint = _isReady.HasFunction || _stopAsync.HasFunction;
                return true;
            }
            catch { return false; }
        }

        public bool IsPathing
        {
            get { try { return _ipc.IsPathing; } catch { return false; } }
        }

        public Task Start(MtrRequest request, CancellationToken token) => request switch
        {
            MtrTerritoryRequest t => _ipc.PathToTerritoryAsync(t.Territory, token),
            MtrPositionRequest p => _ipc.PathToAsync(p.Territory, p.Position, token),
            MtrAreaRequest a => _ipc.PathToAreaAsync(a.Territory, a.Center, a.Radius, a.IncludeHeight, token,
                a.LandAndDismount ? new MappingTheRealm.Ipc.MovementOptions { LandAndDismount = true } : null),
            MtrNpcRequest n when n.Territory != 0 => _ipc.PathToInteractableAsync(n.Territory, n.NpcId, token, n.Range),
            MtrNpcRequest n => _ipc.PathToEnpcAsync(n.NpcId, token),
            MtrNearestEobjRequest e => _ipc.PathToNearestEobjAsync(e.EobjIds, token),
            _ => throw new NotSupportedException(request.GetType().Name),
        };

        public void Stop() => _ipc.Stop();

        public Task StopAsync()
        {
            try
            {
                if (_stopAsync.HasFunction)
                {
                    var task = _stopAsync.InvokeFunc();
                    if (task is not null)
                    {
                        if (task.IsFaulted)
                        {
                            _ = task.Exception;
                            _ipc.Stop();
                            return Task.CompletedTask;
                        }
                        return task;
                    }
                }
            }
            catch { /* fall back to fire-and-forget Stop */ }
            _ipc.Stop();
            return Task.CompletedTask;
        }
    }
}
