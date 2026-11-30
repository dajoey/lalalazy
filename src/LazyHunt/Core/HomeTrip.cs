namespace LazyHunt.Core;

public enum HomeStep
{
    /// <summary>Nothing to do: still hunting, not idle long enough, never left home, or busy.</summary>
    None,

    /// <summary>On another world: Lifestream world visit to the home world first.</summary>
    ChangeToHomeWorld,

    /// <summary>On the home world: Lifestream's house teleport.</summary>
    TeleportToHouse,
}

/// <summary>
///     Going home when the hunt has nothing left to do. Pure. The trip happens once per hunting spell: only after
///     LazyHunt went somewhere for a mark, and only after a minute with nothing that qualifies.
/// </summary>
public static class HomeTrip
{
    public const long IdleBeforeHomeMs = 60_000;

    public static HomeStep Next(bool enabled, bool huntedSinceHome, long idleMs, bool onHomeWorld, bool ready, bool inCombat, bool lifestreamBusy)
    {
        if (!enabled || !huntedSinceHome || idleMs < IdleBeforeHomeMs)
            return HomeStep.None;
        if (!ready || inCombat || lifestreamBusy)
            return HomeStep.None;
        return onHomeWorld ? HomeStep.TeleportToHouse : HomeStep.ChangeToHomeWorld;
    }
}
