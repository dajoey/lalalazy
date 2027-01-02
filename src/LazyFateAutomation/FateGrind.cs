using Dalamud.Game.ClientState.Objects.Types;
using DalamudObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using TerritoryIntendedUse = FFXIVClientStructs.FFXIV.Client.Enums.TerritoryIntendedUse;

namespace LazyFateAutomation;

internal sealed class FateGrind(FateToolKit tweak) : TaskBase {

    private int PullSize => Player.ClassJob.Value switch {
        var cj when cj.IsTank => 0, // unlimited
        var cj when cj.IsDps => 3,
        var cj when cj.IsHealer => 5,
        _ => 1,
    };

    protected override async Task Execute() {
        _focusedEmptyZones.Clear();
        _focusPoolSnapshot = null;
        _retainerCooldownUntilMs = 0;
        _lastRetainerPollMs = 0;
        _consecutiveNavStartFailures = 0;
        _chainWatch.Clear();
        _chainWatchTerritoryId = 0;
        PriorityFollowUpFateId = null;
        _lastEngagedFateId = null;
        _lastEngagedFateTerritoryId = 0;
        _lastEngagedFateProgress = 0;
        _lastEngagedFateTimeRemaining = 0f;
        WaitForExpiryFateId = null;
        _waitForExpiryTerritoryId = 0;
        FateBossModControl.ResetForRun();
        using var stop = new OnDispose(() => {
            try { Svc.Navmesh.StopAndCancel(); } catch { }
            try { Svc.TextAdvance.DisableExternalControl(tweak.Name); } catch { }
        });
        try {
            while (!CancelToken.IsCancellationRequested && tweak.Running) {
                tweak.StopIfNoRemaining();
                if (tweak.PendingStopWhenSafe && PublicEvent.CurrentFate is null && !Svc.Condition[ConditionFlag.InCombat]) {
                    tweak.PendingStopWhenSafe = false;
                    tweak.Running = false;
                }
                if (!tweak.Running)
                    break;

                // Inside instanced content (dungeon/trial/raid) there are no public events: pause instead of
                // driving Gluttony/BossMod/vnavmesh. Before 0.0.1.45 the loop kept running here - the Gluttony
                // lease (DPS hard-target overlay + auto-mode presets) stayed live through the duty and every
                // out-of-combat iteration cleared the player's target, which sent WHM heals to self (2026-08-17).
                if (Svc.Condition.IsBoundByDuty() && !PublicEvent.IsFateTerritory) {
                    if (!_pausedForDuty) {
                        _pausedForDuty = true;
                        Log("Entered instanced content - pausing until we are back in a FATE zone.");
                        PauseForDuty();
                    }
                    Status = "Paused (in instance)";
                    tweak.CurrentState = "Paused";
                    await NextFrame(60);
                    continue;
                }
                if (_pausedForDuty) {
                    _pausedForDuty = false;
                    Log("Back in a FATE zone - resuming.");
                }

                UpdateChainFateTracking();

                if (TryShouldStartRetainerTrip()) {
                    await RunAutoRetainerTrip();
                    continue;
                }

                var state = State;
                tweak.CurrentState = state.ToString();

                HandleIntegrations();

                try {
                    switch (state) {
                        case GrindState.Unconscious:
                            await Revive();
                            break;
                        case GrindState.WaitingForFollowUp:
                            await NextFrame(15);
                            break;
                        case GrindState.BetweenFates:
                            await MoveToFate();
                            break;
                        case GrindState.WaitingForFates:
                            await HandleNoFates();
                            break;
                        default:
                            if (FateNavCompat.ShouldLandBeforeEngaging(
                                    PublicEvent.CurrentFate is not null,
                                    PublicEvent.CurrentFate?.Progress ?? 100,
                                    Svc.Condition[ConditionFlag.InFlight])) {
                                await Dismount();
                                break;
                            }
                            await HandleCombatStuckDetection();
                            await NextFrame();
                            break;
                    }
                    _consecutiveNavStartFailures = 0;
                }
                catch (NavmeshStartException ex) {
                    _consecutiveNavStartFailures++;
                    if (_consecutiveNavStartFailures >= FateNavCompat.MaxConsecutiveNavStartFailures)
                        throw;
                    Warning($"Transient navigation start failure ({_consecutiveNavStartFailures}/{FateNavCompat.MaxConsecutiveNavStartFailures}); retrying next cycle: {ex.Message}");
                    await NextFrame(60);
                }
            }
        }
        catch (OperationCanceledException) {
            throw; // expected, don't log
        }
        catch (Exception ex) {
            var msg = $"[FateGrind] Stopped due to error: {ex.Message}";
            Svc.Log.Error(ex, "{Message}", msg);
            Svc.LogToFile("ERR", $"{msg}\n{ex}");
            Helpers.Extensions.IChatGuiExtensions.PrintError(Svc.Chat, $"Stopped: {ex.Message}");
            tweak.Running = false;
        }
    }

    public PublicEvent? NextFate { get; set; }
    private uint? ReturnToFateId { get; set; } // when we die, if the fate we were in progressed enough to not qualify, we want to return to it anyway
    private uint? LastStuckFateId { get; set; }
    private int ConsecutiveStuckRetries { get; set; }
    private int _consecutiveNavStartFailures;
    private readonly FateChainWatchState _chainWatch = new();
    private uint _chainWatchTerritoryId;
    private uint? PriorityFollowUpFateId { get; set; }
    private uint? _lastEngagedFateId;
    private uint _lastEngagedFateTerritoryId;
    private int _lastEngagedFateProgress;
    private float _lastEngagedFateTimeRemaining;
    private uint? WaitForExpiryFateId { get; set; } // id for when we leave a collect fate. Stay in zone until fate is null
    private uint _waitForExpiryTerritoryId;
    private long LastEmptyZoneSwapTimeMs { get; set; }

    // Currency-focus fallback bookkeeping: which focused-pool zones have been visited since the last
    // FATE the bot ran, and the pool membership those marks belong to. When every effective pool zone
    // is marked, the pool is exhausted and the CurrencyFocusFallback setting applies (0.0.3.3 kept
    // rotating the pool forever, so both fallback options did the same thing).
    private readonly HashSet<uint> _focusedEmptyZones = [];
    private IReadOnlySet<uint>? _focusPoolSnapshot;

    private Vector3 _lastEngagePosition;
    private long _lastEngagePositionChangedAt;
    private bool _isCombatStuckMitigationActive;
    private bool _pausedForDuty;
    private bool _bossModPresetWritten; // FateBossModPreset written to BossMod this run (once per FateGrind instance)
    private long _retainerCooldownUntilMs;
    private long _lastRetainerPollMs;

    // Forlorn Maiden (NameId 6737) / the Forlorn (NameId 6738) - rare bonus mobs that spawn mid-FATE
    // (verified against xivapi BNpcName rows 6737/6738, Stormblood patch) and despawn quickly if not
    // killed. Ported from PvPSolver's ObjectHelper.IsForlorn / MajorUpdater forlorn-priority retarget
    // (PvP-only there, so it never ran in fate grind - this is that same idea for FateGrind).
    private static readonly HashSet<uint> ForlornNameIds = [6737, 6738];
    private uint? _lastForlornEntityId;

    public IOrderedEnumerable<PublicEvent> AvailableFates => FateToolKit.ApplySortOrder(PublicEvent.Fates.Where(tweak.FateConditions), tweak.Config.SortOrder);
    private bool HasTwistOfFate => Player.Status?.Any(status => FateToolKit.TwistOfFateStatusIDs.Contains(status.StatusId)) ?? false;

    private GrindState State {
        get {
            if (Svc.Condition[ConditionFlag.Unconscious]) {
                if (PublicEvent.CurrentFate is { Id: var id, Progress: < 100 })
                    ReturnToFateId = id;
                _chainWatch.Clear();
                PriorityFollowUpFateId = null;
                _lastEngagedFateId = null;
                return GrindState.Unconscious;
            }

            if (PublicEvent.CurrentFate is { } current) {
                // treat completed collect fates as done and wait for out of combat/not busy before trying to move away
                if (current is { Rule: FateRule.Collect, Progress: >= 100, Id: var id } && !Player.IsBusy && !Svc.Condition[ConditionFlag.InCombat]) {
                    WaitForExpiryFateId = id;
                    _waitForExpiryTerritoryId = Svc.ClientState.TerritoryType;
                    if (current.FateType == FateType.Normal && GetEligibleFollowUpIds(id).Count > 0) {
                        NextFate = null;
                        Status = "Waiting for collect FATE follow-up";
                        return GrindState.WaitingForFollowUp;
                    }
                    return AvailableFates.FirstOrDefault(f => f.Id != id) is { } ? GrindState.BetweenFates : GrindState.WaitingForFates;
                }
                Status = "Engaging";
                return GrindState.Engaging;
            }

            if (Svc.Condition[ConditionFlag.InCombat]) {
                Status = "Clearing remaining combat";
                return GrindState.Engaging;
            }

            if (ShouldWaitForFollowUp())
                return GrindState.WaitingForFollowUp;

            if (AvailableFates.FirstOrDefault() is { })
                return GrindState.BetweenFates;

            if (!AvailableFates.Any())
                return GrindState.WaitingForFates;

            return GrindState.Idle;
        }
    }
    private enum GrindState {
        Idle,
        WaitingForFates,
        WaitingForFollowUp,
        BetweenFates,
        Engaging,
        Unconscious,
    }

