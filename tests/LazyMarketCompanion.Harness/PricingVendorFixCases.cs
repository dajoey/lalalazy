using LazyMarketCompanion;
using LazyMarketCompanion.AutoMarket;

// Cases 198-207 (0.2.8.34): comprehensive regression suite for pricing, vendor floor (PriceLow-only),
// HQ non-gear vendoring, MarketPull vendor-policy & MinPrice sync, post-Compare-Prices gate
// (including total-stock threshold protection & slot corroboration), single-listing outlier guard,
// multi-unit placeholder recognition, Universalis gate depth, AllaganMarket.json path,
// AutoRetainer IPC load order, LIFO routing/vendor order, non-blocking pull confirmation, and settings wiring.
internal static class PricingVendorFixCases
{
  private static string ResolveSrcRoot()
  {
    var roots = new[]
    {
      Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
      Path.Combine("src", "LazyMarketCompanion"),
    };
    return roots.Where(Directory.Exists).FirstOrDefault() ?? "";
  }

  private static string MethodBody(string src, string signature)
  {
    var start = src.IndexOf(signature, StringComparison.Ordinal);
    if (start < 0) return "";
    var end = src.IndexOf("\n  }\n", start, StringComparison.Ordinal);
    return end < 0 ? "" : src[start..end];
  }

