using System;
using System.Collections.Generic;
using System.Linq;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Exercised by tests/LazyMarketCompanion.Harness (case 201).

/// <summary>What SetNewPrice should do after resolving a live home-world market price.</summary>
public enum PostCompareVerdict
{
  /// <summary>Write the matched price and confirm RetainerSell normally.</summary>
  Accept,
  /// <summary>
  /// Confirmed live home-world board price fails the vendor floor or value gate (over total
  /// sellable quantity) and the item is eligible to vendor in this Auto-Market session. Cancel
  /// RetainerSell, withdraw the slot, and hand the rule to the vendor leg.
  /// </summary>
  CancelPullAndVendor,
  /// <summary>
  /// Confirmed live home-world board price fails the vendor floor or value gate on a newly listed
  /// placeholder that must not be auto-vendored (equippable gear, PriceLow == 0, SellFromRetainer
  /// off, or value gate disabled). Cancel RetainerSell and withdraw the placeholder back to
  /// inventory so it neither sells below threshold nor stays stranded at the placeholder price.
  /// </summary>
  CancelPullAndHold,
  /// <summary>
  /// Confirmed live home-world board price is at or below the NPC vendor floor (PriceLow) on an
  /// existing listing outside an Auto-Market vendor flow (standalone Auto Pinch or value gate
  /// disabled). Cancel RetainerSell without writing the loss-making price. Never returned for a
  /// placeholder: its current price is not a real one. Also returned for an existing listing whose
  /// per-item MaxPrice is at or below the vendor payout while the board is above it: the limit is
  /// not written and the listing keeps its price.
  /// </summary>
  CancelLeaveUnchanged,
  /// <summary>
  /// The board price is at or below the vendor floor on a placeholder that is not being withdrawn
  /// (standalone Auto Pinch, or nowhere for the stack to go). Write
  /// <see cref="ItemVendorPrice.MarketBreakEvenUnitPrice"/>: a real price that never sells for less
  /// than a vendor pays.
  /// </summary>
  AcceptAtVendorFloor,
}

public sealed record PostCompareDecision(PostCompareVerdict Verdict, string Reason);

/// <summary>
/// Live-board backstop for SetNewPrice (0.2.8.34).
///
/// Since 0.2.8.0, Auto-Market lists items blindly when Universalis lacks a fresh home-world quote
/// so the live in-game Compare Prices window can price them. This pure evaluator judges the
/// confirmed live home-world price against both the per-unit PriceLow vendor floor and the
/// total-stock AutoMarketValueGateThresholdGil before RetainerSell is confirmed.
///
/// IMPORTANT: <paramref name="totalSellableQuantity"/> MUST be total sellable quantity across
/// bags, retainer inventory, and active listings (not a single partial listing's quantity), because
/// CancelPullAndVendor feeds the whole ItemRule into VendorPlanner.Plan. An explicit per-item
/// MinPrice override (<paramref name="hasExplicitMinLimit"/>) exempts the item from rejection.
///
/// <paramref name="candidateUnitPrice"/> is the board price as it was compared, never the price after
/// the player's own limits; <paramref name="limitedUnitPrice"/> is the price after them (0 = none).
///
/// <paramref name="referenceIsOwnListing"/> is true when the board price was taken from the player's
/// own listing. That is not a market price, so nothing is pulled or vendored on it: the gate behaves
/// as if the listing could not be withdrawn.
///
/// <paramref name="canPull"/> is whether the listing can actually be withdrawn (known slot, and
/// <see cref="PostComparePull.ChooseTarget"/> found it a place). A pull verdict is only given when it is
/// true, because cancelling the price for a pull that never happens strands a placeholder.
/// </summary>
public static class PostCompareGate
{
  public static PostCompareDecision Evaluate(
    bool valueGateEnabled,
    long thresholdGil,
    bool isAutoMarketSession,
    bool isPlaceholder,
    bool isLiveHomeWorldPrice,
    int candidateUnitPrice,
    long totalSellableQuantity,
    uint sheetPriceLow,
    bool isEquippable,
    bool hasEnabledRule,
    bool sellFromRetainer,
    bool hasExplicitMinLimit = false,
    bool canPull = true,
    bool referenceIsOwnListing = false,
    int limitedUnitPrice = 0)
  {
    if (!isLiveHomeWorldPrice || candidateUnitPrice <= 0 || hasExplicitMinLimit)
      return new PostCompareDecision(PostCompareVerdict.Accept, string.Empty);

    if (referenceIsOwnListing)
      canPull = false;

    // The board passes. A MaxPrice at or below the vendor payout is the player's limit, not a reason
    // to vendor, and it does not overwrite an existing listing with a price a vendor beats.
    PostCompareDecision BoardPasses()
      => !isPlaceholder
         && limitedUnitPrice > 0
         && limitedUnitPrice < candidateUnitPrice
         && ItemVendorPrice.IsAtOrBelowVendorFloor(limitedUnitPrice, sheetPriceLow)
        ? new PostCompareDecision(PostCompareVerdict.CancelLeaveUnchanged,
          $"price limit {limitedUnitPrice:N0} gil is at or below vendor payout {sheetPriceLow:N0} gil while the board is at {candidateUnitPrice:N0} gil")
        : new PostCompareDecision(PostCompareVerdict.Accept, string.Empty);

    var belowVendorFloor = ItemVendorPrice.IsAtOrBelowVendorFloor(candidateUnitPrice, sheetPriceLow);
    var netUnit = MarketGate.NetRevenue(candidateUnitPrice, 1);
    var netTotal = totalSellableQuantity > 0 ? MarketGate.NetRevenue(candidateUnitPrice, totalSellableQuantity) : 0L;
    var belowThreshold = valueGateEnabled && thresholdGil > 0 && totalSellableQuantity > 0 && netTotal <= thresholdGil;

    if (!belowVendorFloor && !belowThreshold)
      return BoardPasses();

    var reason = belowVendorFloor
      ? $"board net {netUnit:N0} gil/unit is at or below vendor payout {sheetPriceLow:N0} gil"
      : $"board net {netTotal:N0} gil (x{totalSellableQuantity} total @ {candidateUnitPrice:N0}) is at or below the {thresholdGil:N0} gil threshold";

    var canPullAndVendor = isAutoMarketSession
      && canPull
      && valueGateEnabled
      && hasEnabledRule
      && sellFromRetainer
      && !isEquippable
      && ItemVendorPrice.Vendorable(sheetPriceLow);

    if (canPullAndVendor)
      return new PostCompareDecision(PostCompareVerdict.CancelPullAndVendor, reason);

    if (isAutoMarketSession && canPull && isPlaceholder && (valueGateEnabled || belowVendorFloor))
      return new PostCompareDecision(PostCompareVerdict.CancelPullAndHold, reason);

    if (belowVendorFloor && isPlaceholder)
      return new PostCompareDecision(PostCompareVerdict.AcceptAtVendorFloor, reason);

    if (belowVendorFloor)
      return new PostCompareDecision(PostCompareVerdict.CancelLeaveUnchanged, reason);

    // Existing non-vendorable listing (gear, unvendorable crystal, or outside Auto-Market) that is
    // above vendor floor: let it price normally so it can clear the slot instead of staying frozen.
    return BoardPasses();
  }
}

