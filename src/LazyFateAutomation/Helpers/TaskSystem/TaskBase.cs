using LazyFateAutomation.Helpers.Services;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Network;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Threading.Tasks;
using LazyFateAutomation.Helpers.Extensions;

namespace LazyFateAutomation.Helpers.TaskSystem;

[Flags]
public enum MovementOptions {
    None = 0,
    Mount = 1 << 0,
    Fly = 1 << 1,
    Dismount = 1 << 2,
}

public enum PathingStrategy {
    Auto = 0,
    Navmesh = 1,
    Direct = 2,
}

public static class MovementOptionsExtensions {
    extension(MovementOptions) {
        public static MovementOptions GetCurrent() {
            if (Svc.Objects.LocalPlayer.InFlight)
                return MovementOptions.Mount | MovementOptions.Fly | MovementOptions.Dismount;
            if (Svc.Objects.LocalPlayer.Mounted)
                return MovementOptions.Mount | MovementOptions.Dismount;
            return MovementOptions.None;
        }
    }
}

public readonly record struct MovementConfig(float? Tolerance, MovementOptions Movement, PathingStrategy Pathing) {
    public static MovementConfig Default => new(null, MovementOptions.None, PathingStrategy.Auto);
    public static MovementConfig Everything => new(null, MovementOptions.Mount | MovementOptions.Fly | MovementOptions.Dismount, PathingStrategy.Auto);
    public static MovementConfig GroundMove => new(null, MovementOptions.Mount | MovementOptions.Dismount, PathingStrategy.Auto);
    public static MovementConfig InteractRange => new(3, MovementOptions.None, PathingStrategy.Auto);

    public MovementConfig WithTolerance(float? tolerance) => this with { Tolerance = tolerance };
    public MovementConfig WithOptions(MovementOptions movement) => this with { Movement = movement };
    public MovementConfig WithStrategy(PathingStrategy pathing) => this with { Pathing = pathing };
}

[Flags]
public enum UiSkipOptions {
    None = 0,
    Talk = 1 << 0,
    YesNo = 1 << 1,
    Request = 1 << 2,
    SelectString = 1 << 3,
}

public abstract class TaskBase : AutoTask {
    protected sealed class NavmeshStartException(string message) : Exception(message);

    /// <summary>
    /// True only while <see cref="MoveTo"/> is actively waiting inside its post-PathfindAndMoveTo travel
    /// loop. False during pre-start phases (Mount, TeleportTo, NavmeshReady, DrainNavHandoff,
    /// TryStartNavmeshMove, and mid-travel remounts) so stuck detectors do not count mount/teleport/drain
    /// prep as a navmesh travel stall.
    /// </summary>
    protected bool IsNavmeshMoving { get; private set; }

    private readonly OverrideMovement movement = new();
    private static IPlayerCharacter? Player => Svc.Objects.LocalPlayer;

    protected TaskBase() {
        RegisterCleanup(movement);
    }

    private async Task NavmeshReady() {
        using var scope = BeginScope("WaitingForNavmesh");
        Status = "Waiting for Navmesh";
        await WaitUntil(() => Svc.Navmesh.IsReady || Svc.Navmesh.BuildProgress >= 0, "WaitForBuildStart");
        if (Svc.Navmesh.BuildProgress >= 0) {
            await WaitWhile(() => Svc.Navmesh.BuildProgress >= 0, "BuildMesh");
        }
        ErrorIf(!Svc.Navmesh.IsReady, "Failed to build navmesh for the zone");
    }

    // ---- Mapping the Realm (MTR) cross-zone / long-haul legs (0.0.3.15) -------------------------------------------------
    // MTR is a soft dependency (src/Shared/MtrNav). Every MTR path below returns "unavailable / failed" instead of throwing,
    // and the caller then runs today's aetheryte teleport + vnavmesh code unchanged. In-zone pathing never goes through here.

    protected enum MtrLeg {
        Unavailable, // MTR off / not loaded / busy with someone else's route / refused: nothing started, run the legacy path
        Arrived,
        Failed,      // the route started and died: run the legacy path
        Stopped,     // the caller's stop condition fired; MTR was stopped, do NOT fall back
    }

