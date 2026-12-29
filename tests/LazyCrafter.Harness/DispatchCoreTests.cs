using LazyCrafter.Core;
using LazyCrafter.Core.Model;

namespace LazyCrafter.Harness;

/// <summary>
/// The dispatcher's lazily created planning objects (Core/DispatchCore). Regression: opening a recipe's ingredient
/// tree before the first dispatch created only the graph, and the dispatch then planned with a null tiering.
/// </summary>
internal static class DispatchCoreTests
{
    private static readonly RetainerStats Miner = new("Miner", Level: 20, JobId: World.Min, ItemLevel: 0, Gathering: 120, Perception: 250);

    /// <summary>What the ingredient tree does from Draw: look up a sub-recipe, nothing else.</summary>
    private static DispatchCore AfterTreeOpened()
    {
        var core = new DispatchCore(World.Build());
        if (core.Graph.RecipeFor(World.Ingot, World.Bsm)?.RecipeId != World.IngotBsm)
            throw new InvalidOperationException("the tree lookup itself is broken");
        return core;
    }

    /// <summary>What a dispatch wave does: assess the cart, then build the plan from the same core.</summary>
    private static DispatchPlan.Plan PlanSword(DispatchCore core, IReadOnlyList<RetainerStats> retainers, IInventory inv)
    {
        var cart = core.TieringFor(retainers, null).AssessCart([(World.SwordRecipe, 1)], inv);
        var lines = cart.Lines.Select(a => new DispatchPlan.Line(a, 1)).ToList();
        return DispatchPlan.Build(lines, cart.Totals, core.Graph, core.Ventures, retainers, null, inv);
    }

    private static FakeInventory SwordMats() => new FakeInventory().Set(World.Ingot, 2).Set(World.Leather, 1);

    public static readonly List<(string Name, Func<bool> Check)> Tests = new()
    {
        ("dispatch with no tree opened first plans the craft", () =>
            PlanSword(new DispatchCore(World.Build()), [], SwordMats()).Crafts is [{ RecipeId: World.SwordRecipe, Crafts: 1 }]),
        ("ingredient tree opened first, then dispatch: the cart is still assessed and planned", () =>
            PlanSword(AfterTreeOpened(), [], SwordMats()).Crafts is [{ RecipeId: World.SwordRecipe, Crafts: 1 }]),
        ("ingredient tree opened first, then a venture lookup: the resolver answers", () =>
            AfterTreeOpened().Ventures.ResolveBest(World.Ore, [Miner], null) is not null),
        ("a venture lookup first does not cost the tiering its retainers", () =>
        {
            var core = AfterTreeOpened();
            _ = core.Ventures;
            var a = core.TieringFor([Miner], null).Assess(World.IngotBsm, new FakeInventory().Set(World.Coal, 1));
            return a.Leaves.Single(l => l.ItemId == World.Ore).Sources.Contains(SourceKind.Venture);
        }),
        ("graph, ventures and tiering are each created once and reused", () =>
        {
            var core = AfterTreeOpened();
            return ReferenceEquals(core.Graph, core.Graph) && ReferenceEquals(core.Ventures, core.Ventures)
                && ReferenceEquals(core.TieringFor([], null), core.TieringFor([], null));
        }),
    };
}
