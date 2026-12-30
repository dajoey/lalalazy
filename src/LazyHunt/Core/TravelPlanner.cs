using System.Numerics;

namespace LazyHunt.Core;

public enum HuntStep
{
    /// <summary>Nothing can be started right now (zone change, cast, Lifestream busy). Check again next tick.</summary>
    Wait,

    /// <summary>The mark is on another world: Lifestream world visit.</summary>
    ChangeWorld,

    /// <summary>The mark is in another zone: Mapping The Realm route into it.</summary>
    RouteToZone,

    /// <summary>Wrong instance and Lifestream cannot change it from here: go to the zone's aetheryte first.</summary>
    GoToAetheryte,

    /// <summary>Wrong instance and Lifestream can change it from here.</summary>
    ChangeInstance,

    /// <summary>Right zone and instance, mark not loaded yet: route to Sonar's last position.</summary>
    RouteToMark,

    /// <summary>Mark loaded but out of reach: close in on foot (no mount, no flight).</summary>
    Approach,

    /// <summary>Mark loaded and in reach: target it and let Gluttony fight.</summary>
    Fight,

    /// <summary>The mark cannot be reached from here (its instance no longer exists): skip it.</summary>
    GiveUp,
}

public enum FightMountAction
{
    /// <summary>Grounded and unmounted: engage the mark.</summary>
    Engage,

    /// <summary>Grounded on a mount: press Dismount first.</summary>
    PressDismount,

    /// <summary>Airborne (or grounded Dismount timed out): ask Mapping The Realm to land and dismount.</summary>
    LandWithMtr,
}

public enum RouteRetryAction
{
    /// <summary>Re-run the same route call (grounded retry).</summary>
    RetrySame,

    /// <summary>Switch the next attempt to a landing route (flight allowed, LandAndDismount = true) while mounted or airborne.</summary>
    LandingRoute,

    /// <summary>Retry budget exhausted: skip the mark.</summary>
    Skip,
}

/// <summary>What the planner needs to know about this tick. All plain values.</summary>
public readonly record struct TravelInputs
{
    public required PlayerPlace Player { get; init; }
    public required HuntMark Mark { get; init; }

    /// <summary>The player can act: logged in, not between zones, not casting, not in a cutscene or menu.</summary>
    public required bool PlayerReady { get; init; }

    public bool LifestreamBusy { get; init; }

    /// <summary>Instance count of the current zone, 0 when it is not instanced.</summary>
    public int InstanceCount { get; init; }

    public bool CanChangeInstance { get; init; }

    /// <summary>The mark is in the object table (loaded, targetable, alive).</summary>
    public bool MarkVisible { get; init; }

    /// <summary>Distance from the player's edge to the mark's edge (hitboxes removed), when visible.</summary>
    public float Gap { get; init; }

    public required float EngageRange { get; init; }

    /// <summary>The character is on a mount (on the ground or flying).</summary>
    public bool Mounted { get; init; }

    /// <summary>The character is currently flying.</summary>
    public bool InFlight { get; init; }

    /// <summary>A MarkRoute flight or approach is currently running in Mapping The Realm.</summary>
    public bool MarkRouteActive { get; init; }

    /// <summary>The last MarkRoute completed without dismounting (e.g. an older MTR build).</summary>
    public bool MarkRouteFinished { get; init; }
}

/// <summary>
///     Decides the next travel or fight step for one chosen mark. Pure: the executor does the calling,
///     this only decides what is wanted. The executor keeps a running action that already serves the
///     wanted step rather than restarting it.
/// </summary>
public static class TravelPlanner
{
    /// <summary>A visible mark farther than this is still reached by the normal (mounted, flying) route.</summary>
    public const float FlyWithin = 30f;

    /// <summary>Maximum consecutive failed route attempts before skipping a mark.</summary>
    public const int MaxRouteAttempts = 3;