    /// <summary>
    ///     Runs one MTR trip to its end. The 3-4 s planning pause (MTR plans before it moves) shows as the task status and
    ///     is NOT stuck time: the MoveTracker stands down while <c>Plugin.Mtr.IsBusy</c>. A cancelled task or any exit stops MTR.
    /// </summary>
    protected async Task<MtrLeg> MtrTravel(Func<Lalalazy.MtrNav.MtrNav, Action<string>, Lalalazy.MtrNav.MtrBegin> begin, Func<bool>? stopCondition = null) {
        if (Plugin.Mtr is not { IsAvailable: true } mtr)
            return MtrLeg.Unavailable;

        using var scope = BeginScope("MtrTravel");
        Svc.Navmesh.Stop();
        await WaitWhile(() => Player.IsBusy, "WaitForNotBusyBeforeMtr");
        if (Svc.Condition[ConditionFlag.InCombat]) {
            Status = "Waiting for combat to end before travelling";
            await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndMtr");
        }

        var started = begin(mtr, why => Warning($"Mapping the Realm route failed: {why}"));
        if (!started.Started) {
            Log($"Mapping the Realm not used: {started.Reason}");
            return MtrLeg.Unavailable;
        }

        using var stop = new OnDispose(() => mtr.Stop());
        while (mtr.IsBusy) {
            Status = mtr.StatusLine;
            if (stopCondition?.Invoke() == true) {
                await StopMtrAndDrain(mtr);
                return MtrLeg.Stopped;
            }
            await NextFrame();
        }

        // Ensure MTR has finished clearing TravelHost.IsPathing (e.g. after timeout cancellation or
        // route completion) before returning so immediate vnavmesh IPC handoffs aren't rejected.
        await DrainMtrBackend(mtr);

        if (mtr.Phase == Lalalazy.MtrNav.MtrPhase.Arrived)
            return MtrLeg.Arrived;
        Warning($"Mapping the Realm route ended as {mtr.Phase}: {mtr.Detail}");
        return MtrLeg.Failed;
    }

    private async Task StopMtrAndDrain(Lalalazy.MtrNav.MtrNav mtr) {
        var stopTask = mtr.StopAsync();
        if (!stopTask.IsCompleted)
            _ = stopTask.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        var startedAt = Environment.TickCount64;
        while (FateNavCompat.ShouldContinueMtrStopDrain(!stopTask.IsCompleted, mtr.IsBackendPathing, Environment.TickCount64 - startedAt))
            await NextFrame();
        if (stopTask.IsFaulted)
            _ = stopTask.Exception;
        if (!stopTask.IsCompleted || mtr.IsBackendPathing)
            Warning($"Mapping the Realm stop drain timed out after {FateNavCompat.MtrStopDrainTimeoutMs}ms (stopDone={stopTask.IsCompleted}, mtrPathing={mtr.IsBackendPathing}).");
    }

