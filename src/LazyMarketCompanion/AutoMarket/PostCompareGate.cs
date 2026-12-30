using System;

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
  /// disabled). Cancel RetainerSell without writing the loss-making price.
  /// </summary>
  CancelLeaveUnchanged,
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
    bool hasExplicitMinLimit = false)
  {
    if (!isLiveHomeWorldPrice || candidateUnitPrice <= 0 || hasExplicitMinLimit)
      return new PostCompareDecision(PostCompareVerdict.Accept, string.Empty);

    var belowVendorFloor = ItemVendorPrice.IsAtOrBelowVendorFloor(candidateUnitPrice, sheetPriceLow);
    var netUnit = MarketGate.NetRevenue(candidateUnitPrice, 1);
    var netTotal = totalSellableQuantity > 0 ? MarketGate.NetRevenue(candidateUnitPrice, totalSellableQuantity) : 0L;
    var belowThreshold = valueGateEnabled && thresholdGil > 0 && totalSellableQuantity > 0 && netTotal <= thresholdGil;

    if (!belowVendorFloor && !belowThreshold)
      return new PostCompareDecision(PostCompareVerdict.Accept, string.Empty);

    var reason = belowVendorFloor
      ? $"board net {netUnit:N0} gil/unit is at or below vendor payout {sheetPriceLow:N0} gil"
      : $"board net {netTotal:N0} gil (x{totalSellableQuantity} total @ {candidateUnitPrice:N0}) is at or below the {thresholdGil:N0} gil threshold";

    var canPullAndVendor = isAutoMarketSession
      && valueGateEnabled
      && hasEnabledRule
      && sellFromRetainer
      && !isEquippable
      && ItemVendorPrice.Vendorable(sheetPriceLow);

    if (canPullAndVendor)
      return new PostCompareDecision(PostCompareVerdict.CancelPullAndVendor, reason);

    if (isAutoMarketSession && isPlaceholder && (valueGateEnabled || belowVendorFloor))
      return new PostCompareDecision(PostCompareVerdict.CancelPullAndHold, reason);

    if (belowVendorFloor)
      return new PostCompareDecision(PostCompareVerdict.CancelLeaveUnchanged, reason);

    // Existing non-vendorable listing (gear, unvendorable crystal, or outside Auto-Market) that is
    // above vendor floor: let it price normally so it can clear the slot instead of staying frozen.
    return new PostCompareDecision(PostCompareVerdict.Accept, string.Empty);
  }
}
