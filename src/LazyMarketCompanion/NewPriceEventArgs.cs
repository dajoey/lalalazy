using System;

namespace LazyMarketCompanion
{
  internal sealed class NewPriceEventArgs(int newPrice, bool ownListing, int competingMarketPrice = -1) : EventArgs
  {
    public int NewPrice { get; } = newPrice;

    /// <summary>True when the price was taken from one of the player's own listings.</summary>
    public bool OwnListing { get; } = ownListing;

    /// <summary>
    /// Cheapest competing (non-own) reference unit price on the board, or -1 when no other seller
    /// has a listing of the wanted quality. Used by the post-compare gate so an own-retainer price
    /// tie still judges the competing market.
    /// </summary>
    public int CompetingMarketPrice { get; } = competingMarketPrice;
  }
}