    private async Task DrainMtrBackend(Lalalazy.MtrNav.MtrNav mtr) {
        var startedAt = Environment.TickCount64;
        while (FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: false, mtr.IsBackendPathing, Environment.TickCount64 - startedAt))
            await NextFrame();
    }

    private async Task DrainNavHandoff(long startedAt, Func<bool>? stopCondition = null) {
        while (FateNavCompat.ShouldWaitBeforePathfindStart(
                   Plugin.Mtr?.IsBackendPathing == true,
                   Svc.Navmesh.PathfindingInProgress,
                   Environment.TickCount64 - startedAt)) {
            if (stopCondition?.Invoke() == true)
                return;
            await NextFrame();
        }
    }

    private async Task<FateNavCompat.NavStartResult> TryStartNavmeshMove(Vector3 dest, bool fly, Func<bool>? stopCondition, string failureLabel) {
        await NavmeshReady();
        // Share a single MtrStopDrainTimeoutMs budget across the initial drain and retry drains so a
        // stuck external route cannot multiply the timeout across PathfindStartMaxAttempts.
        var drainStartedAt = Environment.TickCount64;
        await DrainNavHandoff(drainStartedAt, stopCondition);

        var result = await FateNavCompat.TryStartPathfindAsync(
            isBlocked: () => !Svc.Navmesh.IsReady || Plugin.Mtr?.IsBackendPathing == true || Svc.Navmesh.PathfindingInProgress,
            startPathfind: () => Svc.Navmesh.PathfindAndMoveTo(dest, fly),
            stopCondition: stopCondition,
            waitBeforeRetry: async () => {
                await NextFrame(FateNavCompat.PathfindStartRetryDelayFrames);
                if (!Svc.Navmesh.IsReady)
                    await NavmeshReady();
                await DrainNavHandoff(drainStartedAt, stopCondition);
            });

        if (result != FateNavCompat.NavStartResult.Exhausted)
            return result;

        var detail = $"{failureLabel} (dest={dest}, fly={fly}, meshReady={Svc.Navmesh.IsReady}, mtrPathing={Plugin.Mtr?.IsBackendPathing == true}, pathfindInProgress={Svc.Navmesh.PathfindingInProgress})";
        Warning(detail);
        throw new NavmeshStartException(detail);
    }

    /// <summary>
    ///     Cross-zone travel: Mapping the Realm when it is available (<paramref name="wholeZone"/> = arrive anywhere in the
    ///     territory, else to the position), otherwise - or when MTR refuses or fails - the aetheryte teleport exactly as before.
    ///     Returns false only when there is no way in at all (a zone without a teleport aetheryte while MTR is unavailable);
    ///     the caller must then not pretend it moved.
    /// </summary>
    protected async Task<bool> TravelTo(uint territoryId, Vector3 destination, bool wholeZone = false) {
        using var scope = BeginScope("TravelTo");
        if (Svc.ClientState.TerritoryType == territoryId)
            return true; // already in the right zone

        var name = FateToolKit.GetZoneName(territoryId);
        var route = FateZoneLogic.ChooseCrossZoneRoute(FateZones.MtrOn, FateZones.CanTeleportInto(territoryId));
        if (route == FateZoneLogic.CrossZoneRoute.Mtr) {
            var leg = await MtrTravel((mtr, fail) => wholeZone
                ? mtr.NavigateToTerritory(territoryId, name, fail)
                : mtr.NavigateTo(territoryId, destination, fail));
            if (leg == MtrLeg.Arrived) {
                await WaitUntil(() => Player.Available, "WaitForPlayerAfterMtr");
                if (Svc.ClientState.TerritoryType == territoryId)
                    return true;
                Warning($"Mapping the Realm finished but the player is not in {name}");
            }
            Warning($"Mapping the Realm did not reach {name} ({leg}); using the aetheryte teleport instead");
            route = FateZoneLogic.ChooseCrossZoneRoute(false, FateZones.CanTeleportInto(territoryId));
        }

        if (route == FateZoneLogic.CrossZoneRoute.Teleport) {
            await TeleportTo(territoryId, destination);
            return true;
        }

        Warning($"No route into {name}: it has no teleport aetheryte and Mapping the Realm is not available");
        return false;
    }

    protected async Task MoveToFlag(MovementConfig config, bool allowTeleportIfFaster = true, Func<bool>? stopCondition = null, Func<Task>? onStopReached = null) {
        using var scope = BeginScope("MoveToFlag");
        if (FlagMapMarker.Get() is not { } flag) {
            Error($"No flag set!");
            return;
        }
        await TeleportTo(flag.TerritoryId, flag.Position.ToVector3());
        await NavmeshReady();
        if (Svc.Navmesh.FlagToPoint() is not { } pof) {
            Error($"Unable to convert flag to point on floor");
            return;
        }
        await MoveTo(pof, config, allowTeleportIfFaster, stopCondition, onStopReached);
    }

    protected async Task MoveTo(Vector3 dest, MovementConfig config, bool allowTeleportIfFaster = true, Func<bool>? stopCondition = null, Func<Task>? onStopReached = null) {
        using var scope = BeginScope("MoveTo");
        await WaitUntil(() => Player.Available, "WaitingForPlayer");
        var tolerance = FateNavCompat.ResolveTolerance(config.Tolerance, Svc.Navmesh.GetTolerance);
        if (Player.WithinRange(dest, tolerance)) {
            if (config.Movement.HasFlag(MovementOptions.Dismount) && Player.Mounted)
                await Dismount();
            return;
        }

        var farLeg = allowTeleportIfFaster && Coords.IsTeleportingFaster(dest);
        if (FateZoneLogic.RouteFarLegViaMtr(allowTeleportIfFaster, farLeg, FateZones.MtrOn)) {
            // A long leg: MTR's shortest-route planner decides walk / fly / teleport instead of the fixed aetheryte rule.
            // On MTR 2.0+, request LandAndDismount via PathToArea when this move wants to dismount (issue #53).
            var useAreaLand = FateNavCompat.ShouldUseMtrLandAndDismount(
                FateZones.MtrOn,
                Plugin.Mtr?.SupportsV2 == true,
                config.Movement.HasFlag(MovementOptions.Dismount));
            var leg = await MtrTravel((mtr, fail) => useAreaLand
                ? mtr.NavigateToArea(Svc.ClientState.TerritoryType, dest, MathF.Max(tolerance, 1f), includeHeight: false, landAndDismount: true, fail)
                : mtr.NavigateTo(Svc.ClientState.TerritoryType, dest, fail), stopCondition);
            if (leg == MtrLeg.Stopped) {
                Svc.Navmesh.Stop();
                if (onStopReached is not null)
                    await onStopReached();
                return;
            }
            if (leg == MtrLeg.Arrived) {
                farLeg = false; // vnavmesh finishes the last stretch (usually nothing)
                if (Player.WithinRange(dest, tolerance) || (!Player.Mounted && Player.FlatDistanceTo(dest) <= tolerance)) {
                    if (config.Movement.HasFlag(MovementOptions.Dismount) && Player.Mounted)
                        await Dismount();
                    return;
                }
            }
            else {
                Warning($"Mapping the Realm leg ended as {leg}; using the aetheryte teleport rule");
                farLeg = Coords.IsTeleportingFaster(dest); // legacy path, unchanged
            }
        }
        if (farLeg) {
            await TeleportTo(Svc.ClientState.TerritoryType, dest, allowSameZoneTeleport: true);
            await WaitWhile(() => Player.IsBusy, "WaitForAvailable");
        }

        if (config.Movement.HasFlag(MovementOptions.Mount) || config.Movement.HasFlag(MovementOptions.Fly)) {
            await Mount();
            // Retry mounting loop until successful if CanMount is true (e.g. if combat started during cast)
            while (Player.CanMount && !Player.Mounted) {
                if (Svc.Condition[ConditionFlag.InCombat]) {
                    Status = "Waiting for combat to end to mount";
                    await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndMountRetry");
                }
                await Mount();
                if (!Player.Mounted) {
                    await NextFrame(30); // wait 0.5s before retrying
                }
            }
        }

        if (config.Pathing == PathingStrategy.Direct)
            await MoveToDirectly(dest, tolerance);
        else {
            var fly = Player.InFlight || config.Movement.HasFlag(MovementOptions.Fly) && Control.CanFly;
            var startResult = await TryStartNavmeshMove(dest, fly, stopCondition, "Failed to start pathfinding to destination");
            if (startResult == FateNavCompat.NavStartResult.Stopped) {
                if (onStopReached is not null) {
                    Svc.Navmesh.Stop();
                    await onStopReached();
                }
                return;
            }
            Status = $"Moving to {dest}";
            using var stop = new OnDispose(Svc.Navmesh.Stop);
            using var restoreMovement = new OnDispose(() => Svc.Navmesh.SetMovementAllowed(true));
            var prevNavmeshMoving = IsNavmeshMoving;
            using var restoreNavmeshFlag = new OnDispose(() => IsNavmeshMoving = prevNavmeshMoving);
            IsNavmeshMoving = true;

            var wasCasting = false;
            if (stopCondition is null) {
                while (!Player.WithinRange(dest, tolerance)) {
                    // Check if we got dismounted mid-travel and need to remount
                    if (config.Movement.HasFlag(MovementOptions.Mount) && Player.CanMount && !Player.Mounted) {
                        IsNavmeshMoving = false;
                        Svc.Navmesh.Stop();
                        while (Player.CanMount && !Player.Mounted) {
                            if (Svc.Condition[ConditionFlag.InCombat]) {
                                Status = "Waiting for combat to end to remount";
                                await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndMountRetry");
                            }
                            await Mount();
                            if (!Player.Mounted) {
                                await NextFrame(30);
                            }
                        }
                        var resumeFly = Player.InFlight || config.Movement.HasFlag(MovementOptions.Fly) && Control.CanFly;
                        await TryStartNavmeshMove(dest, resumeFly, stopCondition: null, "Failed to resume pathfinding to destination");
                        IsNavmeshMoving = true;
                    }

                    var isCasting = Player?.IsCasting ?? false;
                    if (isCasting != wasCasting) {
                        Svc.Navmesh.SetMovementAllowed(!isCasting);
                        wasCasting = isCasting;
                    }
                    await NextFrame();
                }
            }
            else {
                var stoppedDuringResume = false;
                while (!(Player.WithinRange(dest, tolerance) || stopCondition())) {
                    // Check if we got dismounted mid-travel and need to remount
                    if (config.Movement.HasFlag(MovementOptions.Mount) && Player.CanMount && !Player.Mounted) {
                        IsNavmeshMoving = false;
                        Svc.Navmesh.Stop();
                        while (Player.CanMount && !Player.Mounted) {
                            if (Svc.Condition[ConditionFlag.InCombat]) {
                                Status = "Waiting for combat to end to remount";
                                await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndMountRetry");
                            }
                            await Mount();
                            if (!Player.Mounted) {
                                await NextFrame(30);
                            }
                        }
                        var resumeFly = Player.InFlight || config.Movement.HasFlag(MovementOptions.Fly) && Control.CanFly;
                        if (await TryStartNavmeshMove(dest, resumeFly, stopCondition, "Failed to resume pathfinding to destination") == FateNavCompat.NavStartResult.Stopped) {
                            stoppedDuringResume = true;
                            break;
                        }
                        IsNavmeshMoving = true;
                    }

                    var isCasting = Player?.IsCasting ?? false;
                    if (isCasting != wasCasting) {
                        Svc.Navmesh.SetMovementAllowed(!isCasting);
                        wasCasting = isCasting;
                    }
                    await NextFrame();
                }
                IsNavmeshMoving = prevNavmeshMoving;
                if ((stoppedDuringResume || stopCondition()) && onStopReached is not null) {
                    Svc.Navmesh.Stop(); // must be stopped because onStopReached's MoveTo (if present) calls !PathfindingInProgress
                    await onStopReached();
                }
            }
        }

        if (config.Movement.HasFlag(MovementOptions.Dismount) && Player.WithinRange(dest, tolerance)) // only dismount if we're close
            await Dismount();
    }

    protected async Task MoveToDirectly(Vector3 dest, Func<bool> stopCondition) {
        using var scope = BeginScope("MoveDirectly");
        if (stopCondition())
            return;

        Status = $"Moving to {dest}";
        var wasCasting = false;
        using var stop = new OnDispose(() => movement.Enabled = false);
        
        while (!stopCondition()) {
            var isCasting = Player?.IsCasting ?? false;
            if (isCasting != wasCasting) {
                movement.Enabled = !isCasting;
                wasCasting = isCasting;
            }
            if (!isCasting) {
                movement.DesiredPosition = dest;
            }
            await NextFrame();
        }
    }

    protected async Task MoveToDirectly(Vector3 dest, float tolerance) {
        using var scope = BeginScope("MoveDirectlyWithTolerance");
        await MoveToDirectly(dest, () => Player.WithinRange(dest, tolerance));
    }

    protected async Task MoveDirectlyWithTimeout(Vector3 dest, Func<bool> stopCondition, long timeoutMs) {
        using var scope = BeginScope("MoveDirectlyWithTimeout");
        if (stopCondition())
            return;

        var deadline = Environment.TickCount64 + timeoutMs;
        var enabled = false;
        using var stop = new OnDispose(() => movement.Enabled = false);
        while (!stopCondition() && Environment.TickCount64 < deadline) {
            var isCasting = Player?.IsCasting ?? false;
            var wantEnabled = !isCasting;
            if (wantEnabled)
                movement.DesiredPosition = dest;
            if (wantEnabled != enabled) {
                movement.Enabled = wantEnabled;
                enabled = wantEnabled;
            }
            await NextFrame();
        }
    }

    protected async Task TeleportTo(uint territoryId, FlagMapMarker flag, bool allowSameZoneTeleport = false)
        => await TeleportTo(territoryId, new Vector3(flag.XFloat, 0, flag.YFloat), allowSameZoneTeleport);

    protected async Task TeleportTo(uint territoryId, Vector3 destination, bool allowSameZoneTeleport = false) {
        using var scope = BeginScope("Teleport");
        if (!allowSameZoneTeleport && Svc.ClientState.TerritoryType == territoryId)
            return; // already in correct zone

        Svc.Navmesh.Stop();
        await WaitWhile(() => Player.IsBusy, "WaitForNotBusyBeforeTeleport");

        if (Svc.Condition[ConditionFlag.InCombat]) {
            Status = "Waiting for combat to end before teleporting";
            await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndTeleport");
        }

        var closestAetheryteId = Coords.FindClosestAetheryte(territoryId, destination) ?? 0;
        var teleportAetheryteId = Coords.FindPrimaryAetheryte(closestAetheryteId);
        ErrorIf(teleportAetheryteId == 0, $"Failed to find aetheryte in [{territoryId}] {Svc.Data.GetRef<Sheets.TerritoryType>(territoryId).Value.PlaceName.Value.Name}");
        
        if (Svc.Data.GetRef<Sheets.Aetheryte>(teleportAetheryteId) is { Value.Territory.RowId: var destinationId, Value.PlaceName.Value.Name: var destinationName } && Svc.ClientState.TerritoryType != destinationId) {
            Status = $"Teleporting to {destinationName}";
            
            var success = false;
            for (var attempt = 0; attempt < 3; attempt++) {
                if (ActionManager.Teleport(teleportAetheryteId)) {
                    success = true;
                    break;
                }
                Warning($"Teleport attempt {attempt + 1} failed. Waiting to retry...");
                await NextFrame(30); // wait 0.5s before retrying
            }
            
            var started = false;
            if (success) {
                // Wait up to 2 seconds for teleport cast to start
                for (var i = 0; i < 100; i++) {
                    if (Player.IsBusy) {
                        started = true;
                        break;
                    }
                    await NextFrame();
                }
            }
            
            if (started) {
                await WaitUntilTerritory(destinationId);
            } else {
                Warning($"Teleport to {destinationName} failed to start casting. Attempting Return as fallback.");
                Svc.Chat.PrintMessage("Teleport stuck. Executing '/return' to reset...");
                Svc.Chat.ExecuteCommand("/return");
                // Wait for and accept the Return confirmation dialog
                await WaitUntilSkipping(
                    () => Player.IsBusy || AtkUnitBase.IsAddonReady("SelectYesno"),
                    "WaitReturnConfirm",
                    UiSkipOptions.None
                );
                if (AtkUnitBase.IsAddonReady("SelectYesno"))
                    AddonSelectYesno.Yes();
                // Wait for Return cast to start and finish
                var returnStarted = false;
                for (var j = 0; j < 100; j++) {
                    if (Player.IsBusy) {
                        returnStarted = true;
                        break;
                    }
                    await NextFrame();
                }
                if (returnStarted) {
                    await WaitUntil(() => !Player.IsBusy, "ReturnFinish");
                } else {
                    Warning("Failed to start Return to reset stuck teleport state.");
                }
            }
            
            if (destinationId == territoryId) return; // we're in target zone; otherwise fall through to aethernet to get from primary zone to target zone
        }

        if (Svc.ClientState.TerritoryType == territoryId) {
            Status = "Teleporting to aetheryte";
            
            var success = false;
            for (var attempt = 0; attempt < 3; attempt++) {
                if (ActionManager.Teleport(teleportAetheryteId)) {
                    success = true;
                    break;
                }
                Warning($"Same-zone teleport attempt {attempt + 1} failed. Waiting to retry...");
                await NextFrame(30);
            }
            
            var started = false;
            if (success) {
                // Wait up to 2 seconds for same-zone teleport cast to start
                for (var i = 0; i < 100; i++) {
                    if (Player.IsBusy) {
                        started = true;
                        break;
                    }
                    await NextFrame();
                }
            }
            
            if (started) {
                await WaitUntil(() => !Player.IsBusy, "TeleportFinish");
            } else {
                Warning("Same-zone teleport failed to start casting. Attempting Return as fallback.");
                Svc.Chat.PrintMessage("Teleport stuck. Executing '/return' to reset...");
                Svc.Chat.ExecuteCommand("/return");
                // Wait for and accept the Return confirmation dialog
                await WaitUntilSkipping(
                    () => Player.IsBusy || AtkUnitBase.IsAddonReady("SelectYesno"),
                    "WaitReturnConfirm",
                    UiSkipOptions.None
                );
                if (AtkUnitBase.IsAddonReady("SelectYesno"))
                    AddonSelectYesno.Yes();
                // Wait for Return cast to start and finish
                var returnStarted = false;
                for (var j = 0; j < 100; j++) {
                    if (Player.IsBusy) {
                        returnStarted = true;
                        break;
                    }
                    await NextFrame();
                }
                if (returnStarted) {
                    await WaitUntil(() => !Player.IsBusy, "ReturnFinish");
                } else {
                    Warning("Failed to start Return to reset stuck teleport state.");
                }
            }

            if (teleportAetheryteId == closestAetheryteId) return;

            var (aetheryteId, aetherytePos) = Coords.FindAetheryte(teleportAetheryteId);
            if (!Player.WithinRange(aetherytePos, 15))
                await MoveTo(aetherytePos, MovementConfig.GroundMove.WithTolerance(10));
            ErrorIf(!TargetSystem.InteractWith(aetheryteId), "Failed to interact with aetheryte");
            await WaitUntilSkipping(() => AtkUnitBase.IsAddonReady("SelectString"), "WaitSelectAethernet", UiSkipOptions.Talk);
            PacketDispatcher.TeleportToAethernet(teleportAetheryteId, closestAetheryteId);
            await WaitUntil(() => Player.IsBusy, "TeleportStart");
            await WaitUntil(() => Svc.ClientState.TerritoryType == territoryId && GameMain.IsTerritoryLoaded && Player.Interactable, "TeleportFinish");
            return;
        }

        if (teleportAetheryteId != closestAetheryteId) {
            Status = $"Interacting with aethernet to get to [{territoryId}]";
            var (aetheryteId, aetherytePos) = Coords.FindAetheryte(teleportAetheryteId);
            await MoveTo(aetherytePos, MovementConfig.Default.WithTolerance(10));
            ErrorIf(!TargetSystem.InteractWith(aetheryteId), "Failed to interact with aetheryte");
            await WaitUntilSkipping(() => AtkUnitBase.IsAddonReady("SelectString"), "WaitSelectAethernet", UiSkipOptions.Talk);
            PacketDispatcher.TeleportToAethernet(teleportAetheryteId, closestAetheryteId);
            await WaitUntil(() => Player.IsBusy, "TeleportStart"); // TODO: something better
            await WaitUntil(() => Svc.ClientState.TerritoryType == territoryId && GameMain.IsTerritoryLoaded && Player.Interactable, "TeleportFinish");
        }

        if (territoryId == 886) {
            // firmament special case
            Status = $"Interacting with aetheryte to get to the Firmament";
            var (aetheryteId, aetherytePos) = Coords.FindAetheryte(teleportAetheryteId);
            await MoveTo(aetherytePos, MovementConfig.Default.WithTolerance(10));
            ErrorIf(!TargetSystem.InteractWith(aetheryteId), "Failed to interact with aetheryte");
            await WaitUntilSkipping(() => AtkUnitBase.IsAddonReady("SelectString"), "WaitSelectFirmament", UiSkipOptions.Talk);
            PacketDispatcher.TeleportToFirmament(teleportAetheryteId);
            await WaitUntilTerritory(territoryId);
        }

        // I think this check gives more problems than it solves
        WarningIf(Svc.ClientState.TerritoryType != territoryId, $"Failed to teleport to expected zone (exp: {territoryId}, act: {Svc.ClientState.TerritoryType})");
    }

    protected async Task Mount() {
        using var scope = BeginScope(nameof(Mount));
        if (!Player.CanMount) return; // early return if not in mounting territories
        if (Player.Mounted) return;

        if (Svc.Condition[ConditionFlag.InCombat]) {
            Status = "Waiting for combat to end before mounting";
            await WaitWhile(() => Svc.Condition[ConditionFlag.InCombat], "WaitForCombatEndMount");
        }

        Status = "Mounting";
        while (!Player.Mounted && !Svc.Condition[ConditionFlag.InCombat]) {
            if (!Player.IsBusy && !ActionManager.IsActionInUse(ActionType.GeneralAction, 24))
                ActionManager.UseAction(ActionType.GeneralAction, 24);
            await NextFrame();
        }
    }

    protected async Task Dismount() {
        using var scope = BeginScope("Dismount");
        if (Player is null || !Player.Mounted) return;

        // If airborne and MTR 2.0+ is enabled & available, let MTR land on verified ground and dismount natively (issue #53).
        if (Player.InFlight && FateNavCompat.ShouldUseMtrLandAndDismount(FateZones.MtrOn, Plugin.Mtr?.SupportsV2 == true, wantsDismount: true)) {
            Status = "Landing (Mapping the Realm)";
            var anchor = Player.Position;
            var leg = await MtrTravel((mtr, fail) =>
                mtr.NavigateToArea(Svc.ClientState.TerritoryType, anchor, 8f, includeHeight: false, landAndDismount: true, fail));
            if (Player is null || !Player.Mounted)
                return;
            Log($"MTR landing leg ended as {leg} (mounted={Player.Mounted}, inFlight={Player.InFlight}); falling back to local dismount.");
        }

        // Descend to ground while airborne: check NearestPointReachable first, then PointOnFloor for hovers > 5y above ground.
        // Run without MovementOptions.Dismount (no recursion), without teleporting, and with a bounded stopCondition.
        if (Player.InFlight) {
            var landingPoint = Svc.Navmesh.NearestPointReachable(Player.Position)
                ?? Svc.Navmesh.PointOnFloor(Player.Position, allowUnlandable: false, halfExtentXZ: 5f);
            if (landingPoint is { } nearestPoint) {
                var startedAt = Environment.TickCount64;
                var lastActiveAt = startedAt;
                var landingTol = FateNavCompat.ResolveTolerance(null, Svc.Navmesh.GetTolerance);
                try {
                    await MoveTo(nearestPoint,
                        new MovementConfig(landingTol, MovementOptions.Mount | MovementOptions.Fly, PathingStrategy.Auto),
                        allowTeleportIfFaster: false,
                        stopCondition: () => {
                            if (Player is null) return true;
                            var now = Environment.TickCount64;
                            var running = Svc.Navmesh.IsRunning();
                            var pathing = Svc.Navmesh.PathfindingInProgress;
                            if (running || pathing) lastActiveAt = now;
                            return FateNavCompat.ShouldEndDismountDescent(
                                Player.Mounted, Player.InFlight, Player.IsAirDismountable,
                                Player.WithinRange(nearestPoint, MathF.Max(landingTol, 1.5f)),
                                running, pathing, now - lastActiveAt, now - startedAt);
                        });
                }
                catch (NavmeshStartException ex) {
                    Warning($"Dismount descent could not start ({ex.Message}); proceeding to manual dismount.");
                }
            }
            else
                Warning($"No nearest landable point found from {Player.Position}. Dismounting may fail");
        }

        Status = "Dismounting";
        var dismountStart = Environment.TickCount64;
        var nextActionAt = 0L;
        while (Player is not null && Player.Mounted) {
            var now = Environment.TickCount64;
            if (now - dismountStart >= FateNavCompat.DismountLoopTimeoutMs) {
                Warning($"Dismount timed out after {FateNavCompat.DismountLoopTimeoutMs / 1000}s (inFlight={Player.InFlight}, airDismountable={Player.IsAirDismountable}, pos={Player.Position})");
                break;
            }
            if (now >= nextActionAt) {
                nextActionAt = now + 250;
                if (Player.InFlight && !Player.IsAirDismountable) {
                    Log("Descending");
                    ActionManager.UseAction(ActionType.GeneralAction, 23);
                }
                else if (Player.InFlight && Player.IsAirDismountable) {
                    Log("Air Dismount");
                    GameMain.ExecuteLocationCommand(LocationCommandFlag.Dismount, Player.Position, (int)Player.PackedRotation);
                }
                else if (Player.Mounted && !Player.InFlight) {
                    Log("Ground Dismount");
                    GameMain.ExecuteCommand(CommandFlag.Dismount, 1);
                }
            }
            await NextFrame();
        }
    }

    protected async Task WaitUntilSkipping(Func<bool> condition, string scopeName, UiSkipOptions skip) {
        using var scope = BeginScope(scopeName);
        var startTime = Environment.TickCount64;
        while (!condition()) {
            var talkReady = AtkUnitBase.IsAddonReady("Talk");
            var yesNoReady = AtkUnitBase.IsAddonReady("SelectYesno");
            var requestReady = AtkUnitBase.IsAddonReady("Request");
            var selectStringReady = AtkUnitBase.IsAddonReady("SelectString");

            if (skip.HasFlag(UiSkipOptions.Talk) && talkReady) {
                Log("progressing talk...");
                AddonTalk.Progress();
            }
            if (skip.HasFlag(UiSkipOptions.YesNo) && yesNoReady) {
                Log("progressing yes/no...");
                AddonSelectYesno.Yes();
            }
            if (skip.HasFlag(UiSkipOptions.Request) && requestReady) {
                Log("progressing request...");
                AgentNpcTrade.TurnInRequests();
            }
            if (skip.HasFlag(UiSkipOptions.SelectString) && selectStringReady) {
                Log("progressing select string...");
                AddonSelectString.Select(0);
            }

            // If we've been waiting for at least 1.5 seconds, and the player is not busy and no dialogue addons are open, we're done.
            if (Environment.TickCount64 - startTime > 1500 && !Player.IsBusy && !talkReady && !yesNoReady && !requestReady && !selectStringReady) {
                Log("Dialogue closed and player is not busy, exiting wait");
                break;
            }

            Log("waiting...");
            await NextFrame();
        }
    }

    protected async Task WaitUntilTerritory(uint territoryId) {
        using var scope = BeginScope("WaitUntilTerritory");
        await WaitUntil(() => Svc.ClientState.TerritoryType == territoryId && GameMain.IsTerritoryLoaded && Player.Interactable, "WaitingForTerritory");
    }

    protected async Task InteractWith(IGameObject obj, Func<bool>? waitUntil = null, int? selectStringIndex = null, UiSkipOptions skip = UiSkipOptions.None) {
        using var scope = BeginScope("InteractWith");

        if (!obj.IsInInteractRange()) {
            Log("Not in interact range, moving closer");
            await MoveToDirectly(obj.Position, obj.IsInInteractRange);
        }

        Status = $"Interacting with {obj.GameObjectId}";
        await WaitWhile(() => Player.IsJumping, "WaitForAbleToInteract");
        const int maxAttempts = 5;
        for (var attempt = 0; attempt < maxAttempts; attempt++) {
            if (TargetSystem.InteractWith(obj.GameObjectId)) {
                if (selectStringIndex is { } index) {
                    await WaitUntil(() => AtkUnitBase.IsAddonReady("SelectString"), "WaitingForSelectString");
                    AddonSelectString.Select(index);
                }
                if (waitUntil is { } condition) {
                    await WaitUntilSkipping(condition, "WaitingForNpcInteractionToFinish", skip);
                    return;
                }
                else return;
            }
            await NextFrame();
        }
        ErrorIf(true, $"Failed to interact with object after {maxAttempts} tries");
    }
}
