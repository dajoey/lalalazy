using LazyMarketCompanion.AutoMarket;

// Cases 195-197 (0.2.8.30): the retainer list's Auto Market button walks every retainer in ONE run,
// while AutoRetainer hands over one retainer per run. State that decides what a retainer lists, pulls
// or vendors has to start fresh per retainer in both, or the button decides differently.
internal static class SweepParityCases
{
  public static void Run(Action<string, bool, string> report)
  {
    void check(string name, bool ok, string detail = "") => report(name, ok, detail);

    // 195. Why the reset matters: a junk rule the gate held on the first retainer, still on the held
    // list at the second, vendors the second retainer's stock of it without that retainer's gate
    // ever judging it.
    {
      const uint junk = 44029;
      const int retainerPage1 = 10000;
      var rule = new ItemRule(junk, false, 99, 0, 0, 0, true, true, 0, 999);
      var secondRetainerStock = new List<StockStack> { new(StockOrigin.Retainer, retainerPage1, 3, junk, false, 40) };
      var prices = new Dictionary<uint, (uint, uint)> { [junk] = (8u, 4u) };

      var carried = VendorPlanner.Plan([rule], secondRetainerStock, prices, preferHq: false);
      var fresh = VendorPlanner.Plan([], secondRetainerStock, prices, preferHq: false);
      check("195 a held rule carried over from the previous retainer would vendor this retainer's stock", carried.Ops.Count == 1, carried.Ops.Count.ToString());
      check("195 a fresh held list vendors nothing the gate did not judge here", fresh.Ops.Count == 0, fresh.Ops.Count.ToString());
    }

    var roots = new[]
    {
      Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
      Path.Combine("src", "LazyMarketCompanion"),
    };
    var path = Path.Combine(roots.Where(Directory.Exists).FirstOrDefault() ?? "", "MarketAutomation.cs");
    check("196 scan: MarketAutomation.cs is found", File.Exists(path), path);
    if (!File.Exists(path))
      return;
    var src = File.ReadAllText(path).Replace("\r\n", "\n");

    // The body of a method, from its signature to the next line that closes at member indentation.
    string Body(string signature)
    {
      var start = src.IndexOf(signature, StringComparison.Ordinal);
      if (start < 0) return "";
      var end = src.IndexOf("\n  }\n", start, StringComparison.Ordinal);
      return end < 0 ? "" : src[start..end];
    }

    // 196. One reset, reached by both paths: the AutoRetainer session through ClearState, the sweep at
    // the start of every retainer, before that retainer is clicked.
    {
      var reset = Body("private void BeginRetainerSession()");
      foreach (var state in new[] { "_cachedPrices = []", "_gateRetryDone = false", "_routingPulledThisRun.Clear()", "_vendorPlan = null", "_vendorPlanPlaced = false", "AutoMarketService.ResetGateHeld()" })
        check($"196 scan: the per-retainer reset covers {state}", reset.Contains(state), "missing from BeginRetainerSession");
      check("196 scan: the AutoRetainer session starts from the same reset",
        Body("private void ClearState()").Contains("BeginRetainerSession();") && Body("private void OnArReadyToPostprocess(").Contains("ClearState();"), "ClearState does not call it");
      var single = Body("private void EnqueueSingleRetainer(");
      var resetAt = single.IndexOf("BeginRetainerSession();", StringComparison.Ordinal);
      var clickAt = single.IndexOf("ClickRetainer(index)", StringComparison.Ordinal);
      check("196 scan: every retainer of an Auto Market sweep starts from the same reset, before it is opened",
        resetAt >= 0 && clickAt > resetAt, $"reset at {resetAt}, click at {clickAt}");
    }

    // 197. The run totals the done line reports are NOT per-retainer state.
    {
      var reset = Body("private void BeginRetainerSession()");
      check("197 scan: a sweep's totals survive from retainer to retainer",
        reset.Length > 0 && !new[] { "_listedTotal", "_vendoredThisRun", "_pulledThisRun", "_routingMovedOk", "_vendorPlannedCount" }.Any(reset.Contains),
        "the per-retainer reset clears a run total");
    }
  }
}
