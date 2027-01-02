using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Exercised by tests/LazyMarketCompanion.Harness (case 218).

/// <summary>
/// Persisted per-world memory of live home-world Compare Prices observations (0.2.8.37).
///
/// Serves two strictly bounded jobs:
///   1. Fresh home-world quote overlay (within the gate's own freshness window): when Universalis
///      lacks a fresh home-world quote for an item+quality (stale upload, missing, data-center
///      fallback, or quality hidden past the listing limit), a live competing non-own price the
///      client itself just observed on the SAME world stands in as a confirmed home-world quote.
///      Never overwrites a newer fresh home-world Universalis quote, and never crosses worlds.
///   2. Unvendorable-item hold cooldown (24 h, PriceLow == 0 only): when PostCompareGate pulls
///      and holds a newly listed unvendorable item (e.g. Lugworm, Moth Pupa) because its live
///      home-world net is below threshold, remembers that hold for 24 h so the item is not
///      re-listed every 6 h when Universalis goes stale. Never applies to vendorable items and
///      yields immediately to any newer fresh home-world Universalis quote.
/// </summary>
public sealed class LiveBoardQuoteMemory
{
  public const long UnvendorableHoldTtlMs = 24L * 3_600_000L;
  public const long MaxPersistedQuoteAgeMs = 168L * 3_600_000L;

  public sealed record LiveQuoteEntry(uint WorldId, uint ItemId, bool HQ, int UnitPrice, long ObservedUnixMs);
  public sealed record UnvendorableHoldEntry(uint WorldId, uint ItemId, bool HQ, int UnitPrice, long ObservedUnixMs);

  private sealed class PersistedState
  {
    public int Version { get; set; } = 1;
    public List<LiveQuoteEntry> Quotes { get; set; } = [];
    public List<UnvendorableHoldEntry> UnvendorableHolds { get; set; } = [];
  }

  private readonly object _lock = new();
  private readonly Dictionary<(uint WorldId, uint ItemId, bool HQ), LiveQuoteEntry> _quotes = new();
  private readonly Dictionary<(uint WorldId, uint ItemId, bool HQ), UnvendorableHoldEntry> _holds = new();

  public int QuoteCount
  {
    get { lock (_lock) return _quotes.Count; }
  }

  public int HoldCount
  {
    get { lock (_lock) return _holds.Count; }
  }

  /// <summary>Records one live home-world competing non-own market price observation.</summary>
  public bool RecordQuote(uint worldId, uint itemId, bool hq, int unitPrice, long nowUnixMs)
  {
    if (worldId == 0 || itemId == 0 || unitPrice <= 0 || nowUnixMs <= 0)
      return false;

    lock (_lock)
    {
      _quotes[(worldId, itemId, hq)] = new LiveQuoteEntry(worldId, itemId, hq, unitPrice, nowUnixMs);
      return true;
    }
  }

  /// <summary>Records a 24 h hold cooldown for an unvendorable item confirmed below threshold.</summary>
  public bool RecordUnvendorableHold(uint worldId, uint itemId, bool hq, int unitPrice, long nowUnixMs)
  {
    if (worldId == 0 || itemId == 0 || unitPrice <= 0 || nowUnixMs <= 0)
      return false;

    lock (_lock)
    {
      _holds[(worldId, itemId, hq)] = new UnvendorableHoldEntry(worldId, itemId, hq, unitPrice, nowUnixMs);
      return true;
    }
  }

  public bool ClearUnvendorableHold(uint worldId, uint itemId, bool hq)
  {
    if (worldId == 0 || itemId == 0)
      return false;

    lock (_lock)
      return _holds.Remove((worldId, itemId, hq));
  }