  public static void Run(Action<string, bool, string> report)
  {
    void check(string name, bool ok, string detail = "") => report(name, ok, detail);

    const long Now = 1_788_710_000_000L;
    const long Fresh = 6 * 3_600_000L;
    var gate1000 = new GateOptions(true, 1000, Fresh);

    // 198. ItemVendorPrice.UnitFor must NEVER use PriceMid (the 99,999 sentinel behind 2026-09-27).
    {
      var hqSentinel = ItemVendorPrice.UnitFor(itemHq: true, stockHq: true, priceMid: 99_999, priceLow: 4, preferHq: true);
      check("198 vendor unit: HQ stock uses PriceLow (4), never sentinel PriceMid (99,999)",
        hqSentinel == 4, $"got {hqSentinel}");

      var hqSmall = ItemVendorPrice.UnitFor(itemHq: true, stockHq: true, priceMid: 154, priceLow: 1, preferHq: true);
      check("198 vendor unit: HQ stock with preferHq uses PriceLow (1), never PriceMid (154)",
        hqSmall == 1, $"got {hqSmall}");

      var nqDemimateria = ItemVendorPrice.UnitFor(itemHq: false, stockHq: false, priceMid: 50_000, priceLow: 5_000, preferHq: true);
      check("198 vendor unit: Clear Demimateria III uses PriceLow (5,000)",
        nqDemimateria == 5_000, $"got {nqDemimateria}");
    }

    // 199. PriceLow-only vendor floor math (exact cross-multiplication, no tiny-price floor distortion) & MarketGate integration.
    {
      check("199 break-even: 5000 -> 5264, 500 -> 527, 150 -> 158, 1 -> 2, 0 -> 0",
        ItemVendorPrice.MarketBreakEvenUnitPrice(5000) == 5264
        && ItemVendorPrice.MarketBreakEvenUnitPrice(500) == 527
        && ItemVendorPrice.MarketBreakEvenUnitPrice(150) == 158
        && ItemVendorPrice.MarketBreakEvenUnitPrice(1) == 2
        && ItemVendorPrice.MarketBreakEvenUnitPrice(0) == 0,
        $"got {ItemVendorPrice.MarketBreakEvenUnitPrice(5000)},{ItemVendorPrice.MarketBreakEvenUnitPrice(500)},{ItemVendorPrice.MarketBreakEvenUnitPrice(150)},{ItemVendorPrice.MarketBreakEvenUnitPrice(1)}");

      check("199 floor: Clear Demimateria III (PriceLow 5000) at 600, 4400, 5263 -> below floor; 5264 -> above",
        ItemVendorPrice.IsAtOrBelowVendorFloor(600, 5000)
        && ItemVendorPrice.IsAtOrBelowVendorFloor(4400, 5000)
        && ItemVendorPrice.IsAtOrBelowVendorFloor(5263, 5000)
        && !ItemVendorPrice.IsAtOrBelowVendorFloor(5264, 5000));

      check("199 floor: Battlecraft Demimateria III (PriceLow 500) at 499, 526 -> below; 527 -> above",
        ItemVendorPrice.IsAtOrBelowVendorFloor(499, 500)
        && ItemVendorPrice.IsAtOrBelowVendorFloor(526, 500)
        && !ItemVendorPrice.IsAtOrBelowVendorFloor(527, 500));

      check("199 floor exactness: 2 gil/unit with PriceLow 1 is ABOVE floor (x99 nets 188 vs 99 NPC); 1 gil is below",
        !ItemVendorPrice.IsAtOrBelowVendorFloor(2, 1)
        && ItemVendorPrice.IsAtOrBelowVendorFloor(1, 1));

      check("199 floor cap: synthetic 99,999 sentinel or 60,000 Mansion Permit never triggers vendor floor",
        !ItemVendorPrice.IsAtOrBelowVendorFloor(15_000, 99_999)
        && !ItemVendorPrice.IsAtOrBelowVendorFloor(50_000, 60_000));

      var clearDemiHome = new ItemQuote(8144, true, Now - 1000, [new QuoteListing(4400, false, false), new QuoteListing(4500, false, false)]);
      check("199 gate: Clear Demimateria III x2 @ 4400 (net 8360 > 1000) -> Vendor on home world",
        MarketGate.Decide(2, clearDemiHome, false, true, gate1000, Now, sheetPriceLow: 5000) == GateVerdict.Vendor);

      var clearDemiDc = clearDemiHome with { DataCenterScope = true };
      check("199 gate: Clear Demimateria III on DataCenterScope -> List (never vendors on DC quote)",
        MarketGate.Decide(2, clearDemiDc, false, true, gate1000, Now, sheetPriceLow: 5000) == GateVerdict.List);

      var clearDemiBait = new ItemQuote(8144, true, Now - 1000, [new QuoteListing(600, false, false), new QuoteListing(5500, false, false), new QuoteListing(5600, false, false)]);
      check("199 gate: Clear Demimateria III with single 600g bait vs 5500g real market -> List",
        MarketGate.Decide(2, clearDemiBait, false, true, gate1000, Now, sheetPriceLow: 5000) == GateVerdict.List);

      var titanoboa = new ItemQuote(37832, true, Now - 1000, [new QuoteListing(3970, true, false)]);
      check("199 gate: Titanoboa Leather HQ x4 @ 3970 (PriceLow 4) -> List",
        MarketGate.Decide(4, titanoboa, true, true, gate1000, Now, sheetPriceLow: 4) == GateVerdict.List);

      check("199 policy: CanAutoVendor accepts Clear Demimateria III @ 4400 x2, refuses gear and unconfirmed",
        VendorPolicy.CanAutoVendor(true, 4400, 2, 1000, isProtectedFromVendor: false, sheetPriceLow: 5000)
        && !VendorPolicy.CanAutoVendor(true, 4400, 2, 1000, isProtectedFromVendor: true, sheetPriceLow: 5000)
        && !VendorPolicy.CanAutoVendor(false, 4400, 2, 1000, isProtectedFromVendor: false, sheetPriceLow: 5000));
    }

    // 200. HQ non-gear vendoring allowed; equippable gear stays protected; MarketPull.Plan enforces
    //      vendor-policy, FixedPrice, and explicit MinPrice limits.
    {
      check("200 hq vendor: confirmed below-threshold HQ non-gear is JunkPathEligible",
        VendorPolicy.JunkPathEligible(marketConfirmed: true, marketNet: 22, thresholdGil: 1000, isHq: true, isProtectedFromVendor: false, sheetPriceLow: 1),
        "HQ non-gear junk was refused");

      check("200 gear guard: equippable gear stays refused even when below threshold",
        !VendorPolicy.JunkPathEligible(marketConfirmed: true, marketNet: 38, thresholdGil: 1000, isHq: false, isProtectedFromVendor: true, sheetPriceLow: 1));
      check("200 gear guard: HQ equippable gear stays refused",
        !VendorPolicy.JunkPathEligible(marketConfirmed: true, marketNet: 38, thresholdGil: 1000, isHq: true, isProtectedFromVendor: true, sheetPriceLow: 1));

      var hqJunkRule = new ItemRule(4849u, true, 99, 0, 0, 0, true, true, 0, 999);
      var hqStock = new List<StockStack> { new(StockOrigin.Retainer, 10000, 2, 4849u, true, 4) };
      var prices = new Dictionary<uint, (uint, uint)> { [4849u] = (99_999u, 1u) };
      var hqPlan = VendorPlanner.Plan([hqJunkRule], hqStock, prices, preferHq: true, isProtectedFromVendor: _ => false);
      check("200 hq vendor planner: produces VendorOp for HQ non-gear using PriceLow estimate",
        hqPlan.Ops.Count == 1 && hqPlan.Ops[0].Quantity == 4 && hqPlan.Ops[0].EstGil == 4,
        $"ops={hqPlan.Ops.Count} est={(hqPlan.Ops.Count > 0 ? hqPlan.Ops[0].EstGil : -1)}");

      var market = new List<MarketSlot>
      {
        new(0, 20268u, false, 1),  // Black Daisy Corsage (equippable gear) @ 40g -> DO NOT PULL
        new(1, 9u, false, 50),     // Ice Crystal (PriceLow = 0) @ 10g -> DO NOT PULL
        new(2, 8144u, false, 2),   // Clear Demimateria III (PriceLow = 5000) @ 4400g -> PULL
        new(3, 4849u, true, 1),    // Maple Syrup HQ (PriceLow = 1) @ 24g -> PULL
        new(4, 5111u, false, 1),   // Fixed-price rule @ 500g -> DO NOT PULL
        new(5, 37832u, true, 1),   // Explicit MinPrice limit (50,000) @ 50g crash -> DO NOT PULL
      };
      var rules = new List<ItemRule>
      {
        new(20268u, false, 1, 0, 0, 0, true, true, 0, 1),
        new(9u, false, 999, 0, 0, 0, true, true, 0, 9999),
        new(8144u, false, 99, 0, 0, 0, true, true, 0, 999),
        new(4849u, true, 99, 0, 0, 0, true, true, 0, 999),
        new(5111u, false, 99, 0, 0, 0, true, true, 500, 999),
        new(37832u, true, 99, 0, 0, 0, true, true, 0, 999),
      };
      var quotes = new Dictionary<uint, ItemQuote>
      {
        [20268u] = new(20268u, true, Now - 1000, [new QuoteListing(40, false, false)]),
        [9u] = new(9u, true, Now - 1000, [new QuoteListing(10, false, false)]),
        [8144u] = new(8144u, true, Now - 1000, [new QuoteListing(4400, false, false), new QuoteListing(4500, false, false)]),
        [4849u] = new(4849u, true, Now - 1000, [new QuoteListing(24, true, false)]),
        [5111u] = new(5111u, true, Now - 1000, [new QuoteListing(50, false, false)]),
        [37832u] = new(37832u, true, Now - 1000, [new QuoteListing(50, true, false), new QuoteListing(50, true, false)]),
      };
      uint PriceLowOf(uint id) => id switch { 20268u => 1u, 9u => 0u, 8144u => 5000u, 4849u => 1u, 5111u => 10u, 37832u => 4u, _ => 0u };
      bool IsGear(uint id) => id == 20268u;
      bool HasMinLimit(uint id) => id == 37832u;
      var pullPlan = MarketPull.Plan(market, new Dictionary<int, ulong>(), rules, quotes, gate1000, true, Now,
        () => 10, () => true, PriceLowOf, IsGear, HasMinLimit);
      var pulledSlots = pullPlan.Ops.Select(o => o.Slot).OrderBy(s => s).ToList();
      check("200 pull sync: pulls only Clear Demimateria III (#2) and Maple Syrup HQ (#3), skips gear/crystal/fixed/MinPrice",
        pulledSlots.SequenceEqual([2, 3]), $"pulled=[{string.Join(",", pulledSlots)}]");

      // MarketDestined also keeps FixedPrice and explicit MinPrice rules even when quotes crash.
      var stockForDestined = new List<StockStack>
      {
        new(StockOrigin.Bags, 0, 0, 5111u, false, 10),
        new(StockOrigin.Bags, 0, 1, 37832u, true, 10),
      };
      var keptDestined = MarketDestined.ListVerdictRules([rules[4], rules[5]], stockForDestined, quotes, true, true, 1000, Now, Fresh, PriceLowOf, HasMinLimit);
      check("200 MarketDestined: keeps FixedPrice and explicit MinPrice rules under crashed quotes",
        keptDestined.Count == 2, $"kept={keptDestined.Count}");
    }

    // 201. PostCompareGate live-board backstop (all branches including total-stock threshold, MinPrice, and ValueGate-off placeholder).
    {
      var d1 = PostCompareGate.Evaluate(true, 1000, true, false, true, 4400, 2, 5000, false, true, true);
      check("201 post-compare: Clear Demimateria III @ 4400 in AutoMarket -> CancelPullAndVendor",
        d1.Verdict == PostCompareVerdict.CancelPullAndVendor, d1.ToString());

      var d2 = PostCompareGate.Evaluate(true, 1000, false, false, true, 499, 1, 500, false, true, true);
      check("201 post-compare: Battlecraft Demimateria III @ 499 in standalone Auto Pinch -> CancelLeaveUnchanged",
        d2.Verdict == PostCompareVerdict.CancelLeaveUnchanged, d2.ToString());

      var d3 = PostCompareGate.Evaluate(true, 1000, true, true, true, 24, 1, 1, false, true, true);
      check("201 post-compare: Maple Syrup HQ placeholder @ 24 (total x1) in AutoMarket -> CancelPullAndVendor",
        d3.Verdict == PostCompareVerdict.CancelPullAndVendor, d3.ToString());

      // Total-stock guard: 500 units @ 500 gil (237,500 net >> 1,000 threshold) MUST Accept even if one listing is x2!
      var dTotalStock = PostCompareGate.Evaluate(true, 1000, true, true, true, 500, totalSellableQuantity: 500, 4, false, true, true);
      check("201 post-compare: small listing of 500-unit stock @ 500g (237,500 total net) -> Accept (never mass-vendors)",
        dTotalStock.Verdict == PostCompareVerdict.Accept, dTotalStock.ToString());

      // Explicit per-item MinPrice limit -> Accept (never auto-vendored or pulled).
      var dMinPrice = PostCompareGate.Evaluate(true, 1000, true, true, true, 50, 1, 500, false, true, true, hasExplicitMinLimit: true);
      check("201 post-compare: explicit MinPrice limit -> Accept",
        dMinPrice.Verdict == PostCompareVerdict.Accept, dMinPrice.ToString());

      var d4 = PostCompareGate.Evaluate(true, 1000, true, true, true, 40, 1, 1, true, true, true);
      check("201 post-compare: equippable corsage placeholder @ 40 in AutoMarket -> CancelPullAndHold",
        d4.Verdict == PostCompareVerdict.CancelPullAndHold, d4.ToString());

      var d5 = PostCompareGate.Evaluate(true, 1000, true, false, true, 400, 1, 1, true, true, true);
      check("201 post-compare: existing non-vendorable gear @ 400 above PriceLow -> Accept",
        d5.Verdict == PostCompareVerdict.Accept, d5.ToString());

      var d6 = PostCompareGate.Evaluate(true, 1000, true, true, true, 3200, 1, 4, false, true, true);
      check("201 post-compare: Diatryma Felt placeholder @ 3200 -> Accept",
        d6.Verdict == PostCompareVerdict.Accept, d6.ToString());

      var d7 = PostCompareGate.Evaluate(true, 1000, true, true, false, 450, 1, 4, false, true, true);
      check("201 post-compare: DC/sale-history price @ 450 -> Accept (never auto-vendors on DC)",
        d7.Verdict == PostCompareVerdict.Accept, d7.ToString());

      // ValueGate OFF + existing listing below PriceLow -> CancelLeaveUnchanged; brand-new placeholder -> CancelPullAndHold (never strands at 999M).
      var d8Existing = PostCompareGate.Evaluate(false, 1000, true, false, true, 4400, 2, 5000, false, true, true);
      var d8Placeholder = PostCompareGate.Evaluate(false, 1000, true, true, true, 4400, 2, 5000, false, true, true);
      check("201 post-compare: ValueGate off + below PriceLow -> existing leaves unchanged, brand-new placeholder pulls & holds",
        d8Existing.Verdict == PostCompareVerdict.CancelLeaveUnchanged
        && d8Placeholder.Verdict == PostCompareVerdict.CancelPullAndHold,
        $"existing={d8Existing.Verdict} placeholder={d8Placeholder.Verdict}");
    }

    // 202. PriceMath.SelectReferenceListing single-listing bait / crash guard (incl. mixed NQ/HQ bait, overflow, deterministic ties).
    {
      var clearBait = PriceMath.SelectReferenceListing(
        [new(600, false, false), new(4400, false, false), new(4500, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: [600, 4400, 4500] skips single outlier 600 -> 4400",
        clearBait is { SkippedOutlier: true, SkippedOutlierPrice: 600, Listing.PricePerUnit: 4400 });

      var mixedBait = PriceMath.SelectReferenceListing(
        [new(600, false, false), new(4400, true, false), new(4500, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: mixed [NQ 600, HQ 4400, NQ 4500] catches NQ bait 600 -> 4400",
        mixedBait is { SkippedOutlier: true, SkippedOutlierPrice: 600, Listing.PricePerUnit: 4400 });

      var vambraces = PriceMath.SelectReferenceListing(
        [new(6827, true, false), new(40000, true, false), new(42000, true, false)], hqOnly: true, undercutSelf: false);
      check("202 bait guard: Rinascita Vambraces HQ [6827, 40000] -> 40000",
        vambraces is { SkippedOutlier: true, Listing.PricePerUnit: 40000 });

      var earring = PriceMath.SelectReferenceListing(
        [new(16968, true, false), new(40000, true, false)], hqOnly: true, undercutSelf: false);
      check("202 bait guard: Rinascita Earring HQ [16968, 40000] -> 40000",
        earring is { SkippedOutlier: true, Listing.PricePerUnit: 40000 });

      var curtain = PriceMath.SelectReferenceListing(
        [new(5999, false, false), new(29924, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: Stage Curtain [5999, 29924] -> 29924",
        curtain is { SkippedOutlier: true, Listing.PricePerUnit: 29924 });

      var mixedQual = PriceMath.SelectReferenceListing(
        [new(200, false, false), new(500, true, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: sole NQ [NQ 200, HQ 500] never treats NQ as outlier against HQ",
        mixedQual is { SkippedOutlier: false, Listing.PricePerUnit: 200 });

      var normalComp = PriceMath.SelectReferenceListing(
        [new(950, false, false), new(1000, false, false), new(1050, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: normal competition [950, 1000, 1050] keeps 950",
        normalComp is { SkippedOutlier: false, Listing.PricePerUnit: 950 });

      var tinySpread = PriceMath.SelectReferenceListing(
        [new(1, false, false), new(3, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: small junk spread [1, 3] (<100g gap) keeps 1",
        tinySpread is { SkippedOutlier: false, Listing.PricePerUnit: 1 });

      var twoLow = PriceMath.SelectReferenceListing(
        [new(600, false, false), new(600, false, false), new(4400, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: two listings at 600 confirm market -> keeps 600",
        twoLow is { SkippedOutlier: false, Listing.PricePerUnit: 600 });

      var solo = PriceMath.SelectReferenceListing(
        [new(600, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: single listing [600] stays 600",
        solo is { SkippedOutlier: false, Listing.PricePerUnit: 600 });

      var ownLow = PriceMath.SelectReferenceListing(
        [new(600, false, true), new(4400, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: own retainer lowest [600 own, 4400] with undercutSelf=false keeps 600",
        ownLow is { SkippedOutlier: false, Listing.PricePerUnit: 600, Listing.OwnRetainer: true });

      // Overflow safety at long.MaxValue boundary + deterministic tie-break favoring own retainer when !undercutSelf.
      var huge = PriceMath.SelectReferenceListing(
        [new(long.MaxValue - 500, false, false), new(long.MaxValue, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: long.MaxValue prices never overflow",
        huge is { SkippedOutlier: false, Listing.PricePerUnit: long.MaxValue - 500 });

      var tieA = PriceMath.SelectReferenceListing(
        [new(1000, false, false), new(1000, false, true)], hqOnly: false, undercutSelf: false);
      var tieB = PriceMath.SelectReferenceListing(
        [new(1000, false, true), new(1000, false, false)], hqOnly: false, undercutSelf: false);
      check("202 bait guard: own-retainer price tie deterministically picks OwnRetainer when undercutSelf=false",
        tieA is { Listing.OwnRetainer: true } && tieB is { Listing.OwnRetainer: true });
    }

    // 208. A placeholder never ends a pricing pass still at the placeholder price, and a withdrawn
    // stack never lands where its rule cannot sell it.
    {
      var standalone = PostCompareGate.Evaluate(true, 1000, false, true, true, 499, 1, 500, false, true, true);
      check("208a standalone Auto Pinch: placeholder below the vendor floor is priced, never left at the placeholder",
        standalone.Verdict is not (PostCompareVerdict.CancelLeaveUnchanged or PostCompareVerdict.CancelPullAndHold or PostCompareVerdict.CancelPullAndVendor),
        standalone.ToString());

      check("208a the price it gets nets more than a vendor pays",
        standalone.Verdict == PostCompareVerdict.AcceptAtVendorFloor
        && !ItemVendorPrice.IsAtOrBelowVendorFloor(ItemVendorPrice.MarketBreakEvenUnitPrice(500), 500));

      // Nowhere to withdraw to: every verdict must end with a real price on a placeholder.
      var stuck = true;
      foreach (var gateOn in new[] { true, false })
      foreach (var session in new[] { true, false })
      foreach (var gear in new[] { true, false })
      foreach (var fromRetainer in new[] { true, false })
      foreach (var (price, low) in new[] { (499, 500u), (40, 1u), (40, 0u) })
        stuck &= PostCompareGate.Evaluate(gateOn, 1000, session, true, true, price, 1, low, gear, true, fromRetainer, canPull: false).Verdict
          is PostCompareVerdict.Accept or PostCompareVerdict.AcceptAtVendorFloor;
      check("208e placeholder with nowhere to be withdrawn to always gets a real price", stuck);
      var existing = PostCompareGate.Evaluate(true, 1000, true, false, true, 499, 1, 500, false, true, true, canPull: false);
      check("208f existing listing below the vendor floor with nowhere to go keeps its price",
        existing.Verdict == PostCompareVerdict.CancelLeaveUnchanged, existing.ToString());

      var bagsOnly = new ItemRule(4849u, false, 99, 0, 0, 0, true, false, 0, 999);
      var retainerOnly = new ItemRule(4849u, false, 99, 0, 0, 0, false, true, 0, 999);
      var both = new ItemRule(4849u, false, 99, 0, 0, 0, true, true, 0, 999);
      check("208b bags-only rule: withdrawn to the bags even with free retainer slots",
        PostComparePull.ChooseTarget(bagsOnly, 5, false, true) == PullTarget.PlayerBags,
        $"{PostComparePull.ChooseTarget(bagsOnly, 5, false, true)}");
      check("208c bags-only rule: no bag slot -> nowhere, never the retainer inventory",
        PostComparePull.ChooseTarget(bagsOnly, 5, false, false) == null
        && PostComparePull.ChooseTarget(bagsOnly, 5, true, true) == null);
      check("208d other rules: retainer first, one bag fallback only when the rule sells from the bags",
        PostComparePull.ChooseTarget(both, 1, false, true) == PullTarget.RetainerInventory
        && PostComparePull.ChooseTarget(both, 0, false, true) == PullTarget.PlayerBags
        && PostComparePull.ChooseTarget(both, 0, true, true) == null
        && PostComparePull.ChooseTarget(retainerOnly, 0, false, true) == null
        && PostComparePull.ChooseTarget(null, 1, false, true) == PullTarget.RetainerInventory
        && PostComparePull.ChooseTarget(null, 0, false, true) == PullTarget.PlayerBags);
    }

    // 203. Multi-unit placeholder recognition (incl. lowered custom placeholders and quantity == 0).
    {
      const long Ph = 999_999_999L;
      check("203 placeholder math: ExpectedFor clamps to server 999,999,999 total cap",
        PlaceholderPrice.ExpectedFor(Ph, 0) == 999_999_999
        && PlaceholderPrice.ExpectedFor(Ph, 1) == 999_999_999
        && PlaceholderPrice.ExpectedFor(Ph, 2) == 499_999_999
        && PlaceholderPrice.ExpectedFor(Ph, 3) == 333_333_333
        && PlaceholderPrice.ExpectedFor(Ph, 4) == 249_999_999
        && PlaceholderPrice.ExpectedFor(Ph, 99) == 10_101_010
        && PlaceholderPrice.ExpectedFor(Ph, 999) == 1_001_001
        && PlaceholderPrice.ExpectedFor(Ph, 9999) == 100_010);

      // Lowered custom placeholder whose total fits under 999,999,999 is NEVER artificially divided!
      check("203 placeholder lowered: 500,000 x50 stays 500,000; 5,000 x9999 stays 5,000 (and 10,000 is not a placeholder)",
        PlaceholderPrice.ExpectedFor(500_000, 50) == 500_000
        && PlaceholderPrice.ExpectedFor(5_000, 9999) == 5_000
        && PlaceholderPrice.IsPlaceholder(500_000, 50, 500_000)
        && !PlaceholderPrice.IsPlaceholder(10_000, 50, 500_000)
        && PlaceholderPrice.IsPlaceholder(5_000, 9999, 5_000)
        && !PlaceholderPrice.IsPlaceholder(1, 9999, 5_000));

      check("203 placeholder check: recognizes clamped multi-unit placeholders and rejects real prices",
        PlaceholderPrice.IsPlaceholder(999_999_999, 1, Ph)
        && PlaceholderPrice.IsPlaceholder(499_999_999, 2, Ph)
        && PlaceholderPrice.IsPlaceholder(249_999_999, 4, Ph)
        && PlaceholderPrice.IsPlaceholder(10_101_010, 99, Ph)
        && PlaceholderPrice.IsPlaceholder(100_010, 9999, Ph)
        && !PlaceholderPrice.IsPlaceholder(50_000, 2, Ph)
        && !PlaceholderPrice.IsPlaceholder(499_999_999, 1, Ph));

      var scan = SellListRows.ScanPlaceholders(
        planned: [(3, 8144u), (5, 45978u)],
        pricesBySlot: new Dictionary<int, ulong> { [3] = 499_999_999UL, [5] = 999_999_999UL, [9] = 499_999_999UL },
        placeholderPrice: 999_999_999UL,
        quantitiesBySlot: new Dictionary<int, int> { [3] = 2, [5] = 1, [9] = 2 });
      check("203 ScanPlaceholders: multi-unit x2 at 499,999,999 lands in Targets (and foreign x2 detected)",
        scan.Targets.Count == 2 && scan.AlreadyPriced.Count == 0 && scan.Foreign.SequenceEqual([9]),
        $"targets={scan.Targets.Count} already={scan.AlreadyPriced.Count} foreign=[{string.Join(",", scan.Foreign)}]");

      var dupRows = new List<SellListRow>
      {
        new(0, MarketRowMap.NoRow, 8144u, 5500),
        new(1, MarketRowMap.NoRow, 8144u, 499_999_999),
      };
      var byName = SellListRows.MatchByName(dupRows, [(3, 8144u)], Ph, out var nameFail,
        quantitiesBySlot: new Dictionary<int, int> { [3] = 2 });
      check("203 MatchByName: distinguishes multi-unit x2 placeholder row at 499,999,999",
        byName != null && byName.Count == 1 && byName[0].Row == 1, nameFail ?? "");
    }

    // 205. AllaganMarketFlags.ResolveSettingsPath prefers <pluginConfigs>/AllaganMarket.json over subfolder.
    {
      var tmpRoot = Path.Combine(Path.GetTempPath(), $"lmc-allagan-path-{Guid.NewGuid():N}");
      var subDir = Path.Combine(tmpRoot, "AllaganMarket");
      try
      {
        Directory.CreateDirectory(subDir);
        check("205 allagan path: returns null when neither file exists",
          AllaganMarketFlags.ResolveSettingsPath(tmpRoot) == null);

        var subFile = Path.Combine(subDir, AllaganMarketFlags.SettingsFileName);
        File.WriteAllText(subFile, "{}");
        check("205 allagan path: falls back to subfolder when top-level is absent",
          AllaganMarketFlags.ResolveSettingsPath(tmpRoot) == subFile);

        var topFile = Path.Combine(tmpRoot, AllaganMarketFlags.SettingsFileName);
        File.WriteAllText(topFile, "{\"IntegerSettings\":{\"ItemUpdatePeriod\":600}}");
        check("205 allagan path: prefers top-level <pluginConfigs>/AllaganMarket.json when both exist",
          AllaganMarketFlags.ResolveSettingsPath(tmpRoot) == topFile);
      }
      finally
      {
        if (Directory.Exists(tmpRoot))
          Directory.Delete(tmpRoot, recursive: true);
      }
    }

    // 207-sim. End-to-end LIFO queue simulation of the full per-retainer pipeline:
    //          RouteMove -> BuildPlanAfterRouting -> Pull -> BuildPlanAfterPull -> Listing -> Pinch -> PostPinchFinalize -> Pull -> FinalizeVendorLeg -> VendorLeg -> Close.
    {
      var queue = new List<string> { "CloseRetainerSellList", "CloseRetainer" };
      void InsertList(IEnumerable<string> steps)
      {
        var arr = steps.ToList();
        for (var i = arr.Count - 1; i >= 0; i--)
          queue.Insert(0, arr[i]);
      }
      var executed = new List<string>();
      InsertList(["BuildPlan", "PinchAfterMarket"]);
      while (queue.Count > 0)
      {
        var next = queue[0];
        queue.RemoveAt(0);
        executed.Add(next);
        switch (next)
        {
          case "BuildPlan":
            InsertList(["RouteMove0", "RouteMoveSummary", "BuildPlanAfterRouting"]);
            break;
          case "BuildPlanAfterRouting":
            InsertList(["Pull0", "PullWait0", "BuildPlanAfterPull"]);
            break;
          case "BuildPlanAfterPull":
            InsertList(["List1", "Listed1"]);
            break;
          case "PinchAfterMarket":
            queue.Insert(0, "PostPinchFinalize");
            InsertList(["OpenItemContextMenu0", "SetNewPrice0"]);
            break;
          case "PostPinchFinalize":
            InsertList(["PostPinchPullSettle", "PostPull1", "PostPullWait1", "FinalizeVendorLeg"]);
            break;
          case "FinalizeVendorLeg":
            queue.Insert(0, "VendorLeg");
            break;
        }
      }
      var expected = new[]
      {
        "BuildPlan", "RouteMove0", "RouteMoveSummary", "BuildPlanAfterRouting",
        "Pull0", "PullWait0", "BuildPlanAfterPull",
        "List1", "Listed1",
        "PinchAfterMarket", "OpenItemContextMenu0", "SetNewPrice0",
        "PostPinchFinalize", "PostPinchPullSettle", "PostPull1", "PostPullWait1",
        "FinalizeVendorLeg", "VendorLeg",
        "CloseRetainerSellList", "CloseRetainer"
      };
      check("207 lifo sim: full per-retainer pipeline executes routing -> pull -> list -> pinch -> post-pinch pull -> vendor -> close",
        executed.SequenceEqual(expected),
        $"got=[{string.Join(", ", executed)}]");
    }

    // 209. The gate judges the board price, never the player's price limit; the limit only shapes what
    // is written.
    {
      var judged = PostComparePrice.ToJudge(boardPrice: 50_000, limitedPrice: 900);
      var v = PostCompareGate.Evaluate(true, 1000, true, true, true, judged, 1, 4, false, true, true).Verdict;
      check("209a MaxPrice 900 on a 50,000 board is not a reason to pull: Accept",
        v == PostCompareVerdict.Accept, $"judged={judged} verdict={v}");
      check("209b ... and the price written is the limited 900",
        PostComparePrice.ToWrite(v, 50_000, 900, 5) == 900, $"{PostComparePrice.ToWrite(v, 50_000, 900, 5)}");
      check("209c vendor-floor verdict writes the limited floor price, never the board price",
        PostComparePrice.ToWrite(PostCompareVerdict.AcceptAtVendorFloor, 499, 499, 527) == 527,
        $"{PostComparePrice.ToWrite(PostCompareVerdict.AcceptAtVendorFloor, 499, 499, 527)}");
      check("209d cancel verdicts write nothing",
        PostComparePrice.ToWrite(PostCompareVerdict.CancelPullAndVendor, 40, 40, 5) == null
        && PostComparePrice.ToWrite(PostCompareVerdict.CancelPullAndHold, 40, 40, 5) == null
        && PostComparePrice.ToWrite(PostCompareVerdict.CancelLeaveUnchanged, 40, 40, 5) == null);
      check("209e a pull the board price or the own-listing flag prevented is reported",
        PostComparePrice.PreventedPull(PostCompareVerdict.CancelPullAndVendor, PostCompareVerdict.Accept)
        && PostComparePrice.PreventedPull(PostCompareVerdict.CancelPullAndHold, PostCompareVerdict.AcceptAtVendorFloor)
        && !PostComparePrice.PreventedPull(PostCompareVerdict.Accept, PostCompareVerdict.Accept)
        && !PostComparePrice.PreventedPull(PostCompareVerdict.CancelPullAndVendor, PostCompareVerdict.CancelPullAndVendor)
        && !PostComparePrice.PreventedPull(PostCompareVerdict.CancelLeaveUnchanged, PostCompareVerdict.CancelLeaveUnchanged));
    }

    // 210. MaxPrice below the vendor payout on a board above it: a placeholder is priced at the limit,
    // an existing listing keeps its price, nothing is pulled.
    {
      PostCompareDecision Judge(bool placeholder, int board, long threshold = 1000) => PostCompareGate.Evaluate(
        true, threshold, true, placeholder, true, PostComparePrice.ToJudge(board, 400), 1, 500, false, true, true,
        limitedUnitPrice: 400);

      var fresh = Judge(true, 50_000);
      check("210a placeholder: no pull, written at MaxPrice 400",
        fresh.Verdict == PostCompareVerdict.Accept
        && PostComparePrice.ToWrite(fresh.Verdict, 50_000, 400, 400) == 400, fresh.ToString());
      var existing = Judge(false, 50_000);
      check("210b existing listing: keeps its price",
        existing.Verdict == PostCompareVerdict.CancelLeaveUnchanged
        && PostComparePrice.ToWrite(existing.Verdict, 50_000, 400, 400) == null, existing.ToString());
      var underThreshold = Judge(false, 800, 5000);
      check("210c a board that is itself under the threshold still vendors, whatever the limit",
        underThreshold.Verdict == PostCompareVerdict.CancelPullAndVendor,
        "the board itself is under the threshold: " + underThreshold);
      var underThresholdNoPull = PostCompareGate.Evaluate(true, 5000, true, false, true, 800, 1, 500, false, true, true,
        canPull: false, limitedUnitPrice: 400);
      check("210d ... and with nowhere to pull it, it keeps its price instead of being written under the vendor payout",
        underThresholdNoPull.Verdict == PostCompareVerdict.CancelLeaveUnchanged, underThresholdNoPull.ToString());
    }

    // 211. The player's own listing is not the market price: never pulled or vendored on it.
    {
      foreach (var placeholder in new[] { true, false })
      {
        var own = PostCompareGate.Evaluate(true, 1000, true, placeholder, true, 500, 1, 4, false, true, true, referenceIsOwnListing: true);
        var other = PostCompareGate.Evaluate(true, 1000, true, placeholder, true, 500, 1, 4, false, true, true);
        check($"211a own listing at 500 as the reference (placeholder={placeholder}): no pull verdict",
          own.Verdict == PostCompareVerdict.Accept, own.ToString());
        check($"211b another seller at 500 (placeholder={placeholder}): vendor verdict unchanged",
          other.Verdict == PostCompareVerdict.CancelPullAndVendor, other.ToString());
      }

      var ownQuote = new ItemQuote(4849u, true, Now - 1000, [new QuoteListing(500, false, true), new QuoteListing(900, false, false)]);
      var otherQuote = new ItemQuote(4849u, true, Now - 1000, [new QuoteListing(500, false, false), new QuoteListing(900, false, false)]);
      var ownVerdict = MarketGate.Decide(1, ownQuote, false, true, gate1000, Now, sheetPriceLow: 4);
      var otherVerdict = MarketGate.Decide(1, otherQuote, false, true, gate1000, Now, sheetPriceLow: 4);
      check("211c value gate: own listing as the reference -> List, never Vendor",
        ownVerdict == GateVerdict.List, $"{ownVerdict}");
      check("211d value gate: another seller's listing -> Vendor as before",
        otherVerdict == GateVerdict.Vendor, $"{otherVerdict}");
      check("211e the reference price itself is unchanged by the flag",
        MarketGate.CheapestUnitPrice(ownQuote, false, true) == 500);
      var ownRule = new ItemRule(4849u, false, 99, 0, 0, 0, true, true, 0, 999);
      var sight = MarketGate.CountSight([ownRule], new Dictionary<uint, ItemQuote> { [4849u] = ownQuote }, true, Now, Fresh);
      check("211f an item priced only off the own listing is not announced as checked against the threshold",
        sight.Judged == 0 && sight.Unpriceable == 1, sight.ToString());
    }

    // 212. A refused pull must not leave a placeholder behind: it is found, re-priced on its row, and
    // named if it is still there.
    {
      const long Ph = 999_999_999L;
      var refused = new List<PullOp>
      {
        new(2, 4849u, false, 1, Ph, PullTarget.RetainerInventory),
        new(5, 8144u, false, 99, 10_101_010, PullTarget.RetainerInventory),
        new(7, 5111u, false, 1, 4000, PullTarget.RetainerInventory),   // existing listing, real price
        new(9, 9u, false, 3, Ph, PullTarget.RetainerInventory),        // sold / changed since
      };
      var market = new List<MarketSlot> { new(2, 4849u, false, 1), new(5, 8144u, false, 99), new(7, 5111u, false, 1), new(9, 9u, false, 2) };
      var prices = new Dictionary<int, long> { [2] = Ph, [5] = 10_101_010, [7] = 4000, [9] = 333_333_333 };
      var stuck = RefusedPull.StillPlaceholder(refused, market, s => prices[s], Ph);
      check("212a only the unchanged listings still at a placeholder are picked up",
        stuck.Select(o => o.Slot).SequenceEqual([2, 5]), $"[{string.Join(",", stuck.Select(o => o.Slot))}]");

      var rows = new List<SellListRow> { new(0, 7, 5111u, 4000), new(1, 2, 4849u, Ph) };
      var targets = RefusedPull.Rows(stuck, rows, market);
      check("212b the row is read off the sell list; a slot with no row gets none",
        targets.Count == 1 && targets[0].Row == 1 && targets[0].Op.Slot == 2,
        $"[{string.Join(",", targets.Select(x => $"{x.Row}:{x.Op.Slot}"))}]");
      check("212c the unknown row still reaches the warning (still a placeholder)",
        RefusedPull.StillPlaceholder(refused, market, s => prices[s], Ph).Any(o => o.Slot == 5));
      var secondFailure = RefusedPull.StillPlaceholder(refused, market, s => prices[s], Ph).Any(o => o.Slot == 2);
      prices[2] = 4200;
      check("212d a second failure reaches the warning; a re-priced slot does not",
        secondFailure && !RefusedPull.StillPlaceholder(refused, market, s => prices[s], Ph).Any(o => o.Slot == 2));
      check("212e two rows claiming one slot, or a row naming another item, is refused rather than guessed",
        RefusedPull.Rows([refused[0]], [new(0, 2, 4849u, Ph), new(1, 2, 4849u, Ph)], market).Count == 0
        && RefusedPull.Rows([refused[0]], [new(0, 2, 8144u, Ph)], market).Count == 0);
    }

    // 213. A multi-unit placeholder is recognised even when the row is unknown and the item has two listings.
    {
      const long Ph = 999_999_999L;
      check("213a x99 placeholder at 10,101,010 with a second listing of the item is recognised",
        PlaceholderPrice.IsPlaceholderForAny(10_101_010, [99, 5], Ph));
      check("213b single listing, no listing, and real prices behave as before",
        PlaceholderPrice.IsPlaceholderForAny(10_101_010, [99], Ph)
        && PlaceholderPrice.IsPlaceholderForAny(Ph, [], Ph)
        && !PlaceholderPrice.IsPlaceholderForAny(10_101_010, [], Ph)
        && !PlaceholderPrice.IsPlaceholderForAny(50_000, [99, 5], Ph));
    }

    // Source-scan pins for the game-side / cross-file fixes.
    var root = ResolveSrcRoot();
    check("204-207 scan: LazyMarketCompanion source root found", root.Length > 0, root);
    if (root.Length == 0)
      return;

    var autoSrc = File.ReadAllText(Path.Combine(root, "MarketAutomation.cs")).Replace("\r\n", "\n");
    var svcSrc = File.ReadAllText(Path.Combine(root, "AutoMarket", "AutoMarketService.cs")).Replace("\r\n", "\n");
    var mbSrc = File.ReadAllText(Path.Combine(root, "MarketBoardHandler.cs")).Replace("\r\n", "\n");
    var arSrc = File.ReadAllText(Path.Combine(root, "AutoRetainerIPC.cs")).Replace("\r\n", "\n");
    var uniClientSrc = File.ReadAllText(Path.Combine(root, "UniversalisClient.cs")).Replace("\r\n", "\n");
    var uniProvSrc = File.ReadAllText(Path.Combine(root, "UniversalisPriceProvider.cs")).Replace("\r\n", "\n");

    // 208 scan.
    {
      var body = MethodBody(autoSrc, "private unsafe bool? SetNewPrice()");
      var choose = body.IndexOf("PostComparePull.ChooseTarget(", StringComparison.Ordinal);
      var evaluate = body.IndexOf("PostCompareGate.Evaluate(", StringComparison.Ordinal);
      check("208g scan: SetNewPrice reserves the pull destination before judging the price",
        choose >= 0 && choose < evaluate && body.Contains("canPull: pullTarget != null")
        && body.Contains("PostCompareVerdict.AcceptAtVendorFloor"));
      // A cached price loses its "default amount" origin, and the next listing would be judged on it as a live board price.
      var accept = body.IndexOf("if (priceAccepted)", StringComparison.Ordinal);
      var cacheAt = accept < 0 ? -1 : body.IndexOf("_cachedPrices.TryAdd(", accept, StringComparison.Ordinal);
      check("208i scan: the configured default price is never cached as a board price",
        cacheAt >= 0 && body[accept..cacheAt].Contains("if (!usedDefaultAmount)"));
      var finalize = MethodBody(autoSrc, "private bool? PostPinchFinalize()");
      check("208h scan: PostPinchFinalize uses the reserved destination and never drops a queued pull",
        finalize.Contains("item.Target") && !finalize.Contains("continue;"));
    }

    // 201 scan.
    {
      var setNewPrice = MethodBody(autoSrc, "private unsafe bool? SetNewPrice()");
      check("201 scan: SetNewPrice evaluates PostCompareGate with corroborated slot and total sellable qty",
        setNewPrice.Contains("PostCompareGate.Evaluate(")
        && setNewPrice.Contains("slotCorroborated")
        && setNewPrice.Contains("totalSellableQuantity: totalSellableQty")
        && setNewPrice.Contains("expectedItemId:"),
        "SetNewPrice missing PostCompareGate, slot corroboration, or totalSellableQuantity");
    }

    // 202 scan.
    {
      check("202 scan: MarketBoardHandler buffers batches and uses PriceMath.SelectReferenceListing",
        mbSrc.Contains("PriceMath.SelectReferenceListing(") && mbSrc.Contains("_bufferedOfferings"),
        "MarketBoardHandler missing outlier guard or batch-of-10 buffering");
    }

    // 203 scan.
    {
      var preflight = MethodBody(autoSrc, "private List<PinchRow> BuildPreflightRows()");
      var setNewPrice = MethodBody(autoSrc, "private unsafe bool? SetNewPrice()");
      var fallback = MethodBody(autoSrc, "private void RunFallback(");
      check("203 scan: BuildPreflightRows uses PlaceholderPrice.IsPlaceholder and protects _placeholderSlotsThisRetainer",
        preflight.Contains("PlaceholderPrice.IsPlaceholder(") && preflight.Contains("_placeholderSlotsThisRetainer"),
        "BuildPreflightRows missing multi-unit placeholder check or placeholder slot tracking");
      check("203 scan: SetNewPrice uses PlaceholderPrice.IsPlaceholder",
        setNewPrice.Contains("PlaceholderPrice.IsPlaceholder("),
        "SetNewPrice only compares _oldPrice.Value == AutoMarketPlaceholderPrice");
      check("203 scan: OwnItemsOnly fallback repopulates _rowSlots",
        fallback.Contains("_rowSlots[r.Row] = r.Slot"),
        "RunFallback OwnItemsOnly leaves _rowSlots empty");
    }

    // 204 scan.
    {
      var hasDepth50 = uniClientSrc.Contains("GateListingCount = 50")
        && uniProvSrc.Contains("UniversalisClient.GateListingCount");
      check("204 scan: Universalis gate requests at least 50 listings per item",
        hasDepth50,
        "Universalis gate still requests ListingCount = 10");
    }

    // 205 scan.
    {
      var flagsBody = MethodBody(autoSrc, "private AllaganFlagSet? BuildAllaganFlags()");
      check("205 scan: BuildAllaganFlags calls AllaganMarketFlags.ResolveSettingsPath",
        flagsBody.Contains("AllaganMarketFlags.ResolveSettingsPath("),
        "BuildAllaganFlags only checks <pluginConfigs>/AllaganMarket/AllaganMarket.json");
    }

    // 206 scan.
    {
      var initBody = MethodBody(arSrc, "public static void Initialize()");
      check("206 scan: AutoRetainerIPC.Initialize creates instance regardless of initial load order",
        initBody.Length > 0 && !initBody.Contains("if (Installed"),
        "AutoRetainerIPC.Initialize still skips subscription when AR has not loaded yet");
    }

    // 207 scan.
    {
      var buildBody = MethodBody(autoSrc, "private bool? BuildListingStepsNow(");
      var routingIdx = buildBody.IndexOf("InsertSteps(moveSteps);", StringComparison.Ordinal);
      var continuationAfterRouting = buildBody.Contains("BuildPlanAfterRouting");
      check("207a scan: BuildListingStepsNow chains pulls/listings after routing moves via BuildPlanAfterRouting",
        routingIdx >= 0 && continuationAfterRouting && !buildBody.Contains("InsertSteps(pullSteps);"),
        "BuildListingStepsNow still front-inserts pulls/listings ahead of moveSteps (LIFO inversion)");

      check("207b scan: AutoMarketService never blocks the framework thread with Thread.Sleep",
        !svcSrc.Contains("Thread.Sleep("),
        "AutoMarketService still calls Thread.Sleep on the framework thread");

      var overlayBody = MethodBody(autoSrc, "private (string Label, string Tooltip, Action Run)[] OverlayButtonsForRetainerList()");
      check("207c scan: RetainerList Auto Market button honors AutoMarketInPinchAllSweep",
        overlayBody.Contains("AutoMarketInPinchAllSweep") && !overlayBody.Contains("SweepAllRetainers(true)"),
        "OverlayButtonsForRetainerList still hardcodes SweepAllRetainers(true)");

      check("207d scan: AutoMarketService honors AutoMarketRoutingMoveEnabled",
        svcSrc.Contains("AutoMarketRoutingMoveEnabled"),
        "AutoMarketRoutingMoveEnabled is never read by AutoMarketService");

      var resetBody = MethodBody(autoSrc, "private void BeginRetainerSession()");
      check("207e scan: BeginRetainerSession clears _inAutoMarketSession, _postPinchPulls, and _placeholderSlotsThisRetainer",
        resetBody.Contains("_inAutoMarketSession = false")
        && resetBody.Contains("_postPinchPulls.Clear()")
        && resetBody.Contains("_placeholderSlotsThisRetainer.Clear()"),
        "BeginRetainerSession missing per-retainer post-pinch reset");
    }

    // 214 scans: the game-side wiring of 209-213.
    {
      var set = MethodBody(autoSrc, "private unsafe bool? SetNewPrice()");
      check("214a scan: SetNewPrice clamps once and judges the unclamped board price",
        set.Contains("var boardPrice = _newPrice.Value;")
        && set.Contains("unitPrice: PostComparePrice.ToJudge(boardPrice, limitedPrice),")
        && set.Contains("candidateUnitPrice: unitPrice,")
        && set.Contains("limitedUnitPrice: limitedPrice")
        && !set.Contains("_newPrice = limitedPrice"));
      check("214b scan: SetNewPrice passes referenceIsOwnListing to the gate",
        set.Contains("referenceIsOwnListing: _newPriceIsOwnListing"));
      check("214c scan: the only price written is the one PostComparePrice.ToWrite returned",
        set.Split("AskingPrice->SetValue(").Length == 2
        && set.Contains("AskingPrice->SetValue(priceToWrite)")
        && set.Contains("toWrite = PostComparePrice.ToWrite(postGate.Verdict, boardPrice, limitedPrice, limitedFloorPrice);")
        && set.Contains("var priceToWrite = toWrite!.Value;")
        && !set.Contains("_newPrice = floorPrice"));
      check("214d scan: all three cache writes store the unclamped board price",
        set.Split("_cachedPrices.TryAdd(").Length == 4
        && set.Split("new CachedPrice(boardPrice, ").Length == 4);
      check("214e scan: an unknown row is checked against every listing of the item",
        set.Contains("PlaceholderPrice.IsPlaceholderForAny("));
      check("214f scan: a re-priced refused pull is never pulled again",
        set.Contains("_noPullSlots.Contains(mappedSlot)")
        && MethodBody(autoSrc, "private void BeginRetainerSession()").Contains("_noPullSlots.Clear()"));
      check("214g scan: a prevented pull is logged",
        set.Contains("PostComparePrice.PreventedPull(") && set.Contains("[LMC] post-compare gate: kept"));

      var finalize = MethodBody(autoSrc, "private bool? PostPinchFinalize()");
      var pulls = finalize.IndexOf("AddPullSteps(", StringComparison.Ordinal);
      var reprice = finalize.IndexOf("RepriceRefusedPulls(", StringComparison.Ordinal);
      var vendor = finalize.IndexOf("\"FinalizeVendorLeg\"", StringComparison.Ordinal);
      check("214h scan: the re-price step runs after the pulls and before FinalizeVendorLeg",
        pulls >= 0 && reprice > pulls && vendor > reprice && finalize.Contains("onFailed:"));
      var step = MethodBody(autoSrc, "private bool? RepriceRefusedPulls(");
      check("214i scan: the re-price step reads the slot, the sell list, and queues the row and the last check",
        step.Contains("RefusedPull.StillPlaceholder(") && step.Contains("RefusedPull.Rows(")
        && step.Contains("_rowSlots[") && step.Contains("_expectedRowItems[") && step.Contains("_noPullSlots.Add(")
        && step.Contains("InsertSingleItem(") && step.Contains("WarnRefusedPullsStillPlaceholder"));
      var warn = MethodBody(autoSrc, "private bool? WarnRefusedPullsStillPlaceholder(");
      check("214j scan: the last check warns by slot and item and drops the row expectations",
        warn.Contains("RefusedPull.StillPlaceholder(") && warn.Contains("Svc.Log.Warning(")
        && warn.Contains("_expectedRowItems.Clear()"));
      check("214k scan: the refused-pull callback fires where BeginPull fails",
        MethodBody(autoSrc, "private void AddPullSteps(").Contains("onFailed?.Invoke()"));

      var argsSrc = File.ReadAllText(Path.Combine(root, "NewPriceEventArgs.cs"));
      check("214l scan: the own-listing flag travels from the selected listing to SetNewPrice and the cache",
        mbSrc.Contains("CompletePriceRequest(price, requestId, selected.Value.Listing.OwnRetainer)")
        && argsSrc.Contains("bool OwnListing")
        && autoSrc.Contains("_newPriceIsOwnListing = e.OwnListing;")
        && autoSrc.Contains("_newPriceIsOwnListing = cachedPrice.OwnListing;")
        && set.Split("new CachedPrice(boardPrice, _newPriceFromUniversalis, _newPriceIsOwnListing)").Length == 4);
      // Own listings are only recognised for retainers in SeenRetainers: every run path must fill it.
      check("214n scan: every retainer session records the character's retainers before judging own listings",
        MethodBody(autoSrc, "private void BeginRetainerSession()").Contains("_mbHandler.PopulateRetainerCache();"));
      check("214m scan: the flag is set or cleared everywhere the price is",
        System.Text.RegularExpressions.Regex.Matches(autoSrc, @"_newPriceFromCache = [^\n]*\n\s*_newPriceIsOwnListing = ").Count
        == autoSrc.Split("_newPriceFromCache = ").Length - 1
        && autoSrc.Split("_newPriceFromCache = ").Length > 8);
    }
  }
}
