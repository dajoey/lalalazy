// Client for Mapping The Realm IPC (API 6), copied unchanged from the docs folder that ships with
// Mapping The Realm 1.0.0.16 (Knightmore, puni.sh). Its IPC.md says to copy this file and
// MovementOptions.cs into the calling plugin.
using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

using MovementPolicy = (bool UseMount, bool UseMountRoulette, uint MountId, bool UseFlight, bool UseSprint, uint MinMountDistance, uint MinRunDistance);

namespace MappingTheRealm.Ipc;

public sealed class MappingTheRealmIpc
{
    private readonly ICallGateSubscriber<int> version;
    private readonly ICallGateSubscriber<bool> isPathing;
    private readonly ICallGateSubscriber<uint, MovementOptions?, Task> pathToTerritory;
    private readonly ICallGateSubscriber<uint, Vector3, MovementOptions?, Task> pathTo;
    private readonly ICallGateSubscriber<uint, Vector3, float, bool, MovementOptions?, Task> pathToArea;
    private readonly ICallGateSubscriber<MovementPolicy> getMovementPolicy;
    private readonly ICallGateSubscriber<uint, Vector3, int, MovementOptions?, Task> pathToHousing;
    private readonly ICallGateSubscriber<uint, int, int, MovementOptions?, Task> pathToHousingPlot;
    private readonly ICallGateSubscriber<uint, Vector3, uint, float, MovementOptions?, Task> pathToInteractable;
    private readonly ICallGateSubscriber<uint, uint, float, MovementOptions?, Task> pathToInteractableById;
    private readonly ICallGateSubscriber<uint, Vector3, uint[], MovementOptions?, Task> pathToAnyInteractable;
    private readonly ICallGateSubscriber<uint, Vector3, uint, int, MovementOptions?, Task> pathToHousingInteractable;
    private readonly ICallGateSubscriber<uint, MovementOptions?, Task> pathToEnpc;
    private readonly ICallGateSubscriber<uint, Vector3, CancellationToken, MovementOptions?, Task<bool>> canReach;
    private readonly ICallGateSubscriber<uint[], MovementOptions?, Task> pathToNearestEobj;
    private readonly ICallGateSubscriber<object> stop;

    public MappingTheRealmIpc(IDalamudPluginInterface pluginInterface)
    {
        version = pluginInterface.GetIpcSubscriber<int>("MappingTheRealm.ApiVersion");
        isPathing = pluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");
        pathToTerritory = pluginInterface.GetIpcSubscriber<uint, MovementOptions?, Task>("MappingTheRealm.PathToTerritory");
        pathTo = pluginInterface.GetIpcSubscriber<uint, Vector3, MovementOptions?, Task>("MappingTheRealm.PathTo");
        pathToArea = pluginInterface.GetIpcSubscriber<uint, Vector3, float, bool, MovementOptions?, Task>("MappingTheRealm.PathToArea");
        getMovementPolicy = pluginInterface.GetIpcSubscriber<MovementPolicy>("MappingTheRealm.GetMovementPolicy");
        pathToHousing = pluginInterface.GetIpcSubscriber<uint, Vector3, int, MovementOptions?, Task>("MappingTheRealm.PathToHousing");
        pathToHousingPlot = pluginInterface.GetIpcSubscriber<uint, int, int, MovementOptions?, Task>("MappingTheRealm.PathToHousingPlot");
        pathToInteractable = pluginInterface.GetIpcSubscriber<uint, Vector3, uint, float, MovementOptions?, Task>("MappingTheRealm.PathToInteractable");
        pathToInteractableById = pluginInterface.GetIpcSubscriber<uint, uint, float, MovementOptions?, Task>("MappingTheRealm.PathToInteractableById");
        pathToAnyInteractable = pluginInterface.GetIpcSubscriber<uint, Vector3, uint[], MovementOptions?, Task>("MappingTheRealm.PathToAnyInteractable");
        pathToHousingInteractable = pluginInterface.GetIpcSubscriber<uint, Vector3, uint, int, MovementOptions?, Task>("MappingTheRealm.PathToHousingInteractable");
        pathToEnpc = pluginInterface.GetIpcSubscriber<uint, MovementOptions?, Task>("MappingTheRealm.PathToEnpc");
        canReach = pluginInterface.GetIpcSubscriber<uint, Vector3, CancellationToken, MovementOptions?, Task<bool>>("MappingTheRealm.CanReach");
        pathToNearestEobj = pluginInterface.GetIpcSubscriber<uint[], MovementOptions?, Task>("MappingTheRealm.PathToNearestEobj");
        stop = pluginInterface.GetIpcSubscriber<object>("MappingTheRealm.Stop");
    }

