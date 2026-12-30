using ECommons.DalamudServices;
using LazyMarketCompanion.AutoMarket;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LazyMarketCompanion;

internal sealed class UniversalisPriceProvider : IDisposable
{
  private readonly Lumina.Excel.ExcelSheet<Item> _items;
  private readonly UniversalisClient _client;

  /// <summary>Ids per gate lookup request (0.1.19.0) - the size class Universalis answers reliably.</summary>
  private const int GateChunkSize = 50;

  /// <summary>
  /// Ids per DATA-CENTER fallback request (0.2.5.0). The DC aggregate is expensive for
  /// Universalis to compute: measured 2026-09-28, 50-id DC chunks 504 (the same gateway
  /// death the 0.1.18.0 world-scope giant requests hit) while 8-10-id DC chunks answer in
  /// ~0.2-0.3 s - so the fallback stays small even though the primary pass chunks at 50.
  /// </summary>
  private const int DcGateChunkSize = 10;

  /// <summary>
  /// 0.2.6.0: the data-center fallback's wall-time budget in ms. Ten seconds covers the healthy
  /// case (a 46-id stale set measured ~8 s across two gate rounds on 2026-09-28) while capping the
  /// degraded case that starved the task chain behind the gate. Soft bound: an in-flight chunk
  /// finishes its own retries, so the pass can overshoot by at most one chunk's worst case.
  /// </summary>
  internal const long DcFallbackWallBudgetMs = 10_000;

  /// <summary>
  /// Why the most recent sale-history lookup refused to price its item (null when it priced one or
  /// nothing has run yet). Written on the lookup's background thread before the framework-thread
  /// handoff that reads it, so no lock is needed. Consumed by the "no price to set" chat message.
  /// </summary>
  public static string? LastHistoryRefusal { get; private set; }

  private readonly GatePriceCache _gatePriceCache = new();

  // 0.2.8.0: the data-center fallback gets its OWN cache. GatePriceCache is keyed by item id alone,
  // so sharing one instance let a data-center quote come back out of it standing in for a world
  // quote (and one world's quote for another world's). Each cache also drops everything when the
  // scope it is about to query changes (GatePriceCache.EnsureScope).
  private readonly GatePriceCache _dcGatePriceCache = new();

  public UniversalisPriceProvider()
  {
    _items = Svc.Data.GetExcelSheet<Item>();
    _client = new UniversalisClient();
  }

  public bool CanResolveItem(string itemName, string rawItemName) => TryGetItem(itemName, rawItemName, out _, out _);

  /// <summary>Name-based lookup used by the pinch chain (the RetainerSell addon only gives us text).</summary>
  public Task<int> GetNewPrice(string itemName, string rawItemName, CancellationToken cancellationToken)
  {
    if (!TryGetItem(itemName, rawItemName, out var itemId, out var hqOnly))
    {
      Svc.Log.Warning($"[LMC] could not resolve item id for Universalis price check: {itemName}");
      return Task.FromResult(-1);
    }

    return GetNewPriceById(itemId, hqOnly, cancellationToken);
  }

