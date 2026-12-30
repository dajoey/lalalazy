using System;

namespace LazyMarketCompanion
{
  internal sealed class NewPriceEventArgs(int newPrice, bool ownListing) : EventArgs
  {
    public int NewPrice { get; } = newPrice;

    /// <summary>True when the price was taken from one of the player's own listings.</summary>
    public bool OwnListing { get; } = ownListing;
  }
}