    private enum MoveStopReason {
        None,
        FateInvalid,
        HigherPriority,
        NpcLoaded,
        StuckRetry,
        StuckTeleport,
    }

    private sealed class MoveTracker(Vector3 initialPosition, long initialTick) {
        private Vector3 LastProgressPosition { get; set; } = initialPosition;
        private long LastProgressAt { get; set; } = initialTick;
        private long LastPathActivityAt { get; set; } = initialTick;
        private Vector3 RetryPosition { get; set; }
        private bool RetriedOnce { get; set; }
        private bool WasRunning { get; set; }

        public MoveStopReason CheckStuck(Vector3 currentPosition, bool isNavmeshMoving) {
            var now = Environment.TickCount64;

            // Stand down while Mapping the Realm is planning/travelling/draining OR while MoveTo is in pre-navmesh
            // prep (Mount, TeleportTo, NavmeshReady, DrainNavHandoff, TryStartNavmeshMove, remount loop).
            if (FateNavCompat.ShouldSuppressMoveTrackerStuck(
                    Plugin.Mtr is { IsBusy: true },
                    Plugin.Mtr is { IsBackendPathing: true },
                    isNavmeshMoving)) {
                LastProgressPosition = currentPosition;
                LastProgressAt = now;
                LastPathActivityAt = now;
                WasRunning = false;
                return MoveStopReason.None;
            }

            var isRunning = Svc.Navmesh.IsRunning();
            var isPathfinding = Svc.Navmesh.PathfindInProgress();

            if (isRunning || isPathfinding)
                LastPathActivityAt = now;

            if (!isRunning) {
                WasRunning = false;
                LastProgressPosition = currentPosition;
                LastProgressAt = now;

                // if vnav hard fails then it'll go back to being idle while MoveTo is waiting for it
                if (!isPathfinding && now - LastPathActivityAt >= 1500) {
                    if (RetriedOnce && Vector3.Distance(currentPosition, RetryPosition) <= 3f)
                        return MoveStopReason.StuckTeleport;

                    RetryPosition = currentPosition;
                    RetriedOnce = true;
                    return MoveStopReason.StuckRetry;
                }

                return MoveStopReason.None;
            }

            if (!WasRunning) {
                WasRunning = true;
                LastProgressPosition = currentPosition;
                LastProgressAt = now;
                return MoveStopReason.None;
            }

            if (Vector3.Distance(currentPosition, LastProgressPosition) > 1.5f) {
                LastProgressPosition = currentPosition;
                LastProgressAt = now;
                return MoveStopReason.None;
            }

            if (now - LastProgressAt < 2000)
                return MoveStopReason.None;

            if (RetriedOnce && Vector3.Distance(currentPosition, RetryPosition) <= 3f)
                return MoveStopReason.StuckTeleport;

            RetryPosition = currentPosition;
            RetriedOnce = true;
            return MoveStopReason.StuckRetry;
        }
    }

    private async Task Revive() {
        using var scope = BeginScope(nameof(Revive));
        await WaitUntil(() => Player.Revivable, "WaitForRevivable");
        (var lastZone, var lastPos) = (Player.Territory, Player.Position);
        if (Svc.Party.Length is 0) {
            Status = "Reviving";
            GameMain.ExecuteCommand(CommandFlag.Revive.Value, AgentReviveOp.Return.Value);
        }
        else {
            Status = "Waiting For Raise";
            await WaitUntil(() => Player.ReviveState is 2, "WaitingForRaise"); // 1 = return, 2 = raise
            GameMain.ExecuteCommand(CommandFlag.Revive.Value, AgentReviveOp.AcceptRevive.Value); // a1=5 for raises
        }
        await WaitWhile(() => Svc.Condition[ConditionFlag.Unconscious], "WaitForAlive");

        if (Player.Territory.RowId != lastZone.RowId) {
            await TravelTo(lastZone.RowId, lastPos); // Mapping the Realm when available, else the aetheryte teleport
        }
    }

    private async Task MoveToFate() {
        using var scope = BeginScope(nameof(MoveToFate));

        if (PriorityFollowUpFateId is { } pendingFollowUpId
            && PublicEvent.GetFateById(pendingFollowUpId) is { FateType: FateType.Normal, IsPending: true }) {
            Status = "Waiting for follow-up FATE to become active";
            await NextFrame(5);
            return;
        }

        IEnumerable<PublicEvent> GetAvailableFates() {
            // If current is a collect at 100% we're leaving it; pick a different fate.
            if (PublicEvent.CurrentFate is { Rule: FateRule.Collect, Progress: >= 100, Id: var currentId })
                return AvailableFates.Where(f => f.Id != currentId);
            return AvailableFates;
        }

        bool TrySelectNextFate(out PublicEvent selected) {
            if (ReturnToFateId is { } returnFateId) {
                if (PublicEvent.GetFateById(returnFateId) is { Progress: < 100 } returnFate) {
                    selected = returnFate;
                    return true;
                }

                ReturnToFateId = null;
            }

            if (PriorityFollowUpFateId is { } followUpId) {
                if (PublicEvent.GetFateById(followUpId) is { FateType: FateType.Normal } followUp && tweak.FateConditions(followUp)) {
                    selected = followUp;
                    return true;
                }

                PriorityFollowUpFateId = null;
            }

            if (GetAvailableFates().FirstOrDefault() is { } candidate) {
                selected = candidate;
                return true;
            }

            selected = null!;
            return false;
        }

        if (!TrySelectNextFate(out var nextFate))
            return;

        NextFate = nextFate;
        if (_lastEngagedFateId != NextFate.Id)
            _lastEngagedFateId = null;
        _focusedEmptyZones.Clear(); // the pool found something to run: the next empty stretch starts a fresh lap

        if (Player.DistanceTo(NextFate.Position) <= NextFate.Radius * 0.5f) {
            if (NextFate.State == FateState.Running && Svc.Condition[ConditionFlag.InFlight]) {
                await Dismount();
                return;
            }
            if (NextFate is { State: FateState.Preparing, MotivationNpcId: not 0xE0000000 } && PublicEvent.Fates.Any(f => f.Id == NextFate.Id)) {
                await ActivateFate();
            } else {
                Status = "Waiting for FATE to start";
                await NextFrame(60);
            }
            return;
        }

        // TODO: if rnd=msh, retry?
        var rnd = NextFate.Position.RandomPoint(NextFate.Radius * 0.5f);
        var msh = rnd.OnMesh();
        WarningIf(rnd == msh, "Failed to find a random point on mesh. Destination might not land.");
        Log($"[NextFate={NextFate.Position}] -> [rnd={rnd}] -> [mesh={msh}]");

        var progress = new MoveTracker(Player.Position, Environment.TickCount64);
        var stopReason = MoveStopReason.None;

        bool IsCurrentFateInvalid() {
            if (NextFate is null)
                return true;
            if (PublicEvent.GetFateById(NextFate.Id) is not { } current)
                return true;

            NextFate = current; // keep nextfate fresh in case an unactivated fate disappears while pathing to it
            return ReturnToFateId == current.Id ? current.Progress >= 100 : !tweak.FateConditions(current);
        }

        bool TrySwitchToHigherPriorityFate() {
            // don't check if we're returning to a previous fate or heading to a spawned chain follow-up
            if (ReturnToFateId is not null
                || (PriorityFollowUpFateId is not null && NextFate?.Id == PriorityFollowUpFateId)
                || NextFate is null)
                return false;

            if (GetAvailableFates().FirstOrDefault() is not { } higherPrio || higherPrio.Id == NextFate.Id)
                return false;

            Log($"Switching target fate {NextFate.Id} -> {higherPrio.Id} (higher priority)");
            NextFate = higherPrio;
            return true;
        }

        bool ShouldSwitchToNpc() => NextFate is { State: FateState.Preparing } fate && TryGetValidMotivationNpc(fate, out _);

        bool ShouldStopMove() {
            // preserve the first reason so it can't be overwritten by a later check.
            if (stopReason != MoveStopReason.None)
                return true;

            stopReason = MoveStopReason.None;

            if (IsCurrentFateInvalid()) {
                stopReason = MoveStopReason.FateInvalid;
                return true;
            }

            if (TrySwitchToHigherPriorityFate()) {
                stopReason = MoveStopReason.HigherPriority;
                return true;
            }

            if (ShouldSwitchToNpc()) {
                stopReason = MoveStopReason.NpcLoaded;
                return true;
            }

            if (progress.CheckStuck(Player.Position, IsNavmeshMoving) is not MoveStopReason.None and var reason) {
                if (reason == MoveStopReason.StuckTeleport)
                    Warning("Stuck again; teleporting instead");
                else
                    Warning("Stuck on the way to fate. Retrying from current position");

                stopReason = reason;
                return true;
            }

            return false;
        }

        await MoveTo(msh, MovementConfig.Everything.WithTolerance(3),
            // also prohibit when you have the xp buff or when waiting for collect fate rewards
            allowTeleportIfFaster: NextFate is not null && !HasTwistOfFate && WaitForExpiryFateId is null,
            stopCondition: ShouldStopMove,
            onStopReached: async () => {
                if (stopReason == MoveStopReason.NpcLoaded)
                    await ActivateFate();
            });

        Log($"{nameof(MoveToFate)} finished with stopReason={stopReason} fate={NextFate?.Id}");

        if (stopReason == MoveStopReason.StuckRetry && NextFate is { Id: var stuckFateId }) {
            if (LastStuckFateId == stuckFateId)
                ConsecutiveStuckRetries++;
            else {
                LastStuckFateId = stuckFateId;
                ConsecutiveStuckRetries = 1;
            }

            if (ConsecutiveStuckRetries >= 2) {
                Warning($"Escalating repeated stuck retries to teleport for fate {stuckFateId}");
                stopReason = MoveStopReason.StuckTeleport;
            }
        }
        else if (stopReason != MoveStopReason.StuckTeleport) {
            LastStuckFateId = null;
            ConsecutiveStuckRetries = 0;
        }

        if (stopReason == MoveStopReason.HigherPriority)
            return;

        if (stopReason == MoveStopReason.StuckTeleport && WaitForExpiryFateId is null && NextFate is { Id: var fateId } && PublicEvent.GetFateById(fateId) is { } currentFate) {
            NextFate = currentFate;
            LastStuckFateId = null;
            ConsecutiveStuckRetries = 0;
            Status = "Teleporting to fate";
            await Mount();
            await TeleportTo(Player.Territory.RowId, currentFate.Position, allowSameZoneTeleport: true);
            return;
        }

        // only activate after a normal arrival; if we explicitly stopped (e.g. npcloaded), let the loop re-handle
        if (stopReason == MoveStopReason.None && NextFate is { State: FateState.Preparing, MotivationNpcId: not 0xE0000000 } && PublicEvent.Fates.Any(f => f.Id == NextFate.Id))
            await ActivateFate();
    }

