using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Network.Structures;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lalalazy.Telemetry;
using FFXIVClientStructs.FFXIV.Client.UI;
using Lumina.Excel.Sheets;
using System;
using System.Linq;

namespace LazyMarketCompanion
{
  internal unsafe sealed class MarketBoardHandler : IDisposable
  {
    private const int UnknownRequestId = -1;
    private const int ListingsPerBatch = 10;

    private readonly Lumina.Excel.ExcelSheet<Item> _items;
    private bool _newRequest;
    private bool _useHq;
    private bool _itemHq;
    private int _lastRequestId = UnknownRequestId;
    private int _pendingNoMatchRequestId = UnknownRequestId;
    private long _pendingNoMatchTimeoutAt;
    private long _pendingNoOfferingsTimeoutAt;
    // 0.2.8.34: batch-of-10 accumulator so a lone HQ outlier at index 9 of batch 1 waits for
    // batch 2 (or falls back to the buffered listing on timeout) before PriceMath chooses.
    private readonly System.Collections.Generic.List<BoardListing> _bufferedOfferings = [];
    private int _bufferedRequestId = UnknownRequestId;
    private uint _bufferedItemId;
    private bool _bufferedSkipNq;

    // Error reporting (2026-09-21): circuit breaker for the per-frame timeout check (it raises
    // NewPriceReceived, whose handlers are automation code).
    private readonly TelemetryGuard _tickGuard = LalaTelemetry.CreateGuard("market-board.tick", "the market board price watcher");

    public event EventHandler<NewPriceEventArgs>? NewPriceReceived;

