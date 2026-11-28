using LazyMarketCompanion.AutoMarket;

// Offline case 183: the accepted-with-lag pull line logs at Debug, not Warning (0.2.8.27,
// fingerprint 251120fdda97, t-plugerr-251120fdda97). ExecutePull's post-move read-back already
// polls the market slot six times at 250 ms; when the slot still reads occupied after that
// window the server has merely lagged the client's cache - the pull was accepted (rc=0), the
// classification is AcceptedWithLag, and the next pass re-reads the board and heals any stale
// slot state (the 0.2.6.0 contract, case 154). A handled, self-healing race is not a
// warning-worthy condition, so the executor must emit PullOutcome.LagLine at Debug. The
// executor itself (AutoMarketService.cs) is Dalamud-bound and cannot run offline, so its
// wiring is pinned by source scan; the classification contract behind the line runs for real
// here (PullOutcome.cs is Dalamud-free). Control rule (case 46): a missing source read FAILS,
// never passes vacuously.
internal static class PullCases
{
  public static void Run(Action<string, bool, string> check)
  {
    // 183a. The contract behind the line, executed: rc=0 with a lagging read-back stays
    // AcceptedWithLag - the result the executor logs and returns as success.
    check("183 lag: rc=0 + lagging read-back classifies AcceptedWithLag",
      PullOutcome.Classify(0, slotClearedAfterRetry: false) == PullOutcome.AcceptedWithLag, "");

    // 183b-f. Source scan of the Dalamud-bound executor.
    var roots = new[]
    {
      Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
      Path.Combine("src", "LazyMarketCompanion"),
    };
    var root = roots.Where(Directory.Exists).FirstOrDefault() ?? "";
    var svcPath = Path.Combine(root, "AutoMarket", "AutoMarketService.cs");
    check("183 lag: AutoMarketService.cs is found",
      root.Length > 0 && File.Exists(svcPath), svcPath);

    if (!File.Exists(svcPath))
      return;

    var svc = File.ReadAllText(svcPath);
    int Count(string s, string needle) => (s.Length - s.Replace(needle, "").Length) / needle.Length;

    // Control: the scan grades the real emission. If the LagLine call moves out of the
    // executor or the read-back is reshaped, this fails loudly instead of passing vacuously.
    check("183 lag: finds the LagLine emission it grades",
      Count(svc, "PullOutcome.LagLine(") == 1, $"LagLine calls={Count(svc, "PullOutcome.LagLine(")}");

    check("183 lag: the accepted-with-lag line is logged at Debug",
      Count(svc, "Svc.Log.Debug($\"[LMC] {PullOutcome.LagLine(") == 1,
      "expected exactly one Svc.Log.Debug($\"[LMC] {PullOutcome.LagLine(...)\")");

    check("183 lag: no Warning-level accepted-with-lag line remains",
      Count(svc, "Svc.Log.Warning($\"[LMC] {PullOutcome.LagLine(") == 0,
      $"Warning-form count={Count(svc, "Svc.Log.Warning($\"[LMC] {PullOutcome.LagLine(")}");
  }
}
