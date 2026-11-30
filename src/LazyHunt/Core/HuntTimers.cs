namespace LazyHunt.Core;

/// <summary>When to give up on a chosen mark. Pure.</summary>
public static class HuntTimers
{
    /// <summary>Time allowed to reach a mark (world visit, flight, instance change, finding it).</summary>
    public const long MarkTimeoutMs = 8 * 60_000;

    /// <summary>
    ///     True when the mark has taken too long. Never while fighting it: a mark already engaged and still in
    ///     combat is finished by its death, not by the clock (giving up mid-fight would leave the character
    ///     in combat with Gluttony switched off).
    /// </summary>
    public static bool ShouldGiveUp(long elapsedMs, bool engaged, bool inCombat) =>
        elapsedMs > MarkTimeoutMs && !(engaged && inCombat);
}