  /// <summary>
  /// Returns a merged quote map where fresh live home-world observations for <paramref name="worldId"/>
  /// fill in missing, stale, data-center-scope, or older Universalis quotes without crossing worlds or
  /// mixing listings of different ages for the same quality.
  /// </summary>
  public Dictionary<uint, ItemQuote>? OverlayMissingOrStale(
    uint worldId,
    IReadOnlyDictionary<uint, ItemQuote>? quotes,
    long nowUnixMs,
    long freshnessMs)
  {
    if (worldId == 0 || freshnessMs <= 0 || nowUnixMs <= 0)
      return quotes == null ? null : new Dictionary<uint, ItemQuote>(quotes);

    Dictionary<uint, (LiveQuoteEntry? Nq, LiveQuoteEntry? Hq)> freshByItem;
    lock (_lock)
    {
      if (_quotes.Count == 0)
        return quotes == null ? null : new Dictionary<uint, ItemQuote>(quotes);

      freshByItem = new Dictionary<uint, (LiveQuoteEntry? Nq, LiveQuoteEntry? Hq)>();
      foreach (var kv in _quotes)
      {
        if (kv.Key.WorldId != worldId)
          continue;
        var entry = kv.Value;
        if (entry.UnitPrice <= 0 || entry.ObservedUnixMs <= 0 || nowUnixMs - entry.ObservedUnixMs > freshnessMs)
          continue;
        freshByItem.TryGetValue(entry.ItemId, out var pair);
        freshByItem[entry.ItemId] = entry.HQ ? (pair.Nq, entry) : (entry, pair.Hq);
      }
    }

    if (freshByItem.Count == 0)
      return quotes == null ? null : new Dictionary<uint, ItemQuote>(quotes);

    var merged = quotes == null
      ? new Dictionary<uint, ItemQuote>(freshByItem.Count)
      : new Dictionary<uint, ItemQuote>(quotes);

    foreach (var (itemId, pair) in freshByItem)
    {
      merged.TryGetValue(itemId, out var existing);
      var existingFreshHome = existing != null
        && existing.HasData
        && !existing.DataCenterScope
        && existing.LastUploadUnixMs > 0
        && nowUnixMs - existing.LastUploadUnixMs <= freshnessMs;

      var existingNq = existingFreshHome
        ? existing!.Listings.Where(l => !l.Hq && !l.OwnRetainer && l.PricePerUnit > 0).ToList()
        : [];
      var existingHq = existingFreshHome
        ? existing!.Listings.Where(l => l.Hq && !l.OwnRetainer && l.PricePerUnit > 0).ToList()
        : [];

      var useLiveNq = pair.Nq != null
        && (!existingFreshHome || existingNq.Count == 0 || pair.Nq.ObservedUnixMs > existing!.LastUploadUnixMs);
      var useLiveHq = pair.Hq != null
        && (!existingFreshHome || existingHq.Count == 0 || pair.Hq.ObservedUnixMs > existing!.LastUploadUnixMs);

      if (!useLiveNq && !useLiveHq)
        continue;

      var combined = new List<QuoteListing>();
      if (useLiveNq)
        combined.Add(new QuoteListing(pair.Nq!.UnitPrice, Hq: false, OwnRetainer: false));
      else if (existingFreshHome)
        combined.AddRange(existing!.Listings.Where(l => !l.Hq));

      if (useLiveHq)
        combined.Add(new QuoteListing(pair.Hq!.UnitPrice, Hq: true, OwnRetainer: false));
      else if (existingFreshHome)
        combined.AddRange(existing!.Listings.Where(l => l.Hq));

      var uploadMs = existingFreshHome ? existing!.LastUploadUnixMs : 0L;
      if (useLiveNq && pair.Nq!.ObservedUnixMs > uploadMs)
        uploadMs = pair.Nq.ObservedUnixMs;
      if (useLiveHq && pair.Hq!.ObservedUnixMs > uploadMs)
        uploadMs = pair.Hq.ObservedUnixMs;

      merged[itemId] = new ItemQuote(
        itemId,
        HasData: true,
        LastUploadUnixMs: uploadMs,
        Listings: combined,
        NqVelocityPerDay: existing?.NqVelocityPerDay ?? 0.0,
        HqVelocityPerDay: existing?.HqVelocityPerDay ?? 0.0,
        DataCenterScope: false);
    }

    return merged;
  }

