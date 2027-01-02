using System;
using System.Collections.Generic;

namespace LazyMarketCompanion;

// Dalamud-free. Everything in this file is exercised by tests/LazyMarketCompanion.Harness.
//
// NOTE on the namespace (PriceMath precedent): MarketSortMode is a Configuration property type, so it
// declares the PARENT namespace while this file's collaborators (ItemRule, StockStack, ItemQuote,
// MarketListingCap) live in LazyMarketCompanion.AutoMarket. The file-level using above bridges them
// without adding a using directive to any other file.

/// <summary>How a matched price is derived from the lowest listing on the board.</summary>
public enum UndercutMode
{
  FixedAmount,
  Percentage
}

/// <summary>One board listing projection used by the outlier-guarded reference-price selector.</summary>
public readonly record struct BoardListing(long PricePerUnit, bool IsHq, bool OwnRetainer);

/// <summary>Result of selecting a reference listing from a board snapshot.</summary>
public readonly record struct ReferenceListingResult(BoardListing Listing, bool SkippedOutlier, long SkippedOutlierPrice);

/// <summary>
/// The one price formula: given the board listings of the wanted quality, what would this plugin ask?
///
/// It exists as its own Dalamud-free class because 0.1.9.0 added a SECOND caller. The Auto Pinch
/// pre-flight (<see cref="AutoMarket.PinchPreflight"/>) predicts what the pricing pass would write so it
/// can skip rows where the answer is the price the listing already has. 0.2.8.34 adds
/// <see cref="SelectReferenceListing"/> to guard against single-listing crash/bait outliers.
/// </summary>
public static class PriceMath
{
  /// <summary>
  /// Minimum gil gap between listing #0 and listing #1 before listing #0 can be treated as a
  /// single-listing bait/crash outlier. Prevents tiny junk spreads (e.g. 1 gil vs 3 gil) from
  /// skipping the real low.
  /// </summary>
  public const long OutlierMinGapGil = 100;

  /// <summary>
  /// Picks the reference listing from a board snapshot, skipping an isolated single-listing
  /// crash/bait outlier: when at least two listings of the wanted quality exist, the cheapest is
  /// NOT the player's own matched retainer, is strictly less than half of the second-cheapest
  /// listing (<c>first * 2 &lt; second</c>), and sits at least <see cref="OutlierMinGapGil"/> gil
  /// below it, the second-cheapest listing is selected instead. When two or more listings confirm
  /// the low price, or only one listing exists, the cheapest listing stands.
  /// </summary>
  public static ReferenceListingResult? SelectReferenceListing(
    IReadOnlyList<BoardListing> listings,
    bool hqOnly,
    bool undercutSelf)
  {
    if (listings == null || listings.Count == 0)
      return null;

    var eligible = new List<BoardListing>(listings.Count);
    for (var i = 0; i < listings.Count; i++)
    {
      var l = listings[i];
      if (l.PricePerUnit <= 0 || (hqOnly && !l.IsHq))
        continue;
      eligible.Add(l);
    }

    if (eligible.Count == 0)
      return null;

    eligible.Sort((a, b) =>
    {
      var cmp = a.PricePerUnit.CompareTo(b.PricePerUnit);
      if (cmp != 0)
        return cmp;
      if (!undercutSelf && a.OwnRetainer != b.OwnRetainer)
        return a.OwnRetainer ? -1 : 1;
      return a.IsHq.CompareTo(b.IsHq);
    });

    var first = eligible[0];
    if (eligible.Count == 1)
      return new ReferenceListingResult(first, false, 0);

    var second = eligible[1];
    var isMatchedOwn = !undercutSelf && first.OwnRetainer;
    if (!isMatchedOwn)
    {
      // Compare against the next listing AND the next same-quality listing (overflow-free):
      // avoids treating the sole NQ listing as an outlier against a pricier HQ listing ([NQ 200, HQ 500]),
      // while still catching NQ bait sitting below both an HQ listing and the real NQ market
      // ([NQ 600, HQ 4400, NQ 4500] -> skips 600 and matches 4400).
      BoardListing? nextSameQuality = null;
      for (var i = 1; i < eligible.Count; i++)
      {
        if (eligible[i].IsHq == first.IsHq)
        {
          nextSameQuality = eligible[i];
          break;
        }
      }

      if (nextSameQuality.HasValue)
      {
        var secondGap = second.PricePerUnit - first.PricePerUnit;
        var sameQualGap = nextSameQuality.Value.PricePerUnit - first.PricePerUnit;
        if (secondGap > first.PricePerUnit
            && secondGap >= OutlierMinGapGil
            && sameQualGap > first.PricePerUnit
            && sameQualGap >= OutlierMinGapGil)
        {
          return new ReferenceListingResult(second, SkippedOutlier: true, SkippedOutlierPrice: first.PricePerUnit);
        }
      }
    }

    return new ReferenceListingResult(first, false, 0);
  }

  /// <summary>
  /// Picks the reference listing among OTHER sellers only (excluding the player's own retainers),
  /// using the same single-listing outlier guard as <see cref="SelectReferenceListing"/>.
  /// Returns null when no other seller has a listing of the wanted quality.
  ///
  /// Used by the value gate and post-compare gate (0.2.8.37): matching another seller on a price
  /// tie ([Own 7, Other 7] with UndercutAmount = 0) still judges the competing 7 gil market,
  /// while a lone own listing ([Own 500]) or an underpriced own listing ([Own 500, Other 5000])
  /// never triggers a pull or vendor decision.
  /// </summary>
  public static ReferenceListingResult? SelectCompetingReferenceListing(
    IReadOnlyList<BoardListing> listings,
    bool hqOnly)
  {
    if (listings == null || listings.Count == 0)
      return null;

    var competing = new List<BoardListing>(listings.Count);
    for (var i = 0; i < listings.Count; i++)
    {
      if (!listings[i].OwnRetainer)
        competing.Add(listings[i]);
    }

    return competing.Count == 0 ? null : SelectReferenceListing(competing, hqOnly, undercutSelf: false);
  }

  /// <param name="lowestPricePerUnit">Unit price of the cheapest listing of the wanted quality on the board.</param>
  /// <param name="lowestIsOwnRetainer">True when that cheapest listing is one of the user's own retainers.</param>
  /// <param name="mode">Fixed gil below, or a percentage of, the lowest listing.</param>
  /// <param name="undercutAmount">Gil (FixedAmount) or percent (Percentage). 0 = match the lowest exactly.</param>
  /// <param name="undercutSelf">
  /// When false (the default) the user's own listing is MATCHED rather than undercut - which is exactly why
  /// the pre-flight has anything to do: if the user is already the cheapest on the data centre, the answer
  /// is the price already on the listing.
  /// </param>
  public static int Candidate(long lowestPricePerUnit, bool lowestIsOwnRetainer, UndercutMode mode, int undercutAmount, bool undercutSelf)
  {
    var price = (int)Math.Min(lowestPricePerUnit, int.MaxValue);

    if (!undercutSelf && lowestIsOwnRetainer)
      return price;

    if (mode == UndercutMode.FixedAmount)
      return Math.Max(price - undercutAmount, 1);

    return (int)Math.Max((100L - undercutAmount) * price / 100L, 1);
  }
}
