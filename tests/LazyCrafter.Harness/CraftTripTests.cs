using LazyCrafter.Core;
using static LazyCrafter.Core.CraftTripPolicy;

namespace LazyCrafter.Harness;

/// <summary>"Craft in the nearest city" (Core/CraftTripPolicy): the city choice and the hold before the craft queue.</summary>
internal static class CraftTripTests
{
    private static readonly TimeSpan Zero = TimeSpan.Zero;

    public static readonly List<(string Name, Func<bool> Check)> Tests = new()
    {
        ("nearest city = lowest teleport fee, ties by aetheryte id, none -> null", () =>
            Nearest([new(8, 129, 900), new(216, 1185, 240), new(217, 1186, 310)]) is { AetheryteId: 216 }
            && Nearest([new(9, 1, 100), new(2, 2, 100)]) is { AetheryteId: 2 }
            && Nearest([]) is null),
        ("already in a city, house or inn -> craft here, no teleport", () =>
            Next(inField: false, zoning: false, tries: 0, Zero, Zero) == Step.CraftHere),
        ("in the field -> teleport once, then wait for the cast", () =>
            Next(inField: true, zoning: false, tries: 0, Zero, Zero) == Step.Teleport
            && Next(inField: true, zoning: false, tries: 1, TimeSpan.FromSeconds(5), Zero) == Step.Wait),
        ("loading screen -> wait, however long it takes", () =>
            Next(inField: true, zoning: true, tries: 0, Zero, Zero) == Step.Wait
            && Next(inField: true, zoning: true, tries: MaxTries, TimeSpan.FromMinutes(5), Zero) == Step.Wait
            && Next(inField: false, zoning: true, tries: 1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5)) == Step.Wait),
        ("arrived -> a short settle, then craft", () =>
            Next(inField: false, zoning: false, tries: 1, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(1)) == Step.Wait
            && Next(inField: false, zoning: false, tries: 1, TimeSpan.FromSeconds(15), Settle) == Step.CraftHere),
        ("refused or interrupted teleports -> retry, then give up and craft on the spot", () =>
            Next(inField: true, zoning: false, tries: 1, RetryAfter, Zero) == Step.Teleport
            && Next(inField: true, zoning: false, tries: MaxTries, TimeSpan.FromSeconds(5), Zero) == Step.Wait
            && Next(inField: true, zoning: false, tries: MaxTries, RetryAfter, Zero) == Step.GiveUp),
    };
}