  /// <summary>
  /// True when an UNVENDORABLE item (PriceLow == 0) was confirmed below threshold on this world
  /// within the last 24 h and no newer fresh home-world quote supersedes that observation.
  /// Always false for vendorable items (PriceLow &gt; 0): this method can only hold, never vendor.
  /// </summary>
  public bool IsHeldUnvendorable(
    uint worldId,
    uint itemId,
    bool hq,
    uint sheetPriceLow,
    ItemQuote? quote,
    bool preferHq,
    long nowUnixMs,
    long freshnessMs)
  {
    if (worldId == 0 || itemId == 0 || ItemVendorPrice.Vendorable(sheetPriceLow) || nowUnixMs <= 0)
      return false;

    UnvendorableHoldEntry entry;
    lock (_lock)
    {
      if (!_holds.TryGetValue((worldId, itemId, hq), out entry!))
        return false;
      if (entry.ObservedUnixMs <= 0 || nowUnixMs - entry.ObservedUnixMs > UnvendorableHoldTtlMs)
      {
        _holds.Remove((worldId, itemId, hq));
        return false;
      }
    }

    var newerFreshHome = quote != null
      && quote.HasData
      && !quote.DataCenterScope
      && quote.LastUploadUnixMs > entry.ObservedUnixMs
      && nowUnixMs - quote.LastUploadUnixMs <= freshnessMs
      && MarketGate.CompetingUnitPrice(quote, hq, preferHq) is > 0;

    return !newerFreshHome;
  }

  public string Serialize(long nowUnixMs)
  {
    var state = new PersistedState();
    lock (_lock)
    {
      foreach (var e in _quotes.Values)
      {
        if (e.WorldId != 0 && e.ItemId != 0 && e.UnitPrice > 0
            && (nowUnixMs <= 0 || nowUnixMs - e.ObservedUnixMs <= MaxPersistedQuoteAgeMs))
          state.Quotes.Add(e);
      }
      foreach (var h in _holds.Values)
      {
        if (h.WorldId != 0 && h.ItemId != 0 && h.UnitPrice > 0
            && (nowUnixMs <= 0 || nowUnixMs - h.ObservedUnixMs <= UnvendorableHoldTtlMs))
          state.UnvendorableHolds.Add(h);
      }
    }
    return JsonSerializer.Serialize(state);
  }

  public int LoadJson(string json, long nowUnixMs)
  {
    if (string.IsNullOrWhiteSpace(json))
      return 0;

    var state = JsonSerializer.Deserialize<PersistedState>(json);
    if (state == null)
      return 0;

    var loaded = 0;
    lock (_lock)
    {
      _quotes.Clear();
      _holds.Clear();
      if (state.Quotes != null)
      {
        foreach (var e in state.Quotes)
        {
          if (e.WorldId == 0 || e.ItemId == 0 || e.UnitPrice <= 0 || e.ObservedUnixMs <= 0)
            continue;
          if (nowUnixMs > 0 && nowUnixMs - e.ObservedUnixMs > MaxPersistedQuoteAgeMs)
            continue;
          _quotes[(e.WorldId, e.ItemId, e.HQ)] = e;
          loaded++;
        }
      }
      if (state.UnvendorableHolds != null)
      {
        foreach (var h in state.UnvendorableHolds)
        {
          if (h.WorldId == 0 || h.ItemId == 0 || h.UnitPrice <= 0 || h.ObservedUnixMs <= 0)
            continue;
          if (nowUnixMs > 0 && nowUnixMs - h.ObservedUnixMs > UnvendorableHoldTtlMs)
            continue;
          _holds[(h.WorldId, h.ItemId, h.HQ)] = h;
          loaded++;
        }
      }
    }
    return loaded;
  }

  public void Clear()
  {
    lock (_lock)
    {
      _quotes.Clear();
      _holds.Clear();
    }
  }
}
