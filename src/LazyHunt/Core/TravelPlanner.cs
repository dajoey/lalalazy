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
}

/// <summary>
///     Decides the next travel or fight step for one chosen mark. Pure: the executor does the calling,
///     this only decides what is wanted. The executor keeps a running action that already serves the
///     wanted step rather than restarting it.
/// </summary>
public static class TravelPlanner
{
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
            return t.Gap <= t.EngageRange ? HuntStep.Fight : HuntStep.Approach;
        return HuntStep.RouteToMark;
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
