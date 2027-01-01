using System;
using System.Collections.Generic;
using LazyFateAutomation.Helpers.Utils;

namespace LazyFateAutomation;

/// <summary>
/// Pure, Dalamud-free decision core for pausing FATE grinding to visit a summoning bell when
/// AutoRetainer reports ready retainers, waiting for AutoRetainer (including any postprocess
/// such as Lazy Market Companion) to finish, and returning to the saved FATE zone.
/// Compiled into both LazyFateAutomation and tests/LazyFateAutomation.Harness.
/// </summary>
public static class FateRetainerLogic {
    /// <summary>Minimum empty inventory slots required before leaving for a summoning bell (matches AutoRetainer's default).</summary>
    public const int MinFreeInventorySlots = 2;

    /// <summary>Cooldown (ms) after an incomplete or failed bell trip so the bot never loops back to the bell.</summary>
    public const long FailureCooldownMs = 300_000;

    /// <summary>Grace period (ms) after opening a bell before sending /autoretainer e if AutoRetainer did not auto-start.</summary>
    public const long AutoRetainerStartGraceMs = 1_500;

    /// <summary>Maximum wait (ms) for AutoRetainer to begin or resume processing while retainers still show ready.</summary>
    public const long AutoRetainerStartTimeoutMs = 15_000;

    /// <summary>Continuous idle duration (ms) required while the bell is still open (bridges AR's 2 s between-retainer throttle).</summary>
    public const long CompletionSettleMs = 3_500;

    /// <summary>Continuous idle duration (ms) required once AutoRetainer has also closed the summoning bell.</summary>
    public const long BellClosedSettleMs = 2_000;

    /// <summary>Hard cap (ms) on one bell session so a wedged UI can never stall FATE grinding indefinitely.</summary>
    public const long MaxBellSessionMs = 900_000;

    /// <summary>Hard cap (ms) on Lifestream or Mapping the Realm travel to a summoning bell.</summary>
    public const long TravelTimeoutMs = 120_000;

    /// <summary>Known Summoning Bell BaseIds across housing interiors, inns, and city plazas.</summary>
    public static readonly uint[] SummoningBellDataIds =
    [
        196630u,   // Housing interior / yard summoning bell
        2000401u,  // ARR & Ishgard city plazas
        2000403u,  // Inn rooms
        2000439u,  // City plaza variant
        2000441u,  // Stormblood / Endwalker / Dawntrail hubs
        2006565u,  // Doman Enclave
        2010284u,  // Crystarium / Eulmore
    ];

    /// <summary>Public summoning bell EObj IDs suitable for Mapping the Realm's PathToNearestEobj (excludes indoor housing).</summary>
    public static readonly uint[] PublicSummoningBellEobjIds =
    [
        2000401u,
        2000403u,
        2000439u,
        2000441u,
        2006565u,
        2010284u,
    ];

    public static string DestinationLabel(RetainerBellDestination destination) => destination switch {
        RetainerBellDestination.Auto => "Auto (Lifestream priority)",
        RetainerBellDestination.PersonalHome => "Personal Home",
        RetainerBellDestination.Inn => "Inn",
        RetainerBellDestination.Apartment => "Apartment",
        RetainerBellDestination.FcEstate => "FC Estate",
        RetainerBellDestination.NearestBell => "Nearest bell (Mapping the Realm)",
        _ => "Auto (Lifestream priority)",
    };

    public static bool IsSummoningBellObject(uint baseId, string? name) {
        for (var i = 0; i < SummoningBellDataIds.Length; i++) {
            if (SummoningBellDataIds[i] == baseId)
                return true;
        }
        return !string.IsNullOrWhiteSpace(name)
            && name.Trim().Equals("Summoning Bell", StringComparison.OrdinalIgnoreCase);
    }