    private async Task ActivateFate() {
        using var scope = BeginScope(nameof(ActivateFate));
        if (NextFate is not { } fate)
            return;

        // sometimes fates are in prep for a very long time before they're on the map. Wait until the npc is actually ready before returning/attempting anything
        await WaitUntil(() => PublicEvent.GetFateById(fate.Id) is not { } current
            || current.State is FateState.Running
            || TryGetValidMotivationNpc(current, out _), "");

        if (PublicEvent.GetFateById(fate.Id) is not { } liveFate)
            return;
        NextFate = liveFate;
        if (liveFate.State is FateState.Running) return;

        if (!TryGetValidMotivationNpc(liveFate, out var npc)) {
            Warning($"Skipping fate activation: activation npc unavailable for [{liveFate.Id}]");
            return;
        }

        Log($"ActivateFate start: fate={liveFate.Id} npc={npc.EntityId} npcPos={npc.Position} playerPos={Player.Position} dist={Player.DistanceTo(npc.Position):F2} inRange={npc.IsInInteractRange()}");
        await MoveTo(npc.Position, MovementConfig.InteractRange.WithOptions(MovementOptions.GetCurrent()));

        // Re-fetch fate and NPC after MoveTo in case the FATE started or vanished while approaching.
        if (PublicEvent.GetFateById(liveFate.Id) is not { } refreshedFate) {
            Warning($"Skipping fate activation: fate [{liveFate.Id}] disappeared while approaching npc");
            return;
        }
        NextFate = refreshedFate;
        if (refreshedFate.State is FateState.Running)
            return;
        if (!TryGetValidMotivationNpc(refreshedFate, out npc)) {
            Warning($"Skipping fate activation: activation npc vanished while approaching [{refreshedFate.Id}]");
            return;
        }

        Log($"ActivateFate after MoveTo: npc={npc.EntityId} playerPos={Player.Position} dist={Player.DistanceTo(npc.Position):F2} inRange={npc.IsInInteractRange()}");
        try {
            await InteractWith(npc, () => PublicEvent.GetFateById(refreshedFate.Id) is not { } current || current.State == FateState.Running, skip: UiSkipOptions.Talk | UiSkipOptions.YesNo | UiSkipOptions.SelectString);
        }
        catch (OperationCanceledException) {
            throw;
        }
        catch (Exception ex) {
            // Re-fetch fresh FateContext first; reading .State on a vanished FATE's stale pointer would dereference null.
            if (PublicEvent.GetFateById(refreshedFate.Id) is not { } current
                || current.State != FateState.Preparing
                || !TryGetValidMotivationNpc(current, out _)) {
                Warning($"Skipping fate activation: npc/fate vanished before interact ({ex.Message})");
                return;
            }
            throw;
        }
    }

    private async Task HandleNoFates() {
        if (WaitForExpiryFateId is not null) {
            using var scope = BeginScope("WaitForFateRewards");
            Status = "Waiting for fate rewards";
            await Mount();
            await NextFrame(60);
            return;
        }

        var rawZones = tweak.GetRawSwapZones();
        var hasRawZones = rawZones is { Count: > 0 };
        var effectiveZones = tweak.GetEffectiveSwapZones();
        var hasEffectiveZones = effectiveZones is { Count: > 0 };
        var focusSteers = !tweak.ModeSuppliesSwapZones
            && tweak.Config.CurrencyFocus != FateCurrency.None
            && hasRawZones;

        if (!HasTwistOfFate && (hasEffectiveZones || (tweak.Config.SwapZones && !hasRawZones) || focusSteers)) {
            var timeSinceLastSwap = Environment.TickCount64 - LastEmptyZoneSwapTimeMs;
            if (timeSinceLastSwap < 30_000) {
                Status = $"Empty zone swap cooldown ({(30_000 - timeSinceLastSwap) / 1000 + 1}s)";
                await Mount();
                await NextFrame(60);
                return;
            }

            using var scope = BeginScope("SwapZones");
            uint destination;
            if (focusSteers) {
                // The currency focus owns the zone pool: rotate inside it, marking each zone we stand
                // in with nothing to run. Once every pool zone has been tried (a full lap), the
                // fallback setting decides: leave the pool for the usual swap chain, or stay and
                // wait for focused FATEs.
                TrackFocusPool(effectiveZones);
                switch (FateFocusSwap.Decide(
                            focusSteers, hasEffectiveZones,
                            IsFocusPoolExhausted(effectiveZones),
                            tweak.Config.CurrencyFocusFallback)) {
                    case FocusSwapAction.IdleAndWait:
                        Status = $"Waiting for {FateToolKit.CurrencyName(tweak.Config.CurrencyFocus)} fates";
                        await Mount();
                        await NextFrame(60);
                        return;
                    case FocusSwapAction.LeavePool:
                        // GetRandomSameExpacZone always lands somewhere (current zone when nothing else),
                        // so the chain is total
                        destination = GetNextAchievementZone() ?? GetRandomSameExpacZone();
                        break;
                    default: // RotateInPool
                        destination = tweak.GetNextPreferredSwapZone(Player.Territory.RowId) ?? GetNextAchievementZone() ?? GetRandomSameExpacZone();
                        break;
                }
            }
            else {
                destination = tweak.GetNextPreferredSwapZone(Player.Territory.RowId) ?? GetNextAchievementZone() ?? GetRandomSameExpacZone();
            }
            if (destination == Player.Territory.RowId) {
                Status = "Waiting for fates in selected zones";
                await Mount();
                await NextFrame(60);
                return;
            }

            var fromTerritoryId = Player.Territory.RowId;
            await Mount();
            // Mapping the Realm plans the whole route when available (and is the only way into a zone with no
            // teleport aetheryte); otherwise the aetheryte teleport, exactly as before.
            if (!await TravelTo(destination, Vector3.Zero, wholeZone: true)) {
                LastEmptyZoneSwapTimeMs = Environment.TickCount64; // cooldown: a hop nothing can route is not retried every frame
                return;
            }
            LastEmptyZoneSwapTimeMs = Environment.TickCount64;
            await tweak.GetCurrentMode().OnSwapZone(fromTerritoryId, destination, CancelToken);
        }
        else {
            using var scope = BeginScope("WaitForFates");
            Status = HasTwistOfFate ? "Waiting for fates (preserving Twist of Fate)" : "Waiting for fates to spawn";
            await Mount();
            await NextFrame(60);
        }
    }

