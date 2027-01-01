using System;

namespace LazyFateAutomation;

/// <summary>
/// Pure navigation compatibility and landing/dismount decisions shared by LazyFateAutomation
/// and its offline harness (no Dalamud dependencies).
///
/// Covers issue #53:
/// - Mapping The Realm's legacy vnavmesh IPC bridge (/mtr vnavipc) omits Path.SetMovementAllowed,
///   Path.GetTolerance, and Nav.PathfindCancelAll. Calling them unguarded throws IpcNotReadyError
///   right before Dismount() runs, leaving the character hovering indefinitely above a FATE.
/// - Direct Mapping The Realm 2.0+ flights (PathToArea with LandAndDismount = true) handle landing
///   and dismounting natively, while the local dismount descent is bounded and non-recursive.
/// </summary>
public static class FateNavCompat {
    /// <summary>Default waypoint arrival tolerance used by both vnavmesh and MappingTheRealm RouteFollower.</summary>
    public const float DefaultWaypointTolerance = 0.25f;

    /// <summary>Idle duration (ms) after which a finished/empty dismount descent route yields to dismount.</summary>
    public const long DismountDescentIdleStopMs = 1_500;

    /// <summary>Hard upper bound (ms) on the local dismount descent sub-move.</summary>
    public const long DismountDescentTimeoutMs = 15_000;

    /// <summary>Hard upper bound (ms) on the final dismount retry loop.</summary>
    public const long DismountLoopTimeoutMs = 15_000;

    /// <summary>
    /// Resolves arrival tolerance: prefers a finite positive caller override, otherwise queries the
    /// navmesh IPC provider and falls back to <see cref="DefaultWaypointTolerance"/> when the channel
    /// is missing, throws, or returns a non-positive/non-finite value (0f would make WithinRange impossible).
    /// </summary>
    public static float ResolveTolerance(float? configuredTolerance, Func<float>? queryProviderTolerance) {
        if (configuredTolerance is { } configured && float.IsFinite(configured) && configured > 0f)
            return configured;

        if (queryProviderTolerance is not null) {
            try {
                var queried = queryProviderTolerance();
                if (float.IsFinite(queried) && queried > 0f)
                    return queried;
            } catch {
                // Missing optional IPC channel (e.g. MTR /mtr vnavipc omits vnavmesh.Path.GetTolerance).
            }
        }

        return DefaultWaypointTolerance;
    }

    /// <summary>
    /// Invokes PathfindCancelAll and Path.Stop independently so a missing PathfindCancelAll channel
    /// (e.g. under MTR /mtr vnavipc) never prevents Path.Stop from running.
    /// </summary>
    public static void SafeStopAndCancel(Action? cancelAll, Action? stop) {
        if (cancelAll is not null) {
            try { cancelAll(); } catch { }
        }
        if (stop is not null) {
            try { stop(); } catch { }
        }
    }

    /// <summary>
    /// Invokes Path.SetMovementAllowed safely so an absent channel (e.g. MTR /mtr vnavipc)
    /// never aborts MoveTo teardown before Dismount() runs.
    /// </summary>
    public static void SafeSetMovementAllowed(Action<bool>? setMovementAllowed, bool allowed) {
        if (setMovementAllowed is null)
            return;
        try { setMovementAllowed(allowed); } catch { }
    }

    /// <summary>
    /// Decides when the local landing descent sub-move inside Dismount() should finish and hand off
    /// to the dismount commands. Prevents infinite hovers if the navmesh provider returns an empty
    /// flight-to-ground path or stops slightly outside arrival tolerance.
    /// </summary>
    public static bool ShouldEndDismountDescent(
        bool mounted,
        bool inFlight,
        bool isAirDismountable,
        bool withinTarget,
        bool isRunning,
        bool isPathfinding,
        long idleMs,
        long elapsedMs) {
        if (!mounted || !inFlight)
            return true;
        if (isAirDismountable && withinTarget)
            return true;
        if (!isRunning && !isPathfinding && idleMs >= DismountDescentIdleStopMs)
            return true;
        if (elapsedMs >= DismountDescentTimeoutMs)
            return true;
        return false;
    }

    /// <summary>
    /// True when Mapping The Realm 2.0+ is enabled, available, supports v2 endpoints (LandAndDismount),
    /// and the move wants to dismount on arrival.
    /// </summary>
    public static bool ShouldUseMtrLandAndDismount(bool mtrAvailable, bool mtrSupportsV2, bool wantsDismount)
        => mtrAvailable && mtrSupportsV2 && wantsDismount;

    /// <summary>
    /// True when the player is already inside an active (unfinished) FATE while still airborne and
    /// must land/dismount before combat integrations can engage.
    /// </summary>
    public static bool ShouldLandBeforeEngaging(bool inFate, int fateProgress, bool inFlight)
        => inFate && fateProgress < 100 && inFlight;
}
