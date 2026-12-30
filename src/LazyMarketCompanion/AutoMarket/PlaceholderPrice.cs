using System;
using System.Collections.Generic;
using System.Linq;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Exercised by tests/LazyMarketCompanion.Harness (case 203).

/// <summary>
/// Recognises Auto-Market placeholder unit prices across single- and multi-unit stacks (0.2.8.34).
///
/// The market board caps total listing value (<c>unitPrice * quantity</c>) at 999,999,999 gil.
/// When Auto-Market lists a multi-unit stack at placeholder 999,999,999, the server stores
/// <c>min(configuredPlaceholder, floor(999,999,999 / quantity))</c> per unit (e.g., 499,999,999 for
/// x2, 249,999,999 for x4, 10,101,010 for x99), while a lowered placeholder whose total fits under
/// 999,999,999 (e.g. 500,000 x50 = 25,000,000) stays untouched at 500,000.
/// </summary>
public static class PlaceholderPrice
{
  /// <summary>FFXIV market-board maximum total value for one listing (unitPrice * quantity).</summary>
  public const long MaxListingTotal = 999_999_999L;

  /// <summary>Unit price the server will hold for a placeholder listing of <paramref name="quantity"/> units.</summary>
  public static long ExpectedFor(long configuredPlaceholder, int quantity)
  {
    if (configuredPlaceholder <= 0)
      return 0;
    if (quantity <= 1)
      return Math.Min(configuredPlaceholder, MaxListingTotal);
    var serverCapPerUnit = Math.Max(MaxListingTotal / quantity, 1L);
    return Math.Min(configuredPlaceholder, serverCapPerUnit);
  }

  /// <summary>
  /// True when <paramref name="price"/> is the Auto-Market placeholder unit price for a stack of
  /// <paramref name="quantity"/> units (either the raw configured placeholder or the server's
  /// total-value-clamped per-unit price <see cref="ExpectedFor"/>).
  /// </summary>
  public static bool IsPlaceholder(long price, int quantity, long configuredPlaceholder)
  {
    if (price <= 0 || configuredPlaceholder <= 0)
      return false;
    if (price == configuredPlaceholder)
      return true;
    if (quantity > 1)
      return price == ExpectedFor(configuredPlaceholder, quantity);
    return false;
  }

  /// <summary>
  /// <see cref="IsPlaceholder"/> for an open listing whose row is unknown: true when the price is the
  /// placeholder of any of the listings it could be, given their quantities.
  /// </summary>
  public static bool IsPlaceholderForAny(long price, IEnumerable<int> quantities, long configuredPlaceholder)
    => IsPlaceholder(price, 1, configuredPlaceholder)
       || quantities.Any(quantity => IsPlaceholder(price, quantity, configuredPlaceholder));
}