    private void TrackFocusPool(IReadOnlySet<uint>? effectiveZones) {
        var pool = effectiveZones ?? new HashSet<uint>();
        if (_focusPoolSnapshot == null || !_focusPoolSnapshot.SetEquals(pool)) {
            _focusPoolSnapshot = new HashSet<uint>(pool);
            _focusedEmptyZones.Clear(); // mode/focus/exclusion edit: the old marks say nothing about the new pool
        }

        _focusedEmptyZones.Add(Player.Territory.RowId); // standing here and nothing to run
    }

    private bool IsFocusPoolExhausted(IReadOnlySet<uint>? effectiveZones)
        => _focusPoolSnapshot != null && _focusedEmptyZones.IsSupersetOf(effectiveZones ?? new HashSet<uint>());

    private void HandleIntegrations() {
        if (PublicEvent.CurrentFate is { } fate) {
            // when we leave collect fates early, it's still CurrentFate, so we need to ignore that and deactivate anyway
            if (fate is { Rule: FateRule.Collect, Progress: >= 100 } && (NextFate is null || NextFate.Id != fate.Id) && !Svc.Condition[ConditionFlag.InCombat]) {
                DeactivateIntegrations(clearNextFate: false);
                return;
            }

            // only activate for the fate we're pathfinding to (or any if NextFate is null)
            if (NextFate is { } next && fate.Id != next.Id) {
                DeactivateIntegrations(clearNextFate: false);
                return;
            }

            try {
                if (Service.BossMod.IsLoaded) {
                    // Write the plugin's own MiscAI-only preset once per run (overwrite), so a stale or hand-edited
                    // copy cannot carry job rotations. Earlier builds activated a preset named "Gluttony" holding 21
                    // BossMod job rotations, which cast beside Gluttony Combo during FATEs; that preset is left untouched.
                    if (!_bossModPresetWritten) {
                        _bossModPresetWritten = true;
                        if (Service.BossMod.Mode == BossModControlMode.RebornV2) {
                            Log($"BossModReborn IPCV2 detected; using temporary automovement settings under owner '{FateBossModV2.Owner}'.");
                        } else if (Service.BossMod.Mode == BossModControlMode.LegacyPresets) {
                            var written = Service.BossMod.Create(FateBossModPreset.Json, true);
                            if (written)
                                Log($"BossMod preset '{FateBossModPreset.Name}' written (MiscAI movement/targeting modules only).");
                            else
                                Warning($"BossMod did not accept preset '{FateBossModPreset.Name}'; BossMod movement and FATE targeting may be unavailable this run.");
                        }
                    }
                    // Stock BMR: SetActive turns the preset on (there is no Presets.Activate).
                    FateBossModControl.Activate();
                    FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.AutoTarget", "Retarget", "NoTarget");
                    FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.AutoTarget", "FATE", "Enabled");
                    FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.AutoTarget", "MaxTargets", PullSize.ToString());
                    // Walk to the target at role range (melee 2.6, everyone else 10, as AutoDuty does).
                    FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.StayCloseToTarget", "range", FateBossModPreset.StayCloseRange(Player.ClassJob.Value.Role));

                    // Protect against BossMod moving character outside FATE range
                    var dist = Svc.Objects.LocalPlayer != null ? Svc.Objects.LocalPlayer.DistanceTo(fate.Position) : 0f;
                    var maxAllowedDist = fate.Radius * 0.9f;
                    var safeDist = fate.Radius * 0.8f;
                    if (dist > maxAllowedDist)
                        FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination", "None");
                    else if (dist <= safeDist)
                        FateBossModControl.ClearTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination");
                }
            } catch (Exception ex) {
                Log($"Failed to configure BossMod preset: {ex.Message}");
            }

            // Hand combat rotation + targeting to Gluttony Combo (BossMod above only moves + dodges).
            try {
                Service.Gluttony.Enable();
            } catch (Exception ex) {
                Log($"Failed to enable Gluttony Combo: {ex.Message}");
            }

            ApplyForlornPriority();

            try {
                if (PublicEvent.CurrentFate is { Rule: FateRule.Collect } && !Svc.TextAdvance.IsInExternalControl()) {
                    Svc.TextAdvance.EnableExternalControl(tweak.Name, new() { EnableTalkSkip = true, EnableRequestFill = true, EnableRequestHandin = true });
                }
            } catch (Exception ex) {
                Log($"Failed to call TextAdvance EnableExternalControl IPC: {ex.Message}");
            }
        }
        else {
            // Fate ended; clear NextFate so routing is correct. Only turn off combat preset once out of combat,
            // so we don't get stuck if a non-fate mob is still aggroed when the fate completes.
            NextFate = null;
            if (!Svc.Condition[ConditionFlag.InCombat])
                DeactivateIntegrations(clearNextFate: false);
        }
    }

    /// <summary>
    /// Entering instanced content: tear down the BossMod preset, stop any navmesh movement and RELEASE the
    /// Gluttony lease outright (not just Disable) so the FATE config overlay and forced auto-mode presets
    /// disappear and Auto-Rotation falls back to the user's own settings for the duty. Deliberately does NOT
    /// touch the player's target. The lease is re-acquired on the next Enable() back in a FATE zone.
    /// </summary>
    private void PauseForDuty() {
        NextFate = null;
        _chainWatch.Clear();
        PriorityFollowUpFateId = null;
        _lastEngagedFateId = null;
        WaitForExpiryFateId = null;
        _waitForExpiryTerritoryId = 0;
        try { Svc.Navmesh.StopAndCancel(); } catch (Exception ex) { Log($"Failed to stop vnavmesh: {ex.Message}"); }

        // Only our own preset is cleared: AutoDuty sets its preset on duty entry and must keep it.
        FateBossModControl.ClearAllTransient();
        FateBossModControl.Release();

        try {
            Service.Gluttony.Release();
        } catch (Exception ex) {
            Log($"Failed to release Gluttony Combo lease for duty: {ex.Message}");
        }

        try {
            if (Svc.TextAdvance.IsInExternalControl())
                Svc.TextAdvance.DisableExternalControl(tweak.Name);
        } catch (Exception ex) {
            Log($"Failed to call TextAdvance DisableExternalControl IPC: {ex.Message}");
        }
    }

    private bool TryShouldStartRetainerTrip() {
        var now = Environment.TickCount64;
        if (now - _lastRetainerPollMs < 1_000)
            return false;
        _lastRetainerPollMs = now;

        if (!tweak.Config.PauseForAutoRetainer || Service.AutoRetainer is not { IsLoaded: true })
            return false;

        if (!Player.Available || !GameMain.IsTerritoryLoaded || Svc.Objects.LocalPlayer is null)
            return false;

        // Refresh collect-FATE wait expiry before evaluating trigger conditions.
        if (WaitForExpiryFateId is { } waitId && PublicEvent.GetFateById(waitId) is null)
            WaitForExpiryFateId = null;

        var hasTravelProvider = Service.Lifestream is { IsLoaded: true } || FateZones.MtrOn;
        // Any duty/foray instance (including Bozja, Occult Crescent, Cosmic Exploration) blocks bell trips.
        var inInstance = Svc.Condition.IsBoundByDuty();
        var returnZoneRoutable = FateZones.IsSwapTarget(Svc.ClientState.TerritoryType);
        var inCombat = Svc.Condition[ConditionFlag.InCombat];
        var unconscious = Svc.Condition[ConditionFlag.Unconscious];
        var inActiveFate = PublicEvent.CurrentFate is not null;
        var waitingForCollect = WaitForExpiryFateId is not null;
        var waitingForFollowUp = _chainWatch.IsActive(now) || PriorityFollowUpFateId is not null;
        var twistOfFate = HasTwistOfFate;

        // Avoid AutoRetainer IPC calls while busy in combat/FATEs, inside non-routable zones, or cooling down.
        if (!hasTravelProvider || inInstance || !returnZoneRoutable || tweak.PendingStopWhenSafe
            || unconscious || inCombat || inActiveFate || waitingForCollect || waitingForFollowUp
            || twistOfFate || now < _retainerCooldownUntilMs)
            return false;

        var ctx = new RetainerTripContext(
            SettingEnabled: tweak.Config.PauseForAutoRetainer,
            AutoRetainerLoaded: Service.AutoRetainer.IsLoaded,
            HasTravelProvider: hasTravelProvider,
            AutoRetainerSuppressed: Service.AutoRetainer.IsSuppressed(),
            InInstance: inInstance,
            ReturnZoneRoutable: returnZoneRoutable,
            PendingStopWhenSafe: tweak.PendingStopWhenSafe,
            Unconscious: unconscious,
            InCombat: inCombat,
            InActiveFate: inActiveFate,
            WaitingForCollectReward: waitingForCollect,
            WaitingForFollowUp: waitingForFollowUp,
            HasTwistOfFate: twistOfFate,
            FreeInventorySlots: Service.AutoRetainer.GetInventoryFreeSlotCount(),
            RetainersReady: Service.AutoRetainer.AreAnyRetainersAvailableForCurrentChara(),
            NowMs: now,
            CooldownUntilMs: _retainerCooldownUntilMs);

        return FateRetainerLogic.ShouldStartBellTrip(ctx).ShouldStart;
    }