    /// <summary>How far past the engage range the mark may drift before the player closes in again.</summary>
    public const float RangeSlack = 1.5f;

    public static HuntStep Next(in TravelInputs t)
    {
        if (!t.PlayerReady || t.LifestreamBusy)
            return HuntStep.Wait;

        var m = t.Mark;
        var p = t.Player;
        if (m.WorldId != p.WorldId)
            return HuntStep.ChangeWorld;
        if (m.TerritoryId != p.TerritoryId)
            return HuntStep.RouteToZone;
        if (NeedsInstanceChange(t))
        {
            if (t.Mark.Instance > t.InstanceCount)
                return HuntStep.GiveUp;
            return t.CanChangeInstance ? HuntStep.ChangeInstance : HuntStep.GoToAetheryte;
        }
        if (t.MarkVisible)
        {
            var mounted = t.Mounted || t.InFlight;
            if (t.Gap <= t.EngageRange)
            {
                // Keep an active MarkRoute running while mounted or airborne so MTR finishes landing and dismounting.
                if (mounted && t.MarkRouteActive)
                    return HuntStep.RouteToMark;
                return HuntStep.Fight;
            }
            // Stay in RouteToMark beyond FlyWithin or while mounted/airborne so MTR lands before a ground-only Approach.
            // If MarkRoute already finished while grounded-but-mounted (e.g. older MTR), fall through to Approach to avoid looping.
            if (t.Gap > FlyWithin || t.InFlight || (mounted && !t.MarkRouteFinished))
                return HuntStep.RouteToMark;
            return HuntStep.Approach;
        }
        return HuntStep.RouteToMark;
    }

    /// <summary>
    ///     Decides how Fight handles a mounted or flying character: while flying, land with Mapping The Realm
    ///     immediately instead of pressing Dismount in mid-air; press Dismount only when grounded-but-mounted.
    /// </summary>
    public static FightMountAction FightMount(bool mounted, bool inFlight, long dismountElapsedMs, long dismountFallbackMs)
    {
        if (!mounted && !inFlight)
            return FightMountAction.Engage;
        if (inFlight)
            return FightMountAction.LandWithMtr;
        return dismountElapsedMs < dismountFallbackMs
            ? FightMountAction.PressDismount
            : FightMountAction.LandWithMtr;
    }

    /// <summary>
    ///     Decides what happens after a route faults or is cancelled. Keeps the 3-attempt budget; when the
    ///     character is still mounted or airborne, the retry must run a landing route rather than repeating
    ///     the same ground-only call from the air.
    /// </summary>
    public static RouteRetryAction OnRouteFault(int failedAttempts, bool mounted, bool inFlight)
    {
        if (failedAttempts >= MaxRouteAttempts)
            return RouteRetryAction.Skip;
        return mounted || inFlight ? RouteRetryAction.LandingRoute : RouteRetryAction.RetrySame;
    }

    /// <summary>True when the mark is in a numbered instance, the zone is instanced, and the player is in another instance.</summary>
    public static bool NeedsInstanceChange(in TravelInputs t) =>
        t.Mark.Instance != 0 && t.InstanceCount > 0 && t.Player.Instance != t.Mark.Instance;

    /// <summary>While fighting, whether the mark has moved far enough out of reach to walk after it.</summary>
    public static bool ShouldFollow(float gap, float engageRange) => gap > engageRange + RangeSlack;

    /// <summary>
    ///     Reach for a job role (Lumina ClassJob.Role: 1 tank, 2 melee, 3 ranged, 4 healer), with a margin
    ///     inside the real action range so a step back by the mark does not drop the next cast.
    /// </summary>
    public static float EngageRangeForRole(byte role) => role switch
    {
        1 or 2 => 2.5f,
        3 or 4 => 20f,
        _ => 2.5f,
    };

    /// <summary>Horizontal distance, the way the game measures reach for most actions.</summary>
    public static float Horizontal(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
}