  /// <summary>
  /// History-only lookup used by the in-game "Compare Prices" path when the board came back empty.
  /// Asks for no live listings at all - the caller has already established there are none.
  /// </summary>
  public async Task<int> GetSaleHistoryPrice(string itemName, string rawItemName, CancellationToken cancellationToken)
  {
    if (!TryGetItem(itemName, rawItemName, out var itemId, out var hqOnly))
    {
      Svc.Log.Warning($"[LMC] could not resolve item id for sale-history price check: {itemName}");
      LastHistoryRefusal = "could not resolve the item id";
      return -1;
    }

    LastHistoryRefusal = null;
    var dataCenterName = await ResolveDataCenter().ConfigureAwait(false);
    if (dataCenterName == null)
    {
      LastHistoryRefusal = "could not resolve the data center";
      return -1;
    }

    UniversalisMarketDataResponse marketData;
    try
    {
      marketData = await _client.GetMarketData(itemId, dataCenterName, hqOnly, 0, EntryCount, cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
    catch (Exception ex)
    {
      // 0.2.8.14: the HttpClient's own timeout is also an OperationCanceledException. It used to be
      // rethrown as if the caller had cancelled, and the caller swallowed it without an answer.
      Svc.Log.Warning(ex, $"[LMC] sale-history lookup failed for item {itemId}");
      LastHistoryRefusal = ex is OperationCanceledException ? "Universalis did not answer in time" : "the Universalis request failed";
      return -1;
    }

    return PriceFromSaleHistory(itemId, hqOnly, marketData, dataCenterName);
  }

  /// <summary>Id-based lookup used before a fresh auto-market listing.</summary>
  public async Task<int> GetNewPriceById(uint itemId, bool hq, CancellationToken cancellationToken)
  {
    var hqOnly = Plugin.Configuration.HQ && hq;
    var dataCenterName = await ResolveDataCenter().ConfigureAwait(false);
    if (dataCenterName == null)
      return -1;

    // Recent sales ride along in the SAME request when the fallback is on, so an empty board costs
    // one call, not two. With the fallback off the query is unchanged (entries=0).
    var wantHistory = Plugin.Configuration.UseUniversalisSaleHistoryFallback;
    var marketData = await _client.GetMarketData(
      itemId, dataCenterName, hqOnly, UniversalisClient.ListingCount, wantHistory ? EntryCount : 0, cancellationToken).ConfigureAwait(false);

    if (marketData.HasData && marketData.Listings.Count > 0)
    {
      var board = new List<BoardListing>(marketData.Listings.Count);
      foreach (var item in marketData.Listings)
      {
        var own = ulong.TryParse(item.RetainerId, out var retainerId)
                  && Plugin.Configuration.SeenRetainers.Contains(retainerId);
        board.Add(new BoardListing(item.PricePerUnit, item.Hq, own));
      }

      var selected = PriceMath.SelectReferenceListing(board, hqOnly, Plugin.Configuration.UndercutSelf);
      if (selected.HasValue)
      {
        if (selected.Value.SkippedOutlier)
          Svc.Log.Information($"[LMC] price guard: skipped single Universalis outlier at {selected.Value.SkippedOutlierPrice:N0} gil for item {itemId} on {dataCenterName}; matching next listing at {selected.Value.Listing.PricePerUnit:N0} gil");
        Svc.Log.Debug($"[LMC] Universalis reference data center price for {itemId}: {selected.Value.Listing.PricePerUnit} on {dataCenterName}");
        return CalculateNewPrice(selected.Value.Listing.PricePerUnit, selected.Value.Listing.OwnRetainer);
      }
    }

    // Nothing live to match. Either refuse exactly as before, or fall back to recent sales.
    return wantHistory ? PriceFromSaleHistory(itemId, hqOnly, marketData, dataCenterName) : -1;
  }

  /// <summary>How many recent sales to request, bounded so a stray config value cannot ask for thousands.</summary>
  private static int EntryCount => Math.Clamp(Plugin.Configuration.SaleHistoryEntryCount, 5, 100);

  private static async Task<string?> ResolveDataCenter()
  {
    var dataCenterName = await Svc.Framework.RunOnFrameworkThread(() =>
      Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.DataCenter.ValueNullable?.Name.ToString()).ConfigureAwait(false);

    if (!string.IsNullOrWhiteSpace(dataCenterName))
      return dataCenterName;

    Svc.Log.Warning("[LMC] could not resolve current data center for Universalis price check");
    return null;
  }

  /// <summary>
  /// The empty-board fallback: median of the recent data-centre sales inside the freshness window,
  /// or -1 (refuse) when there is no history or the newest sale is too old. The undercut/match rule is
  /// deliberately NOT applied - there is no competing listing to undercut, and the median already IS
  /// what the item has been clearing at. Per-item min/max limits still apply at the call site.
  /// A refusal records WHY in <see cref="_lastHistoryRefusal"/> (thread-unsafe by design: every write
  /// happens before the framework-thread handoff that reads it), so the plugin's chat message can name
  /// the actual reason instead of a bare "set it manually".
  /// </summary>
  private static int PriceFromSaleHistory(uint itemId, bool hqOnly, UniversalisMarketDataResponse marketData, string dataCenterName)
  {
    var entries = marketData.RecentHistory
      .Select(e => new SaleHistoryEntry(e.PricePerUnit, e.Timestamp, e.Hq))
      .ToList();

    var maxAgeDays = Plugin.Configuration.SaleHistoryMaxAgeDays;
    var result = SaleHistoryPricing.Evaluate(entries, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), maxAgeDays, hqOnly);

    switch (result.Outcome)
    {
      case SaleHistoryOutcome.Priced:
        Svc.Log.Information($"[LMC] {itemId}: board is empty on {dataCenterName}; pricing from the median of {result.SampleCount} sale(s) in the last {maxAgeDays} day(s): {result.UnitPrice} gil");
        return (int)Math.Clamp(result.UnitPrice, 1, int.MaxValue);

      case SaleHistoryOutcome.Stale:
        var ageDays = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - result.NewestUnixSeconds) / 86400;
        Svc.Log.Information($"[LMC] {itemId}: board is empty on {dataCenterName} and the newest sale is {ageDays} day(s) old (limit {maxAgeDays}); refusing to price from it");
        LastHistoryRefusal = $"newest sale is {ageDays} day(s) old (limit {maxAgeDays})";
        return -1;

      default:
        Svc.Log.Information($"[LMC] {itemId}: board is empty on {dataCenterName} and there is no sale history to price from");
        LastHistoryRefusal = "Universalis has no sale history for it";
        return -1;
    }
  }

