namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Exercised by tests/LazyMarketCompanion.Harness (cases 130, 133, 136, 198-200).
//
// 0.2.8.34 (amending docs/AutoMarket-Design.md §4): automated vendoring enters through two
// strictly bounded rules, both requiring a CONFIRMED home-world (or live Compare Prices) quote,
// non-equippable item (!isProtectedFromVendor), and Item sheet PriceLow > 0:
//
//   1. Bounded junk path (JunkPathEligible): confirmed market net (5% fee) <= thresholdGil.
//      HQ non-gear items are now eligible because ItemVendorPrice.UnitFor no longer reads
//      sentinel PriceMid (the 99,999 value that caused the 2026-09-27 losses).
//   2. Vendor floor (BelowVendorFloorEligible): confirmed market unit net (5% fee) <= PriceLow
//      (capped at ItemVendorPrice.MaxVendorFloorUnit = 10,000 gil, NEVER PriceMid), so items
//      like Clear Demimateria III (PriceLow 5,000) or Battlecraft Demimateria III (PriceLow 500)
//      are vendored instead of sold at a guaranteed loss on the board.
//
// Equippable gear is NEVER auto-vendored, and unconfirmed / data-center quotes NEVER vendor.
public static class VendorPolicy
{
  /// <summary>
  /// Whether one item's stock qualifies for the bounded below-threshold junk path.
  /// </summary>
  public static bool JunkPathEligible(
    bool marketConfirmed,
    long marketNet,
    long thresholdGil,
    bool isHq,
    bool isProtectedFromVendor,
    uint sheetPriceLow)
    => marketConfirmed
       && thresholdGil > 0
       && marketNet <= thresholdGil
       && !isProtectedFromVendor
       && ItemVendorPrice.Vendorable(sheetPriceLow);

  /// <summary>
  /// Whether one item's confirmed home-world unit net is at or below its actual NPC vendor payout
  /// (<c>PriceLow</c>, bounded by <see cref="ItemVendorPrice.MaxVendorFloorUnit"/>).
  /// </summary>
  public static bool BelowVendorFloorEligible(
    bool marketConfirmed,
    long unitPrice,
    bool isProtectedFromVendor,
    uint sheetPriceLow)
    => marketConfirmed
       && !isProtectedFromVendor
       && ItemVendorPrice.IsAtOrBelowVendorFloor(unitPrice, sheetPriceLow);

  /// <summary>
  /// Combined vendor-eligibility gate used by the value gate and pull pass: true when either the
  /// bounded junk threshold or the PriceLow vendor floor justifies vendoring this non-gear item.
  /// </summary>
  public static bool CanAutoVendor(
    bool marketConfirmed,
    long unitPrice,
    long sellableQuantity,
    long thresholdGil,
    bool isProtectedFromVendor,
    uint sheetPriceLow)
    => BelowVendorFloorEligible(marketConfirmed, unitPrice, isProtectedFromVendor, sheetPriceLow)
       || JunkPathEligible(
            marketConfirmed,
            MarketGate.NetRevenue(unitPrice, sellableQuantity),
            thresholdGil,
            isHq: false,
            isProtectedFromVendor,
            sheetPriceLow);
}
