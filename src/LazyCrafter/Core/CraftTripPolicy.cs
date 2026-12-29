namespace LazyCrafter.Core;

/// <summary>
/// "Craft in the nearest city": which city to teleport to, and whether the craft queue may start yet. Pure; the
/// game reads and the teleport itself live in <c>Adapters/Dispatch/CraftTrip</c>.
/// </summary>
public static class CraftTripPolicy
{
    /// <summary>Teleports to ask for before crafting on the spot instead.</summary>
    public const int MaxTries = 3;

    /// <summary>Long enough for the cast to finish and the zone change to start.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(15);

    /// <summary>Wait after arriving, so the first craft does not meet a character that cannot act yet.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    public enum Step { CraftHere, Teleport, Wait, GiveUp }

    public readonly record struct City(uint AetheryteId, uint TerritoryId, uint GilCost);

    /// <summary>
    /// The cheapest city to teleport to, or <c>null</c> without one. The fee grows with distance, which makes it the
    /// game's own measure of "near" across regions; ties go to the lower aetheryte id so the choice is stable.
    /// </summary>
    public static City? Nearest(IEnumerable<City> cities)
    {
        City? best = null;
        foreach (var c in cities)
            if (best is not { } b || c.GilCost < b.GilCost || (c.GilCost == b.GilCost && c.AetheryteId < b.AetheryteId))
                best = c;
        return best;
    }

    /// <param name="inField">The character stands in an open-world zone. Cities, housing and inns are fine to craft in.</param>
    /// <param name="zoning">A zone change is in progress.</param>
    /// <param name="pending">
    /// A cast is running or a window waits for an answer, such as the game asking whether to use an aetheryte ticket.
    /// The answer is the player's and can take any time, so this is neither a failed try nor a moment to craft.
    /// </param>
    /// <param name="travelled">A cast or zone change was seen since the wave began, whoever started it.</param>
    /// <param name="tries">Teleports asked for so far, refused ones included.</param>
    /// <param name="sinceTry">Time since the last of them, or since <paramref name="pending"/> last held.</param>
    /// <param name="sinceArrival">Time since the character was first seen outside the field.</param>
    public static Step Next(bool inField, bool zoning, bool pending, bool travelled, int tries, TimeSpan sinceTry, TimeSpan sinceArrival)
    {
        if (zoning) return Step.Wait;
        if (!inField) return travelled && sinceArrival < Settle ? Step.Wait : Step.CraftHere;
        if (pending) return Step.Wait;
        if (tries == 0) return Step.Teleport;
        if (sinceTry < RetryAfter) return Step.Wait;
        return tries >= MaxTries ? Step.GiveUp : Step.Teleport;
    }
}