    public bool IsAvailable => version.HasFunction;
    public int ApiVersion => version.InvokeFunc();
    public bool IsPathing => isPathing.InvokeFunc();

    public Task PathToTerritoryAsync(uint territory, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToTerritory.InvokeFunc(territory, movementOptions), token);

    public Task PathToAsync(uint territory, Vector3 position, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathTo.InvokeFunc(territory, position, movementOptions), token);

    public Task PathToAreaAsync(uint territory, Vector3 center, float radius, bool includeHeight, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToArea.InvokeFunc(territory, center, radius, includeHeight, movementOptions), token);

    public Task PathToHousingAsync(uint territory, Vector3 position, int ward, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToHousing.InvokeFunc(territory, position, ward, movementOptions), token);

    public Task PathToHousingPlotAsync(uint territory, int ward, int plot, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToHousingPlot.InvokeFunc(territory, ward, plot, movementOptions), token);

    public Task PathToInteractableAsync(uint territory, Vector3 position, uint baseId, CancellationToken token, float range = 0,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToInteractable.InvokeFunc(territory, position, baseId, range, movementOptions), token);

    public Task PathToInteractableAsync(uint territory, uint baseId, CancellationToken token, float range = 0,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToInteractableById.InvokeFunc(territory, baseId, range, movementOptions), token);

    public Task PathToAnyInteractableAsync(uint territory, Vector3 position, uint[] baseIds, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToAnyInteractable.InvokeFunc(territory, position, baseIds, movementOptions), token);

    public Task PathToHousingInteractableAsync(uint territory, Vector3 position, uint baseId, int ward, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToHousingInteractable.InvokeFunc(territory, position, baseId, ward, movementOptions), token);

    public Task PathToEnpcAsync(uint enpcId, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToEnpc.InvokeFunc(enpcId, movementOptions), token);

    public Task PathToNearestEobjAsync(uint[] eobjIds, CancellationToken token,
        MovementOptions? movementOptions = null) =>
        RunRouteAsync(() => pathToNearestEobj.InvokeFunc(eobjIds, movementOptions), token);

    public Task<bool> CanReachAsync(uint territory, Vector3 position, CancellationToken token,
        MovementOptions? movementOptions = null)
    {
        token.ThrowIfCancellationRequested();
        RequireVersion(6);
        return canReach.InvokeFunc(territory, position, token, movementOptions).WaitAsync(token);
    }

    public MovementPolicy GetMovementPolicy()
    {
        RequireVersion(4);
        return getMovementPolicy.InvokeFunc();
    }

    private async Task RunRouteAsync(Func<Task> start, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireVersion(6);
        var route = start();
        using var cancellation = token.Register(Stop);
        await route.WaitAsync(token);
    }

    private void RequireVersion(int minimumVersion)
    {
        if (version.InvokeFunc() < minimumVersion)
            throw new InvalidOperationException($"This call requires MappingTheRealm IPC version {minimumVersion} or later.");
    }

    public void Stop()
    {
        try { stop.InvokeAction(); }
        catch (IpcNotReadyError) { }
    }
}