  /// <summary>
  /// Quotes for the Auto-Market value gate and listing order (0.1.11.0): one request for every enabled
  /// Auto-Market item, with recent sales requested so the per-item sale-velocity fields are populated
  /// (an entries=0 query zeroes them - measured 2026-09-06). Same scope rule as
  /// <see cref="GetQuotes"/>: ask the board the pricing pass reads, i.e. the home world unless the user
  /// prices from the data centre. Returns null on ANY failure - the gate and the sort then leave every
  /// item alone, which is exactly the pre-0.1.11.0 behaviour.
  /// </summary>
  public async Task<Dictionary<uint, ItemQuote>?> GetRuleQuotes(IReadOnlyList<uint> itemIds, CancellationToken cancellationToken)
  {
    if (itemIds.Count == 0)
      return [];

    var useDataCenter = Plugin.Configuration.UseUniversalisDataCenterPrices;
    var scopeName = await Svc.Framework.RunOnFrameworkThread(() => useDataCenter
      ? Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.DataCenter.ValueNullable?.Name.ToString()
      : Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.Name.ToString()).ConfigureAwait(false);

    if (string.IsNullOrWhiteSpace(scopeName))
    {
      Svc.Log.Warning($"[LMC] could not resolve the current {(useDataCenter ? "data center" : "world")} for the Auto-Market gate");
      return null;
    }

    Svc.Log.Debug($"[LMC] Auto-Market gate asking Universalis about {itemIds.Count} item(s) on {scopeName} in chunks of {GateChunkSize}");
    // 0.1.19.0: chunked. The old single request carried every enabled id at once (243 on the
    // live install) and a 243-id body is exactly what Universalis 504s under load - measured
    // 2026-09-07, the request died at the gateway on 9 of 10 sweeps and the gate ran blind all
    // day. Chunks of 50 stay in the size class the API answers reliably; one dead chunk logs and
    // the rest still answer, so a single flaky batch costs a few unpriceable items (announced by
    // the gate) instead of the whole gate's sight. Every chunk dead returns null: the declared
    // blind gate, never a silent one.
    // 0.1.68.0: one retry per chunk. Measured 2026-09-21, a 50-id chunk died on the HttpClient's
    // own 8 s timeout while its siblings answered, and all 50 items listed with the threshold
    // unchecked; on the next evening's sweep nearly every chunk timed out (125 of 129 unpriced).
    // 0.2.1.0: three attempts with backoff and short-TTL price cache fallback. A transient
    // timeout or gateway dropout is retried with backoff, and persistently dead chunks degrade to
    // recent valid quotes within freshness rather than starving all stocked items.
    var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    var freshnessMs = (long)Math.Clamp(Plugin.Configuration.AutoMarketGateFreshnessHours, 1, 168) * 3_600_000L;
    // 0.2.8.0: quotes recovered from the cache must come from the scope being asked about right now.
    if (_gatePriceCache.EnsureScope($"{(useDataCenter ? "dc" : "world")}:{scopeName}"))
      Svc.Log.Information($"[LMC] gate: price cache dropped - the market scope changed to {(useDataCenter ? "data center" : "world")} {scopeName}");
    var result = await GateChunkFetch.FetchAllAsync(
      itemIds,
      GateChunkSize,
      async (chunk, ct) =>
      {
        var json = await _client.GetMarketDataJson(chunk, scopeName, ct, listings: UniversalisClient.GateListingCount, entries: 20).ConfigureAwait(false);
        var parsed = UniversalisQuotes.Parse(json, Plugin.Configuration.SeenRetainers);
        // 0.2.8.0: when the gate reads the whole data center, every quote is a data-center
        // minimum, not this world's price - stamped at the source so it can list but never vendor.
        return useDataCenter ? GateDcFallback.StampDataCenterScope(parsed) : parsed;
      },
      (count, ex) => Svc.Log.Warning(ex, $"[LMC] Auto-Market gate lookup failed for {count} item(s) after 3 attempts; continuing with the other chunks"),
      cancellationToken,
      cache: _gatePriceCache,
      nowUnixMs: nowMs,
      cacheTtlMs: freshnessMs,
      backoffDelay: attempt => Task.Delay((attempt + 1) * 250, cancellationToken)).ConfigureAwait(false);

    if (result.CachedItemCount > 0)
      Svc.Log.Information($"[LMC] Auto-Market gate recovered {result.CachedItemCount} item quote(s) from short-TTL cache after chunk failure(s)");

    // 0.2.5.0: world-scope staleness fallback (GateDcFallback carries the full rationale). When the
    // primary scope is the HOME WORLD and part of the fetch came back with no source-usable data
    // (stale world upload, hasData=false, no positive listing), re-ask JUST those ids at the data-
    // center scope in small no-history chunks. Every quote used is real Universalis data inside the
    // same freshness window - a stale DC answer overwrites nothing and the item stays held. DC
    // fallback quotes carry zero sale velocity (entries=0), so they rank at the end of the
    // fastest-selling-first order but still take free slots - that is the starvation this fixes.
    if (!useDataCenter)
    {
      var destination = result.Quotes ?? new Dictionary<uint, ItemQuote>();
      var needing = GateDcFallback.Select(itemIds, result.Quotes, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), freshnessMs);
      if (needing.Count > 0)
      {
        var dcName = await ResolveDataCenter().ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(dcName))
        {
          // 0.2.6.0: the DC pass is WALL-TIME BOUNDED. On a full stale set the fallback had no
          // deadline and the task chain behind it starved (2026-09-28 session: GateWait overrun,
          // 42 tasks cleared on timeout, a CloseRetainer timeout, a sweep's tail lost). Past the
          // budget no NEW chunk is issued; the never-asked ids stay held this pass - unconfirmed
          // means hold - and the next pass asks again. Held-stays-safe is unchanged.
          _dcGatePriceCache.EnsureScope($"dc:{dcName}");
          var dcStarted = System.Diagnostics.Stopwatch.StartNew();
          var dcResult = await GateChunkFetch.FetchAllAsync(
            needing,
            DcGateChunkSize,
            async (chunk, ct) =>
            {
              var json = await _client.GetMarketDataJson(chunk, dcName!, ct, listings: 20, entries: 0).ConfigureAwait(false);
              // 0.2.8.0: stamped at the source (see GateDcFallback.StampDataCenterScope) so the
              // scope survives the shared GatePriceCache; a data-center quote never vendors.
              return GateDcFallback.StampDataCenterScope(UniversalisQuotes.Parse(json, Plugin.Configuration.SeenRetainers));
            },
            (count, ex) => Svc.Log.Warning(ex, $"[LMC] Auto-Market data-center fallback lookup failed for {count} item(s) after 3 attempts; continuing with what the world scope returned"),
            cancellationToken,
            cache: _dcGatePriceCache,
            nowUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            cacheTtlMs: freshnessMs,
            backoffDelay: attempt => Task.Delay((attempt + 1) * 250, cancellationToken),
            elapsedMs: () => dcStarted.ElapsedMilliseconds,
            wallBudgetMs: DcFallbackWallBudgetMs).ConfigureAwait(false);
          if (dcResult.SkippedForDeadlineItemCount > 0)
            Svc.Log.Information($"[LMC] gate: data-center fallback stopped at the {DcFallbackWallBudgetMs / 1000.0:0.#}s wall-time bound; {dcResult.SkippedForDeadlineItemCount} item(s) were not re-asked and are listed without a data-center quote this pass (nothing vendors or pulls on it; the next pass asks again)");

          if (dcResult.Quotes != null)
          {
            var mergedIn = GateDcFallback.MergeUsable(destination, dcResult.Quotes, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), freshnessMs);
            Svc.Log.Information($"[LMC] {GateDcFallback.Summarize(needing.Count, mergedIn)}");
            if (mergedIn > 0 && result.Quotes == null)
              result = new GateFetchResult(destination, result.AnsweredItemCount + mergedIn, result.RetriedChunks, result.FailedChunks, result.CachedItemCount);
          }
        }
      }
    }

    return result.Quotes;
  }

  /// <summary>
  /// One board snapshot for many items, for the Auto Pinch pre-flight (0.1.9.0). Unlike
  /// <see cref="GetNewPriceById"/> this does NOT decide a price - it hands the raw listings to
  /// <see cref="PinchPreflight"/>, which predicts what the pricing pass would do with them.
  /// Returns an empty map on any failure, and an empty map means every row gets walked.
  /// </summary>
  public async Task<Dictionary<uint, ItemQuote>> GetQuotes(IReadOnlyList<uint> itemIds, CancellationToken cancellationToken)
  {
    if (itemIds.Count == 0)
      return [];

    // SCOPE (0.1.10.0). Ask the SAME board the pricing pass reads, or the prediction is meaningless.
    // With UseUniversalisDataCenterPrices off (the default) the pass reads the in-game Compare Prices
    // window, which is the player's HOME WORLD. 0.1.9.0 asked the whole data centre regardless, so it
    // predicted a DC-wide lowest price that almost never equalled the world price on the listing and
    // walked nearly every row. Replayed over 80 live listings: asking the data centre skipped 17 rows,
    // asking the world skipped 66.
    var useDataCenter = Plugin.Configuration.UseUniversalisDataCenterPrices;
    var scopeName = await Svc.Framework.RunOnFrameworkThread(() => useDataCenter
      ? Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.DataCenter.ValueNullable?.Name.ToString()
      : Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.Name.ToString()).ConfigureAwait(false);

    if (string.IsNullOrWhiteSpace(scopeName))
    {
      Svc.Log.Warning($"[LMC] could not resolve the current {(useDataCenter ? "data center" : "world")} for the Auto Pinch pre-flight");
      return [];
    }

    Svc.Log.Debug($"[LMC] Auto Pinch pre-flight asking Universalis about {itemIds.Count} item(s) on {scopeName}");
    var json = await _client.GetMarketDataJson(itemIds, scopeName, cancellationToken).ConfigureAwait(false);
    return UniversalisQuotes.Parse(json, Plugin.Configuration.SeenRetainers);
  }

  public void Dispose()
  {
    _gatePriceCache.Clear();
    _dcGatePriceCache.Clear();
    _client.Dispose();
  }

  private bool TryGetItem(string itemName, string rawItemName, out uint itemId, out bool hqOnly)
  {
    var itemHq = itemName.Contains('\uE03C') || rawItemName.Contains('\uE03C');
    hqOnly = Plugin.Configuration.HQ && itemHq;
    return ItemNameResolver.TryGetItemId(itemName, rawItemName, out itemId);
  }

  /// <summary>
  /// The formula itself lives in <see cref="PriceMath"/> since 0.1.9.0, because the Auto Pinch pre-flight
  /// has to predict this exact number to decide a row is not worth walking. Two copies of it would drift,
  /// and a drifted prediction is a SKIPPED row that should have been re-priced - so there is only one.
  /// </summary>
  private static int CalculateNewPrice(long pricePerUnit, bool ownRetainer)
    => PriceMath.Candidate(
      pricePerUnit,
      ownRetainer,
      Plugin.Configuration.UndercutMode,
      Plugin.Configuration.UndercutAmount,
      Plugin.Configuration.UndercutSelf);
}