    public static RetainerTripDecision ShouldStartBellTrip(in RetainerTripContext ctx) {
        if (!ctx.SettingEnabled)
            return RetainerTripDecision.Skip("setting disabled");
        if (!ctx.AutoRetainerLoaded)
            return RetainerTripDecision.Skip("AutoRetainer not loaded");
        if (!ctx.HasTravelProvider)
            return RetainerTripDecision.Skip("no bell travel plugin loaded");
        if (ctx.InInstance)
            return RetainerTripDecision.Defer("inside an instance");
        if (!ctx.ReturnZoneRoutable)
            return RetainerTripDecision.Skip("current zone is not a routable FATE zone");
        if (ctx.PendingStopWhenSafe)
            return RetainerTripDecision.Skip("soft stop pending");
        if (ctx.Unconscious)
            return RetainerTripDecision.Defer("unconscious");
        if (ctx.InCombat)
            return RetainerTripDecision.Defer("in combat");
        if (ctx.InActiveFate)
            return RetainerTripDecision.Defer("inside an active FATE");
        if (ctx.WaitingForCollectReward)
            return RetainerTripDecision.Defer("waiting for FATE rewards");
        if (ctx.WaitingForFollowUp)
            return RetainerTripDecision.Defer("waiting for follow-up FATE");
        if (ctx.HasTwistOfFate)
            return RetainerTripDecision.Defer("preserving Twist of Fate");
        if (ctx.NowMs < ctx.CooldownUntilMs)
            return RetainerTripDecision.Defer("retainer retry cooldown active");
        if (ctx.AutoRetainerSuppressed)
            return RetainerTripDecision.Defer("AutoRetainer is suppressed");
        if (ctx.FreeInventorySlots < MinFreeInventorySlots)
            return RetainerTripDecision.Defer("inventory full");
        if (!ctx.RetainersReady)
            return RetainerTripDecision.Skip("no retainers ready");
        return RetainerTripDecision.Start();
    }