    private void PauseForRetainers() {
        NextFate = null;
        _chainWatch.Clear();
        PriorityFollowUpFateId = null;
        _lastEngagedFateId = null;
        WaitForExpiryFateId = null;
        _waitForExpiryTerritoryId = 0;
        try { Plugin.Mtr?.Stop(); } catch (Exception ex) { Log($"Failed to stop Mapping the Realm: {ex.Message}"); }
        try { Svc.Navmesh.StopAndCancel(); } catch (Exception ex) { Log($"Failed to stop vnavmesh: {ex.Message}"); }

        FateBossModControl.ClearAllTransient();
        FateBossModControl.Release();

        try {
            Service.Gluttony.SetForlornTarget(null);
        } catch (Exception ex) {
            Log($"Failed to clear Forlorn target override: {ex.Message}");
        }
        _lastForlornEntityId = null;

        try {
            Service.Gluttony.Release();
        } catch (Exception ex) {
            Log($"Failed to release Gluttony Combo lease for AutoRetainer: {ex.Message}");
        }

        try {
            if (Svc.TextAdvance.IsInExternalControl())
                Svc.TextAdvance.DisableExternalControl(tweak.Name);
        } catch (Exception ex) {
            Log($"Failed to call TextAdvance DisableExternalControl IPC: {ex.Message}");
        }
    }

    private async Task RunAutoRetainerTrip() {
        using var scope = BeginScope("AutoRetainer");
        var returnTerritoryId = Svc.ClientState.TerritoryType;
        tweak.CurrentState = "AutoRetainer";
        Status = "AutoRetainer: preparing for bell trip";
        Log($"AutoRetainer reports ready retainers; pausing FATEs in territory {returnTerritoryId} to visit a summoning bell.");

        PauseForRetainers();

        var prepDeadline = Environment.TickCount64 + 10_000;
        while (Player.IsBusy && Environment.TickCount64 < prepDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
                Log("Combat or KO began before leaving for summoning bell; deferring bell trip.");
                return;
            }
            await NextFrame(10);
        }