/// <summary>Which price SetNewPrice judges, which it writes, and whether a pull was prevented.</summary>
public static class PostComparePrice
{
  /// <summary>The gate judges the market, never the player's price limit.</summary>
  public static int ToJudge(int boardPrice, int limitedPrice) => boardPrice;

  /// <summary>
  /// Resolves the price and own-only flag for <see cref="PostCompareGate.Evaluate"/> (0.2.8.37).
  /// When a competing non-own seller exists on the board (<paramref name="competingMarketPrice"/> &gt; 0),
  /// the gate judges that competing market price even if the player tied it (UndercutAmount = 0).
  /// Only when NO other seller exists on the board does <c>OwnOnly</c> read true.
  /// </summary>
  public static (int UnitPrice, bool OwnOnly) PriceToJudge(int boardPrice, int competingMarketPrice, bool referenceIsOwnListing)
    => competingMarketPrice > 0
      ? (competingMarketPrice, false)
      : (boardPrice, referenceIsOwnListing);

  /// <summary>The price RetainerSell is confirmed with, or null when the price update is cancelled.</summary>
  public static int? ToWrite(PostCompareVerdict verdict, int boardPrice, int limitedPrice, int limitedFloorPrice)
    => verdict switch
    {
      PostCompareVerdict.Accept => limitedPrice,
      PostCompareVerdict.AcceptAtVendorFloor => limitedFloorPrice,
      _ => null,
    };

  /// <summary>True when the verdict on the limited price would have pulled and the real one does not.</summary>
  public static bool PreventedPull(PostCompareVerdict before, PostCompareVerdict after)
    => IsPull(before) && !IsPull(after);

  private static bool IsPull(PostCompareVerdict verdict)
    => verdict is PostCompareVerdict.CancelPullAndVendor or PostCompareVerdict.CancelPullAndHold;
}

/// <summary>A post-compare pull the game refused: which listings are still at a placeholder, and on which row.</summary>
public static class RefusedPull
{
  public static List<PullOp> StillPlaceholder(
    IReadOnlyList<PullOp> refused,
    IReadOnlyList<MarketSlot> market,
    Func<int, long> priceOf,
    long configuredPlaceholder)
    => refused
      .Where(op => market.Any(m => m.Slot == op.Slot && m.ItemId == op.ItemId && m.HQ == op.HQ && m.Quantity == op.Quantity)
                   && PlaceholderPrice.IsPlaceholder(priceOf(op.Slot), op.Quantity, configuredPlaceholder))
      .ToList();

  /// <summary>The sell-list row of each listing, under the checks a new listing's row gets. No row, no entry.</summary>
  public static List<(int Row, PullOp Op)> Rows(
    IReadOnlyList<PullOp> stuck,
    IReadOnlyList<SellListRow> rows,
    IReadOnlyList<MarketSlot> market)
  {
    var result = new List<(int Row, PullOp Op)>();
    foreach (var op in stuck)
    {
      var match = SellListRows.MatchBySlot(rows, market, [(op.Slot, op.ItemId)], out _);
      if (match != null)
        result.Add((match[0].Row, op));
    }

    return result;
  }
}

/// <summary>
/// Where a listing rejected by <see cref="PostCompareGate"/> goes when it is withdrawn, or null when
/// it has nowhere to go. Decided while RetainerSell is still open, so a listing that cannot be
/// withdrawn gets a real price instead of having its price update cancelled.
///
/// A rule that does not sell from the retainer only ever gets its stack back in the bags: in the
/// retainer inventory nothing would list or vendor it again (same guard as <see cref="MarketPull"/>).
/// The bags take at most one stack per retainer visit.
/// </summary>
public static class PostComparePull
{
  public static PullTarget? ChooseTarget(ItemRule? rule, int freeRetainerSlots, bool bagPullUsed, bool hasFreeBagSlot)
  {
    if (freeRetainerSlots > 0 && (rule?.SellFromRetainer ?? true))
      return PullTarget.RetainerInventory;
    if (!bagPullUsed && (rule?.SellFromBags ?? true) && hasFreeBagSlot)
      return PullTarget.PlayerBags;
    return null;
  }
}
