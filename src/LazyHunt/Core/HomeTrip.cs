namespace LazyHunt.Core;

/// <summary>
///     Going home when the hunt has nothing left to do. Pure. Lifestream's house teleport goes back to the home
///     world itself, so there is one step. The trip happens once per hunting spell: only after the character
///     has left the place where the hunt started (or the last trip home ended), and only after a minute with
///     nothing that qualifies.
/// </summary>
public static class HomeTrip
{
    public const long IdleBeforeHomeMs = 60_000;

    public static bool ShouldGoHome(bool enabled, bool leftHome, long idleMs, bool ready, bool inCombat, bool lifestreamBusy) =>
        enabled && leftHome && idleMs >= IdleBeforeHomeMs && ready && !inCombat && !lifestreamBusy;

    /// <summary>The character counts as away once its world or zone differs from where the hunt started.</summary>
    public static bool LeftHome(uint baselineWorld, uint baselineTerritory, uint world, uint territory) =>
        baselineWorld != 0 && (world != baselineWorld || territory != baselineTerritory);
}