    public MarketBoardHandler()
    {
      _items = Svc.Data.GetExcelSheet<Item>();

      Plugin.MarketBoard.OfferingsReceived += MarketBoardOnOfferingsReceived;
      Svc.Framework.Update += FrameworkOnUpdate;

      Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "RetainerSell", AddonRetainerSellPostSetup);
      Plugin.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "ItemSearchResult", ItemSearchResultPostSetup);
    }

    public void Dispose()
    {
      Plugin.MarketBoard.OfferingsReceived -= MarketBoardOnOfferingsReceived;
      Svc.Framework.Update -= FrameworkOnUpdate;
      Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "RetainerSell", AddonRetainerSellPostSetup);
      Plugin.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "ItemSearchResult", ItemSearchResultPostSetup);
    }

    private void MarketBoardOnOfferingsReceived(IMarketBoardCurrentOfferings currentOfferings)
    {
      if (!_newRequest)
        return;

      if (currentOfferings.RequestId == _lastRequestId)
        return;

      ClearPendingNoOfferings();

      if (currentOfferings.ItemListings.Count == 0)
      {
        CompletePriceRequest(-1, currentOfferings.RequestId);
        return;
      }

      var itemId = currentOfferings.ItemListings[0].ItemId;
      var skipNq = _useHq && _items.TryGetRow(itemId, out var itemRow) && itemRow.CanBeHq;
      if (currentOfferings.RequestId != _bufferedRequestId)
      {
        _bufferedOfferings.Clear();
        _bufferedRequestId = currentOfferings.RequestId;
        _bufferedItemId = itemId;
        _bufferedSkipNq = skipNq;
      }

      for (var i = 0; i < currentOfferings.ItemListings.Count; i++)
      {
        var listing = currentOfferings.ItemListings[i];
        _bufferedOfferings.Add(new BoardListing(listing.PricePerUnit, listing.IsHq, IsOwnRetainer(listing.RetainerId)));
      }

      var matchingCount = 0;
      var nonOwnMatchingCount = 0;
      var firstIsMatchedOwn = false;
      foreach (var l in _bufferedOfferings)
      {
        if (l.PricePerUnit <= 0 || (skipNq && !l.IsHq))
          continue;
        if (matchingCount == 0 && !Plugin.Configuration.UndercutSelf && l.OwnRetainer)
          firstIsMatchedOwn = true;
        if (!l.OwnRetainer)
          nonOwnMatchingCount++;
        matchingCount++;
      }

      // Offerings arrive in batches of 10. If a full batch arrived with 0 matches — or with only 1
      // non-own match (which could be a lone HQ outlier at index 9 before batch 2 starts, or a batch
      // dominated by the player's own listings hiding competitors) — wait for the next batch;
      // CheckPriceRequestTimeouts falls back to the buffered listings if no batch 2 arrives.
      if (currentOfferings.ItemListings.Count >= ListingsPerBatch
          && (matchingCount == 0
              || (matchingCount == 1 && !firstIsMatchedOwn)
              || (firstIsMatchedOwn && nonOwnMatchingCount <= 1)))
      {
        _pendingNoMatchRequestId = currentOfferings.RequestId;
        _pendingNoMatchTimeoutAt = Environment.TickCount64 + GetMarketBoardResultTimeoutMs();
        return;
      }

      ResolveBufferedOfferings(currentOfferings.RequestId);
    }

    private void ResolveBufferedOfferings(int requestId)
    {
      var selected = PriceMath.SelectReferenceListing(_bufferedOfferings, _bufferedSkipNq, Plugin.Configuration.UndercutSelf);
      if (!selected.HasValue)
      {
        CompletePriceRequest(-1, requestId);
        return;
      }

      ClearPendingNoMatch();

      if (selected.Value.SkippedOutlier)
        Svc.Log.Information($"[LMC] price guard: skipped single board outlier listing at {selected.Value.SkippedOutlierPrice:N0} gil for item {_bufferedItemId}; matching next listing at {selected.Value.Listing.PricePerUnit:N0} gil");

      var price = PriceMath.Candidate(
        selected.Value.Listing.PricePerUnit,
        selected.Value.Listing.OwnRetainer,
        Plugin.Configuration.UndercutMode,
        Plugin.Configuration.UndercutAmount,
        Plugin.Configuration.UndercutSelf);

      // Competing non-own reference for the post-compare gate (0.2.8.37): matching another seller
      // on a price tie breaks to OwnRetainer=true for pricing, but the gate still judges the real
      // competing market when another seller is present.
      var competing = PriceMath.SelectCompetingReferenceListing(_bufferedOfferings, _bufferedSkipNq);
      var competingPrice = competing is { Listing.PricePerUnit: > 0 }
        ? (int)Math.Min(competing.Value.Listing.PricePerUnit, int.MaxValue)
        : -1;

      CompletePriceRequest(price, requestId, selected.Value.Listing.OwnRetainer, competingPrice);
    }

    private void FrameworkOnUpdate(object _)
    {
      if (!_newRequest || !_tickGuard.TryEnter())
        return;

      try
      {
        CheckPriceRequestTimeouts();
      }
      catch (Exception ex)
      {
        _tickGuard.Failed(ex);
      }
    }

    private void CheckPriceRequestTimeouts()
    {
      var now = Environment.TickCount64;
      if (_pendingNoMatchRequestId >= 0 && now >= _pendingNoMatchTimeoutAt)
      {
        if (_bufferedOfferings.Count > 0 && _bufferedRequestId == _pendingNoMatchRequestId)
        {
          Svc.Log.Debug("No further market board batch received before timeout; resolving from buffered batch");
          ResolveBufferedOfferings(_pendingNoMatchRequestId);
          return;
        }
        Svc.Log.Debug("No matching market board listing received before timeout");
        CompletePriceRequest(-1, _pendingNoMatchRequestId);
        return;
      }

      if (_pendingNoOfferingsTimeoutAt > 0 && now >= _pendingNoOfferingsTimeoutAt)
      {
        Svc.Log.Debug("No market board offerings received before timeout");
        CompletePriceRequest(-1, UnknownRequestId);
      }
    }

    /// <summary>
    /// 0.2.8.14: a row was skipped or the chain stopped while its Compare Prices reply was still
    /// outstanding. Dropping the pending request means a late reply cannot raise NewPriceReceived and
    /// hand the NEXT row a price that belongs to this item.
    /// </summary>
    public void AbandonRequest()
    {
      _newRequest = false;
      ClearPendingNoMatch();
      ClearPendingNoOfferings();
      ClearBufferedOfferings();
    }

    private void ItemSearchResultPostSetup(AddonEvent type, AddonArgs args)
    {
      _newRequest = true;
      _useHq = Plugin.Configuration.HQ && _itemHq;
      ClearPendingNoMatch();
      ClearBufferedOfferings();
      _pendingNoOfferingsTimeoutAt = Environment.TickCount64 + GetMarketBoardResultTimeoutMs();
    }

    private unsafe void AddonRetainerSellPostSetup(AddonEvent type, AddonArgs args)
    {
      string nodeText = ((AddonRetainerSell*)args.Addon.Address)->ItemName->NodeText.ToString();
      _itemHq = nodeText.Contains('\uE03C');
    }

    public void PopulateRetainerCache()
    {
      bool changed = false;
      var retainerManager = RetainerManager.Instance();

      for (uint i = 0; i < retainerManager->GetRetainerCount(); ++i)
      {
        if (!Plugin.Configuration.SeenRetainers.Contains(retainerManager->GetRetainerBySortedIndex(i)->RetainerId))
        {
          Plugin.Configuration.SeenRetainers.Add(retainerManager->GetRetainerBySortedIndex(i)->RetainerId);
          changed = true;
        }
        
      }

      if (changed)
        Plugin.Configuration.Save();
    }

    private static bool IsOwnRetainer(ulong retainerId) => Plugin.Configuration.SeenRetainers.Contains(retainerId);

    private static int GetMarketBoardResultTimeoutMs() => Math.Max(Plugin.Configuration.MarketBoardKeepOpenMS, 1000);

    private void CompletePriceRequest(int price, int requestId, bool ownListing = false, int competingMarketPrice = -1)
    {
      ClearPendingNoMatch();
      ClearPendingNoOfferings();
      ClearBufferedOfferings();
      if (requestId >= 0)
        _lastRequestId = requestId;
      _newRequest = false;
      NewPriceReceived?.Invoke(this, new NewPriceEventArgs(price, ownListing, competingMarketPrice));
    }

    private void ClearBufferedOfferings()
    {
      _bufferedOfferings.Clear();
      _bufferedRequestId = UnknownRequestId;
      _bufferedItemId = 0;
      _bufferedSkipNq = false;
    }

    private void ClearPendingNoMatch()
    {
      _pendingNoMatchRequestId = UnknownRequestId;
      _pendingNoMatchTimeoutAt = 0;
    }

    private void ClearPendingNoOfferings()
    {
      _pendingNoOfferingsTimeoutAt = 0;
    }
  }
}