    /// <summary>
    /// Builds an ordered list of bell-travel attempts for the chosen destination and currently loaded plugins.
    /// The caller stops as soon as one step reaches a summoning bell.
    /// </summary>
    public static IReadOnlyList<BellTravelStep> ResolveBellTravelPlan(
        RetainerBellDestination destination,
        bool lifestreamLoaded,
        bool mtrAvailable) {
        var steps = new List<BellTravelStep>(3);

        void AddLifestream(string cmd) {
            if (!lifestreamLoaded) return;
            foreach (var existing in steps) {
                if (existing.Kind == BellTravelKind.LifestreamCommand
                    && string.Equals(existing.Command, cmd, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            steps.Add(BellTravelStep.Lifestream(cmd));
        }

        void AddMtr() {
            if (!mtrAvailable) return;
            foreach (var existing in steps) {
                if (existing.Kind == BellTravelKind.MtrNearestBell)
                    return;
            }
            steps.Add(BellTravelStep.Mtr());
        }

        switch (destination) {
            case RetainerBellDestination.PersonalHome:
                AddLifestream("home");
                AddLifestream("auto");
                AddMtr();
                break;
            case RetainerBellDestination.Inn:
                AddLifestream("inn");
                AddMtr();
                break;
            case RetainerBellDestination.Apartment:
                AddLifestream("apt");
                AddLifestream("inn");
                AddMtr();
                break;
            case RetainerBellDestination.FcEstate:
                AddLifestream("fc");
                AddLifestream("inn");
                AddMtr();
                break;
            case RetainerBellDestination.NearestBell:
                AddMtr();
                AddLifestream("inn");
                AddLifestream("auto");
                break;
            case RetainerBellDestination.Auto:
            default:
                AddLifestream("auto");
                AddMtr();
                break;
        }

        return steps;
    }
}

public readonly record struct RetainerTripContext(
    bool SettingEnabled,
    bool AutoRetainerLoaded,
    bool HasTravelProvider,
    bool AutoRetainerSuppressed,
    bool InInstance,
    bool ReturnZoneRoutable,
    bool PendingStopWhenSafe,
    bool Unconscious,
    bool InCombat,
    bool InActiveFate,
    bool WaitingForCollectReward,
    bool WaitingForFollowUp,
    bool HasTwistOfFate,
    int FreeInventorySlots,
    bool RetainersReady,
    long NowMs,
    long CooldownUntilMs);

public readonly record struct RetainerTripDecision(bool ShouldStart, bool Deferred, string Reason) {
    public static RetainerTripDecision Start() => new(true, false, "");
    public static RetainerTripDecision Defer(string reason) => new(false, true, reason);
    public static RetainerTripDecision Skip(string reason) => new(false, false, reason);
}

public enum BellTravelKind {
    LifestreamCommand,
    MtrNearestBell,
}

public readonly record struct BellTravelStep(BellTravelKind Kind, string Command) {
    public static BellTravelStep Lifestream(string command) => new(BellTravelKind.LifestreamCommand, command);
    public static BellTravelStep Mtr() => new(BellTravelKind.MtrNearestBell, "");
}

public enum RetainerWaitAction {
    Wait,
    SendEnableCommand,
    CompletedSuccess,
    AbortWithCooldown,
}

public readonly record struct RetainerWaitStep(RetainerWaitAction Action, string Reason) {
    public static RetainerWaitStep KeepWaiting() => new(RetainerWaitAction.Wait, "");
    public static RetainerWaitStep Enable() => new(RetainerWaitAction.SendEnableCommand, "AutoRetainer did not auto-start");
    public static RetainerWaitStep Done() => new(RetainerWaitAction.CompletedSuccess, "");
    public static RetainerWaitStep Abort(string reason) => new(RetainerWaitAction.AbortWithCooldown, reason);
}

/// <summary>
/// Pure wait state machine run after opening a summoning bell. Bridges AutoRetainer's 2 s between-retainer
/// throttle while keeping the FATE bot parked through retainer postprocess (e.g. Lazy Market Companion),
/// and guarantees termination with cooldown on full bags, manual close, or stalled AutoRetainer state.
/// </summary>
public sealed class FateRetainerWaitState(long startedAtMs) {
    private readonly long _startedAtMs = startedAtMs;
    private bool _everObservedBusy;
    private bool _sentEnableCommand;
    private long? _doneIdleSinceMs;
    private long? _readyIdleSinceMs;

    public bool EverObservedBusy => _everObservedBusy;
    public bool SentEnableCommand => _sentEnableCommand;

    public RetainerWaitStep Step(
        long nowMs,
        bool arBusy,
        bool retainersReady,
        bool occupiedBell,
        bool retainerListOpen,
        int freeInventorySlots) {
        if (arBusy) {
            _everObservedBusy = true;
            _doneIdleSinceMs = null;
            _readyIdleSinceMs = null;
            if (nowMs - _startedAtMs >= FateRetainerLogic.MaxBellSessionMs)
                return RetainerWaitStep.Abort("AutoRetainer session timed out");
            return RetainerWaitStep.KeepWaiting();
        }

        if (nowMs - _startedAtMs >= FateRetainerLogic.MaxBellSessionMs)
            return RetainerWaitStep.Abort("AutoRetainer session timed out");

        if (retainersReady && freeInventorySlots < FateRetainerLogic.MinFreeInventorySlots)
            return RetainerWaitStep.Abort("inventory full");

        if (!retainersReady) {
            _readyIdleSinceMs = null;
            _doneIdleSinceMs ??= nowMs;
            var settleMs = !occupiedBell && !retainerListOpen
                ? FateRetainerLogic.BellClosedSettleMs
                : FateRetainerLogic.CompletionSettleMs;
            if (nowMs - _doneIdleSinceMs.Value >= settleMs)
                return RetainerWaitStep.Done();
            return RetainerWaitStep.KeepWaiting();
        }

        // !arBusy && retainersReady
        _doneIdleSinceMs = null;
        if (!_everObservedBusy) {
            _readyIdleSinceMs = null;
            if (!_sentEnableCommand
                && (occupiedBell || retainerListOpen)
                && nowMs - _startedAtMs >= FateRetainerLogic.AutoRetainerStartGraceMs) {
                _sentEnableCommand = true;
                return RetainerWaitStep.Enable();
            }
            if (nowMs - _startedAtMs >= FateRetainerLogic.AutoRetainerStartTimeoutMs)
                return RetainerWaitStep.Abort("AutoRetainer did not start");
            return RetainerWaitStep.KeepWaiting();
        }

        // AutoRetainer was busy earlier, is now idle, and retainers still show ready.
        // Between two retainers (bell open), AR throttles up to ~2 s before picking the next one;
        // if AR closed the bell or stays idle past the timeout, bail cleanly with a cooldown.
        _readyIdleSinceMs ??= nowMs;
        var idleFor = nowMs - _readyIdleSinceMs.Value;
        if (!occupiedBell && !retainerListOpen && idleFor >= FateRetainerLogic.CompletionSettleMs)
            return RetainerWaitStep.Abort("AutoRetainer closed the bell with retainers still ready");
        if (idleFor >= FateRetainerLogic.AutoRetainerStartTimeoutMs)
            return RetainerWaitStep.Abort("AutoRetainer stayed idle with retainers still ready");

        return RetainerWaitStep.KeepWaiting();
    }
}