        if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
            Log("In combat or unconscious before bell travel; deferring bell trip.");
            return;
        }

        // FFXIV refuses Teleport while airborne; land before handing travel to Lifestream.
        if (Svc.Condition[ConditionFlag.InFlight]) {
            Status = "AutoRetainer: landing before bell trip";
            await Dismount();
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
                Log("Entered combat while landing for bell trip; deferring.");
                return;
            }
            if (Svc.Condition[ConditionFlag.InFlight]) {
                Warning("Still airborne after landing attempt; deferring AutoRetainer bell trip.");
                return;
            }
        }

        var bell = FindNearestSummoningBell();
        if (bell is null)
            bell = await TravelToSummoningBell();

        if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
            Log("Combat or KO interrupted summoning bell travel; returning to FATE loop.");
            if (Svc.ClientState.TerritoryType != returnTerritoryId)
                await ReturnToFateZone(returnTerritoryId);
            return;
        }

        if (bell is null) {
            Warning("Could not reach a summoning bell; pausing AutoRetainer checks for 5 minutes.");
            _retainerCooldownUntilMs = Environment.TickCount64 + FateRetainerLogic.FailureCooldownMs;
            await ReturnToFateZone(returnTerritoryId);
            return;
        }

        if (Player.Mounted) {
            Status = "AutoRetainer: dismounting at summoning bell";
            await Dismount();
        }

        if (!IsBellInInteractRange(bell) && DistanceToBell(bell) > 3.5f) {
            Status = "AutoRetainer: walking to summoning bell";
            await ApproachSummoningBell(bell);
        }

        bell = FindNearestSummoningBell() ?? bell;
        if (bell is null || !bell.IsValid() || !await OpenSummoningBell(bell)) {
            Warning("Summoning bell did not open; pausing AutoRetainer checks for 5 minutes.");
            _retainerCooldownUntilMs = Environment.TickCount64 + FateRetainerLogic.FailureCooldownMs;
            await ReturnToFateZone(returnTerritoryId);
            return;
        }

        // Once AutoRetainer owns the bell, user Stop cancels FateGrind without aborting AutoRetainer.
        var waitState = new FateRetainerWaitState(Environment.TickCount64);
        while (!CancelToken.IsCancellationRequested && tweak.Running) {
            var now = Environment.TickCount64;
            var arBusy = Service.AutoRetainer.IsBusy();
            var retainersReady = Service.AutoRetainer.AreAnyRetainersAvailableForCurrentChara();
            var occupiedBell = Svc.Condition[ConditionFlag.OccupiedSummoningBell];
            var retainerListOpen = AtkUnitBase.IsAddonReady("RetainerList");
            var freeSlots = Service.AutoRetainer.GetInventoryFreeSlotCount();

            Status = arBusy
                ? "AutoRetainer: processing retainers"
                : retainersReady
                    ? "AutoRetainer: waiting for retainers"
                    : "AutoRetainer: finishing up";

            var step = waitState.Step(now, arBusy, retainersReady, occupiedBell, retainerListOpen, freeSlots);
            if (step.Action == RetainerWaitAction.SendEnableCommand) {
                Log("AutoRetainer did not start automatically at the bell; running /autoretainer e.");
                Service.AutoRetainer.Enable();
            }
            else if (step.Action == RetainerWaitAction.CompletedSuccess) {
                Log("AutoRetainer finished processing retainers.");
                break;
            }
            else if (step.Action == RetainerWaitAction.AbortWithCooldown) {
                Warning($"AutoRetainer bell trip ended early ({step.Reason}); pausing retainer checks for 5 minutes.");
                _retainerCooldownUntilMs = Environment.TickCount64 + FateRetainerLogic.FailureCooldownMs;
                break;
            }

            await NextFrame(15);
        }

        if (CancelToken.IsCancellationRequested || !tweak.Running)
            return;

        // Only close RetainerList when AutoRetainer is idle (never close under an active AR/LMC session).
        if (!Service.AutoRetainer.IsBusy()
            && (AtkUnitBase.IsAddonReady("RetainerList") || Svc.Condition[ConditionFlag.OccupiedSummoningBell])) {
            Status = "AutoRetainer: closing summoning bell";
            var closeDeadline = Environment.TickCount64 + 5_000;
            var nextCloseAt = 0L;
            while ((Svc.Condition[ConditionFlag.OccupiedSummoningBell] || AtkUnitBase.IsAddonReady("RetainerList"))
                   && Environment.TickCount64 < closeDeadline) {
                if (Service.AutoRetainer.IsBusy())
                    break;
                var now = Environment.TickCount64;
                if (now >= nextCloseAt && AtkUnitBase.IsAddonReady("RetainerList")) {
                    nextCloseAt = now + 500;
                    CloseRetainerListAddon();
                }
                await NextFrame(10);
            }
        }

        if (Svc.Condition[ConditionFlag.OccupiedSummoningBell] || AtkUnitBase.IsAddonReady("RetainerList")) {
            Warning("Summoning bell remained open after AutoRetainer wait; pausing retainer checks for 5 minutes without forcing teleport.");
            _retainerCooldownUntilMs = Environment.TickCount64 + FateRetainerLogic.FailureCooldownMs;
            return;
        }

        await ReturnToFateZone(returnTerritoryId);
    }

    private async Task<IGameObject?> TravelToSummoningBell() {
        var plan = FateRetainerLogic.ResolveBellTravelPlan(
            tweak.Config.RetainerBellDestination,
            Service.Lifestream is { IsLoaded: true },
            FateZones.MtrOn);

        foreach (var step in plan) {
            if (CancelToken.IsCancellationRequested || !tweak.Running)
                return null;
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
                return null;

            if (step.Kind == BellTravelKind.LifestreamCommand) {
                if (await TravelToBellViaLifestream(step.Command) is { } found)
                    return found;
            }
            else if (step.Kind == BellTravelKind.MtrNearestBell) {
                if (await TravelToBellViaMtr() is { } found)
                    return found;
            }
        }

        return FindNearestSummoningBell();
    }

    private async Task<IGameObject?> TravelToBellViaLifestream(string command) {
        using var scope = BeginScope($"Lifestream:{command}");
        var busyWaitDeadline = Environment.TickCount64 + 5_000;
        while (Service.Lifestream.IsBusy() && Environment.TickCount64 < busyWaitDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
                return null;
            await NextFrame(15);
        }

        if (Service.Lifestream.IsBusy()) {
            Warning("Lifestream remained busy; skipping Lifestream bell route.");
            return null;
        }

        if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
            return null;

        var startTerritory = Svc.ClientState.TerritoryType;
        Status = $"AutoRetainer: travelling to bell (/li {command})";
        using var abortOnCancel = new OnDispose(() => {
            if (CancelToken.IsCancellationRequested)
                try { Service.Lifestream.Abort(); } catch { }
        });

        if (!Service.Lifestream.ExecuteCommand(command)) {
            Warning($"Lifestream.ExecuteCommand(\"{command}\") failed.");
            return null;
        }

        // Give Lifestream a short window to enqueue its task or begin zoning.
        var startDeadline = Environment.TickCount64 + 5_000;
        while (Environment.TickCount64 < startDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
                Service.Lifestream.Abort();
                return null;
            }
            if (Service.Lifestream.IsBusy() || Svc.ClientState.TerritoryType != startTerritory || FindNearestSummoningBell() is not null)
                break;
            await NextFrame(10);
        }

        var travelDeadline = Environment.TickCount64 + FateRetainerLogic.TravelTimeoutMs;
        while (Environment.TickCount64 < travelDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious]) {
                Service.Lifestream.Abort();
                return null;
            }
            if (!Service.Lifestream.IsBusy() && GameMain.IsTerritoryLoaded && Player.Interactable && !Player.IsBusy)
                break;
            await NextFrame(15);
        }

        if (Service.Lifestream.IsBusy()) {
            Warning($"Lifestream /li {command} timed out after {FateRetainerLogic.TravelTimeoutMs / 1000}s; aborting travel.");
            Service.Lifestream.Abort();
            return null;
        }

        // Wait briefly for housing/inn objects to populate after zoning.
        var settleDeadline = Environment.TickCount64 + 3_000;
        while (Environment.TickCount64 < settleDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
                return null;
            if (FindNearestSummoningBell() is { } bell)
                return bell;
            await NextFrame(10);
        }

        Warning($"Lifestream /li {command} finished in territory {Svc.ClientState.TerritoryType} with no summoning bell visible.");
        return null;
    }

    private async Task<IGameObject?> TravelToBellViaMtr() {
        using var scope = BeginScope("MtrNearestBell");
        if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
            return null;

        Status = "AutoRetainer: routing to nearest summoning bell";
        var mtrDeadline = Environment.TickCount64 + FateRetainerLogic.TravelTimeoutMs;
        var leg = await MtrTravel(
            (mtr, fail) => mtr.NavigateToNearestEobj(FateRetainerLogic.PublicSummoningBellEobjIds, "the nearest summoning bell", fail),
            stopCondition: () => Svc.Condition[ConditionFlag.InCombat]
                || Svc.Condition[ConditionFlag.Unconscious]
                || Environment.TickCount64 >= mtrDeadline);

        if (leg != MtrLeg.Arrived) {
            Warning($"Mapping the Realm bell route ended as {leg}.");
            return null;
        }

        var settleDeadline = Environment.TickCount64 + 3_000;
        while (Environment.TickCount64 < settleDeadline) {
            if (Svc.Condition[ConditionFlag.InCombat] || Svc.Condition[ConditionFlag.Unconscious])
                return null;
            if (Player.Available && Player.Interactable && FindNearestSummoningBell() is { } bell)
                return bell;
            await NextFrame(10);
        }

        return FindNearestSummoningBell();
    }

    private async Task ApproachSummoningBell(IGameObject bell) {
        using var scope = BeginScope("ApproachSummoningBell");
        if (Svc.Objects.LocalPlayer is null || !bell.IsValid())
            return;
        var bellPos = bell.Position;
        try {
            var readyDeadline = Environment.TickCount64 + 10_000;
            while (!Svc.Navmesh.IsReady && Environment.TickCount64 < readyDeadline) {
                if (Svc.Objects.LocalPlayer is null || !bell.IsValid())
                    return;
                await NextFrame(15);
            }

            if (Svc.Navmesh.IsReady && Svc.Navmesh.PathfindAndMoveTo(bellPos, false)) {
                using var stopNav = new OnDispose(() => { try { Svc.Navmesh.Stop(); } catch { } });
                var moveDeadline = Environment.TickCount64 + 25_000;
                var lastActiveAt = Environment.TickCount64;
                while (Environment.TickCount64 < moveDeadline) {
                    if (Svc.Objects.LocalPlayer is null || !bell.IsValid())
                        return;
                    if (IsBellInInteractRange(bell) || DistanceToBell(bell) <= 3.2f)
                        return;
                    if (Svc.Navmesh.IsRunning() || Svc.Navmesh.PathfindingInProgress)
                        lastActiveAt = Environment.TickCount64;
                    else if (Environment.TickCount64 - lastActiveAt >= 2_000)
                        break;
                    await NextFrame(5);
                }
            }
        }
        catch (Exception ex) {
            Warning($"Navmesh approach to summoning bell failed ({ex.Message}); trying direct walk.");
        }

        if (Svc.Objects.LocalPlayer is not null && bell.IsValid() && !IsBellInInteractRange(bell) && DistanceToBell(bell) > 3.5f) {
            await MoveDirectlyWithTimeout(
                bellPos,
                () => Svc.Objects.LocalPlayer is null || !bell.IsValid() || IsBellInInteractRange(bell) || DistanceToBell(bell) <= 3.2f,
                20_000);
        }
    }

    private async Task<bool> OpenSummoningBell(IGameObject bell) {
        using var scope = BeginScope("OpenSummoningBell");
        Status = "AutoRetainer: opening summoning bell";
        var deadline = Environment.TickCount64 + 10_000;
        var nextTryAt = 0L;
        while (Environment.TickCount64 < deadline) {
            if (Svc.Condition[ConditionFlag.OccupiedSummoningBell]
                || AtkUnitBase.IsAddonReady("RetainerList")
                || Service.AutoRetainer.IsBusy())
                return true;
            if (Svc.Objects.LocalPlayer is null || !bell.IsValid())
                return false;

            var now = Environment.TickCount64;
            if (now >= nextTryAt && !Player.IsJumping && !Player.IsBusy) {
                nextTryAt = now + 1_000;
                TargetSystem.InteractWith(bell.GameObjectId);
            }
            await NextFrame(10);
        }

        return Svc.Condition[ConditionFlag.OccupiedSummoningBell]
            || AtkUnitBase.IsAddonReady("RetainerList")
            || Service.AutoRetainer.IsBusy();
    }

    private async Task ReturnToFateZone(uint returnTerritoryId) {
        if (returnTerritoryId == 0 || Svc.ClientState.TerritoryType == returnTerritoryId)
            return;
        if (CancelToken.IsCancellationRequested || !tweak.Running)
            return;

        using var scope = BeginScope("ReturnToFateZone");
        var zoneName = FateToolKit.GetZoneName(returnTerritoryId);
        if (!FateZones.IsSwapTarget(returnTerritoryId)) {
            Warning($"Saved territory {zoneName} ({returnTerritoryId}) is not routable; resuming from current zone.");
            return;
        }

        Status = $"AutoRetainer: returning to {zoneName}";

        var readyDeadline = Environment.TickCount64 + 10_000;
        while ((Player.IsBusy || !Player.Interactable) && Environment.TickCount64 < readyDeadline)
            await NextFrame(10);

        if (Player.IsBusy || !Player.Interactable) {
            Warning($"Player remained busy before returning to {zoneName}; deferring return so FATE loop stays responsive.");
            _retainerCooldownUntilMs = Environment.TickCount64 + FateRetainerLogic.FailureCooldownMs;
            return;
        }

        try {
            if (await TravelTo(returnTerritoryId, Vector3.Zero, wholeZone: true))
                Log($"Returned to {zoneName} after AutoRetainer - resuming FATE automation.");
            else
                Warning($"Could not return to {zoneName}; resuming from current zone.");
        }
        catch (OperationCanceledException) {
            throw;
        }
        catch (Exception ex) {
            Warning($"Failed to return to {zoneName} ({ex.Message}); resuming from current zone.");
        }
    }

    private static bool IsBellInInteractRange(IGameObject? bell)
        => Svc.Objects.LocalPlayer is not null && bell is not null && bell.IsValid() && bell.IsInInteractRange();

    private static float DistanceToBell(IGameObject? bell)
        => Svc.Objects.LocalPlayer is { } player && bell is not null && bell.IsValid()
            ? Vector3.Distance(player.Position, bell.Position)
            : float.MaxValue;

    private static IGameObject? FindNearestSummoningBell() {
        var player = Svc.Objects.LocalPlayer;
        if (player is null)
            return null;

        IGameObject? closest = null;
        var bestDist = float.MaxValue;
        foreach (var obj in Svc.Objects) {
            if (!obj.IsTargetable)
                continue;
            if (obj.ObjectKind is not (DalamudObjectKind.EventObj or DalamudObjectKind.HousingEventObject))
                continue;
            if (!FateRetainerLogic.IsSummoningBellObject(obj.BaseId, obj.Name.TextValue))
                continue;
            var dist = Vector3.Distance(player.Position, obj.Position);
            if (dist < bestDist) {
                bestDist = dist;
                closest = obj;
            }
        }
        return closest;
    }

    private static unsafe void CloseRetainerListAddon() {
        try {
            var addon = RaptureAtkUnitManager.Instance()->GetAddonByName("RetainerList");
            if (addon != null && addon->IsVisible)
                addon->Close(true);
        } catch { }
    }

    private void DeactivateIntegrations(bool clearNextFate) {
        if (clearNextFate)
            NextFate = null;

        // Runs every loop iteration between FATEs: the release is a no-op unless our own preset is still active,
        // and a failing BossMod endpoint is logged once per run (FateBossModControl).
        FateBossModControl.ClearAllTransient();
        FateBossModControl.Release();

        try {
            Service.Gluttony.SetForlornTarget(null); // restore DPSRotationMode before dropping control
        } catch (Exception ex) {
            Log($"Failed to clear Forlorn target override: {ex.Message}");
        }
        _lastForlornEntityId = null;

        try {
            Service.Gluttony.Disable();
        } catch (Exception ex) {
            Log($"Failed to disable Gluttony Combo: {ex.Message}");
        }

        Svc.Targets.Target = null; // avoid preset trying to go to the mob and interfering with casts

        try {
            if (Svc.TextAdvance.IsInExternalControl())
                Svc.TextAdvance.DisableExternalControl(tweak.Name);
        } catch (Exception ex) {
            Log($"Failed to call TextAdvance DisableExternalControl IPC: {ex.Message}");
        }
    }
    /// <summary>
    /// Hands Gluttony Combo a hard target on a live Forlorn Maiden / the Forlorn (see ForlornNameIds)
    /// so its autorotation attacks it instead of whatever is nearest, and restores normal targeting
    /// once none remain in range. Ported from PvPSolver's ObjectHelper.IsForlorn +
    /// MajorUpdater forlorn-priority retarget (PvP-only there, so it never ran during FATE grinding).
    /// Runs every frame inside a FATE (called from HandleIntegrations); cheap when no config toggle
    /// or no Forlorn is present - one object-table scan, no allocation on the common path.
    /// </summary>
    private void ApplyForlornPriority() {
        if (!Plugin.Config.PrioritizeForlornMaidens) {
            if (_lastForlornEntityId is not null) {
                Service.Gluttony.SetForlornTarget(null);
                _lastForlornEntityId = null;
            }
            return;
        }

        IGameObject? forlorn = null;
        foreach (var obj in Svc.Objects) {
            if (obj is IBattleChara chara && ForlornNameIds.Contains(chara.NameId) && chara.IsTargetable && !chara.IsDead) {
                forlorn = chara;
                break;
            }
        }

        if (forlorn is { EntityId: var id }) {
            if (_lastForlornEntityId != id) {
                Log($"Forlorn detected (entityId={id}, nameId={((IBattleChara)forlorn).NameId}); prioritizing over normal FATE targets.");
                _lastForlornEntityId = id;
            }
            Service.Gluttony.SetForlornTarget(forlorn);
        }
        else if (_lastForlornEntityId is { } previousId) {
            Log($"Forlorn (entityId={previousId}) no longer present; restoring normal targeting.");
            Service.Gluttony.SetForlornTarget(null);
            _lastForlornEntityId = null;
        }
    }

    private bool TryGetValidMotivationNpc(PublicEvent fate, [NotNullWhen(true)] out IGameObject? npc) {
        npc = null;
        if (Player.DistanceTo(fate.Position) > 50) // half the object table range
            return false;

        if (fate.MotivationNpc is not { IsTargetable: true } target)
            return false;

        npc = target;
        return true;
    }

    private void UpdateChainFateTracking() {
        var currentTerritory = Svc.ClientState.TerritoryType;

        if (WaitForExpiryFateId is { } waitId && PublicEvent.GetFateById(waitId) is null) {
            WaitForExpiryFateId = null;
            if (_lastEngagedFateId == waitId)
                _lastEngagedFateId = null;
            if (PublicEvent.CurrentFate is null && !Svc.Condition[ConditionFlag.Unconscious] && _waitForExpiryTerritoryId == currentTerritory)
                TryArmFollowUpWatch(waitId);
        }

        if (Svc.Condition[ConditionFlag.Unconscious]) {
            _chainWatch.Clear();
            PriorityFollowUpFateId = null;
            _lastEngagedFateId = null;
            return;
        }

        if (_lastEngagedFateId is not null && _lastEngagedFateTerritoryId != currentTerritory) {
            _lastEngagedFateId = null;
            _chainWatch.Clear();
            PriorityFollowUpFateId = null;
        }
        else if (_chainWatch.CompletedFateId is not null && _chainWatchTerritoryId != currentTerritory) {
            _chainWatch.Clear();
            PriorityFollowUpFateId = null;
        }

        if (PriorityFollowUpFateId is { } priorityId
            && (PublicEvent.GetFateById(priorityId) is not { FateType: FateType.Normal } priorityFate
                || (!tweak.FateConditions(priorityFate) && !priorityFate.IsPending))) {
            PriorityFollowUpFateId = null;
        }

        if (PublicEvent.CurrentFate is { } current) {
            // Track normal overworld FATEs we are actually engaging (not Preparing FATEs we fly past,
            // not DynamicEvent/MechaEvent whose IDs belong to other sheets, and not already-left Collect FATEs).
            if (current.FateType == FateType.Normal
                && current.State != FateState.Preparing
                && (NextFate is null || NextFate.Id == current.Id)
                && !(current is { Rule: FateRule.Collect, Progress: >= 100 } && WaitForExpiryFateId == current.Id)) {
                _lastEngagedFateId = current.Id;
                _lastEngagedFateTerritoryId = currentTerritory;
                _lastEngagedFateProgress = current.Progress;
                _lastEngagedFateTimeRemaining = current.TimeRemaining;
                if (PriorityFollowUpFateId == current.Id)
                    PriorityFollowUpFateId = null;

                if (current.Progress >= 100 && current.Rule != FateRule.Collect) {
                    _lastEngagedFateId = null;
                    if (_chainWatch.CompletedFateId != current.Id)
                        _chainWatch.Clear();
                    TryArmFollowUpWatch(current.Id);
                }
                else {
                    _chainWatch.Clear();
                }
            }
            return;
        }

        // Catch normal kill/boss FATEs that complete by jumping straight from <100% progress to CurrentFate == null.
        if (_lastEngagedFateId is { } prevFateId && PublicEvent.GetFateById(prevFateId) is null) {
            _lastEngagedFateId = null;
            if (FateChainLogic.ShouldTreatAsCompletedForChain(_lastEngagedFateTimeRemaining, _lastEngagedFateProgress))
                TryArmFollowUpWatch(prevFateId);
        }
    }

    private IReadOnlyList<uint> GetEligibleFollowUpIds(uint completedFateId) {
        if (!Svc.Data.TryGetRow<Fate>(completedFateId, out var completedRow))
            return [];

        var expectedIds = completedRow.GetFollowUpIds();
        if (!FateChainLogic.HasEligibleFollowUp(expectedIds, IsFollowUpFateEligible))
            return [];

        return expectedIds.Where(IsFollowUpFateEligible).ToList();
    }

    private bool IsFollowUpFateEligible(uint followUpId) {
        if (!Svc.Data.TryGetRow<Fate>(followUpId, out var row))
            return false;

        if (tweak.Config.ExcludedFateRules.Contains((FateRule)row.Rule))
            return false;

        if (tweak.Config.Blacklist.TryGetValue(FateType.Normal, out var blacklist) && blacklist.Contains(followUpId))
            return false;

        var playerLevel = FateToolKit.PlayerLevel;
        if (playerLevel > 0 && row.ClassJobLevel > 0 && row.ClassJobLevel > playerLevel)
            return false;

        return true;
    }

    private void TryArmFollowUpWatch(uint completedFateId) {
        var eligibleIds = GetEligibleFollowUpIds(completedFateId);
        if (eligibleIds.Count == 0)
            return;

        if (_chainWatch.CompletedFateId != completedFateId)
            Log($"Watching for follow-up fate(s) [{string.Join(", ", eligibleIds)}] after {completedFateId} for {FateChainLogic.DefaultFollowUpWaitMs / 1000}s");

        _chainWatchTerritoryId = Svc.ClientState.TerritoryType;
        _chainWatch.Arm(completedFateId, eligibleIds, Environment.TickCount64);
    }

    private bool ShouldWaitForFollowUp() {
        if (_chainWatch.CompletedFateId is not { } completedFateId)
            return false;

        var activeNormalFates = AvailableFates
            .Where(f => f.FateType == FateType.Normal)
            .Select(f => f.Id)
            .ToList();

        var step = _chainWatch.Step(Environment.TickCount64, activeNormalFates);
        switch (step.Action) {
            case ChainWatchAction.FollowUpSpawned:
                PriorityFollowUpFateId = step.SpawnedFollowUpId;
                Log($"Detected follow-up fate {step.SpawnedFollowUpId} after {completedFateId}; prioritizing it.");
                return false;
            case ChainWatchAction.Wait:
                Status = $"Waiting for follow-up fate ({step.RemainingMs / 1000 + 1}s)";
                return true;
            case ChainWatchAction.TimedOut:
                Log($"No follow-up fate spawned for {completedFateId} within {FateChainLogic.DefaultFollowUpWaitMs / 1000}s; resuming normal routing.");
                return false;
            default:
                return false;
        }
    }

    private unsafe uint? GetNextAchievementZone() {
        var agent = AgentFateProgress.Instance();
        if (agent == null) return null;

        // prioritise zones in the same expac as current area
        var currentTabIndex = Array.FindIndex(agent->Tabs.ToArray(), tab => tab.Zones.ToArray().Any(zone => Player.Territory.RowId == zone.TerritoryTypeId));
        var zones = (currentTabIndex != -1 && currentTabIndex < agent->Tabs.Length - 1)
            ? agent->Tabs[currentTabIndex].Zones.ToArray()
            : agent->Tabs.ToArray().SelectMany(tab => tab.Zones.ToArray());

        var mtrOn = FateZones.MtrOn;
        var match = zones.FirstOrDefault(zone => zone.TerritoryTypeId != 0 && zone.NeededFates - zone.FateProgress > 0 && Svc.Data.GetRef<Sheets.TerritoryType>(zone.TerritoryTypeId).Value.Mount && FateZones.IsSwapTarget(zone.TerritoryTypeId, mtrOn));
        return match.TerritoryTypeId != 0 ? match.TerritoryTypeId : null;
    }

    private uint GetRandomSameExpacZone() {
        // aetheryte guard: never pick a zone the aetheryte network cannot teleport into (e.g. the
        // Dravanian Hinterlands has aethernet shards only; TeleportTo would fail and stop the task) -
        // unless Mapping the Realm is available, which routes in through a neighbouring zone
        var mtrOn = FateZones.MtrOn;
        var rows = TerritoryType.Where(x => x.IsInUse && x.TerritoryIntendedUse.Value.StructsEnum is TerritoryIntendedUse.Overworld && x.ExVersion.RowId == Player.Territory.Value.ExVersion.RowId && !x.IsPvpZone && x.Mount && FateZones.IsSwapTarget(x.RowId, mtrOn)).ToArray();
        if (rows.Length == 0) return Player.Territory.RowId;
        return rows[new Random().Next(rows.Length)].RowId;
    }

    private async Task HandleCombatStuckDetection() {
        var localPlayer = Svc.Objects.LocalPlayer;
        if (localPlayer is null || !localPlayer.Available) return;

        // With our BossMod preset active, BossMod walks to the target (StayCloseToTarget) and dodges (NormalMovement).
        // This vnavmesh fallback stays armed as a backstop: it waits longer and counts anywhere inside BossMod's role
        // range as "at the target" (FateStuckBackstop), so it neither fights a dodge nor drags a ranged job into melee.
        // It used to bail out entirely here, which left melee jobs standing still once the job rotations were dropped
        // from the preset.
        var bossModDriving = false;
        try { bossModDriving = FateBossModControl.IsOwnActive(); } catch {}
        float? bossModRange = bossModDriving ? FateBossModPreset.StayCloseRangeYalms(Player.ClassJob.Value.Role) : null;

        var now = Environment.TickCount64;

        // If we are casting, we stand still on purpose; reset tracking
        if (localPlayer.IsCasting) {
            _lastEngagePosition = localPlayer.Position;
            _lastEngagePositionChangedAt = now;
            return;
        }

        // We only care about stuck detection if we have a target that we want to reach
        var target = Svc.Targets.Target;
        var hasValidTarget = target is { } && target.IsTargetable && !target.IsDead;

        // If we don't have a valid target, reset tracking and clear mitigation if it was active
        if (!hasValidTarget) {
            _lastEngagePosition = localPlayer.Position;
            _lastEngagePositionChangedAt = now;
            if (_isCombatStuckMitigationActive) {
                _isCombatStuckMitigationActive = false;
                try {
                    Svc.Navmesh.Stop();
                } catch {}
                FateBossModControl.ClearTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination");
            }
            return;
        }

        // If we are already close to the target, we don't need to move; reset tracking and clear mitigation
        var distanceToTarget = Vector3.Distance(localPlayer.Position, target!.Position);
        var targetRadius = target!.HitboxRadius;
        var combatRange = FateStuckBackstop.ReachRange(targetRadius, bossModRange);
        if (distanceToTarget <= combatRange) {
            _lastEngagePosition = localPlayer.Position;
            _lastEngagePositionChangedAt = now;
            if (_isCombatStuckMitigationActive) {
                _isCombatStuckMitigationActive = false;
                try {
                    Svc.Navmesh.Stop();
                } catch {}
                FateBossModControl.ClearTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination");
            }
            return;
        }

        // If mitigation is already active, check if we've moved or timed out
        if (_isCombatStuckMitigationActive) {
            var distMoved = Vector3.Distance(localPlayer.Position, _lastEngagePosition);
            // If we've made progress (moved at least 1.5 yalms) or 3.5 seconds passed, we restore BossMod movement
            if (distMoved > 1.5f || now - _lastEngagePositionChangedAt > 3500) {
                Log("Combat stuck mitigation finished or timed out. Restoring BossMod movement.");
                _isCombatStuckMitigationActive = false;
                try {
                    Svc.Navmesh.Stop();
                } catch {}
                FateBossModControl.ClearTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination");
                _lastEngagePosition = localPlayer.Position;
                _lastEngagePositionChangedAt = now;
            }
            return;
        }

        // Track movement and check if we are stuck (we are not casting, have a target, and are far from it)
        var distanceMoved = Vector3.Distance(localPlayer.Position, _lastEngagePosition);
        if (distanceMoved > 0.5f) {
            _lastEngagePosition = localPlayer.Position;
            _lastEngagePositionChangedAt = now;
        } else if (FateStuckBackstop.IsStuck(now - _lastEngagePositionChangedAt, bossModDriving)) {
            // We haven't moved more than 0.5 yalms for 1.5 s (4 s while BossMod drives) while out of reach of the target.
            Log($"Detected player stuck in combat/engage (dist={distanceMoved:F2}, targetDist={distanceToTarget:F2}, reach={combatRange:F1}, bossmod={(bossModDriving ? "backstop" : "off")}). Activating vnavmesh pathfinding to target {target.GameObjectId} at {target.Position}.");
            _isCombatStuckMitigationActive = true;
            _lastEngagePosition = localPlayer.Position;
            _lastEngagePositionChangedAt = now;

            // Disable BossMod's own movement control
            FateBossModControl.SetTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination", "None");

            try {
                if (Svc.Navmesh.IsReady) {
                    Svc.Navmesh.PathfindAndMoveTo(target.Position, false);
                }
            } catch (Exception ex) {
                Log($"Failed to start stuck mitigation pathfinding: {ex.Message}");
            }
        }
    }
}
