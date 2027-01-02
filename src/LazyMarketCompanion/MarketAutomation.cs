using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using ECommons;
using ECommons.Automation.LegacyTaskManager;
using ECommons.DalamudServices;
using ECommons.ExcelServices.Sheets;
using ECommons.ImGuiMethods;
using ECommons.UIHelpers.AddonMasterImplementations;
using ECommons.UIHelpers.AtkReaderImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Common.Math;
using FFXIVClientStructs.FFXIV.Component.GUI;
using LazyMarketCompanion.AutoMarket;
using LazyMarketCompanion.Windows;
using LalaUiKit;
using Lalalazy.Telemetry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static ECommons.UIHelpers.AtkReaderImplementations.ReaderContextMenu;

namespace LazyMarketCompanion;

/// <summary>
/// The retainer-side automation: overlay buttons on RetainerList / RetainerSellList, the
/// price-match ("Auto Pinch") task chain inherited from Dagobert, the Auto-Market listing
/// chain, and the AutoRetainer postprocess session that runs both unattended.
/// </summary>
internal sealed class MarketAutomation : Window, IDisposable
{
  // The retainer overlay's kit window scope (opened in ImGuiSetup, closed in ImGuiPostSetup).
  private LalaUiKit.Layout.Overlay? _overlay;
  private readonly MarketBoardHandler _mbHandler;
  private readonly UniversalisPriceProvider _universalisPriceProvider;
  private int? _oldPrice;
  private int? _newPrice;
  private bool _newPriceFromUniversalis;
  // Whether the candidate price came from the per-run cache rather than a fresh lookup. Read only
  // by the decision tap: _newPriceFromUniversalis records where a price ORIGINATED (a cached price
  // keeps the origin it was cached with), so it cannot answer "was this a cache hit" on its own.
  private bool _newPriceFromCache;
  // True when the candidate was taken from the player's own listing on the board; travels with
  // _newPrice (and into CachedPrice) so the post-compare gate never pulls or vendors on an own-only price.
  private bool _newPriceIsOwnListing;
  // Cheapest competing (non-own) reference price from Compare Prices, or -1 when no other seller exists.
  // Travels with _newPrice (and into CachedPrice) so matching another seller on a tie still judges the market.
  private int _newPriceCompetingMarket = -1;
  private bool _skipCurrentItem = false;
  private readonly TaskManager _taskManager;
  private Dictionary<string, CachedPrice> _cachedPrices = [];
  private bool _cachedPricesUseUniversalisDataCenterPrices;
  private int _universalisPriceRequestId;
  private bool _disposed;
  private CancellationTokenSource? _universalisPriceRequestCts;
  // The pinch hotkey's edge state (0.2.8.18, ported from upstream Dagobert 0020488611): see
  // PinchKeyEdge.Consume. One cell shared by the retainer list and sell list draws, consumed
  // once per frame in Draw.
  private bool _pinchKeyWasDown;

  // Auto-market run bookkeeping
  private readonly List<ListingOp> _listedThisRetainer = [];
  private readonly HashSet<int> _placeholderSlotsThisRetainer = [];
  private int _listedTotal;
  private bool _inAutoMarketSession;
  private sealed record PostPinchPull(int Slot, uint ItemId, bool HQ, int Quantity, long OldPrice, int BoardPrice, bool VendorAfterPull, ItemRule? Rule, string Reason, PullTarget Target);
  private readonly List<PostPinchPull> _postPinchPulls = [];
  // Slots whose post-compare pull the game refused: they are re-priced, never pulled again.
  private readonly HashSet<int> _noPullSlots = [];

  /// <summary>
  /// 0.2.6.0: the monotonic Auto-Market run id. Every run (sweep, manual current-retainer run,
  /// AutoRetainer postprocess session) logs a tagged start line and its AnnounceRunDone logs a
  /// tagged done line, so a game session containing several runs reconciles per-run instead of
  /// one surviving done line reading as undercounted against the whole session's ops.
  /// </summary>
  private int _runSeq;
  private int _listingFailures;
  private int _vendoredThisRun;
  private int _vendorFailedThisRun;
  // Pull pass (0.1.32.0, t_4d12b8b0): how many below-threshold LISTINGS this run pulled back into
  // inventory so the unchanged vendor leg below could sell them. Reset per-run in ClearState like
  // every other counter here.
  private int _pulledThisRun;
  // 0.1.40.0: routing-mover counters for the whole run (all retainers), reported by the done line.
  private int _routingMovedOk;
  private int _routingMovedFail;
  // 0.1.62.0: manual "Sweep to Bags" run bookkeeping. Only the RetainerList button starts this;
  // nothing else increments these. Cleared in ClearState with the other run-scoped counters.
  private int _reviewMovedOk;
  private int _reviewMovedFail;
  private int _reviewLeftForSpace;
  private int _reviewSkippedEnrolled;
  private int _reviewSkippedIneligible;
  private readonly List<string> _reviewMovedLines = [];
  private bool _reviewBagsFull;
  // 0.1.44.0: once-per-run pull guard (the related support thread). Stack keys this run has already
  // pulled to bags; a stack whose deposit got rolled back mid-switch reappears in a retainer, and
  // without this set every later pass/lap would pull it again - the endless shuffle. Cleared in
  // ClearState with the other run-scoped state.
  private readonly HashSet<string> _routingPulledThisRun = [];
  // 0.1.50.0: post-move reconciliation ledger - session-qualified ReconcileKeys of every routing
  // move that reported OK (both legs, both entry points below). NOT cleared in ClearState on
  // purpose: the 20:34-20:39 ET double sweep proved locally-OK moves can silently not stick
  // server-side, and the per-run guard above forgets by the next sweep - which is exactly why
  // the same 16/51 pull-outs re-fired. A plan op whose key is already here means the stack is
  // back where a previous sweep moved it from, so the planner skips it instead of re-moving
  // every sweep.
  // 0.1.51.0: the value is the last-OK UTC. Prune-on-absence proved racy on the 0.1.50.0 log -
  // five RetainerC pulls verified empty seconds after firing (ledger pruned mid-run as
  // "landed") yet sat back in the same slots on the next sweep two minutes later and re-fired.
  // Entries now survive absence for RoutingMove.ReconcileStickyWindow (30 min) so a slow server
  // rollback keeps hitting a live entry; genuinely new misplaced stock still routes after the
  // window lapses. Bounded by stuck stacks plus the window, never growing with runs.
  private readonly Dictionary<string, DateTime> _routingReconcileSkip = [];
  // 0.1.53.0: session-qualified ledger keys dropped by the live 24-hour expiry (see
  // PruneReconcileSkip) whose re-attempt has not yet reported back. Lets RecordRoutingReconciled
  // name the retry outcome in the log - a retried move that lands vs one that still does not
  // stick - which is the remaining evidence for the server-side non-stick residual.
  private readonly HashSet<string> _retriedReconcileKeys = new(StringComparer.Ordinal);
  // 0.1.57.0: moves executed in a retainer's session that no probe has been able to grade yet.
  // They are graded on that retainer's NEXT session, when the game has re-sent its pages - the
  // only moment a routing move can be told apart from the client's own optimistic view of it.
  // Naturally bounded: every entry for a retainer is consumed the next time that retainer opens,
  // which every sweep does.
  private readonly List<RoutingMovePending> _routingPendingVerify = [];
  // 0.1.57.0: one chat line per run about moves the game did not keep; the log always carries the
  // full list.
  private bool _routingPersistenceAnnounced;
  // 0.1.44.0: settle-step state. TaskManager steps run on the framework update thread, so the
  // settle gate is a RETRY STEP (false = retried next tick), never a sleeping loop. The internal
  // 6s soft deadline always fires before the 10s step TimeLimitMS, so the abort path is
  // unreachable and a slow load costs one WARN, not the sweep.
  private long _settleDeadline;
  // 0.1.48.0: settle OUTCOME for the session whose steps are running now. WaitRoutingSettled sets
  // it true on a clean settle and false when the 6s soft deadline fires first; the two routing-move
  // entry points (BuildListingStepsNow, RunLapDepositMover) skip their moves on false. Planning
  // moves from an unconfirmed page view is how correctly-placed stock got pulled off its retainer
  // every sweep - the per-move identity check only compares the retainer NAME, which can already
  // read as the new retainer while its pages are still the previous one's. Default true so a path
  // that never ran a settle step keeps today's behavior.
  private bool _routingSessionSettled = true;
  // 0.1.43.0: set the first time per sweep a plan reports bags stock no category rule covers, so
  // the line is logged and announced exactly once no matter how many sessions see the same stock.
  private bool _unroutedBagsAnnounced;
  // t_deb0e274 (2026-09-10): listings whose Listed{slot} confirmation never landed even after one
  // retry - see AddListingSteps. Reported in the done line so a strand is never silent again.
  private int _unconfirmedThisRun;
  // The vendored leg is DEFERRED to the end of the retainer session (see EnqueueVendorLegTrigger):
  // the plan is built with the listings and fired after the sell list closes and the bell menu is back.
  private VendorPlan? _vendorPlan;
  private bool _vendorPlanPlaced;
  private int _vendorPlannedCount;
  // 0.1.15.2: set by the vendor leg's own failure path (StopOnVendorFailure) and read by
  // the close steps. A FAILED vendoring leg halts the sweep ON PURPOSE (the design decision in the related support thread): a failed vendoring action means an unjudged sale is still possible,
  // so nothing further runs until a human looks. The halt is CLEAN - the closing chat line and
  // log line are printed first, then the remaining tasks are discarded without the task
  // manager's timeout abort, which spews "Clearing N remaining tasks because of timeout" and
  // reads like a crash. A trigger with no plan (state-change race) returns false WITHOUT
  // setting this, so a repeat scan of the same retainer does not stop the sweep.
  private bool _vendorStopRequested;
  private string? _vendorStopReason;
  // 0.1.23.0, the Tick NRE: ECommons' legacy TaskManager.Tick calls the step's action and then
  // dereferences CurrentTask for its completion log line. CancelEverything -> _taskManager.Abort()
  // runs INSIDE that invocation and nulls CurrentTask, so Tick's very next line reads
  // CurrentTask.Name on null - the "Object reference not set... at TaskManager.Tick" the stop
  // path logged 3 ms after the 2026-09-07 15:06 halt. The halt therefore does NOT tear the queue
  // down from inside the step: it records the reason, and the per-frame watcher (Draw) performs
  // the Abort/EndArSession on a later frame, when no Tick invocation is on the stack. The NRE was
  // caught by Tick's own catch and the abort still happened - but the fix removes both the
  // exception and the inside-the-iteration teardown.
  private bool _deferredAbortRequested;
  private string? _deferredAbortReason;
  private readonly MissingSellListStallGuard _missingSellListStalls = new();

  // "Pinch only what I just listed" bookkeeping. Which listings qualify is decided from the market
  // CONTAINER since 0.1.6.0 - a slot this run listed into that is still at the placeholder price - and the
  // UI ROW for each is READ off the open sell list (SellListReader/SellListRows). Neither is inferred from
  // container order; that inference was wrong on 5 of 5 measured runs and its safety net re-priced
  // everything, which is the bug this replaced.
  // _expectedRowItems records what each targeted row was observed to hold so the chain can still refuse a
  // row that turns out to hold something else; _newOnlyPendingSlots is every slot still waiting to be
  // priced, and anything left in it when the pass ends means the reading was wrong after all, which is
  // when AutoMarketPinchFallback decides what happens.
  private readonly Dictionary<int, uint> _expectedRowItems = [];
  private readonly Dictionary<int, int> _rowSlots = [];
  private readonly HashSet<int> _newOnlyPendingSlots = [];
  private int _currentPinchRow = -1;

  // Pre-listing Universalis lookups (UniversalisFirst mode)
  private int? _preListPrice;
  private bool _preListDone;

  // Auto Pinch pre-flight (0.1.9.0). One Universalis request per full-row pinch pass decides which rows are
  // worth opening; see AutoMarket/PinchPreflight.cs. A null decision list - request failed, timed out, or was
  // superseded - means every row is walked, which is exactly what every version before this one did.
  private List<PinchDecision>? _preflightDecisions;
  private bool _preflightDone;
  private int _preflightRequestId;
  private CancellationTokenSource? _preflightCts;

  // AllaganMarket flag set (0.1.16.0): the parsed red/yellow verdicts Auto Pinch goes by, built by
  // BuildAllaganFlags at the start of every full-row pass from AllaganMarket's own files (no IPC exists,
  // so the files are the only surface). Null = nothing is flagged and only placeholders walk.
  private AllaganFlagSet? _allaganFlags;


  // Auto-Market value gate + listing order lookup (0.1.11.0). One Universalis request per retainer,
  // fired before the plan is built so the gate can drop below-threshold items and the sort can order
  // the survivors BEFORE the planner hands out the retainer's scarce free market slots. Same shape as
  // the pre-flight lookup: fire, wait with a time limit, apply - and a null result means the gate and
  // the sort both step aside (everything lists, in list order).
  private Dictionary<uint, ItemQuote>? _gateQuotes;
  private bool _gateQuotesDone;
  private int _gateQuotesRequestId;
  private CancellationTokenSource? _gateQuotesCts;
  private bool _gateRetryDone;
  private bool _gateRetryQuotesDone;
  private int _gateRetryRequestId;
  private CancellationTokenSource? _gateRetryCts;

  // Empty-board sale-history fallback (0.1.8.0). The in-game "Compare Prices" path is synchronous and
  // has already failed by the time SetNewPrice runs, so the fallback lookup is fired from there and the
  // step re-runs until it lands. Keyed by item name so one lookup happens per listing, not per retry.
  private string? _historyRequestItem;
  private bool _historyRequestDone;
  private long _historyRequestDeadline;

  /// <summary>
  /// Why Universalis' sale-history fallback last refused to price an item (stale history, no sales,
  /// request failure - set by <see cref="StartSaleHistoryRequest"/>'s completion handler). Consumed by
  /// the "no price to set" chat message so that message only ever appears with the actual reason
  /// Universalis had no answer. Reset with the per-row lookup state.
  /// </summary>
  private string? _lastUniversalisRefusalReason;

  /// <summary>
  /// How long SetNewPrice may spin waiting for the sale-history lookup. Deliberately SHORTER than the
  /// TaskManager's 10 s per-step limit (AbortOnTimeout is on, so overrunning it kills the whole run) and
  /// shorter than the HttpClient's 8 s timeout, so a slow Universalis costs one unpriced listing rather
  /// than the rest of the sweep.
  /// </summary>
  private const int SaleHistoryWaitMs = 6000;

  // AutoRetainer postprocess session
  private string? _arRetainer;
  private long _arStartedAt;
  private const int ArSessionCapMs = 5 * 60 * 1000;

  // 0.2.8.14, the retainer-dialog stall guard (AutoMarket/StallGuard.cs, harness cases 163-169).
  // Every row step waits on a dialog or a price and used to wait out the task manager's hard 10 s
  // limit, which clears the WHOLE remaining chain and leaves the dialog on screen. _stall puts a
  // soft deadline in front of that limit; the recovery below closes what an aborted chain left open
  // before AutoRetainer is handed back.
  private readonly StepStall _stall = new();
  private readonly SweepProgress _sweep = new();
  private DialogRecovery? _recovery;
  private string _recoveryReason = "";
  private bool _recoveryLoud;
  private bool _recoveryReleaseAr;
  private bool _recoveryManualRun;
  private string _recoveryStage = "";
  private long _recoveryMenuDeadline;
  private string _lastStage = "none yet";
  // A run (sweep, Auto-Market, AutoRetainer session) is in flight and has not reached its closing
  // step. A chain that goes idle while this is set ended by timeout/abort, not by finishing.
  private bool _chainOpen;
  // Rows queued this session; the session cap grows with them (see ArSessionCapNow).
  private int _arRowsQueued;
  // The run in flight is a SweepAllRetainers (so _sweep describes it); every other entry point clears this.
  private bool _sweepActive;

  // Error reporting (2026-09-21): circuit breaker around the per-frame Draw below. A Draw that throws on
  // every frame used to abort, log and (with ShowErrorsInChat) print on EVERY frame; now it is stopped after
  // repeated failures (one ER|trip line + one chat notice), retries on its own, and while it is stopped the
  // AutoRetainer postprocess hooks release AutoRetainer untouched instead of starting a session nothing
  // would watch (OnArPostprocessStep / OnArReadyToPostprocess).
  private readonly TelemetryGuard _drawGuard = LalaTelemetry.CreateGuard("automation.draw", "retainer automation");

  public bool IsBusy => _taskManager.IsBusy || _recovery != null;
  public string? ActiveAutoRetainerSession => _arRetainer;

  public MarketAutomation()
    : base("Lazy Market Companion##overlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.AlwaysAutoResize, true)
  {
    _mbHandler = new MarketBoardHandler();
    _mbHandler.NewPriceReceived += MBHandler_NewPriceReceived;
    _universalisPriceProvider = new UniversalisPriceProvider();
    _cachedPricesUseUniversalisDataCenterPrices = Plugin.Configuration.UseUniversalisDataCenterPrices;

    Position = new System.Numerics.Vector2(0, 0);
    IsOpen = true;
    ShowCloseButton = false;
    RespectCloseHotkey = false;
    DisableWindowSounds = true;
    SizeConstraints = new WindowSizeConstraints()
    {
      MaximumSize = new System.Numerics.Vector2(0, 0),
    };

    _taskManager = new TaskManager
    {
      TimeLimitMS = 10000,
      AbortOnTimeout = true
    };

    Svc.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "RetainerSell", RetainerSellPostSetup);

    // 0.1.52.0: the reconciliation ledger survives reloads from disk (see
    // LoadReconcileLedger) - otherwise the first sweep after a reload re-fires every
    // quarantined move at once.
    LoadReconcileLedger();
    AutoMarketService.LoadLiveQuoteMemory();

    if (AutoRetainerIPC.Instance != null)
    {
      AutoRetainerIPC.Instance.OnRetainerPostprocessStep += OnArPostprocessStep;
      AutoRetainerIPC.Instance.OnRetainerReadyToPostprocess += OnArReadyToPostprocess;
    }
  }

  public void Dispose()
  {
    _disposed = true;
    if (AutoRetainerIPC.Instance != null)
    {
      AutoRetainerIPC.Instance.OnRetainerPostprocessStep -= OnArPostprocessStep;
      AutoRetainerIPC.Instance.OnRetainerReadyToPostprocess -= OnArReadyToPostprocess;
    }
    _chainOpen = false;
    _recovery = null;
    _taskManager.Abort();
    EndArSession("plugin unloading");
    CancelPreflightLookup();
    CancelGateLookup();
    CancelUniversalisPriceRequest();
    _universalisPriceProvider.Dispose();
    Svc.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "RetainerSell", RetainerSellPostSetup);
    _mbHandler.NewPriceReceived -= MBHandler_NewPriceReceived;
    _mbHandler.Dispose();
    RemoveTalkAddonListeners();
  }

  // =====================================================================================
  // Draw: overlay buttons + watchdogs
  // =====================================================================================

  public override void Draw()
  {
    if (!_drawGuard.TryEnter())
      return;

    try
    {
      ClearCachedPricesIfUniversalisSettingChanged();
      // 0.1.23.0: the stop-on-failure teardown runs here, OUTSIDE any TaskManager.Tick
      // invocation (a step can no longer abort the queue from inside its own execution).
      // Suppression is lifted first so AutoRetainer is never held longer than this frame.
      if (_deferredAbortRequested)
      {
        _deferredAbortRequested = false;
        var customReason = _deferredAbortReason;
        _deferredAbortReason = null;
        var abortReason = customReason ?? $"vendoring leg failed: {_vendorStopReason}";
        if (_arRetainer != null)
        {
          // 0.2.8.14: the halt is still on purpose, but AutoRetainer is no longer handed back with
          // the sell list or the retainer inventory panel open.
          StartRecovery(abortReason, loud: false, releaseAr: true);
        }
        else if (customReason != null)
        {
          // 0.2.8.38: a manual pinch/sweep whose sell list closed goes through recovery too so
          // sweep-resume tracking and interrupted-sweep reporting stay intact.
          StartRecovery(abortReason, loud: false, releaseAr: false);
        }
        else
        {
          _chainOpen = false;
          _taskManager.Abort();
          AutoRetainerIPC.Suppressed(false);
          RemoveTalkAddonListeners();
          EndArSession(abortReason);
        }
      }
      ArSessionWatchdog();
      // The pinch hotkey is consumed as an edge once per frame (0.2.8.18, ported from upstream
      // Dagobert 0020488611): one press is one fire, a held key does not repeat.
      var pinchKeyPressed = PinchKeyEdge.Consume(
        Plugin.Configuration.EnablePinchKey && Plugin.KeyState[Plugin.Configuration.PinchKey], ref _pinchKeyWasDown);
      DrawForRetainerList(pinchKeyPressed);
      DrawForRetainerSellList(pinchKeyPressed);
    }
    catch (Exception ex)
    {
      _taskManager.Abort();
      // ER| line (rate-limited per fingerprint) instead of an ERR line per frame. The chat line follows
      // the same limit: a repeat of an error already written in full is not printed again.
      if (_drawGuard.Failed(ex) && Plugin.Configuration.ShowErrorsInChat)
        Svc.Chat.PrintError($"[LMC] Error: {ex.Message}");

      RemoveTalkAddonListeners();
      _chainOpen = false;
      _recovery = null;
      EndArSession("exception");
    }
  }

  private void DrawForRetainerList(bool pinchKeyPressed)
  {
    unsafe
    {
      if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerList", out var addon) && GenericHelpers.IsAddonReady(addon))
      {
        if (pinchKeyPressed)
          SweepAllRetainers(Plugin.Configuration.AutoMarketInPinchAllSweep);

        var node = addon->UldManager.NodeList[27];
        if (node == null)
          return;

        var oldSize = ImGuiSetup(addon, "RetainerList", node);
        DrawButtons(OverlayButtonsForRetainerList());
        ImGuiPostSetup(oldSize);
      }
    }
  }

  private void DrawForRetainerSellList(bool pinchKeyPressed)
  {
    unsafe
    {
      if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon))
      {
        if (pinchKeyPressed)
          PinchCurrentRetainer();

        var node = addon->UldManager.NodeList[17];
        if (node == null)
          return;

        var oldSize = ImGuiSetup(addon, "RetainerSellList", node);
        DrawButtons(OverlayButtonsForRetainerSellList());
        ImGuiPostSetup(oldSize);
      }
    }
  }

  /// <summary>
  /// The RetainerList overlay buttons, filtered by each button's visibility setting (issue #12).
  /// An empty selection draws nothing: the in-run Cancel button (DrawButtons) is unaffected.
  /// </summary>
  private (string Label, string Tooltip, Action Run)[] OverlayButtonsForRetainerList()
  {
    var c = Plugin.Configuration;
    var buttons = new List<(string Label, string Tooltip, Action Run)>();
    if (c.ShowAutoPinchOverlayButton)
      buttons.Add(("Auto Pinch", "Re-price every listing on every enabled retainer (match, never undercut).", () => SweepAllRetainers(false)));
    if (c.ShowAutoMarketOverlayButton)
    {
      var tip = c.AutoMarketInPinchAllSweep
        ? "List your always-sell items on every enabled retainer, then price the new listings.\r\nA retainer nothing could be listed on is left alone - use Auto Pinch to re-price existing listings.\r\n(The 'Pinch everything after listing' setting overrides that and re-prices every retainer.)"
        : "Re-price every listing on every enabled retainer ('Include in Auto Market sweep' is off in settings).";
      buttons.Add(("Auto Market", tip, () => SweepAllRetainers(Plugin.Configuration.AutoMarketInPinchAllSweep)));
    }
    if (c.ShowSweepToBagsOverlayButton)
      buttons.Add(("Sweep to Bags", "Move MARKETABLE items that are NOT on the Auto-Market list (the grey marker ones) from retainer inventory into the character's bags for manual review.\r\nItems on the Auto-Market list and unmarketable items are never touched. Stops cleanly when bags are full.\r\nNever runs on its own - only when this button is pressed.", SweepEligibleToBags));
    return buttons.ToArray();
  }

  /// <summary>The RetainerSellList overlay buttons, filtered the same way (issue #12).</summary>
  private (string Label, string Tooltip, Action Run)[] OverlayButtonsForRetainerSellList()
  {
    var c = Plugin.Configuration;
    var buttons = new List<(string Label, string Tooltip, Action Run)>();
    if (c.ShowAutoPinchOverlayButton)
      buttons.Add(("Auto Pinch", "Re-price every listing of this retainer.", PinchCurrentRetainer));
    if (c.ShowAutoMarketOverlayButton)
      buttons.Add(("Auto Market", "List your always-sell items on this retainer, then price the new listings.\r\nIf nothing can be listed, nothing is re-priced - use Auto Pinch for that.", AutoMarketCurrentRetainer));
    return buttons.ToArray();
  }

  private unsafe float ImGuiSetup(AtkUnitBase* addon, string addonName, AtkResNode* node)
  {
    var position = GetNodePosition(node);
    var scale = GetNodeScale(node);
    var size = new Vector2(node->Width, node->Height) * scale;

    // The overlay is laid out from its right edge (pivot 1,0), kept left of the window's header
    // buttons and of the game's own content in the anchor's slot (issue #12), so content wider
    // than the anchor grows left over empty header space, never over the close button.
    var keepClear = KeepClear(addon, node, scale.X);
    var right = OverlayPlacement.RightEdge(position, size, [.. keepClear.Buttons, .. keepClear.Content], scale.X);

    ImGuiHelpers.ForceNextWindowMainViewport();
    ImGuiHelpers.SetNextWindowPosRelativeMainViewport(new System.Numerics.Vector2(right, position.Y), ImGuiCond.None, new System.Numerics.Vector2(1f, 0f));

    var oldSize = ImGui.GetFont().Scale;
    ImGui.GetFont().Scale *= scale.X;
    ImGui.PushFont(ImGui.GetFont());
    ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8f.Scale());
    ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(3f.Scale(), 3f.Scale()));
    ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(0f.Scale(), 0f.Scale()));
    ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f.Scale());
    ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, size);
    _overlay = LalaUiKit.Layout.Overlay.Begin($"###LMCOverlay{node->NodeId}", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoNavFocus
        | ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
    // Window positions include the main viewport's offset; the node boxes are game screen coordinates.
    LogOverlayPlacement(addonName, position.X, position.X + size.X, right, ImGui.GetWindowPos().X - ImGui.GetMainViewport().Pos.X, scale.X, keepClear);

    return oldSize;
  }

  private void ImGuiPostSetup(float oldSize)
  {
    _overlay?.Dispose();
    _overlay = null;
    ImGui.PopStyleVar(5);
    ImGui.GetFont().Scale = oldSize;
    ImGui.PopFont();
  }

  private void DrawButtons(params (string Label, string Tooltip, Action Run)[] buttons)
  {
    MarketChrome.PushFrame(compact: true);
    try
    {
      if (_taskManager.IsBusy)
      {
        var pos = ImGui.GetCursorScreenPos();
        var label = "Running";
        var size = new Vector2(ImGui.CalcTextSize(label).X + 43, ImGui.GetFrameHeight());
        MarketChrome.StatusPill(ImGui.GetWindowDrawList(), pos, size, label, UiState.Running);
        ImGui.Dummy(size);
        ImGui.SameLine();
        var stopLabel = _arRetainer != null ? "Stop (AutoRetainer)" : "Stop";
        if (MarketChrome.StopButton(stopLabel))
          CancelEverything("cancelled by user");
        if (ImGui.IsItemHovered())
          ImGui.SetTooltip("Stops the running automation");
        return;
      }

      for (var i = 0; i < buttons.Length; i++)
      {
        var (label, tooltip, run) = buttons[i];
        if (i > 0) ImGui.SameLine();
        var disabled = label == "Auto Market" && !Plugin.Configuration.AutoMarketEnabled;
        if (disabled) ImGui.BeginDisabled();
        if (MarketChrome.Button(label))
          run();
        if (disabled) ImGui.EndDisabled();
        if (ImGui.IsItemHovered())
          ImGui.SetTooltip(tooltip + "\r\nPlease do not interact with the game while this runs." + (disabled ? "\r\n(Auto-Market is disabled in settings.)" : string.Empty));
      }
    }
    finally
    {
      MarketChrome.PopFrame();
    }
  }

  public void CancelEverything(string reason)
  {
    _chainOpen = false;
    _recovery = null;
    _taskManager.Abort();
    AutoRetainerIPC.Suppressed(false);
    RemoveTalkAddonListeners();
    EndArSession(reason);
  }

  // =====================================================================================
  // Public entry points (buttons, /lmc subcommands)
  // =====================================================================================

  /// <summary>Walk every enabled retainer from the RetainerList: optional auto-market, then pinch.</summary>
  public unsafe void SweepAllRetainers(bool withAutoMarket)
  {
    if (_taskManager.IsBusy)
      return;

    ClearState();
    BeginRun();
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerList", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return;

    AutoRetainerIPC.Suppressed(true);
    Svc.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "Talk", SkipRetainerDialog);
    Svc.AddonLifecycle.RegisterListener(AddonEvent.PostUpdate, "Talk", SkipRetainerDialog);

    var retainerList = new AddonMaster.RetainerList(addon);
    var retainers = retainerList.Retainers;
    var num = retainers.Length;

    if (Plugin.Configuration.EnabledRetainerNames.Contains(Configuration.ALL_DISABLED_SENTINEL))
    {
      Communicator.PrintAllRetainersDisabled();
      AutoRetainerIPC.Suppressed(false);
      RemoveTalkAddonListeners();
      return;
    }

    var allEnabled = Plugin.Configuration.EnabledRetainerNames.Count == 0;
    var doMarket = withAutoMarket && Plugin.Configuration.AutoMarketEnabled;

    // 0.2.8.14: a sweep that was interrupted inside the resume window runs only the retainers that
    // did not finish; the ones that did are never re-priced.
    var sweepNames = new List<string>();
    for (var i = 0; i < num; i++)
    {
      var name = retainers[i].Name;
      if (allEnabled || Plugin.Configuration.EnabledRetainerNames.Contains(name))
        sweepNames.Add(name);
    }
    var resumedPast = _sweep.Begin(sweepNames, Environment.TickCount64);
    _sweepActive = true;
    if (resumedPast.Count > 0)
    {
      var resumeLine = $"resuming the interrupted sweep: skipping {resumedPast.Count} retainer(s) that already finished ({string.Join(", ", resumedPast)}); running {_sweep.Planned.Count} remaining";
      Svc.Log.Information($"[LMC] {resumeLine}");
      Communicator.PrintInfo(resumeLine);
    }

    for (var i = 0; i < num; i++)
    {
      var retainerName = retainers[i].Name;
      if (!allEnabled && !Plugin.Configuration.EnabledRetainerNames.Contains(retainerName))
      {
        Svc.Log.Debug($"[LMC] skipping retainer '{retainerName}' (excluded by configuration)");
        continue;
      }
      if (resumedPast.Contains(retainerName))
        continue;
      EnqueueSingleRetainer(i, doMarket, retainerName);
    }
    _chainOpen = true;

    // 0.1.42.0, final deposit lap (fixes "mostly just filled up my bags", the related support thread):
    // After the last retainer's Auto-Market session, deposit any remaining routed stock stranded in bags.
    // The candidate list is built here because retainers is an ECommons AddonMaster array whose element
    // type has no nameable nested type here - var at the call site avoids inventing one.
    if (doMarket && Plugin.Configuration.CategoryRetainerRules.Count > 0)
    {
      var lapRetainers = new List<(int Index, string Name)>();
      for (var lapI = 0; lapI < num; lapI++)
      {
        if (!allEnabled && !Plugin.Configuration.EnabledRetainerNames.Contains(retainers[lapI].Name))
          continue;
        lapRetainers.Add((lapI, retainers[lapI].Name));
      }
      EnqueueFinalDepositLap(lapRetainers);
    }

    _taskManager.Enqueue(RemoveTalkAddonListeners);
    _taskManager.Enqueue(AnnounceRunDone, "AnnounceSweepDone");
    _taskManager.Enqueue(() => { _sweep.Complete(); _sweepActive = false; return true; }, "SweepComplete");
    _taskManager.Enqueue(() => AutoRetainerIPC.Suppressed(false));
  }

  /// <summary>
  /// 0.1.62.0: manual-only button. Walk every enabled retainer and move marketable items that
  /// are NOT on the Auto-Market list (the markers' grey state - nothing automated looks after
  /// them) into the character's bags for review. Never scheduled, never hooked to AutoRetainer,
  /// never started by anything other than the RetainerList overlay button.
  /// 0.1.63.0: the target set is corrected. 0.1.62.0 pulled enrolled Auto-Market stock instead;
  /// with a full market board that is the entire sell backlog, and the routing mover deposited
  /// every bit of it straight back on the next session.
  /// </summary>
  public unsafe void SweepEligibleToBags()
  {
    if (_taskManager.IsBusy)
      return;

    ClearState();
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerList", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return;

    AutoRetainerIPC.Suppressed(true);
    Svc.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "Talk", SkipRetainerDialog);
    Svc.AddonLifecycle.RegisterListener(AddonEvent.PostUpdate, "Talk", SkipRetainerDialog);

    var retainerList = new AddonMaster.RetainerList(addon);
    var retainers = retainerList.Retainers;
    var num = retainers.Length;

    if (Plugin.Configuration.EnabledRetainerNames.Contains(Configuration.ALL_DISABLED_SENTINEL))
    {
      Communicator.PrintAllRetainersDisabled();
      AutoRetainerIPC.Suppressed(false);
      RemoveTalkAddonListeners();
      return;
    }

    var allEnabled = Plugin.Configuration.EnabledRetainerNames.Count == 0;
    var visited = 0;
    for (var i = 0; i < num; i++)
    {
      var retainerName = retainers[i].Name;
      if (!allEnabled && !Plugin.Configuration.EnabledRetainerNames.Contains(retainerName))
      {
        Svc.Log.Debug($"[LMC] review sweep: skipping retainer '{retainerName}' (excluded by configuration)");
        continue;
      }
      EnqueueSingleReviewRetainer(i, retainerName);
      visited++;
    }

    if (visited == 0)
      Communicator.PrintInfo("review sweep: no enabled retainers to visit");

    _chainOpen = true;
    _taskManager.Enqueue(RemoveTalkAddonListeners);
    _taskManager.Enqueue(AnnounceReviewSweepDone, "AnnounceReviewSweepDone");
    _taskManager.Enqueue(() => AutoRetainerIPC.Suppressed(false));
  }

  private void EnqueueSingleReviewRetainer(int index, string retainerName)
  {
    _taskManager.Enqueue(() => ClickRetainer(index), $"ReviewClickRetainer{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(ClickSellItems, $"ReviewClickSellItems{index}");
    _taskManager.DelayNext(500);
    _taskManager.Enqueue(() => WaitRoutingSettled(retainerName), $"ReviewSettle{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(() => RunReviewSweepMover(retainerName), $"ReviewMover{index}");
    _taskManager.DelayNext(500);
    _taskManager.Enqueue(CloseRetainerSellList, $"ReviewCloseSellList{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(CloseRetainer, $"ReviewCloseRetainer{index}");
    _taskManager.DelayNext(100);
  }

  /// <summary>
  /// Plan and execute one retainer's review-sweep moves. Eligible = marketable (Item-sheet test,
  /// same as the markers' grey state) AND not an enabled Auto-Market entry for that item+quality.
  /// Enrolled stock and market-board listings are never candidates - listings live in the
  /// RetainerMarket container, which the snapshot never reads. Stops scheduling further moves
  /// once bags report no free slots.
  /// </summary>
  private unsafe bool? RunReviewSweepMover(string retainerName)
  {
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return false;

    if (!_routingSessionSettled)
    {
      Svc.Log.Warning($"[LMC] review sweep: {retainerName} session never settled - moves skipped");
      return true;
    }

    var enrolled = AutoMarketService.BuildEnabledRules()
      .Select(r => (r.ItemId, r.HQ))
      .ToList();
    var freeBags = AutoMarketService.CountFreeBagSlots();
    var stock = AutoMarketService.SnapshotStock();
    var plan = ReviewSweep.Plan(stock, enrolled, AutoMarketService.MarketableItemIds(stock), freeBags, retainerName);

    foreach (var note in plan.Notes)
      Svc.Log.Information($"[LMC] {note}");

    _reviewSkippedEnrolled += plan.Skipped.Count(s => s.Reason == "on Auto-Market list");
    _reviewSkippedIneligible += plan.Skipped.Count(s => s.Reason == "not marketable");
    _reviewLeftForSpace += plan.Skipped.Count(s => s.Reason == "bags full");
    if (plan.StoppedForSpace)
      _reviewBagsFull = true;

    Svc.Log.Information($"[LMC] review sweep plan on {retainerName}: {ReviewSweep.Summarize(plan)} (free bags={freeBags})");

    foreach (var op in plan.Ops)
    {
      var move = new RoutingMoveOp(MoveLeg.RetainerToBags, op.SrcContainer, op.SrcSlot, op.ItemId, op.HQ)
      {
        SessionRetainer = retainerName,
        MappedRetainer = retainerName,
        CategoryId = 0,
      };
      if (AutoMarketService.ExecuteRoutingMove(move, out var rc))
      {
        _reviewMovedOk++;
        var name = ItemNameResolver.GetItemName(op.ItemId) + (op.HQ ? " (HQ)" : "");
        _reviewMovedLines.Add($"{retainerName}: {name} x{op.Quantity}");
        Svc.Log.Information($"[LMC] review sweep: OK pulled to bags: {name} x{op.Quantity} from {AutoMarketService.NameOfContainer((InventoryType)op.SrcContainer)}#{op.SrcSlot} on {retainerName}");
      }
      else
      {
        _reviewMovedFail++;
        if (rc == -2)
        {
          _reviewBagsFull = true;
          _reviewLeftForSpace++;
        }
        Svc.Log.Warning($"[LMC] review sweep: FAILED item {op.ItemId}{(op.HQ ? " HQ" : "")} on {retainerName} rc={rc}");
      }
    }

    return true;
  }

  private void AnnounceReviewSweepDone()
  {
    _chainOpen = false;
    var moved = _reviewMovedOk;
    var left = _reviewLeftForSpace;
    var enrolled = _reviewSkippedEnrolled;
    var ineligible = _reviewSkippedIneligible;
    var fail = _reviewMovedFail;
    var spaceNote = _reviewBagsFull ? " Bags were full - remaining marketable stacks left in place." : "";
    var detail = moved > 0 && _reviewMovedLines.Count > 0
      ? " " + string.Join("; ", _reviewMovedLines.Take(12)) + (_reviewMovedLines.Count > 12 ? $" (+{_reviewMovedLines.Count - 12} more)" : "")
      : "";
    var line = $"review sweep: moved {moved} marketable stack(s) to bags (not on the Auto-Market list), left for space {left}, stayed on the Auto-Market list {enrolled}, not marketable {ineligible}, failed {fail}.{spaceNote}{detail}";
    Svc.Log.Information($"[LMC] {line}");
    Communicator.PrintInfo(line);
  }

  /// <summary>Pinch the retainer whose sell list is open.</summary>
  public void PinchCurrentRetainer()
  {
    _mbHandler.PopulateRetainerCache();
    if (_taskManager.IsBusy)
      return;

    ClearState();
    // Same execution order as the sweep's InsertSingleItem path: Insert front-pushes, so inserting rows
    // N-1..0 runs them 0..N-1. Unified onto one helper in 0.1.9.0 so the pre-flight covers all three
    // full-row entry points instead of two of them.
    _chainOpen = true;
    InsertPinchPass();
    _taskManager.Enqueue(() => { _chainOpen = false; return true; }, "PinchDone");
  }

  /// <summary>Auto-market + pinch the retainer whose sell list is open.</summary>
  public void AutoMarketCurrentRetainer()
  {
    _mbHandler.PopulateRetainerCache();
    if (_taskManager.IsBusy)
      return;
    if (!Plugin.Configuration.AutoMarketEnabled)
    {
      Communicator.PrintInfo("Auto-Market is disabled in settings.");
      return;
    }

    ClearState();
    BeginRun();
    _chainOpen = true;
    _taskManager.Enqueue(() => InsertAutoMarketThenPinch(), "AutoMarketCurrent");
    _taskManager.Enqueue(AnnounceRunDone, "AnnounceDone");
  }

  // =====================================================================================
  // Per-retainer chain (sweep)
  // =====================================================================================

  private void EnqueueSingleRetainer(int index, bool withAutoMarket, string retainerName = "")
  {
    // Auto Pinch alone keeps its run-wide price cache: it lists, pulls and vendors nothing.
    if (withAutoMarket)
      _taskManager.Enqueue(() => { BeginRetainerSession(); return true; }, $"RetainerStart{index}");
    _taskManager.Enqueue(() => ClickRetainer(index), $"ClickRetainer{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(ClickSellItems, $"ClickSellItems{index}");
    _taskManager.DelayNext(500);
    // 0.1.44.0: settle before any mover planning - the click that just fired means the pages are
    // mid-swap exactly now. Retry-step semantics; 6s soft deadline inside.
    _taskManager.Enqueue(() => WaitRoutingSettled(retainerName), $"RouteSettle{index}");
    _taskManager.DelayNext(100);
    if (withAutoMarket)
      _taskManager.Enqueue(() => InsertAutoMarketThenPinch(), $"AutoMarket{index}");
    else
      _taskManager.Enqueue(InsertPinchPass, $"EnqueueAllRetainerItems{index}");
    _taskManager.DelayNext(500);
    _taskManager.Enqueue(CloseRetainerSellList, $"CloseRetainerSellList{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(CloseRetainer, $"CloseRetainer{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(() => { _sweep.MarkDone(retainerName); return true; }, $"RetainerDone{index}");
  }

  /// <summary>
  /// 0.1.42.0 (the related support thread, "It tried a lot harder but mostly just filled up my bags"):
  /// Runs a final deposit lap after the last retainer's Auto-Market session. The 2026-09-12 02:32 EDT sweep
  /// pulled 71 stacks to bags but deposited only 16, stranding 55 stacks because stock pulled during later
  /// sessions had no opportunity to deposit into retainers visited earlier. The lap reopens enabled retainers
  /// that have assigned bags stock waiting and runs the mover in deposit-only mode. It never pulls, preventing
  /// newly stranded items and ensuring all routed stock reaches its home retainer in the same sweep.
  /// </summary>
  private void EnqueueFinalDepositLap(List<(int Index, string Name)> lapRetainers)
  {
    if (lapRetainers.Count == 0)
      return;

    _taskManager.Enqueue(() => RunFinalLapGate(lapRetainers), "FinalLapGate");
  }

  private bool? RunFinalLapGate(List<(int Index, string Name)> lapRetainers)
  {
    var names = lapRetainers.Select(r => r.Name).ToList();
    if (!AutoMarketService.HasPendingRoutingDepositsForAny(names, gateQuotes: _gateQuotes))
    {
      Svc.Log.Information("[LMC] routing lap: no pending deposits - skipping the lap");
      return true;
    }

    var candidateSteps = new List<Step>();
    foreach (var (index, name) in lapRetainers)
    {
      var capturedIndex = index;
      var capturedName = name;
      candidateSteps.Add(new Step(() =>
      {
        if (!AutoMarketService.HasPendingRoutingDepositsForAny(new[] { capturedName }, gateQuotes: _gateQuotes))
        {
          Svc.Log.Information($"[LMC] routing lap: {capturedName} has nothing pending - skipped");
          return true;
        }

        var sessionSteps = new List<Step>
        {
          new(() => ClickRetainer(capturedIndex), $"LapClickRetainer_{capturedName}", DelayAfterMs: 100),
          new(ClickSellItems, $"LapClickSellItems_{capturedName}", DelayAfterMs: 500),
          new(() => WaitRoutingSettled(capturedName), $"LapRouteSettle_{capturedName}", DelayAfterMs: 100),
          new(() => RunLapDepositMover(capturedName), $"LapDepositMover_{capturedName}", DelayAfterMs: 500),
          new(CloseRetainerSellList, $"LapCloseSellList_{capturedName}", DelayAfterMs: 100),
          new(CloseRetainer, $"LapCloseRetainer_{capturedName}", DelayAfterMs: 100),
        };
        // 0.1.42.0: reuses InsertSteps (front-insert, reverse order - LegacyTaskManager semantics).
        InsertSteps(sessionSteps);
        return true;
      }, $"LapCandidate_{capturedName}"));
    }
    // 0.1.42.0: reuses InsertSteps (front-insert, reverse order - LegacyTaskManager semantics).
    InsertSteps(candidateSteps);
    return true;
  }

  private unsafe bool? RunLapDepositMover(string retainerName)
  {
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return false;

    // 0.1.47.0: the deposit-only lap runs whether or not this board can list this sweep.
    // Depositing assigned stock into the assigned retainer's own pages is the satisfied state
    // itself (held there, listed or not) and needs no free market slot; the listing plan lists
    // it the session a slot frees. Skipping here stranded pulled stock in the bags whenever the
    // boards were full, which is exactly when organizing matters most.
    // 0.1.48.0: the lap fails closed like the session mover - depositing into a half-open
    // session is the rollback source that re-feeds the shuffle (the move grades rc=0 against the
    // local view and the server rolls it back when the real pages swap in).
    if (!_routingSessionSettled)
    {
      Svc.Log.Warning($"[LMC] routing lap: {retainerName} session never settled - deposits skipped (stock stays in the bags; the next sweep retries)");
      return true;
    }
    // 0.1.50.0: reconcile before planning - drops ledger entries this session's fresh snapshot
    // no longer shows (landed or moved on) and skips stacks an earlier sweep moved OK that are
    // still sitting in place (the move did not stick) instead of re-moving them every sweep.
    // 0.1.57.0: grade the previous session's moves for this retainer BEFORE planning, so a move
    // the game did not keep is already quarantined when this lap's plan is built.
    VerifyRoutingPersistence(retainerName);
    PruneReconcileSkip(retainerName);
    var routingPlan = AutoMarketService.PlanRoutingDepositsOnly(_routingReconcileSkip.Keys, gateQuotes: _gateQuotes);
    foreach (var note in routingPlan.Notes)
      Svc.Log.Information($"[LMC] {note}");

    if (routingPlan.Ops.Count == 0)
    {
      Svc.Log.Information($"[LMC] routing lap: {retainerName} plan came back empty (bags/retainer full or state changed) - skipped");
      return true;
    }

    Svc.Log.Information($"[LMC] routing move plan: {RoutingMove.Summarize(routingPlan.Ops)}: {string.Join(", ", routingPlan.Ops.Select(o => $"in {o.ItemId}{(o.HQ ? " HQ" : "")} @{AutoMarket.AutoMarketService.NameOfContainer((InventoryType)o.SrcContainer)}#{o.SrcSlot} session='{o.SessionRetainer}' mapped='{o.MappedRetainer}' cat={o.CategoryId}"))}");
    var moveSteps = new List<Step>();
    var movedOk = 0;
    var movedFail = 0;
    var okOps = new List<RoutingMoveOp>();
    foreach (var op in routingPlan.Ops)
    {
      var captured = op;
      moveSteps.Add(new Step(() =>
      {
        if (AutoMarketService.ExecuteRoutingMove(captured, out var rc))
        {
          movedOk++;
          okOps.Add(captured);
          Svc.Log.Information($"[LMC] routing move: OK deposited to retainer: item {captured.ItemId}{(captured.HQ ? " HQ" : "")} from container {captured.SrcContainer} slot {captured.SrcSlot}");
        }
        else
        {
          movedFail++;
          Svc.Log.Warning($"[LMC] routing move: FAILED item {captured.ItemId}{(captured.HQ ? " HQ" : "")} container {captured.SrcContainer}#{captured.SrcSlot} rc={rc}; leaving the stack where it is");
        }
        return true;
      }, $"LapRouteMove{captured.SrcSlot}", DelayAfterMs: 250));
    }
    moveSteps.Add(new Step(() =>
    {
      _routingMovedOk += movedOk;
      _routingMovedFail += movedFail;
      RecordRoutingReconciled(okOps);
      if (Plugin.Configuration.ShowAutoMarketMessages && movedOk + movedFail > 0)
        Communicator.PrintInfo($"routing lap: deposited {movedOk} stack(s) into {retainerName}" + (movedFail > 0 ? $", {movedFail} could not move (full or busy)" : string.Empty));
      return true;
    }, "LapRouteMoveSummary", DelayAfterMs: 100));

    InsertSteps(moveSteps);  // 0.1.42.0: InsertSteps verified identical (front-insert, reverse order)
    return true;
  }

  private static unsafe bool? ClickRetainer(int index)
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerList", out var addon) && GenericHelpers.IsAddonReady(addon))
    {
      Communicator.PrintRetainerName(new AddonMaster.RetainerList(addon).Retainers[index].Name);
      ECommons.Automation.Callback.Fire(addon, true, 2, index);
      return true;
    }
    return false;
  }

  /// <summary>
  /// Selects "Sell items in your inventory on the market." from the retainer menu. Matches the
  /// Addon-sheet text (row 2380) so it survives menu reordering; falls back to Dagobert's index 2.
  /// </summary>
  private static unsafe bool? ClickSellItems()
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectString", out var addon) && GenericHelpers.IsAddonReady(addon))
    {
      var menu = new AddonMaster.SelectString(addon);
      var entries = menu.Entries;
      var wanted = Plugin.MenuText(2380);
      var index = -1;
      for (var i = 0; i < entries.Length; i++)
      {
        if (!string.IsNullOrEmpty(wanted) && entries[i].Text.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
        {
          index = i;
          break;
        }
      }
      if (index < 0 && entries.Length > 2)
        index = 2;
      if (index < 0)
        return false;
      entries[index].Select();
      return true;
    }
    return false;
  }

  private static unsafe bool? CloseRetainerSellList()
  {
    // 0.1.26.0: absent = already closed. The vendor leg (inserted ahead of this step) closes the
    // sell list on its way to the bell menu, so the addon is gone by the time this step runs;
    // returning false retried into the time limit and the timeout discarded the session's remaining
    // steps (AR.Announce/Finish), killing the done line that reports the vendored count (the
    // 2026-09-07 18:50 and 21:06 sessions both ended this way after vendoring 5/5 and 1/1).
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon))
    {
      addon->Close(true);
      return true;
    }
    return true;
  }

  private static bool _retainerCloseSent;
  private static int _retainerCloseTicks;
  private static bool _buybackConfirmed;

  private static unsafe bool? CloseRetainer()
  {
    var retainerListReady = GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerList", out var list) && GenericHelpers.IsAddonReady(list);
    var selectYesnoReady = GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out var yesno) && GenericHelpers.IsAddonReady(yesno);
    string? yesnoPrompt = selectYesnoReady ? new AddonMaster.SelectYesno(yesno).Text : null;
    var selectStringReady = GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectString", out var addon) && GenericHelpers.IsAddonReady(addon);

    var action = AutoMarket.RetainerCloseGate.Decide(
      retainerListReady,
      selectYesnoReady,
      yesnoPrompt,
      selectStringReady,
      _retainerCloseSent,
      _retainerCloseTicks,
      _buybackConfirmed,
      BuybackConfirmSheetText());

    switch (action)
    {
      case AutoMarket.RetainerCloseAction.Done:
        _retainerCloseSent = false;
        _retainerCloseTicks = 0;
        _buybackConfirmed = false;
        return true;

      case AutoMarket.RetainerCloseAction.ConfirmBuyback:
        // 0.2.8.30 (design §7): the answer AutoRetainer gives after its own session. Every sweep that
        // vendored something used to stop here and wait for the player. The step keeps running until
        // the retainer list is back; the tick counter re-clicks if the first Yes was dropped.
        Svc.Log.Information($"[LMC] vendor: confirming the buyback warning and leaving the retainer{(_buybackConfirmed ? " (again: it was still up)" : "")}");
        _buybackConfirmed = true;
        _retainerCloseSent = true;
        _retainerCloseTicks = 0;
        new AddonMaster.SelectYesno(yesno).Yes();
        return false;

      case AutoMarket.RetainerCloseAction.CloseMenu:
        _retainerCloseSent = true;
        _retainerCloseTicks = 0;
        addon->Close(true);
        return false;

      case AutoMarket.RetainerCloseAction.Wait:
      default:
        if (_retainerCloseSent)
          _retainerCloseTicks++;
        return false;
    }
  }

  // =====================================================================================
  // Auto-Market chain. Runs as a task while RetainerSellList is open; INSERTS its steps at
  // the front of the queue (reverse order, LegacyTaskManager semantics), then the pinch.
  // =====================================================================================

  private sealed record Step(Func<bool?> Run, string Name, int DelayAfterMs = 0, int TimeLimitMs = 0);

  private void InsertSteps(IReadOnlyList<Step> steps)
  {
    for (var i = steps.Count - 1; i >= 0; i--)
    {
      var s = steps[i];
      if (s.DelayAfterMs > 0)
        _taskManager.InsertDelayNext(s.DelayAfterMs);
      if (s.TimeLimitMs > 0)
        _taskManager.Insert(s.Run, s.TimeLimitMs, false, s.Name);
      else
        _taskManager.Insert(s.Run, s.Name);
    }
  }

  private unsafe bool? InsertAutoMarketThenPinch()
  {
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return false;
    if (!AutoMarketService.IsMarketContainerLoaded())
      return false;

    _inAutoMarketSession = true;
    _listedThisRetainer.Clear();
    _placeholderSlotsThisRetainer.Clear();
    _expectedRowItems.Clear();
    _rowSlots.Clear();
    _newOnlyPendingSlots.Clear();
    _postPinchPulls.Clear();
    var steps = new List<Step>();

    // 0.1.44.0: settle gate for the non-sweep entry points (the manual current-retainer button
    // and the AutoRetainer postprocess hook, which arrive mid-session with the retainer already
    // active - settled or not). The sweep path settles earlier in its own chain; this is the
    // belt to that braces for every path that reaches the mover.
    steps.Add(new Step(() => WaitRoutingSettled(_arRetainer ?? AutoMarketService.CurrentRetainerName()), "RouteSettle"));

    if (Plugin.Configuration.AutoMarketEnabled)
    {
      // 0.1.11.0: when the value gate or a data-backed listing order is on, fetch the quotes FIRST so
      // BuildPlan can drop below-threshold items and order the survivors before any slot is claimed.
      // Both steps no-op (done immediately) when neither feature is on, keeping the old byte-for-byte
      // behaviour for configs that never touch them.
      var gateNeeded = Plugin.Configuration.AutoMarketValueGateEnabled
                       || Plugin.Configuration.AutoMarketSortMode != MarketSortMode.ListOrder;
      steps.Add(new Step(() => { StartGateLookup(gateNeeded); return true; }, "GateLookup"));
      // 0.1.19.0: 25 s. The 10 s window assumed Universalis answers the gate's one request in
      // under 10 s; on 2026-09-07 the (then 243-id) request 504'd at the gateway on 9 of 10
      // sweeps, GateWait expired, BuildPlan ran with null quotes, and the gate listed
      // below-threshold stock blind while announcing "every item is above the threshold" - the
      // 1-gil listings. The fetch is now stocked-only and chunked (GetRuleQuotes), and this wait
      // covers a slow Universalis day instead of silently blindfolding the gate.
      steps.Add(new Step(() => _gateQuotesDone, "GateWait", TimeLimitMs: 25000));
      steps.Add(new Step(() => BuildListingStepsNow(steps), "BuildPlan"));
    }

    // Pinch afterwards, and how much of the retainer that covers is the ONE decision in
    // AutoMarket/PinchScope.cs - see its remarks for why it is no longer an inline condition.
    // "All" reuses the original per-row chain; "new only" prices just the slots we filled; and a retainer
    // this run listed nothing into is left completely alone (Testing, 2026-09-05: the full retainers "didn't
    // need auto-market b/c they were full. and so it re-pinched all of their items").
    steps.Add(new Step(() =>
    {
      // 0.1.38.0 / 0.2.8.34 (LIFO): Insert() pushes to index 0, so the LAST Insert() call runs FIRST.
      // PostPinchFinalize is inserted FIRST so it runs strictly AFTER the pinch pass (while
      // RetainerSellList is still open), executes any post-Compare-Prices pulls non-blockingly,
      // builds the vendor plan from a fresh stock snapshot that includes those pulled stacks, and
      // then inserts VendorLeg ahead of CloseRetainerSellList.
      _taskManager.Insert(PostPinchFinalize, "PostPinchFinalize");

      switch (PinchScope.Decide(Plugin.Configuration.AutoMarketPinchAllAfter, _listedThisRetainer.Count))
      {
        case PinchAfterMarket.FullRePass:
          InsertPinchPass();
          break;
        case PinchAfterMarket.NewListingsOnly:
          InsertPinchForNewListings();
          break;
        default:
          Svc.Log.Information("[LMC] pinch: nothing was listed on this retainer, leaving its listings alone");
          break;
      }
      return true;
    }, "PinchAfterMarket", DelayAfterMs: 0));

    InsertSteps(steps);
    return true;
  }

  /// <summary>
  /// Runs right after the pinch pass while RetainerSellList is still open (0.2.8.34). Withdraws
  /// any listing rejected by <see cref="PostCompareGate"/> during SetNewPrice, adds vendor-eligible
  /// rules to <see cref="AutoMarketService.HeldBackRules"/>, and then plans &amp; triggers the
  /// retainer vendor leg against a fresh stock snapshot.
  /// </summary>
  private bool? PostPinchFinalize()
  {
    if (_postPinchPulls.Count == 0)
      return FinalizeVendorLegNow();

    var pending = _postPinchPulls.ToList();
    _postPinchPulls.Clear();

    var pullSteps = new List<Step>();
    var refused = new List<PullOp>();

    foreach (var item in pending)
    {
      // The destination was reserved in SetNewPrice, before the price update was cancelled.
      var pullOp = new PullOp(item.Slot, item.ItemId, item.HQ, item.Quantity, item.OldPrice, item.Target);
      var capturedItem = item;
      AddPullSteps(
        pullSteps,
        pullOp,
        $"post-compare gate ({capturedItem.Reason})",
        onAccepted: () =>
        {
          if (capturedItem.VendorAfterPull && capturedItem.Rule != null)
            AutoMarketService.AddPostPinchVendorRule(capturedItem.Rule);
        },
        onFailed: () => refused.Add(pullOp));
    }

    // Brief settle delay before the first withdrawal so RetainerSell's cancel/close packet completes
    // cleanly in FullRePass mode (NewListingsOnly already waits 1000ms before VerifyNewListingsPriced).
    pullSteps.Insert(0, new Step(() => true, "PostPinchPullSettle", DelayAfterMs: 250));
    // A refused pull was judged with its price update already cancelled: price what is still a placeholder.
    pullSteps.Add(new Step(() => RepriceRefusedPulls(refused), "RepriceRefusedPulls"));
    pullSteps.Add(new Step(FinalizeVendorLegNow, "FinalizeVendorLeg"));
    InsertSteps(pullSteps);
    return true;
  }

  /// <summary>
  /// Runs after the post-compare pulls. A listing whose pull the game refused and that is still at a
  /// placeholder goes through the price chain once more, with pulling off for its slot.
  /// </summary>
  private bool? RepriceRefusedPulls(IReadOnlyList<PullOp> refused)
  {
    if (refused.Count == 0)
      return true;

    var market = AutoMarketService.SnapshotMarket();
    var stuck = RefusedPull.StillPlaceholder(refused, market, RefusedPullPrice, Plugin.Configuration.AutoMarketPlaceholderPrice);
    if (stuck.Count == 0)
      return true;

    var sellRows = SellListReader.Read(market);
    _rowSlots.Clear();
    foreach (var r in sellRows)
      if (r.Slot != MarketRowMap.NoRow)
        _rowSlots[r.Row] = r.Slot;
    _expectedRowItems.Clear();

    var targets = RefusedPull.Rows(stuck, sellRows, market);
    foreach (var (row, op) in targets)
    {
      _expectedRowItems[row] = op.ItemId;
      _noPullSlots.Add(op.Slot);
    }

    // Insert front-pushes: the last check goes in first so it runs after the rows, after a short wait
    // for the written price to reach the market container.
    _taskManager.Insert(() => WarnRefusedPullsStillPlaceholder(refused), "RefusedPullCheck");
    _taskManager.InsertDelayNext(1000);
    foreach (var (row, _) in targets.OrderByDescending(t => t.Row))
      InsertSingleItem(row);
    return true;
  }

  private bool? WarnRefusedPullsStillPlaceholder(IReadOnlyList<PullOp> refused)
  {
    // The rows this re-price expected must not veto the next retainer's pass.
    _expectedRowItems.Clear();
    _rowSlots.Clear();

    var market = AutoMarketService.SnapshotMarket();
    foreach (var op in RefusedPull.StillPlaceholder(refused, market, RefusedPullPrice, Plugin.Configuration.AutoMarketPlaceholderPrice))
      Svc.Log.Warning($"[LMC] pull: market#{op.Slot} item {op.ItemId}{(op.HQ ? " HQ" : "")} x{op.Quantity} could not be pulled or re-priced; it is still listed at the placeholder price");
    return true;
  }

  private static long RefusedPullPrice(int slot)
    => (long)Math.Min(AutoMarketService.MarketPrice(slot), long.MaxValue);

  private bool? FinalizeVendorLegNow()
  {
    BuildVendoringSteps();
    if (_vendorPlanPlaced)
      EnqueueVendorLegTrigger();
    return true;
  }

  /// <summary>
  /// The full-row pinch pass - every row of the open sell list - minus the rows a Universalis pre-flight can
  /// show do not need pricing. This is Auto Pinch itself, and the "pinch everything after listing" path.
  ///
  /// WHY (the 2026-09-06 11:26-11:36 test sweep): of 39 existing listings re-priced, 17 came out at EXACTLY
  /// the price they already had and 3 moved by a rounding error, at a median 10.5 s per row. Those listings are already the cheapest on the data centre for those items and "Match Self" is off, so the matched price IS the
  /// price already on the listing. One multi-item Universalis request can see that before any context menu
  /// opens.
  ///
  /// WHAT THIS IS NOT: it is a prediction of what the pricing pass would do, and the pricing pass reads the
  /// in-game Compare Prices window, not Universalis. So every uncertainty walks the row - no data, stale
  /// data, an unreadable row, a request that fails or times out, or the feature being off. A needless walk
  /// costs ten seconds; a wrong skip leaves a listing overpriced until the next sweep.
  /// </summary>
  private bool? InsertPinchPass()
  {
    var rowCount = SellListRowCount();
    if (rowCount < 0)
      return false;

    if (!Plugin.Configuration.AutoPinchPreflightEnabled)
      return EnqueueAllRetainerItems(InsertSingleItem, true);

    var rows = BuildPreflightRows();
    if (rows.Count == 0)
    {
      Svc.Log.Information($"[LMC] pinch pre-flight: the sell list or market container could not be read, walking all {rowCount} row(s)");
      return EnqueueAllRetainerItems(InsertSingleItem, true);
    }

    // AllaganMarket's verdicts, read fresh every pass. Built on the framework thread before the lookup
    // task starts - a ~100 KB CSV read, once per pass, not per row.
    _allaganFlags = BuildAllaganFlags();
    if (_allaganFlags == null)
      Svc.Log.Warning("[LMC] pinch pre-flight: AllaganMarket's data is unavailable, so nothing is flagged and only placeholder-priced listings will be re-priced");

    // Same three-step shape as the pre-listing lookup: fire the request, wait for it with a time limit,
    // then insert the rows that survived. The wait step does not abort the run on timeout - the apply step
    // sees no decisions and walks everything.
    InsertSteps([
      new Step(() => { StartPreflightLookup(rows); return true; }, "PinchPreflightLookup"),
      new Step(() => _preflightDone, "PinchPreflightWait", TimeLimitMs: 10000),
      new Step(() => { ApplyPreflight(rowCount); return true; }, "PinchPreflightApply"),
    ]);
    return true;
  }

  /// <summary>
  /// Every sell-list row with what the game says it holds and what it is priced at right now. Both readings
  /// are the ones the new-only pass already relies on: the row/slot pairing off the addon
  /// (<see cref="SellListReader"/>) and the price off the market container
  /// (<see cref="AutoMarketService.MarketPricesBySlot"/>). A row whose slot could not be read comes back
  /// with item 0 and price 0, which the pre-flight treats as "walk it".
  /// </summary>
  private List<PinchRow> BuildPreflightRows()
  {
    var market = AutoMarketService.SnapshotMarket();
    if (market.Count == 0)
      return [];

    var prices = AutoMarketService.MarketPricesBySlot();
    if (prices.Count == 0)
      return [];

    var sellRows = SellListReader.Read(market);
    if (sellRows.Count == 0)
      return [];

    var placeholder = (long)Math.Max(Plugin.Configuration.AutoMarketPlaceholderPrice, 1);
    var rows = new List<PinchRow>(sellRows.Count);
    _rowSlots.Clear();

    foreach (var row in sellRows)
    {
      if (row.Slot != MarketRowMap.NoRow)
        _rowSlots[row.Row] = row.Slot;
      var slotInfo = row.Slot == MarketRowMap.NoRow ? null : market.FirstOrDefault(m => m.Slot == row.Slot);
      var itemId = slotInfo?.ItemId ?? 0u;
      var hq = slotInfo?.HQ ?? false;
      var qty = slotInfo?.Quantity ?? 1;
      long current = 0;
      if (row.Slot != MarketRowMap.NoRow && prices.TryGetValue(row.Slot, out var priced))
        current = (long)Math.Min(priced, long.MaxValue);

      var justListedPlaceholder = row.Slot != MarketRowMap.NoRow
        && _placeholderSlotsThisRetainer.Contains(row.Slot);
      var isPlaceholder = justListedPlaceholder || PlaceholderPrice.IsPlaceholder(current, qty, placeholder);
      rows.Add(new PinchRow(row.Row, row.Slot, itemId, hq, current, isPlaceholder));
    }

    return rows;
  }

  /// <summary>
  /// AllaganMarket's verdicts for the player's home world, parsed from its own files at the start of
  /// every pass: MarketPriceCache.csv (the prices its overlay colours from) and AllaganMarket.json
  /// (UndercutBy, ItemUpdatePeriod, UndercutComparison). AllaganMarket exposes no IPC, so these files
  /// are the only way to go by its flags - a format change there breaks this silently, and the
  /// changelog says so. A missing or unreadable file reads as an EMPTY flag set: nothing is flagged,
  /// and the pass walks nothing but placeholder-priced new listings. That is the honest failure mode
  /// of the flags-only rule - LMC now depends on AllaganMarket being installed and having data.
  /// </summary>
  private AllaganFlagSet? BuildAllaganFlags()
  {
    try
    {
      // Dalamud API 15: the local character's home world lives on IPlayerState via the object table
      // (IClientState no longer exposes LocalPlayer). Same reading the sibling plugins use.
      var worldId = Svc.Objects.LocalPlayer?.HomeWorld.RowId ?? 0;
      if (worldId == 0)
        return null;

      // Dalamud stores AllaganMarket's main config at <pluginConfigs>/AllaganMarket.json while its
      // CSV price cache lives in <pluginConfigs>/AllaganMarket/MarketPriceCache.csv (0.2.8.34).
      var pluginConfigsRoot = Path.GetFullPath(Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, ".."));
      var dir = Path.Combine(pluginConfigsRoot, "AllaganMarket");
      var cachePath = Path.Combine(dir, AllaganMarketFlags.CacheFileName);
      var cacheCsv = File.Exists(cachePath) ? File.ReadAllText(cachePath) : string.Empty;
      var settingsPath = AllaganMarketFlags.ResolveSettingsPath(pluginConfigsRoot);
      var settingsJson = settingsPath != null ? File.ReadAllText(settingsPath) : null;

      var set = AllaganMarketFlags.Parse(cacheCsv, settingsJson, worldId, DateTime.Now);
      Svc.Log.Debug($"[LMC] allagan flags: {set.EntryCount} cache entr(ies) for world {worldId} (settings: {settingsPath ?? "default"})");
      return set;
    }
    catch (Exception ex)
    {
      Svc.Log.Warning(ex, "[LMC] allagan flags: could not read AllaganMarket's data; nothing is flagged this pass");
      return null;
    }
  }

  private void StartPreflightLookup(IReadOnlyList<PinchRow> rows)
  {
    _preflightDecisions = null;
    _preflightDone = false;

    var itemIds = rows.Where(r => r.ItemId != 0).Select(r => r.ItemId).Distinct().ToList();
    if (itemIds.Count == 0)
    {
      _preflightDone = true;
      return;
    }

    var options = new PinchPreflightOptions(Plugin.Configuration.AutoPinchPreflightEnabled);

    var snapshot = rows.ToList();
    var requestId = ++_preflightRequestId;
    _preflightCts?.Cancel();
    _preflightCts?.Dispose();
    _preflightCts = new CancellationTokenSource();
    var token = _preflightCts.Token;

    _ = Task.Run(async () =>
    {
      List<PinchDecision>? decisions = null;
      try
      {
        // 0.1.16.0: the verdict comes from AllaganMarket's flags alone. Universalis is no longer asked
        // here at all - the old prediction round-trip (up to the 10 s wait) bought a candidate that the
        // flags rule never reads, so the pass starts walking flagged rows immediately instead.
        decisions = PinchPreflight.Decide(snapshot, new Dictionary<uint, ItemQuote>(), options,
          DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _allaganFlags, ApplyItemPriceLimitsById);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
      catch (Exception ex) { Svc.Log.Warning(ex, "[LMC] pinch pre-flight failed; the pass will walk nothing but placeholders"); }

      await Svc.Framework.RunOnFrameworkThread(() =>
      {
        if (_disposed || requestId != _preflightRequestId) return;
        _preflightDecisions = decisions;
        _preflightDone = true;
      });
    }, token);
  }

  /// <summary>
  /// Queue the rows the pre-flight kept. The INFO line here is deliberately greppable: it is how this
  /// feature is graded from the client log afterwards, against a pre-fix slice as a control.
  /// </summary>
  private void ApplyPreflight(int rowCount)
  {
    var decisions = _preflightDecisions;
    _preflightDecisions = null;
    _preflightDone = false;

    if (decisions == null || decisions.Count == 0)
    {
      Svc.Log.Information($"[LMC] pinch pre-flight: no flag data, walking all {rowCount} row(s)");
      EnqueueAllRetainerItems(InsertSingleItem, true);
      return;
    }

    Svc.Log.Information($"[LMC] {PinchPreflight.Summarize(decisions)}");

    foreach (var decision in decisions.Where(d => d.Verdict != PinchVerdict.Walk))
      Svc.Log.Debug($"[LMC] pinch pre-flight: skipping row {decision.Row.Row} (slot #{decision.Row.Slot}, item {decision.Row.ItemId}) priced {decision.Row.CurrentPrice} - {decision.Reason}");

    // Insert front-pushes, so the highest row goes in first and the rows are priced lowest-first.
    foreach (var decision in decisions.Where(d => d.Verdict == PinchVerdict.Walk).OrderByDescending(d => d.Row.Row))
      InsertSingleItem(decision.Row.Row);
  }

  /// <summary>
  /// Price ONLY the slots this run just filled, instead of walking the whole retainer.
  ///
  /// TWO QUESTIONS, TWO SOURCES. "Which listings are mine to price?" is answered by the market CONTAINER;
  /// "which UI row is each one on?" is answered by the addon's own per-row slot reading. Neither answer
  /// involves the order of the sell list, and the first involves no text at all.
  ///
  ///   1. <see cref="SellListRows.ScanPlaceholders"/> - a slot qualifies only if this run listed into it AND
  ///      it is still sitting at the Auto-Market placeholder price (999,999,999 gil by default), read back
  ///      through <see cref="AutoMarketService.MarketPricesBySlot"/>
  ///      (<c>InventoryManager.GetRetainerMarketPrice</c>). The standing instruction from testing, 2026-09-05: "there has to
  ///      be a way to see what my listings are and select the one with the WILDLY INFLATED PRICE." A listing made by hand is never at that price, so it is not reachable by this pass at all - which is a
  ///      STRONGER guarantee than the name comparison it replaces, because it is a number from the game
  ///      rather than a string from a UI label.
  ///   2. <see cref="SellListRows.MatchBySlot"/> - the row for each target slot, from
  ///      <c>AtkValues[15 + 13n]</c> (see <see cref="SellListReader"/>). This is the part of 0.1.5.0 that
  ///      worked: on the 20:37:48 run it found the row for the new listing correctly.
  ///
  /// WHAT WENT WRONG IN 0.1.5.0, and why the name is no longer load-bearing: the cross-check ran over EVERY
  /// row that had a readable name, and vetoed the whole batch on the first disagreement. At 20:37:48 the
  /// listing for slot #10 was identified correctly and thrown away anyway, because row 0 - a row nobody was
  /// pricing - carried a clipped label ("Snow Cotton Ushanka of Scouting" resolving to "Snow Cotton") that
  /// disagreed with the container. The name is now a corroborator on the rows being priced only, and a name
  /// that cannot be pinned to exactly one item reads as unknown rather than as a different item
  /// (see <see cref="ItemNameMatch"/>).
  ///
  /// The three 0.1.3.0 guards all stay - they are why a stranger's listing has never been re-priced:
  ///   1. here, before any click: every target slot must be matched to a row, all-or-nothing;
  ///   2. per row, once the game has the item open (see <see cref="DelayMarketBoard"/>): the item actually in
  ///      the dialog must be the item that row was observed to hold, or that row is abandoned unpriced;
  ///   3. at the end (see <see cref="VerifyNewListingsPriced"/>): any target slot that never got as far as
  ///      step 2 hands over to <see cref="Configuration.AutoMarketPinchFallback"/>.
  /// </summary>
  private void InsertPinchForNewListings()
  {
    _expectedRowItems.Clear();
    _rowSlots.Clear();
    _newOnlyPendingSlots.Clear();

    // Fixed-price listings are already at their final price; the match pass has nothing to do for them.
    var pending = _listedThisRetainer.Where(o => o.FixedPrice <= 0).ToList();
    if (pending.Count == 0)
    {
      Svc.Log.Information("[LMC] pinch new-only: every new listing has a fixed price, nothing to match");
      return;
    }

    var market = AutoMarketService.SnapshotMarket();
    var placeholder = (ulong)Math.Max(Plugin.Configuration.AutoMarketPlaceholderPrice, 1);

    // STEP 1 - which of these listings still need a price? Straight off the market container: no item names,
    // no sell-list order, no UI text of any kind. A slot the user priced themselves is not at the
    // placeholder, so it is not selectable here however anything else reads.
    var prices = AutoMarketService.MarketPricesBySlot();
    if (prices.Count == 0)
    {
      Svc.Log.Warning("[LMC] pinch new-only: the market container's prices could not be read");
      RunFallback(pending, [], market, "the retainer's listing prices could not be read");
      return;
    }

    var quantitiesBySlot = market.Where(m => m.ItemId != 0).ToDictionary(m => m.Slot, m => m.Quantity);
    var scan = SellListRows.ScanPlaceholders(pending.Select(o => (o.TargetSlot, o.ItemId)), prices, placeholder, quantitiesBySlot);

    if (scan.AlreadyPriced.Count > 0)
      Svc.Log.Information($"[LMC] pinch new-only: slot(s) {string.Join(", ", scan.AlreadyPriced.Select(s => "#" + s))} already carry a real price; nothing to do for them");
    if (scan.Foreign.Count > 0)
      Svc.Log.Information($"[LMC] pinch new-only: slot(s) {string.Join(", ", scan.Foreign.Select(s => "#" + s))} are at the placeholder price but were not listed by this run; leaving them alone");

    if (scan.Targets.Count == 0)
    {
      // Every listing this run made is already priced. Nothing to do, and specifically NOT a reason to
      // re-price the retainer: there is no listing stranded at the placeholder to rescue.
      Svc.Log.Information($"[LMC] pinch new-only: all {pending.Count} new listing(s) already carry a real price, nothing to re-price");
      return;
    }

    var targetOps = pending.Where(o => scan.Targets.Any(t => t.Slot == o.TargetSlot)).ToList();
    var listed = scan.Targets;

    // STEP 2 - which UI row is each target on? The market snapshot goes into the reader so a clipped row
    // label is recognised as unreadable instead of being reported as some shorter item it happens to contain.
    var sellRows = SellListReader.Read(market);

    if (sellRows.Count == 0)
    {
      Svc.Log.Warning("[LMC] pinch new-only: the sell list could not be read at all");
      RunFallback(targetOps, sellRows, market, "the sell list could not be read");
      return;
    }

    // Necessary condition kept from 0.1.3.0: one row per occupied slot. It never caught the ordering bug
    // (20 rows == 20 slots every time), but a list showing a different number of rows than the container
    // holds means we are not looking at what we think we are, and nothing below should be trusted.
    if (!MarketRowMap.RowCountAgrees(market, sellRows.Count))
    {
      Svc.Log.Warning($"[LMC] pinch new-only: sell list shows {sellRows.Count} row(s) but {MarketRowMap.OccupiedCount(market)} market slot(s) are occupied");
      RunFallback(targetOps, sellRows, market, $"the sell list shows {sellRows.Count} rows for {MarketRowMap.OccupiedCount(market)} listings");
      return;
    }

    List<RowMatch>? matches;
    string? failure;
    if (SellListRows.HasSlotReadings(sellRows))
    {
      matches = SellListRows.MatchBySlot(sellRows, market, listed, out failure);
    }
    else
    {
      // No slot reading available: fall back to identifying rows by the name they display. Only rows the
      // client has actually rendered carry a name (the list virtualises), so this can legitimately fail on a
      // long list - which is what the fallback policy is for.
      Svc.Log.Warning("[LMC] pinch new-only: the sell list reported no slot for any row; matching by item name instead");
      matches = SellListRows.MatchByName(sellRows, listed, Math.Max(Plugin.Configuration.AutoMarketPlaceholderPrice, 1), out failure, quantitiesBySlot);
    }

    if (matches == null)
    {
      Svc.Log.Warning($"[LMC] pinch new-only: could not identify the row(s) holding {string.Join(", ", listed.Select(t => $"slot #{t.Slot} (item {t.ItemId})"))} - {failure}");
      RunFallback(targetOps, sellRows, market, failure ?? "the new listings could not be found on the sell list");
      return;
    }

    foreach (var m in matches)
    {
      _expectedRowItems[m.Row] = m.ItemId;
      _rowSlots[m.Row] = m.Slot;
      _newOnlyPendingSlots.Add(m.Slot);
    }

    Svc.Log.Information($"[LMC] pinch new-only: pricing {matches.Count} new listing(s) instead of all {sellRows.Count} - {string.Join(", ", matches.Select(m => $"row {m.Row}=slot #{m.Slot} (item {m.ItemId}, {(m.Source == RowMatchSource.ObservedSlot ? "read from the list" : "matched by name")})"))}");

    // Insert pushes to the FRONT of the queue, so the backstop goes in first to come out last, and the
    // rows go in highest-first so they are priced lowest-row-first.
    _taskManager.Insert(VerifyNewListingsPriced, "VerifyNewListingsPriced");
    _taskManager.InsertDelayNext(1000);
    foreach (var m in matches.OrderByDescending(m => m.Row))
      InsertSingleItem(m.Row);
  }

  /// <summary>
  /// What happens when a listing this run created cannot be tied to a sell-list row. Before 0.1.5.0 this was
  /// hardcoded to "re-price everything", which is why the feature never once did what it said. It is now the
  /// user's choice, still SHIPPING as that same behaviour so upgrading changes nothing on its own.
  /// </summary>
  private void RunFallback(List<ListingOp> pending, IReadOnlyList<SellListRow> sellRows, IReadOnlyList<MarketSlot> market, string why)
  {
    switch (Plugin.Configuration.AutoMarketPinchFallback)
    {
      case PinchFallbackMode.SkipAndTell:
        Svc.Log.Error($"[LMC] pinch new-only: {why}; leaving {pending.Count} new listing(s) at the placeholder price and touching nothing else (fallback: skip and tell)");
        Communicator.PrintInfo($"couldn't tell which sell-list rows the {pending.Count} new listing(s) landed on, so nothing was re-priced - they are still at the placeholder price. Run Auto Pinch to price them.");
        return;

      case PinchFallbackMode.OwnItemsOnly:
      {
        var own = Plugin.Configuration.AutoMarketItems.Select(i => i.ItemId).ToHashSet();
        var rows = SellListRows.RowsHoldingOwnItems(sellRows, market, own);
        if (rows.Count == 0)
        {
          Svc.Log.Error($"[LMC] pinch new-only: {why}; no row holds an item from your Auto-Market list, so nothing was re-priced (fallback: own items only)");
          Communicator.PrintInfo("couldn't tell which sell-list rows the new listing(s) landed on, and no listing is an item on your Auto-Market list, so nothing was re-priced.");
          return;
        }
        Svc.Log.Error($"[LMC] pinch new-only: {why}; re-pricing the {rows.Count} row(s) holding items from your Auto-Market list (fallback: own items only)");
        Communicator.PrintInfo($"couldn't tell which sell-list rows the new listing(s) landed on, so the {rows.Count} listing(s) of items on your Auto-Market list are being re-priced instead.");
        _rowSlots.Clear();
        foreach (var r in sellRows)
          if (r.Slot != MarketRowMap.NoRow)
            _rowSlots[r.Row] = r.Slot;
        _taskManager.InsertDelayNext(1000);
        foreach (var row in rows.OrderByDescending(r => r))
          InsertSingleItem(row);
        return;
      }

      default:
        Svc.Log.Error($"[LMC] pinch new-only: {why}; re-pricing every row so nothing is left at the placeholder price (fallback: full re-pass)");
        Communicator.PrintInfo("couldn't tell which sell-list rows the new listing(s) landed on, so every listing is being re-priced (nothing was left at the placeholder price).");
        EnqueueAllRetainerItems(InsertSingleItem, true);
        return;
    }
  }

  /// <summary>
  /// Runs after the new-only pass. Any slot still in <see cref="_newOnlyPendingSlots"/> was never opened with
  /// the right item in it: the row we READ turned out not to hold what the client said, so that listing is
  /// still at the placeholder price. What happens then is the user's choice - see
  /// <see cref="Configuration.AutoMarketPinchFallback"/> and <see cref="RunFallback"/>.
  /// </summary>
  private bool? VerifyNewListingsPriced()
  {
    var expectedRows = _expectedRowItems.Count;
    var stranded = _newOnlyPendingSlots.ToList();
    _expectedRowItems.Clear();
    _rowSlots.Clear();
    _newOnlyPendingSlots.Clear();

    // Diagnostic only: a slot the pass DID handle can still be at the placeholder when no board price was
    // found, and that is already reported to the user - re-pricing it would fail the same way.
    var placeholder = (long)Math.Max(Plugin.Configuration.AutoMarketPlaceholderPrice, 1);
    var stillPlaceholder = _listedThisRetainer
      .Where(o => o.FixedPrice <= 0
                  && !_postPinchPulls.Any(p => p.Slot == o.TargetSlot)
                  && PlaceholderPrice.IsPlaceholder((long)AutoMarketService.MarketPrice(o.TargetSlot), o.Quantity, placeholder))
      .Select(o => o.TargetSlot)
      .ToList();
    if (stillPlaceholder.Count > 0)
      Svc.Log.Warning($"[LMC] pinch new-only: slot(s) {string.Join(", ", stillPlaceholder.Select(s => "#" + s))} still hold the placeholder price after the pass");

    if (stranded.Count == 0)
    {
      Svc.Log.Information($"[LMC] pinch new-only: all {expectedRows} new listing(s) were opened on the expected row");
      return true;
    }

    var strandedOps = _listedThisRetainer.Where(o => o.FixedPrice <= 0 && stranded.Contains(o.TargetSlot)).ToList();
    Svc.Log.Error($"[LMC] pinch new-only: {stranded.Count} new listing(s) ({string.Join(", ", stranded.Select(s => "slot #" + s))}) were never reached - the row we opened did not hold the expected item");
    var backstopMarket = AutoMarketService.SnapshotMarket();
    RunFallback(strandedOps, SellListReader.Read(backstopMarket), backstopMarket,
      $"{stranded.Count} new listing(s) were never reached on the row the sell list pointed at");
    return true;
  }

  /// <summary>
  /// Builds the plan with the gate's quotes in hand and front-inserts the listing steps. Runs as a task
  /// step (after GateWait) so the Universalis fetch never blocks the framework thread; InsertSteps from
  /// inside a running task places the listing steps ahead of the pinch/close steps already queued.
  ///
  /// 0.1.32.0: the PULL PASS runs first, at the top of this per-retainer plan build (t_4d12b8b0). Any
  /// occupied market slot under an ENABLED rule whose gate verdict (judged with the gate's own quotes -
  /// GateFetchIds already asked Universalis about listed items too, see MarketGate.GateFetchIds) is
  /// Vendor gets withdrawn back into inventory before the plan below is built, so the SAME unchanged
  /// snapshot/plan/vendor leg that already exists picks the pulled stock up and vendors it like any
  /// other below-threshold stock. Uncertainty never pulls (same polarity as everywhere else in the
  /// gate); a pull failure WARNs and the pass continues (WARN-not-stop) - only running out of
  /// somewhere for a further stack to land ends the pass early, and even that never stops the sweep.
  /// </summary>
  private bool? BuildListingStepsNow(List<Step> steps)
  {
    // 0.1.44.0: the settle wait already ran as the RouteSettle step queued ahead of this one
    // (retry-per-tick, never blocking - TaskManager steps run on the framework update thread, a
    // sleeping loop here would freeze the client). This runs post-settle, so stamping the session
    // from the live active retainer is the honest read; the per-move identity check guards the
    // rest.

    // 0.1.40.0: the routing mover runs FIRST - before pulls, before the listing plan build, while
    // this retainer's session is the one open. Moved stock lands in bags (pull-outs) or this
    // retainer's pages (deposits) BEFORE BuildAndInsertListingSteps takes its fresh snapshot, so a
    // deposited stack can be listed in THIS session. Whole-container calls, no UI walking; full
    // bags / full retainer are normal states that stop their own leg and never the sweep.
    // 0.1.44.0: the once-per-run pull guard rides along - stacks already pulled to bags this run
    // are never re-pulled, whatever a rolled-back deposit left behind.
    // 0.1.45.0: routing auto-fill (the related support thread, testing notes: "HOW DOES A WEAPON NOT
    // HAVE A CATEGORY I'M NOT DOING THAT MANUALLY"). Before the routing plan is built, uncovered
    // categories are assigned to the least-loaded retainer the sweep visits and saved, so the
    // plan below already sees the new rules and the stock moves in THIS pass - a marked item
    // never again waits a whole sweep for a hand-added row.
    var assignedRules = CategoryAutoAssignService.AssignNow();
    if (assignedRules.Count > 0)
    {
      var assignSummary = string.Join(", ", assignedRules.Select(r => $"{ItemNameResolver.GetSearchCategoryName(r.CategoryId)} -> {r.RetainerName}"));
      Svc.Log.Information($"[LMC] routing auto-assign: {assignedRules.Count} rule(s) added, least-loaded retainer: {assignSummary}");
      if (Plugin.Configuration.ShowAutoMarketMessages)
        Communicator.PrintInfo($"routing: auto-assigned {assignSummary}");
    }

    // 0.1.50.0: reconcile before planning - same ledger as the deposit lap below.
    // 0.1.57.0: see VerifyRoutingPersistence - the previous session's moves are graded here,
    // before this session's plan is built.
    VerifyRoutingPersistence(AutoMarketService.CurrentRetainerName());
    PruneReconcileSkip(AutoMarketService.CurrentRetainerName());
    var routingPlan = AutoMarketService.PlanRoutingMoves(_routingPulledThisRun, _routingReconcileSkip.Keys, gateQuotes: _gateQuotes);
    foreach (var note in routingPlan.Notes)
      Svc.Log.Information($"[LMC] {note}");
    // 0.1.49.0: session identity on every planning pass - the live RetainerManager name the
    // stock snapshot was read under, the plan's stamped session, and the settle outcome - so a
    // plan built from the wrong retainer's pages is visible in the log before a single move fires.
    Svc.Log.Information($"[LMC] routing session: live='{AutoMarketService.CurrentRetainerName()}' plan-session='{routingPlan.SessionRetainer}' settled={_routingSessionSettled}");
    // 0.1.43.0: marked bags stock no routing rule covers is never moved (fail-open, see
    // RoutingMove.cs) - but it is named once per sweep, log and chat, so "marked for automarket
    // and never touched" cannot pass silently again (the related support thread).
    if (routingPlan.UnroutedBagsStacks.Count > 0 && !_unroutedBagsAnnounced)
    {
      _unroutedBagsAnnounced = true;
      var sheet = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>();
      string UnroutedName(uint id) => sheet != null && sheet.TryGetRow(id, out var row) ? row.Name.ToString() : $"item {id}";
      var unroutedNames = string.Join(", ", routingPlan.UnroutedBagsStacks.Select(s => $"{UnroutedName(s.ItemId)}{(s.HQ ? " (HQ)" : "")}"));
      Svc.Log.Information($"[LMC] routing: {routingPlan.UnroutedBagsStacks.Count} marked bag stack(s) match no category rule and stay in the bags - the gate still lists them on any retainer when a free market slot reaches them; add a Category Routing rule to divide them onto a retainer: {unroutedNames}");
      if (Plugin.Configuration.ShowAutoMarketMessages)
        Communicator.PrintInfo($"routing: {routingPlan.UnroutedBagsStacks.Count} marked item(s) match no category rule (left in bags; still listed when a slot frees): {unroutedNames}");
    }
    // 0.1.47.0: the mover organizes inventory whether or not this board can list this
    // session. A satisfied retainer holds every assigned item listed or in its own pages, and
    // reaching that state needs no free market slot - pulls free the wrong retainer and deposits
    // fill the assigned one, and the listing plan below still lists only what the board has room
    // for. The 0.1.46.0 board-budget skip is gone: with full boards every sweep was a no-op and
    // the division the rules describe never happened.
    // 0.1.48.0: fail closed when the session never settled (the residual "re-moves
    // correctly-placed stock every sweep" case). The settle step's 6s soft deadline used to
    // proceed to planning anyway, and a plan built from the previous retainer's still-loaded
    // pages pulls stock that is already where it belongs - the per-move identity check cannot
    // catch it because it only compares the retainer NAME, which can already read as the new
    // retainer while its pages are still the previous one's. A skipped session moves nothing;
    // the stock stays put, the next sweep retries, and the pull/listing legs below run unchanged.
    if (!_routingSessionSettled)
    {
      Svc.Log.Warning($"[LMC] routing: session for '{AutoMarketService.CurrentRetainerName()}' never settled - {routingPlan.Ops.Count} routing move(s) skipped this session (stock stays put; the next sweep retries)");
      if (Plugin.Configuration.ShowAutoMarketMessages)
        Communicator.PrintInfo("routing: session never settled - moves skipped on this retainer (stock stays put)");
    }
    else if (routingPlan.Ops.Count > 0)
    {
      Svc.Log.Information($"[LMC] routing move plan: {RoutingMove.Summarize(routingPlan.Ops)}: {string.Join(", ", routingPlan.Ops.Select(o => $"{(o.Leg == MoveLeg.RetainerToBags ? "out" : "in")} {o.ItemId}{(o.HQ ? " HQ" : "")} @{AutoMarket.AutoMarketService.NameOfContainer((InventoryType)o.SrcContainer)}#{o.SrcSlot} session='{o.SessionRetainer}' mapped='{o.MappedRetainer}' cat={o.CategoryId}"))}");
      var moveSteps = new List<Step>();
      var movedOk = 0;
      var movedFail = 0;
      var okOps = new List<RoutingMoveOp>();
      foreach (var op in routingPlan.Ops)
      {
        var captured = op;
        moveSteps.Add(new Step(() =>
        {
          if (AutoMarketService.ExecuteRoutingMove(captured, out var rc))
          {
            movedOk++;
            okOps.Add(captured);
            if (captured.Leg == MoveLeg.RetainerToBags)
              _routingPulledThisRun.Add($"{captured.SrcContainer}:{captured.SrcSlot}:{captured.ItemId}:{(captured.HQ ? "hq" : "nq")}");
            Svc.Log.Information($"[LMC] routing move: OK {(captured.Leg == MoveLeg.RetainerToBags ? "pulled to bags" : "deposited to retainer")}: item {captured.ItemId}{(captured.HQ ? " HQ" : "")} from container {captured.SrcContainer} slot {captured.SrcSlot}");
          }
          else if (rc == -1 && AutoMarketService.SourceSlotVacated(captured))
          {
            // 0.2.6.0: the source slot no longer holds the stack - the listing pass (which runs
            // ahead of the routing moves) already took it from the bags to a market slot. Not a
            // failure, and the stack was not "left where it is" (the 2026-09-28 7488 false FAILED).
            Svc.Log.Information($"[LMC] {RoutingMove.VacatedLine(captured.ItemId, captured.HQ, captured.SrcContainer, captured.SrcSlot)}");
          }
          else
          {
            movedFail++;
            Svc.Log.Warning($"[LMC] routing move: FAILED item {captured.ItemId}{(captured.HQ ? " HQ" : "")} container {captured.SrcContainer}#{captured.SrcSlot} rc={rc}; leaving the stack where it is");
          }
          return true;
        }, $"RouteMove{captured.SrcSlot}", DelayAfterMs: 250));
      }
      // Summary step so the counts land in the log even when every move succeeds quietly.
      moveSteps.Add(new Step(() =>
      {
        _routingMovedOk += movedOk;
        _routingMovedFail += movedFail;
        RecordRoutingReconciled(okOps);
        if (Plugin.Configuration.ShowAutoMarketMessages && movedOk + movedFail > 0)
          Communicator.PrintInfo($"routing: moved {movedOk} stack(s) as assigned" + (movedFail > 0 ? $", {movedFail} could not move (full or busy)" : string.Empty));
        return true;
      }, "RouteMoveSummary", DelayAfterMs: 100));
      // 0.2.8.34 (LIFO fix): pulls and listings MUST run AFTER routing moves finish, against a
      // fresh snapshot. Calling PlanPulls / BuildAndInsertListingSteps synchronously below used to
      // front-insert pulls and listings AHEAD of moveSteps in the LIFO queue, inverting the order.
      moveSteps.Add(new Step(PlanPullsAndListingsNow, "BuildPlanAfterRouting"));
      InsertSteps(moveSteps);
      return true;
    }

    return PlanPullsAndListingsNow();
  }

  private const int PullConfirmTimeoutMs = 1500;

  /// <summary>
  /// Appends a non-blocking two-step market withdrawal (0.2.8.34): step 1 issues the game call,
  /// step 2 polls <see cref="AutoMarketService.IsPullSlotCleared"/> across framework ticks so
  /// incoming packets can clear RetainerMarket without stalling behind Thread.Sleep.
  /// </summary>
  private void AddPullSteps(List<Step> steps, PullOp op, string reason, Action? onAccepted = null, Action? onFailed = null)
  {
    var captured = op;
    var accepted = false;
    steps.Add(new Step(() =>
    {
      var destinationHint = captured.Target == PullTarget.PlayerBags ? "player inventory" : "retainer inventory";
      Svc.Log.Information($"[LMC] pull: market#{captured.Slot} item {captured.ItemId}{(captured.HQ ? " HQ" : "")} x{captured.Quantity} listed at {captured.ListedPrice:N0} gil {reason}; pulling to {destinationHint}");
      accepted = AutoMarketService.BeginPull(captured, out var rc);
      if (!accepted)
      {
        Svc.Log.Warning($"[LMC] pull: FAILED - market#{captured.Slot} item {captured.ItemId}{(captured.HQ ? " HQ" : "")} x{captured.Quantity}: rc={rc}; leaving the listing on the board");
        onFailed?.Invoke();
      }
      return true;
    }, $"Pull{captured.Slot}"));

    long deadline = 0;
    steps.Add(new Step(() =>
    {
      if (!accepted)
        return true;

      if (deadline == 0)
        deadline = Environment.TickCount64 + PullConfirmTimeoutMs;

      if (AutoMarketService.IsPullSlotCleared(captured, out var destination))
      {
        _pulledThisRun++;
        onAccepted?.Invoke();
        Svc.Log.Information($"[LMC] pulled RetainerMarket:{captured.Slot} item {captured.ItemId}{(captured.HQ ? " HQ" : "")} x{captured.Quantity} -> {destination} (rc=0)");
        return true;
      }

      if (Environment.TickCount64 < deadline)
        return false;

      AutoMarketService.LogPullAcceptedWithLag(captured, PullConfirmTimeoutMs);
      _pulledThisRun++;
      onAccepted?.Invoke();
      return true;
    }, $"PullWait{captured.Slot}", DelayAfterMs: 250, TimeLimitMs: PullConfirmTimeoutMs + 3000));
  }

  private bool? PlanPullsAndListingsNow()
  {
    var pullPlan = AutoMarketService.PlanPulls(_gateQuotes);
    foreach (var note in pullPlan.Notes)
      Svc.Log.Information($"[LMC] {note}");

    if (pullPlan.Ops.Count == 0)
      return BuildAndInsertListingSteps();

    var names = string.Join(", ", pullPlan.Ops.Select(o => o.ItemId.ToString() + (o.HQ ? " HQ" : "")));
    Svc.Log.Information($"[LMC] gate: pulling {pullPlan.Ops.Count} listing(s) below threshold/vendor floor: {names}");
    if (Plugin.Configuration.ShowAutoMarketMessages)
      Communicator.PrintInfo($"value gate: pulling {pullPlan.Ops.Count} listing(s) below threshold/vendor floor: {names}");

    var pullSteps = new List<Step>();
    var acceptedCount = 0;
    foreach (var op in pullPlan.Ops)
    {
      AddPullSteps(
        pullSteps,
        op,
        $"is under the {Plugin.Configuration.AutoMarketValueGateThresholdGil:N0} gil net threshold or vendor floor",
        onAccepted: () => acceptedCount++);
    }

    // Continuation: the actual listing plan build runs AFTER every pull has executed, against a
    // fresh stock snapshot that includes what the pass just pulled back.
    pullSteps.Add(new Step(() => BuildAndInsertListingSteps(acceptedCount), "BuildPlanAfterPull"));
    InsertSteps(pullSteps);
    return true;
  }

  private bool? BuildAndInsertListingSteps(int executedPulls = 0)
  {
    var plan = AutoMarketService.BuildPlan(_gateQuotes);

    // 0.2.1.0: if market slots remain unfilled and items were held unpriced due to transient
    // Universalis chunk failure, retry fetching quotes for the unpriced items within the session
    // before abandoning the slots.
    if (!_gateRetryDone && AutoMarketService.HeldUnpricedRules.Count > 0)
    {
      var marketSnapshot = AutoMarketService.SnapshotMarket();
      var emptySlots = AutoMarketService.MarketSlotCount - marketSnapshot.Count(s => s.ItemId != 0) - plan.Ops.Count;
      if (emptySlots > 0)
      {
        _gateRetryDone = true;
        var unpricedIds = AutoMarketService.HeldUnpricedRules.Select(r => r.ItemId).Distinct().ToList();
        Svc.Log.Information($"[LMC] gate: {emptySlots} market slot(s) unfilled and {unpricedIds.Count} item(s) unpriced; retrying quote lookup before finalizing plan");
        StartGateRetryLookup(unpricedIds);
        var retrySteps = new List<Step>
        {
          new Step(() => _gateRetryQuotesDone, "GateRetryWait", TimeLimitMs: 15000),
          new Step(() => BuildAndInsertListingSteps(executedPulls), "BuildPlanAfterRetry")
        };
        InsertSteps(retrySteps);
        return true;
      }
    }

    foreach (var note in plan.Notes)
      Svc.Log.Debug($"[LMC] plan: {note}");
    if (PlanNoteSummary.Format(plan.Notes) is { } listNotesSummary)
      Svc.Log.Information($"[LMC] plan notes: {listNotesSummary}");

    if (plan.Ops.Count == 0)
    {
      var idleFeedback = AutoMarketExecution.FormatPassFeedback(0, executedPulls, AutoMarketService.LastPassHeldUnpriced.Count, HeldItemNamesForFeedback());
      if (idleFeedback != null)
        Communicator.PrintInfo(idleFeedback);
      else
        Communicator.PrintInfo(plan.Notes.Count > 0 ? $"Nothing to list ({plan.Notes[0]})." : "Nothing to list.");
      return true;
    }

    Svc.Log.Information($"[LMC] plan: {plan.Ops.Count} listing(s): {string.Join(", ", plan.Ops.Select(o => $"{o.ItemId}{(o.HQ ? "HQ" : "")}x{o.Quantity}->#{o.TargetSlot}"))}");

    // 0.2.0.0 (design §5, invariant V4): every market slot the fresh snapshot shows empty that
    // this plan does not fill is named with the reason - a recorded hold decision, never a
    // silently empty slot.
    var emptyNote = AutoMarket.SlotAccounting.EmptySlotNote(AutoMarketService.SnapshotMarket(), plan.Ops.Select(o => o.TargetSlot).ToList(), AutoMarketService.MarketSlotCount);
    if (emptyNote.Length > 0)
      Svc.Log.Information($"[LMC] {emptyNote}");

    // 0.2.4.0: live by default - every planned op executes. The single per-pass feedback
    // names the executed count and the held-unpriced count with the hold reason (design §12).
    // 0.2.5.0: the held count is THIS pass's snapshot (LastPassHeldUnpriced), not the sweep's
    // accumulated list, and up to three held item names ride along.
    var execution = AutoMarketExecution.Evaluate(plan, executedPulls, AutoMarketService.LastPassHeldUnpriced.Count, HeldItemNamesForFeedback());
    if (execution.ChatFeedback != null)
      Communicator.PrintInfo(execution.ChatFeedback);

    var listing = new List<Step>();
    foreach (var op in execution.ExecutedOps)
      AddListingSteps(listing, op);
    InsertSteps(listing);

    return true;
  }

  /// <summary>
  /// Display names for the held-unpriced items of the CURRENT pass (0.2.5.0), for the pass
  /// feedback line. Best-effort: an unresolvable name is skipped (the line falls back to the
  /// bare count). Distinct by (id, quality) so an NQ+HQ pair of the same item names once.
  /// </summary>
  private static List<string> HeldItemNamesForFeedback()
  {
    var names = new List<string>();
    try
    {
      var sheet = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>();
      foreach (var group in AutoMarketService.LastPassHeldUnpriced.GroupBy(r => (r.ItemId, r.HQ)))
      {
        if (sheet != null && sheet.TryGetRow(group.Key.ItemId, out var row))
        {
          var name = row.Name.ToString();
          if (!string.IsNullOrWhiteSpace(name))
            names.Add(name + (group.Key.HQ ? " HQ" : string.Empty));
        }
      }
    }
    catch
    {
      // Names are a nicety; the count and the plugin-log id line carry the diagnosis.
    }
    return names;
  }

  /// <summary>
  /// The retainer-vendor leg (0.1.12.0, wired 0.1.15.1). Turns the gate's Vendor-verdict rules into
  /// concrete VendorOps from the CURRENT stock (same snapshot the plan just used). Every op
  /// re-verifies its slot inside ExecuteVendor, so a plan built on a stale snapshot fails safe item
  /// by item. No travel - AgentRetainer is active - and the leg runs inside the same retainer
  /// session Auto-Market already drives. 0.1.15.0 defined this method but never CALLED it: the
  /// vendor plan existed only as dead code, and the full-board path additionally returned before
  /// the trigger was queued (t_bbb89c49).
  /// </summary>
  private void BuildVendoringSteps()
  {
    var held = AutoMarketService.HeldBackRules;
    if (held.Count == 0)
      return;

    var stock = AutoMarketService.SnapshotStock();
    var prices = new Dictionary<uint, (uint, uint)>();
    var preferHq = Plugin.Configuration.HQ;
    foreach (var rule in held)
    {
      if (prices.ContainsKey(rule.ItemId))
        continue;
      prices[rule.ItemId] = AutoMarketService.VendorPrices(rule.ItemId);
    }

    // 0.2.0.0 (design §3, corrected before implementation): VendorPlanner is the ONLY constructor
    // of vendor ops (invariant V2). The keep floor is max(KeepInBags, KeepInRetainer) over bags +
    // retainer stock inside the planner; active listings never reduce it. Enrolled Auto-Market
    // items (including equippable items) confirmed below threshold or PriceLow take the vendor leg
    // (0.2.8.37); non-list stock never enters HeldBackRules.
    var plan = VendorPlanner.Plan(held, stock, prices, preferHq);
    if (plan.Ops.Count == 0)
    {
      foreach (var note in plan.Notes)
        Svc.Log.Debug($"[LMC] plan: {note}");
      if (PlanNoteSummary.Format(plan.Notes) is { } vendorNotesSummary)
        Svc.Log.Information($"[LMC] vendor plan notes: {vendorNotesSummary}");
      return;
    }

    Svc.Log.Information($"[LMC] plan: {plan.Ops.Count} vendor op(s): {string.Join(", ", plan.Ops.Select(o => $"{o.ContainerName()}:{o.Slot} item{o.ItemId}x{o.Quantity}"))}");
    long est = 0;
    foreach (var op in plan.Ops)
      est += op.EstGil;
    _vendorPlannedCount = plan.Ops.Count;
    if (Plugin.Configuration.ShowAutoMarketMessages)
      Communicator.PrintInfo($"value gate: vendoring {plan.Ops.Count} stack(s) through the retainer (est {est:N0} gil)");

    _vendorPlan = plan;
    _vendorPlanPlaced = true;
  }

  /// <summary>
  /// Inserts the trigger that runs the vendor leg at the end of this retainer's session. Called from
  /// BuildListingStepsNow on BOTH the listing and the nothing-to-list path - all three Auto-Market
  /// entry points (sweep, current-retainer button, AutoRetainer postprocess) funnel through it.
  /// 0.1.15.1 semantics: the trigger is INSERTED, so it sits at the front of the remaining queue -
  /// ahead of this session's close steps and ahead of the sweep's other retainers. It closes the
  /// sell list itself if that step has not run yet, then uses the bell menu (the panel the sell
  /// call needs - InventoryRetainer / InventoryRetainerLarge - only opens from the menu; while the
  /// sell list is open there is no menu). If the session ends without the menu returning (the chain
  /// died), the trigger says so in the log and the done line reports the shortfall honestly.
  /// </summary>
  private void EnqueueVendorLegTrigger()
  {
    // 0.1.15.1: INSERT, not Enqueue. Inserting puts the trigger ahead of the steps this session has
    // already queued (pinch close, sell-list close, bell close) and ahead of the sweep's remaining
    // retainers - the leg runs at the END OF THIS retainer's session, which is what the done line's
    // vendored counts assume. Enqueue would have run it after AnnounceRunDone, i.e. after the whole
    // sweep had already reported.
    _taskManager.Insert(RunVendorLegAtSessionEnd, 120000, false, "VendorLeg");
    Svc.Log.Debug("[LMC] vendor leg trigger inserted for the end of this retainer session");
  }

  /// <summary>
  /// Runs at the end of a retainer session, once the bell menu is back. Opens the retainer inventory
  /// panel by selecting the menu's entrust entry (Addon sheet row 2378, the same entry AutoRetainer's
  /// TaskVendorItems uses to reach this panel), waits for the panel, fires one throttled call per
  /// planned op, then closes the panel and the agent. Fails the leg honestly: planned N, executed M,
  /// with per-op reasons in the log.
  /// </summary>
  private unsafe bool? RunVendorLegAtSessionEnd()
  {
    var plan = _vendorPlan;
    var placed = _vendorPlanPlaced;
    _vendorPlanPlaced = false;
    if (!placed || plan == null || plan.Ops.Count == 0)
    {
      // 0.1.16.3: a completed trigger returns true and the task manager just continues the
      // queue; only StopOnVendorFailure stops the sweep, so a no-op cannot halt anything.
      // Returning false here was the 0.1.16.2 defect: false means RETRY, so on a retainer whose
      // gate held no vendor items this dead trigger re-ran every tick for its full 120 s time
      // limit at the FRONT of the queue, stalling the session's own listing steps - the sweep
      // looked hung for two minutes per listing retainer (2026-09-07 10:13-10:15 run).
      // Decision pinned Dalamud-free in VendorMenuGate (harness case 44).
      return AutoMarket.VendorMenuGate.NoPlanTriggerCompletes();
    }

    // 0.1.15.1: the trigger is INSERTED at the front of the queue, ahead of the session's own
    // CloseRetainerSellList/CloseRetainer steps (Enqueue would place it AFTER every remaining
    // retainer and after AnnounceRunDone - the done line would report a shortfall before the leg
    // ever ran). While the sell list is still open the bell menu does not exist yet, so the open
    // step below waits for it; CloseRetainerSellList becomes a no-op (the addon is gone) and
    // CloseRetainer leaves the menu open for us. Vendoring therefore happens INSIDE this
    // retainer's session, before its done line.
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var sellList) && GenericHelpers.IsAddonReady(sellList))
      sellList->Close(true);

    if (Plugin.Configuration.ShowAutoMarketMessages)
      Communicator.PrintInfo($"value gate: vendoring {plan.Ops.Count} stack(s) at the retainer (est {plan.Ops.Sum(o => o.EstGil):N0} gil)");

    // AutoRetainer's own precondition sequence (TaskVendorItems.Enqueue -> WaitUntilInventoryLoaded ->
    // SafeSellSlot -> CloseAgentRetainer): the panel is reached through the bell menu's entrust
    // entry, one SelectString click - not through AgentRetainer.Show.
    // 0.1.15.2: the menu-open step is a WAIT, not a glance (the 0.1.15.1 defect). ClickRetainerEntrust
    // returns false while the bell menu has not come back yet, so the click retries for up to its
    // own time limit - on the 01:45 run the first entry scan happened 135 ms after the sell-list
    // close was queued and the menu had not rendered. Only an exhausted wait or a menu that is
    // really there but has no entrust entry is a failure, and a failure stops the whole sweep
    // (stop-on-failure, the design decision in the related support thread) with a named, human-readable
    // halt instead of the task manager's timeout abort.
    var steps = new List<Step>();
    steps.Add(new Step(ClickRetainerEntrust, "Vendor.OpenPanel", TimeLimitMs: 10000));
    steps.Add(new Step(() => AutoMarketService.IsRetainerInventoryOpen(), "Vendor.WaitPanel", TimeLimitMs: 10000));
    steps.Add(new Step(() =>
    {
      if (!AutoMarketService.IsRetainerInventoryOpen())
        return StopOnVendorFailure("the retainer bell menu never reopened after the sell list closed (waited 10 s) - the vendoring leg could not run");
      var vendorSteps = new List<Step>();
      foreach (var op in plan.Ops)
      {
        var captured = op;
        vendorSteps.Add(new Step(() =>
        {
          var ok = AutoMarketService.ExecuteVendor(captured);
          if (ok) { _vendoredThisRun++; ReleasePendingVerifyAt(captured.Container, captured.Slot, "vendored"); } else { _vendorFailedThisRun++; }
          return true;
        }, $"Vendor{captured.ContainerName()}:{captured.Slot}", DelayAfterMs: 250));
      }
      vendorSteps.Add(new Step(CloseRetainerInventory, "Vendor.ClosePanel", DelayAfterMs: 200));
      InsertSteps(vendorSteps);
      return true;
    }, "Vendor.Fire", DelayAfterMs: 100));
    InsertSteps(steps);
    return true;
  }

  /// <summary>
  /// Selects the bell menu's "Entrust or withdraw items." entry (Addon sheet row 2378) to open the
  /// retainer inventory panel - AutoRetainer's RetainerHandlers.SelectEntrustItems, matched by the
  /// sheet text so it survives menu reordering. Returns false (retry) while the menu is not on screen.
  /// </summary>
  // The bell-menu mismatch grace window (0.1.23.0, VendorMenuGate.MenuGraceWindowMs): a
  // MenuMissingEntry verdict on the FIRST tick of the menu-open step - the 2026-09-07 15:06
  // failure fired 181 ms after the sell-list close was queued - is treated as a transition, not
  // a verdict: the step retries through the grace window and only the mismatch that SURVIVES it
  // stops the sweep. TickCount64 is used instead of a field so a fresh TaskManager (abort/restart
  // mid-window) restarts the window rather than inheriting a stale one.
  private long _menuMismatchSince;

  private unsafe bool? ClickRetainerEntrust()
  {
    // 0.1.15.2: the menu not being on screen YET is the normal case - this step now runs while the
    // sell-list close is still in flight. Returning false makes the step RETRY until its own time
    // limit (TaskManager's per-step timeout), so the 0.1.15.1 single 135 ms glance is gone. The
    // decision table lives in AutoMarket/VendorMenuGate.cs (Dalamud-free, harness case 42); only a
    // menu that is demonstrably up WITHOUT the entrust entry is a failure, and a failure stops the
    // sweep on purpose - the wait-for-menu step behind this one never runs then, so its own stop
    // hook never fires and the message stays the accurate one.
    // 0.1.23.0: matching goes through VendorMenuGate.MatchMenuEntry (row 2378's "(Slots filled: N)"
    // tail is a live runtime payload - the template says 0, a full retainer renders 20, so the
    // old whole-template StartsWith failed on a PERFECT menu and the 15:06 sweep died on a
    // full-board retainer). And a fresh mismatch waits out MenuGraceWindowMs before the verdict:
    // a wrong-menu failure is static, the first 181 ms of a menu transition are not.
    if (!(GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectString", out var addon) && GenericHelpers.IsAddonReady(addon)))
      return false;
    var menu = new AddonMaster.SelectString(addon);
    var entries = menu.Entries;
    var wanted = Plugin.MenuText(2378);
    var found = -1;
    for (var i = 0; i < entries.Length; i++)
    {
      if (VendorMenuGate.MatchMenuEntry(entries[i].Text, wanted))
      {
        found = i;
        break;
      }
    }
    var decision = VendorMenuGate.Decide(menuReady: true, sheetTextLoaded: !string.IsNullOrEmpty(wanted), entryFound: found >= 0);
    switch (decision)
    {
      case VendorMenuDecision.WaitForMenu:
        _menuMismatchSince = 0;
        return false; // retry until the step's own time limit
      case VendorMenuDecision.OpenPanel:
        _menuMismatchSince = 0;
        Svc.Log.Debug($"[LMC] vendor: opening retainer inventory via menu entry '{entries[found].Text}'");
        entries[found].Select();
        return true;
      default:
        if (_menuMismatchSince == 0)
          _menuMismatchSince = Environment.TickCount64;
        if (Environment.TickCount64 - _menuMismatchSince < VendorMenuGate.MenuGraceWindowMs)
          return false; // a transition, not yet a verdict - retry through the grace window
        _menuMismatchSince = 0;
        StopOnVendorFailure("the retainer bell menu is open but has no 'Entrust or withdraw items' entry - the vendoring leg cannot open the inventory panel");
        return true;
    }
  }

  /// <summary>
  /// The vendor leg's failure path (0.1.15.2, stop-on-failure). Logs one named ERROR line, says the
  /// same thing in chat, then STOPS THE WHOLE SWEEP ON PURPOSE: the remaining queued tasks (this
  /// session's close steps and every other retainer's chain) are discarded so nothing sells or
  /// re-prices while a vendoring action is unexplained, AutoRetainer's suppression is lifted and
  /// the AR session is closed. This is the deliberate halt chosen in the related support thread - a controlled stop with a human-readable reason, never the task
  /// manager's timeout abort (that one prints "Clearing N remaining tasks because of timeout",
  /// wipes the queue WITHOUT a reason, and reads like a crash), never silence. Returns true so the
  /// failing step itself completes cleanly and the abort that follows is ours, not a timeout's.
  /// </summary>
  private bool StopOnVendorFailure(string reason)
  {
    Svc.Log.Error($"[LMC] vendor: FAILED - {reason}. Stopping the sweep here on purpose (stop-on-failure); no further retainer will be touched.");
    _vendorStopRequested = true;
    _vendorStopReason = reason;
    // 0.1.23.0: this runs INSIDE a TaskManager.Tick invocation. Calling CancelEverything from
    // here aborted the queue mid-iteration and Tick's next line dereferenced the nulled
    // CurrentTask - the TaskManager.Tick NRE 3 ms after this stop on 2026-09-07 15:06. The
    // teardown is deferred to the per-frame watcher instead (see _deferredAbortRequested); the
    // chat line still prints immediately, and _vendorStopRequested already makes every later
    // AutoRetainer ready-event release without touching the retainer.
    _deferredAbortRequested = true;
    if (Plugin.Configuration.ShowAutoMarketMessages)
      Communicator.PrintInfo($"value gate: vendoring stopped the sweep - {reason}");
    return true;
  }

  /// <summary>Closes the retainer inventory panel (both layouts) so the bell menu is the only thing left open.</summary>
  private unsafe bool? CloseRetainerInventory()
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("InventoryRetainer", out var a) && GenericHelpers.IsAddonReady(a))
    {
      a->Close(true);
      return true;
    }
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("InventoryRetainerLarge", out var b) && GenericHelpers.IsAddonReady(b))
    {
      b->Close(true);
      return true;
    }
    return false;
  }

  /// <summary>Fires (or skips) the gate's Universalis request; see the field block for why it exists.</summary>
  private void StartGateLookup(bool needed)
  {
    _gateQuotes = null;
    _gateQuotesDone = false;

    var ids = needed ? AutoMarketService.GateItemIds() : [];
    if (ids.Count == 0)
    {
      _gateQuotesDone = true;
      return;
    }

    var requestId = ++_gateQuotesRequestId;
    _gateQuotesCts?.Cancel();
    _gateQuotesCts?.Dispose();
    _gateQuotesCts = new CancellationTokenSource();
    var token = _gateQuotesCts.Token;

    _ = Task.Run(async () =>
    {
      Dictionary<uint, ItemQuote>? quotes = null;
      try
      {
        quotes = await _universalisPriceProvider.GetRuleQuotes(ids, token).ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
        // A REAL cancel (sweep aborted, or the next retainer's lookup superseded this one).
        // Nothing sets _gateQuotesDone and the step chain is being torn down anyway.
        return;
      }
      catch (Exception ex)
      {
        // 0.1.19.0: this arm now also catches the HttpClient's OWN timeout. A timeout throws
        // TaskCanceledException, which IS an OperationCanceledException - the old bare
        // a bare catch of OperationCanceledException that only returned swallowed exactly that case SILENTLY:
        // no warning, _gateQuotesDone never set, GateWait burning its whole limit on a fetch
        // that had already died, BuildPlan blind. With the `when` filter above, a timeout lands
        // HERE instead - named, logged, and the wait completes with null quotes: a declared
        // blind gate (ApplyValueGate announces it), never a silent one.
        Svc.Log.Warning(ex, "[LMC] gate lookup failed; every item will list in list order");
      }

      await Svc.Framework.RunOnFrameworkThread(() =>
      {
        if (_disposed || requestId != _gateQuotesRequestId) return;
        _gateQuotes = quotes;
        _gateQuotesDone = true;
      });
    }, token);
  }

  private void CancelGateLookup()
  {
    _gateQuotesRequestId++;
    _gateQuotes = null;
    _gateQuotesDone = false;
    _gateQuotesCts?.Cancel();
    _gateQuotesCts?.Dispose();
    _gateQuotesCts = null;

    _gateRetryDone = false;
    _gateRetryRequestId++;
    _gateRetryQuotesDone = false;
    _gateRetryCts?.Cancel();
    _gateRetryCts?.Dispose();
    _gateRetryCts = null;
  }

  private void StartGateRetryLookup(IReadOnlyList<uint> unpricedIds)
  {
    _gateRetryQuotesDone = false;
    var requestId = ++_gateRetryRequestId;
    _gateRetryCts?.Cancel();
    _gateRetryCts?.Dispose();
    _gateRetryCts = new CancellationTokenSource();
    var token = _gateRetryCts.Token;

    _ = Task.Run(async () =>
    {
      Dictionary<uint, ItemQuote>? newQuotes = null;
      try
      {
        newQuotes = await _universalisPriceProvider.GetRuleQuotes(unpricedIds, token).ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
        return;
      }
      catch (Exception ex)
      {
        Svc.Log.Warning(ex, "[LMC] gate retry lookup failed");
      }

      await Svc.Framework.RunOnFrameworkThread(() =>
      {
        if (_disposed || requestId != _gateRetryRequestId) return;
        if (newQuotes != null && newQuotes.Count > 0)
        {
          _gateQuotes ??= new Dictionary<uint, ItemQuote>();
          foreach (var kv in newQuotes)
            _gateQuotes[kv.Key] = kv.Value;
        }
        _gateRetryQuotesDone = true;
      });
    }, token);
  }

  /// <summary>
  /// t_deb0e274 (2026-09-10): the Listed{slot} confirmation window, and the point at which an
  /// unconfirmed listing gets ONE retry of the MoveToRetainerMarket call. Was a flat 6000ms with no
  /// retry: under Universalis-gate contention on the first retainer of a sweep, three concurrent
  /// value-gate lookups starved three confirmations at 6s each (2026-09-10 11:45:21-59) and every one
  /// was silently dropped - not a slow read, a real failure: item 44011 turned up unvendored and
  /// still unlisted in its source retainer almost two hours later. 15s covers the same contention
  /// with room for a retry in the middle.
  /// </summary>
  private const long ListedConfirmTimeoutMs = 15000;

  private void AddListingSteps(List<Step> steps, ListingOp op)
  {
    var mode = Plugin.Configuration.AutoMarketPriceMode;
    var placeholder = (uint)PlaceholderPrice.ExpectedFor(Math.Max(Plugin.Configuration.AutoMarketPlaceholderPrice, 1), op.Quantity);

    if (op.FixedPrice <= 0 && mode == NewListingPriceMode.UniversalisFirst)
    {
      steps.Add(new Step(() => { StartPreListLookup(op); return true; }, $"UniversalisLookup{op.TargetSlot}"));
      steps.Add(new Step(() => _preListDone, $"UniversalisWait{op.TargetSlot}", TimeLimitMs: 10000));
    }

    // Shared with the confirmation step below so a retry re-issues the SAME price the listing was
    // meant to go out at, rather than recomputing it (the Universalis pre-list price is consumed and
    // cleared right after the first attempt, so a naive recompute would silently fall back to the
    // placeholder on retry).
    uint chosenPrice = placeholder;
    var listedAtPlaceholder = false;

    steps.Add(new Step(() =>
    {
      if (op.FixedPrice > 0)
      {
        chosenPrice = (uint)op.FixedPrice;
        listedAtPlaceholder = false;
      }
      else if (mode == NewListingPriceMode.UniversalisFirst && _preListPrice is > 0)
      {
        chosenPrice = (uint)ApplyItemPriceLimitsById(op.ItemId, _preListPrice.Value);
        listedAtPlaceholder = false;
      }
      else
      {
        chosenPrice = placeholder;
        listedAtPlaceholder = true;
      }

      var ok = AutoMarketService.Execute(op, chosenPrice);
      if (!ok) _listingFailures++;
      _preListPrice = null;
      _preListDone = false;
      return true;
    }, $"List{op.TargetSlot}", DelayAfterMs: 250));

    // Wait for the server to reflect the listing. A single retry fires at the halfway point if it
    // still has not landed; if it STILL has not landed by the deadline, this gives up LOUDLY (ERROR +
    // chat, naming the item and slot) and returns true so the chain moves on cleanly - never the old
    // silent drop, and never the raw TaskManager timeout path either (the step's own TimeLimitMs is
    // padded past our deadline so we always get there first).
    // 0.1.60.0: both deadlines start on this step's FIRST tick, not when the step was built.
    // BuildAndInsertListingSteps builds every op's steps in one synchronous loop, so anchoring here
    // gave the whole plan a single shared deadline while the ops themselves run one after another,
    // each with its own delays and up to a ten-second Universalis wait. Past the first op or two the
    // window had already elapsed before the confirmation was ever looked at: the step re-fired the
    // listing call immediately and then reported "never confirmed even after a retry", in chat and at
    // ERROR, for listings that had landed. Each op now gets the full fifteen seconds it was promised.
    var retried = false;
    long retryAtMs = 0;
    long giveUpAtMs = 0;
    steps.Add(new Step(() =>
    {
      if (giveUpAtMs == 0)
      {
        var startedAtMs = Environment.TickCount64;
        retryAtMs = startedAtMs + ListedConfirmTimeoutMs / 2;
        giveUpAtMs = startedAtMs + ListedConfirmTimeoutMs;
      }

      if (AutoMarketService.IsListed(op))
      {
        _listedThisRetainer.Add(op);
        if (listedAtPlaceholder)
          _placeholderSlotsThisRetainer.Add(op.TargetSlot);
        _listedTotal++;
        ReleasePendingVerifyAt(op.SourceContainer, op.SourceSlot, "listed on the market board");
        Communicator.PrintListed(op.ItemId, op.HQ, op.Quantity);
        return true;
      }

      var now = Environment.TickCount64;
      if (ListingConfirmation.ShouldRetryNow(retried, now, retryAtMs))
      {
        retried = true;
        Svc.Log.Warning($"[LMC] listing of {(InventoryType)op.SourceContainer}#{op.SourceSlot} -> market#{op.TargetSlot} item={op.ItemId}{(op.HQ ? " HQ" : "")} x{op.Quantity} has not confirmed after {ListedConfirmTimeoutMs / 2}ms; retrying the listing call once");
        AutoMarketService.Execute(op, chosenPrice);
        return false;
      }

      if (now < giveUpAtMs)
        return false;

      _unconfirmedThisRun++;
      Svc.Log.Error($"[LMC] listing of {(InventoryType)op.SourceContainer}#{op.SourceSlot} -> market#{op.TargetSlot} item={op.ItemId}{(op.HQ ? " HQ" : "")} x{op.Quantity} never confirmed even after a retry ({ListedConfirmTimeoutMs}ms total) - it may still be sitting unlisted in the source; check the retainer by hand");
      if (Plugin.Configuration.ShowAutoMarketMessages)
        Communicator.PrintInfo($"listing of item {op.ItemId}{(op.HQ ? " HQ" : "")} x{op.Quantity} into market slot #{op.TargetSlot} did not confirm even after a retry - check the retainer, it may still be unlisted");
      return true;
    }, $"Listed{op.TargetSlot}", DelayAfterMs: 300, TimeLimitMs: (int)ListedConfirmTimeoutMs + 3000));
  }

  private void StartPreListLookup(ListingOp op)
  {
    _preListPrice = null;
    _preListDone = false;
    var requestId = ++_universalisPriceRequestId;
    _universalisPriceRequestCts?.Cancel();
    _universalisPriceRequestCts = new CancellationTokenSource();
    var token = _universalisPriceRequestCts.Token;
    _ = Task.Run(async () =>
    {
      var price = -1;
      try { price = await _universalisPriceProvider.GetNewPriceById(op.ItemId, op.HQ, token).ConfigureAwait(false); }
      catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
      catch (Exception ex) { Svc.Log.Warning(ex, $"[LMC] Universalis pre-list lookup failed for {op.ItemId}"); }

      await Svc.Framework.RunOnFrameworkThread(() =>
      {
        if (_disposed || requestId != _universalisPriceRequestId) return;
        _preListPrice = price;
        _preListDone = true;
      });
    }, token);
  }

  // =====================================================================================
  // AutoRetainer postprocess session
  // =====================================================================================

  private void OnArPostprocessStep(string retainer)
  {
    if (!Plugin.Configuration.AutoMarketDuringAutoRetainer || !Plugin.Configuration.AutoMarketEnabled)
      return;
    // The automation's per-frame watchdog is stopped by its error breaker: never claim a session it cannot watch.
    if (_drawGuard.IsOpen)
    {
      Svc.Log.Warning($"[LMC] AR step: retainer automation is stopped after repeated errors; not claiming {retainer}");
      return;
    }
    if (!IsRetainerEnabled(retainer))
    {
      Svc.Log.Debug($"[LMC] AR step: retainer '{retainer}' not enabled, not claiming");
      return;
    }
    if (Plugin.Configuration.AutoMarketItems.Count == 0)
      return;

    Svc.Log.Information($"[LMC] AR step: claiming postprocess for {retainer}");
    AutoRetainerIPC.Instance?.RequestRetainerPostprocess();
  }

  private void OnArReadyToPostprocess(string retainer)
  {
    // 0.1.42.0: The AR-driven path is unchanged because AutoRetainer itself decides which retainer is "last" and LMC cannot add sessions to AR's cycle.
    // 0.1.15.2, stop-on-failure: a vendor-leg failure stopped the sweep on purpose, so further
    // AutoRetainer postprocess sessions are REFUSED until the user starts something new
    // (ClearState resets the flag). Releasing immediately keeps AutoRetainer's own cycle moving -
    // wedging IT would be a different defect - but this plugin touches nothing until then.
    if (_vendorStopRequested)
    {
      Svc.Log.Warning($"[LMC] AR ready for {retainer} but a vendoring leg stopped the sweep on purpose; releasing without touching the retainer");
      AutoRetainerIPC.Instance?.FinishRetainerPostProcess();
      return;
    }

    if (_taskManager.IsBusy || _recovery != null)
    {
      Svc.Log.Warning($"[LMC] AR ready for {retainer} but we are busy; releasing immediately");
      AutoRetainerIPC.Instance?.FinishRetainerPostProcess();
      return;
    }

    if (_drawGuard.IsOpen)
    {
      Svc.Log.Warning($"[LMC] AR ready for {retainer} but retainer automation is stopped after repeated errors; releasing immediately");
      AutoRetainerIPC.Instance?.FinishRetainerPostProcess();
      return;
    }

    _arRetainer = retainer;
    _arStartedAt = Environment.TickCount64;
    ClearState();
    _chainOpen = true;
    BeginRun();
    Communicator.PrintRetainerName(retainer);
    Svc.Log.Information($"[LMC] AR session start: {retainer}");

    _taskManager.Enqueue(ClickSellItems, "AR.ClickSellItems");
    _taskManager.DelayNext(500);
    _taskManager.Enqueue(WaitSellListReady, 15000, "AR.WaitSellList");
    _taskManager.Enqueue(() => InsertAutoMarketThenPinch(), "AR.AutoMarket");
    _taskManager.DelayNext(500);
    _taskManager.Enqueue(CloseRetainerSellList, "AR.CloseSellList");
    _taskManager.DelayNext(300);
    _taskManager.Enqueue(WaitSelectStringReady, 10000, "AR.WaitMenu");
    _taskManager.Enqueue(AnnounceRunDone, "AR.Announce");
    _taskManager.Enqueue(() => { _chainOpen = false; EndArSession("done"); return true; }, "AR.Finish");
  }

  private static unsafe bool? WaitSellListReady()
  {
    return GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon)
        && GenericHelpers.IsAddonReady(addon)
        && AutoMarketService.IsMarketContainerLoaded();
  }

  private static unsafe bool? WaitSelectStringReady()
  {
    return GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectString", out var addon) && GenericHelpers.IsAddonReady(addon);
  }

  /// <summary>
  /// The per-frame watcher for a run in flight. A chain that goes idle without reaching its closing
  /// step ended by timeout/abort; one that overruns its cap is aborted. Either way (0.2.8.14) the
  /// dialogs the chain left open are closed BEFORE AutoRetainer is handed back - the old release
  /// went out with the price dialog still on screen, AutoRetainer's own wait for the retainer menu
  /// then timed out, and the player came back to a stuck retainer dialog.
  /// </summary>
  private void ArSessionWatchdog()
  {
    if (_recovery != null)
    {
      ContinueRecovery();
      return;
    }

    var arActive = _arRetainer != null;
    if (!arActive && !_chainOpen) return;

    if (!_taskManager.IsBusy)
    {
      // t_deb0e274 (2026-09-10): surface it loudly - exactly the "the whole AR session can silently
      // abort mid-menu" half of that bug. The ECommons log names the step that timed out; the stage
      // below is the last step this watcher saw running.
      StartRecovery("chain ended without finishing (timeout/abort)", loud: true, releaseAr: arActive);
      return;
    }

    _lastStage = ReadRunningStepName() ?? _lastStage;
    if (arActive && Environment.TickCount64 - _arStartedAt > ArSessionCapNow())
    {
      Svc.Log.Warning($"[LMC] AR session for {_arRetainer} exceeded {ArSessionCapNow() / 1000}s (base {ArSessionCapMs / 1000}s + its rows); aborting");
      _taskManager.Abort();
      StartRecovery("session cap", loud: true, releaseAr: true);
    }
  }

  // The task manager keeps the running step in a member it does not expose, so the name is read by
  // reflection, once resolved, and only to label a log line: any failure leaves the previous label.
  private static readonly System.Reflection.MemberInfo? RunningStepMember =
    typeof(TaskManager).GetMember("CurrentTask", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).FirstOrDefault();

  private string? ReadRunningStepName()
  {
    try
    {
      var step = RunningStepMember switch
      {
        System.Reflection.FieldInfo f => f.GetValue(_taskManager),
        System.Reflection.PropertyInfo p => p.GetValue(_taskManager),
        _ => null,
      };
      if (step == null) return null;
      var t = step.GetType();
      return (t.GetProperty("Name")?.GetValue(step) ?? t.GetField("Name")?.GetValue(step)) as string;
    }
    catch
    {
      return null;
    }
  }

  /// <summary>The session cap: the flat base plus the per-row budget of every row this session queued.</summary>
  private long ArSessionCapNow()
    => StallPolicy.SessionCapMs(ArSessionCapMs, _arRowsQueued, StallPolicy.PerRowBudgetMs(Plugin.Configuration.GetMBPricesDelayMS, Plugin.Configuration.MarketBoardKeepOpenMS));

  private void StartRecovery(string reason, bool loud, bool releaseAr)
  {
    _chainOpen = false;
    _taskManager.Abort();
    AutoRetainerIPC.Suppressed(false);
    RemoveTalkAddonListeners();
    _stall.Clear();
    _missingSellListStalls.Clear();
    _deferredAbortReason = null;
    CancelUniversalisPriceRequest();
    _mbHandler.AbandonRequest();
    _skipCurrentItem = false;
    _recoveryReason = reason;
    _recoveryLoud = loud;
    _recoveryReleaseAr = releaseAr;
    _recoveryManualRun = !releaseAr;
    _recoveryStage = _lastStage;
    _recoveryMenuDeadline = 0;
    if (_recoveryManualRun && _sweepActive)
      _sweep.Interrupt(Environment.TickCount64);
    _recovery = new DialogRecovery(Environment.TickCount64);
  }

  private static unsafe bool IsDialogOpen(string name) => GenericHelpers.TryGetAddonByName<AtkUnitBase>(name, out _);

  private static unsafe void CloseDialog(string name)
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>(name, out var addon))
    {
      if (name == "RetainerSell" && GenericHelpers.IsAddonReady(addon))
        ECommons.Automation.Callback.Fire(addon, true, 1); // cancel, never confirm
      addon->Close(true);
    }
  }

  private void ContinueRecovery()
  {
    var now = Environment.TickCount64;
    var step = _recovery!.Next(now, IsDialogOpen);
    switch (step.Kind)
    {
      case RecoveryKind.Close:
        CloseDialog(step.Addon!);
        return;
      case RecoveryKind.Wait:
        return;
    }

    // Our dialogs are closed (or the time bound ran out). A manual run has no AutoRetainer to carry
    // on from the retainer menu, so it also backs out of it - unless a yes/no confirm is up: a run
    // that already failed leaves that one to the player.
    if (step.Kind == RecoveryKind.Done && _recoveryManualRun && !IsDialogOpen(DialogRecovery.ProtectedConfirm))
    {
      if (_recoveryMenuDeadline == 0)
        _recoveryMenuDeadline = now + 4000;
      if (now < _recoveryMenuDeadline && CloseRetainer() != true)
        return;
    }

    var stillOpen = _recovery.StillOpen(IsDialogOpen);
    var closed = _recovery.Closed;
    var reason = _recoveryReason;
    var loud = _recoveryLoud;
    var releaseAr = _recoveryReleaseAr;
    var stage = _recoveryStage;
    _recovery = null;

    var line = StallLine.Recovered(reason, stage, closed, stillOpen);
    if (stillOpen.Count > 0) Svc.Log.Error($"[LMC] {line}"); else Svc.Log.Warning($"[LMC] {line}");

    if (!releaseAr)
    {
      ReportInterruptedSweep(reason, stage);
      return;
    }
    EndArSession(reason, surfaceLoudly: loud, lastStage: stage);
  }

  // 0.2.8.31: the client's own text for the post-vendoring buyback confirm - retainer-call sheet
  // custom/000/CmnDefRetainerCall_00010, row 215 (key contains ASK_RETURN_WITH_BUYBACK). Read
  // once, lazily, inside try/catch. A missing, blank, wrong-key or throwing read stores "" and
  // logs one warning; the gate then matches only the English phrase rule. Not retrying within the
  // session is intentional: the sheet does not change mid-session, so a failed read stays failed.
  private const string BuybackConfirmSheetName = "custom/000/CmnDefRetainerCall_00010";
  private const uint BuybackConfirmSheetRow = 215;
  private const string BuybackConfirmSheetKeyNeedle = "ASK_RETURN_WITH_BUYBACK";
  private static string _buybackConfirmSheetText = "";
  private static bool _buybackConfirmSheetTextRead;

  /// <summary>The client's own buyback-confirm text ("" when unreadable: English fallback only).</summary>
  private static string BuybackConfirmSheetText()
  {
    if (!_buybackConfirmSheetTextRead)
    {
      _buybackConfirmSheetTextRead = true;
      try
      {
        var row = Svc.Data.GetExcelSheet<QuestDialogueText>(name: BuybackConfirmSheetName)?.GetRowOrDefault(BuybackConfirmSheetRow);
        var key = row?.Key.GetText() ?? "";
        var value = row?.Value.GetText() ?? "";
        if (row == null || string.IsNullOrWhiteSpace(value) || !key.Contains(BuybackConfirmSheetKeyNeedle, StringComparison.OrdinalIgnoreCase))
        {
          Svc.Log.Warning($"[LMC] buyback-confirm sheet row {BuybackConfirmSheetRow} of {BuybackConfirmSheetName} unreadable (key: '{key}') - only English clients keep the phrase fallback");
          _buybackConfirmSheetText = "";
        }
        else
        {
          _buybackConfirmSheetText = value;
        }
      }
      catch (Exception e)
      {
        Svc.Log.Warning($"[LMC] buyback-confirm sheet read threw ({e.GetType().Name}: {e.Message}) - only English clients keep the phrase fallback");
        _buybackConfirmSheetText = "";
      }
    }
    return _buybackConfirmSheetText;
  }

  /// <summary>Says plainly where a manual sweep stopped and which retainers did not run.</summary>
  private void ReportInterruptedSweep(string reason, string stage)
  {
    // 0.2.8.31: the text is InterruptedSweepMessage.Build (case 169). A yes/no window still open -
    // the buyback confirm a failed run leaves to the player - is named, so a stop that could not
    // dismiss it no longer claims "its dialogs were closed".
    var text = InterruptedSweepMessage.Build(
      stage,
      reason,
      sweepActive: _sweepActive,
      notRun: _sweepActive ? _sweep.NotRun : [],
      yesnoOpen: IsDialogOpen(DialogRecovery.ProtectedConfirm));
    Svc.Log.Error($"[LMC] {text}");
    if (Plugin.Configuration.ShowErrorsInChat)
      Svc.Chat.PrintError($"[LMC] {text}");
  }

  /// <param name="surfaceLoudly">
  /// True for an ending the user did not ask for and has not already been told about elsewhere (a
  /// dead task chain, an exceeded session cap). False for a clean end ("done", plugin unload) and for
  /// endings a caller already announced through its own chat line (the stop-on-failure vendor halt,
  /// the Draw() exception handler) - those would otherwise print twice.
  /// </param>
  private void EndArSession(string reason, bool surfaceLoudly = false, string? lastStage = null)
  {
    if (_arRetainer == null) return;
    if (surfaceLoudly)
    {
      Svc.Log.Error($"[LMC] AR session end: {_arRetainer} ({reason}) - the task chain stopped before finishing at {lastStage ?? _lastStage}; its dialogs were closed and AutoRetainer was released, so it carries on with its next retainer");
      if (Plugin.Configuration.ShowErrorsInChat)
        Svc.Chat.PrintError($"[LMC] Auto-Market stopped mid-retainer on {_arRetainer} ({reason}, at {lastStage ?? _lastStage}). Its dialogs were closed and AutoRetainer carries on with the next retainer - check the log.");
    }
    else
    {
      Svc.Log.Information($"[LMC] AR session end: {_arRetainer} ({reason})");
    }
    FinishArRelease();
  }

  /// <summary>The one place AutoRetainer is handed back.</summary>
  private void FinishArRelease()
  {
    _arRetainer = null;
    AutoRetainerIPC.Instance?.FinishRetainerPostProcess();
  }

  private static bool IsRetainerEnabled(string name)
  {
    var set = Plugin.Configuration.EnabledRetainerNames;
    if (set.Contains(Configuration.ALL_DISABLED_SENTINEL)) return false;
    return set.Count == 0 || set.Contains(name);
  }

  // =====================================================================================
  // Pinch chain (inherited from Dagobert Price Matcher)
  // =====================================================================================

  /// <summary>Number of rows the open RetainerSellList is showing, or -1 when it is not available.</summary>
  private static int SellListRowCount() => SellListReader.RowCount();

  private bool? EnqueueAllRetainerItems(Action<int> enqueueFunc, bool reverseOrder)
  {
    var num = SellListRowCount();
    if (num < 0)
      return false;

    // 0.2.8.34: populate _rowSlots even when pre-flight is off or bypassed so SetNewPrice knows
    // the exact RetainerMarket slot and quantity for post-Compare-Prices checks.
    _rowSlots.Clear();
    var market = AutoMarketService.SnapshotMarket();
    if (market.Count > 0)
    {
      foreach (var r in SellListReader.Read(market))
        if (r.Slot != MarketRowMap.NoRow)
          _rowSlots[r.Row] = r.Slot;
    }

    if (reverseOrder)
    {
      for (int i = num - 1; i >= 0; i--)
        enqueueFunc(i);
    }
    else
    {
      for (int i = 0; i < num; i++)
        enqueueFunc(i);
    }
    return true;
  }

  private void EnqueueSingleItem(int index)
  {
    _arRowsQueued++;
    _taskManager.Enqueue(() => Bounded("OpenItemContextMenu", index, StallPolicy.RowStepSoftMs, "the sell list to be ready", () => OpenItemContextMenu(index)), $"OpenItemContextMenu{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(() => Bounded("ClickAdjustPrice", index, StallPolicy.RowStepSoftMs, "the item's context menu to open", ClickAdjustPrice), $"ClickAdjustPrice{index}");
    _taskManager.DelayNext(100);
    _taskManager.Enqueue(() => Bounded("DelayMarketBoard", index, StallPolicy.RowStepSoftMs, "the price dialog (RetainerSell) to open", DelayMarketBoard), $"DelayMB{index}");
    _taskManager.Enqueue(() => Bounded("ClickComparePrice", index, StallPolicy.RowStepSoftMs, "the price dialog (RetainerSell) to be ready", ClickComparePrice), $"ClickComparePrice{index}");
    _taskManager.DelayNext(Plugin.Configuration.MarketBoardKeepOpenMS);
    _taskManager.Enqueue(() => Bounded("SetNewPrice", index, StallPolicy.PriceStepSoftMs, "a market price (board reply or sale-history answer)", SetNewPrice, lastOfRow: true), $"SetNewPrice{index}");
  }

  private void InsertSingleItem(int index)
  {
    _arRowsQueued++;
    // reverse order because we INSERT
    _taskManager.Insert(() => Bounded("SetNewPrice", index, StallPolicy.PriceStepSoftMs, "a market price (board reply or sale-history answer)", SetNewPrice, lastOfRow: true), $"SetNewPrice{index}");
    _taskManager.InsertDelayNext(Plugin.Configuration.MarketBoardKeepOpenMS);
    _taskManager.Insert(() => Bounded("ClickComparePrice", index, StallPolicy.RowStepSoftMs, "the price dialog (RetainerSell) to be ready", ClickComparePrice), $"ClickComparePrice{index}");
    _taskManager.Insert(() => Bounded("DelayMarketBoard", index, StallPolicy.RowStepSoftMs, "the price dialog (RetainerSell) to open", DelayMarketBoard), $"DelayMB{index}");
    _taskManager.InsertDelayNext(100);
    _taskManager.Insert(() => Bounded("ClickAdjustPrice", index, StallPolicy.RowStepSoftMs, "the item's context menu to open", ClickAdjustPrice), $"ClickAdjustPrice{index}");
    _taskManager.InsertDelayNext(100);
    _taskManager.Insert(() => Bounded("OpenItemContextMenu", index, StallPolicy.RowStepSoftMs, "the sell list to be ready", () => OpenItemContextMenu(index)), $"OpenItemContextMenu{index}");
  }

  /// <summary>
  /// 0.2.8.14: one row step behind its soft deadline. The step runs as before; if it is still
  /// waiting when the budget is spent, the row is skipped - a named log line, its dialogs closed,
  /// any late market reply dropped - and the chain goes on with the next row. Without this the task
  /// manager's hard limit cleared the whole chain with the price dialog still open. A row skipped
  /// here is left at its current price, which is the safe outcome; new listings still at the
  /// placeholder price are re-checked by VerifyNewListingsPriced.
  /// </summary>
  /// <param name="lastOfRow">True for the row's final step (SetNewPrice), which resets the per-row
  /// flags itself; earlier steps set _skipCurrentItem so the rest of the row no-ops.</param>
  private bool? Bounded(string stage, int row, int limitMs, string waitingFor, Func<bool?> step, bool lastOfRow = false)
  {
    _lastStage = stage + row;
    var result = step();
    var verdict = _stall.Evaluate(stage + row, Environment.TickCount64, result, limitMs, out var waited);
    if (verdict == StallVerdict.Done)
    {
      _missingSellListStalls.RecordSuccess(stage);
      return true;
    }
    if (verdict == StallVerdict.Pending)
      return false;

    Svc.Log.Warning($"[LMC] {StallLine.Skipped(stage, row, waited, waitingFor)}");
    if (Plugin.Configuration.ShowErrorsInChat)
      Svc.Chat.PrintError($"[LMC] Row {row}: gave up waiting for {waitingFor} after {waited / 1000.0:0.#} s; skipped it and carried on.");
    CloseRowDialogs();
    CancelUniversalisPriceRequest();
    _mbHandler.AbandonRequest();
    _newPrice = null;
    _newPriceFromUniversalis = false;
    _newPriceFromCache = false;
    _newPriceIsOwnListing = false;
    _newPriceCompetingMarket = -1;
    _historyRequestItem = null;
    _historyRequestDone = false;
    _skipCurrentItem = !lastOfRow;
    if (_missingSellListStalls.RecordStall(stage, IsDialogOpen("RetainerSellList")))
    {
      Svc.Log.Warning($"[LMC] sell list closed across {MissingSellListStallGuard.ConsecutiveMissingLimit} consecutive rows; stopping the remaining pinch chain cleanly.");
      _deferredAbortReason = "sell list closed during pinch";
      _deferredAbortRequested = true;
    }
    return true;
  }

  /// <summary>Closes the three dialogs one pinch row opens: the market result, the item menu and the price dialog.</summary>
  private static unsafe void CloseRowDialogs()
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ItemSearchResult", out var result))
      result->Close(true);
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ContextMenu", out var menu))
      menu->Close(true);
    if (GenericHelpers.TryGetAddonByName<AddonRetainerSell>("RetainerSell", out var sell))
    {
      if (GenericHelpers.IsAddonReady(&sell->AtkUnitBase))
        ECommons.Automation.Callback.Fire(&sell->AtkUnitBase, true, 1); // cancel, as SkipMismatchedRow does
      sell->AtkUnitBase.Close(true);
    }
  }

  private unsafe bool? OpenItemContextMenu(int itemIndex)
  {
    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("RetainerSellList", out var addon) && GenericHelpers.IsAddonReady(addon))
    {
      // Remembered so the price steps can tell WHICH row they are working on; only the new-only pass has
      // an expectation for a row, the pinch-all pass walks every row and needs no mapping.
      _currentPinchRow = itemIndex;
      Svc.Log.Debug($"[LMC] clicking item {itemIndex}");
      ECommons.Automation.Callback.Fire(addon, true, 0, itemIndex, 1);
      return true;
    }
    return false;
  }

  private unsafe bool? ClickAdjustPrice()
  {
    if (_skipCurrentItem)
      return true;

    if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ContextMenu", out var addon) && GenericHelpers.IsAddonReady(addon))
    {
      var reader = new ReaderContextMenu(addon);
      // Addon sheet row 959 (MannequinGate.AdjustPriceMenuTextRowId) is the client's localized "Adjust Price" context-menu action label; row 930 is the window title
      // (upstream Dagobert 811a5cddb: match the client's own text, not a hardcoded language list).
      var adjustPriceText = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Addon>().GetRow(MannequinGate.AdjustPriceMenuTextRowId).Text.GetText();
      if (!MannequinGate.IsMannequin(reader.Entries.Select(entry => entry.Name), adjustPriceText))
      {
        Svc.Log.Debug("[LMC] clicking adjust price");
        ECommons.Automation.Callback.Fire(addon, true, 0, 0, 0, 0, 0);
      }
      else
      {
        Svc.Log.Debug("[LMC] mannequin item, skipping");
        _skipCurrentItem = true;
        addon->Close(true);
      }
      return true;
    }
    return false;
  }

  private unsafe bool? DelayMarketBoard()
  {
    if (_skipCurrentItem)
      return true;

    if (GenericHelpers.TryGetAddonByName<AddonRetainerSell>("RetainerSell", out var addon) && GenericHelpers.IsAddonReady(&addon->AtkUnitBase))
    {
      var itemName = GetRetainerSellItemName(addon);
      var rawItemName = GetRetainerSellRawItemName(addon);

      // First moment the game tells us what the row we clicked actually holds. If the new-only pass
      // predicted a different item, the sell list is not in market-slot order: abandon this row unpriced
      // rather than re-pricing a listing the user never asked us to touch. The slot stays in
      // _newOnlyPendingSlots, so VerifyNewListingsPriced re-prices the whole retainer afterwards.
      if (!VerifyPinchRow(itemName, rawItemName, addon))
        return true;

      // New row: any sale-history lookup belonging to the previous one is finished with.
      _historyRequestItem = null;
      _historyRequestDone = false;
      _historyRequestDeadline = 0;
      _lastUniversalisRefusalReason = null;

      if (Plugin.Configuration.UseUniversalisDataCenterPrices && _universalisPriceProvider.CanResolveItem(itemName, rawItemName))
        return true;

      if (!_cachedPrices.TryGetValue(itemName, out var cachedPrice) || cachedPrice.Value <= 0)
      {
        Svc.Log.Debug($"[LMC] {itemName} has no cached price, delaying next mb open");
        _taskManager.InsertDelayNext(Plugin.Configuration.GetMBPricesDelayMS);
      }
      return true;
    }
    return false;
  }

  /// <summary>
  /// True when this row may be priced. Always true during a pinch-all pass (no row is predicted). During a
  /// new-only pass, compares the item the game has open against the item the row mapping promised; on a
  /// mismatch it logs, cancels out of the price dialog and marks the row skipped.
  /// </summary>
  private unsafe bool VerifyPinchRow(string itemName, string rawItemName, AddonRetainerSell* addon)
  {
    if (!_expectedRowItems.TryGetValue(_currentPinchRow, out var expectedItemId))
      return true;

    // The expected item is passed in so a CLIPPED label is recognised as unreadable rather than reported as
    // the shorter item its text happens to contain - the failure that vetoed the 20:37:48 run.
    if (!ItemNameResolver.TryGetItemId(itemName, rawItemName, out var actualItemId, expectedItemId))
    {
      // Cannot identify what is open, so cannot prove it is the right listing. Treat exactly like a
      // mismatch: skip it here, and let the backstop re-price the retainer.
      Svc.Log.Error($"[LMC] pinch new-only: row {_currentPinchRow} should hold item {expectedItemId} but the open listing '{itemName}' could not be identified; skipping it rather than risk re-pricing the wrong listing");
      SkipMismatchedRow(addon);
      return false;
    }

    if (actualItemId == expectedItemId)
    {
      // Clear the slot this row was OBSERVED to hold. 0.1.3.0 re-derived it here from container order - the
      // very inference that was wrong 4 of 4 runs - so a correct pass could still leave a slot looking
      // stranded. The pairing recorded when the row was matched is the only thing trusted now.
      if (_rowSlots.TryGetValue(_currentPinchRow, out var slot))
        _newOnlyPendingSlots.Remove(slot);
      return true;
    }

    Svc.Log.Error($"[LMC] pinch new-only: row {_currentPinchRow} holds item {actualItemId} ('{itemName}') but the new listing there should be item {expectedItemId} - the sell list is not in market-slot order; skipping this row rather than re-pricing someone else's listing");
    SkipMismatchedRow(addon);
    return false;
  }

  /// <summary>Back out of the price dialog without touching the price, and no-op the rest of this row's chain.</summary>
  private unsafe void SkipMismatchedRow(AddonRetainerSell* addon)
  {
    _skipCurrentItem = true;
    ECommons.Automation.Callback.Fire(&addon->AtkUnitBase, true, 1); // cancel
    addon->AtkUnitBase.Close(true);
  }

  private unsafe bool? ClickComparePrice()
  {
    if (_skipCurrentItem)
      return true;

    if (GenericHelpers.TryGetAddonByName<AddonRetainerSell>("RetainerSell", out var addon) && GenericHelpers.IsAddonReady(&addon->AtkUnitBase))
    {
      var itemName = GetRetainerSellItemName(addon);
      var rawItemName = GetRetainerSellRawItemName(addon);
      if (_cachedPrices.TryGetValue(itemName, out var cachedPrice) && cachedPrice.Value > 0)
      {
        Svc.Log.Debug($"[LMC] {itemName}: using cached price");
        _newPrice = cachedPrice.Value;
        _newPriceFromUniversalis = cachedPrice.FromUniversalis;
        _newPriceFromCache = true;
        _newPriceIsOwnListing = cachedPrice.OwnListing;
        _newPriceCompetingMarket = cachedPrice.CompetingMarketPrice;
        return true;
      }

      if (Plugin.Configuration.UseUniversalisDataCenterPrices && _universalisPriceProvider.CanResolveItem(itemName, rawItemName))
      {
        Svc.Log.Debug($"[LMC] {itemName}: requesting Universalis data center price");
        StartUniversalisPriceRequest(itemName, rawItemName);
        return true;
      }

      Svc.Log.Debug("[LMC] clicking compare prices");
      ECommons.Automation.Callback.Fire(&addon->AtkUnitBase, true, 4);
      return true;
    }
    return false;
  }

  private unsafe bool? SetNewPrice()
  {
    try
    {
      if (_skipCurrentItem)
        return true;

      if (!_newPrice.HasValue)
        return false;

      if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ItemSearchResult", out var addon))
        addon->Close(true);

      if (GenericHelpers.TryGetAddonByName<AddonRetainerSell>("RetainerSell", out var retainerSell) && GenericHelpers.IsAddonReady(&retainerSell->AtkUnitBase))
      {
        var ui = &retainerSell->AtkUnitBase;
        var itemName = GetRetainerSellItemName(retainerSell);
        var rawItemName = GetRetainerSellRawItemName(retainerSell);
        _oldPrice = retainerSell->AskingPrice->Value;
        var itemHq = itemName.Contains(MarketTelemetryFormat.HqGlyph, StringComparison.Ordinal)
                     || rawItemName.Contains(MarketTelemetryFormat.HqGlyph, StringComparison.Ordinal);
        var candidateSlot = _currentPinchRow >= 0 && _rowSlots.TryGetValue(_currentPinchRow, out var rs) ? rs : -1;
        var marketSnapshot = AutoMarketService.SnapshotMarket();
        var candidateSlotInfo = candidateSlot >= 0 ? marketSnapshot.FirstOrDefault(m => m.Slot == candidateSlot) : null;
        ItemNameResolver.TryGetItemId(itemName, rawItemName, out var resolvedItemId, expectedItemId: candidateSlotInfo?.ItemId ?? 0u);
        // 0.2.8.34: corroborate the mapped slot against the open RetainerSell item + quality. If a
        // listing sold mid-pass and shifted UI rows, invalidate mappedSlot rather than acting on the
        // wrong slot or adopting a stale slot's item id.
        var slotCorroborated = candidateSlotInfo != null
          && resolvedItemId != 0
          && candidateSlotInfo.ItemId == resolvedItemId
          && candidateSlotInfo.HQ == itemHq;
        var mappedSlot = slotCorroborated ? candidateSlot : -1;
        var slotInfo = slotCorroborated ? candidateSlotInfo : null;
        var listingQty = slotInfo != null && slotInfo.Quantity > 0
          ? slotInfo.Quantity
          : (resolvedItemId != 0 ? MarketTelemetryFormat.ResolveQuantity(marketSnapshot, resolvedItemId, itemHq) : 0);
        var justListedPlaceholder = mappedSlot >= 0 && _placeholderSlotsThisRetainer.Contains(mappedSlot);
        // Row unknown (single-item pinch hotkey): the open listing may be any listing of this item and
        // quality, and a multi-unit placeholder is only recognised from its own quantity.
        var isPlaceholder = justListedPlaceholder
          || (slotInfo != null
            ? PlaceholderPrice.IsPlaceholder(_oldPrice.Value, Math.Max(listingQty, 1), Plugin.Configuration.AutoMarketPlaceholderPrice)
            : PlaceholderPrice.IsPlaceholderForAny(
              _oldPrice.Value,
              marketSnapshot.Where(m => m.ItemId == resolvedItemId && m.HQ == itemHq).Select(m => m.Quantity),
              Plugin.Configuration.AutoMarketPlaceholderPrice));
        var usedDefaultAmount = false;

        // Nothing on the board. Before falling through to DefaultAmount (or to giving up), try the
        // recent-sales median. On by default since 0.1.14.0 (testing 2026-09-07: the empty-board
        // "no price to set" message should never appear while Universalis is up; the fallback was
        // ratified as option A of the 0.1.8.0 decision card and is now the standard behaviour).
        // The Universalis price path already consulted the sale history in its own request, so this
        // only covers the in-game Compare Prices path.
        string? universalisFailureReason = null;
        if (!(_newPrice > 0) && Plugin.Configuration.UseUniversalisSaleHistoryFallback)
        {
          var universalisAlreadyLooked = Plugin.Configuration.UseUniversalisDataCenterPrices
                                         && _universalisPriceProvider.CanResolveItem(itemName, rawItemName);
          if (!universalisAlreadyLooked)
          {
            if (!string.Equals(_historyRequestItem, itemName, StringComparison.Ordinal))
            {
              Svc.Log.Debug($"[LMC] {itemName}: nothing on the board, requesting the recent-sales price");
              _historyRequestItem = itemName;
              _historyRequestDone = false;
              _historyRequestDeadline = Environment.TickCount64 + SaleHistoryWaitMs;
              StartSaleHistoryRequest(itemName, rawItemName);
              _holdPriceState = true;
              return false;
            }

            if (!_historyRequestDone)
            {
              if (Environment.TickCount64 < _historyRequestDeadline)
              {
                _holdPriceState = true;
                return false;
              }

              Svc.Log.Warning($"[LMC] {itemName}: recent-sales lookup did not answer within {SaleHistoryWaitMs} ms; continuing without it");
              CancelUniversalisPriceRequest();
              _historyRequestDone = true;
              universalisFailureReason = $"Universalis did not answer within {SaleHistoryWaitMs / 1000} s";
            }
          }
        }

        if (!(_newPrice > 0))
        {
          if (Plugin.Configuration.DefaultAmount == 0)
          {
            Svc.Log.Warning("[LMC] SetNewPrice: no price to set");
            Communicator.PrintNoPriceToSetError(itemName, isPlaceholder, universalisFailureReason ?? _lastUniversalisRefusalReason);
            ECommons.Automation.Callback.Fire(&retainerSell->AtkUnitBase, true, 1); // cancel
            ui->Close(true);
            return true;
          }
          Svc.Log.Warning("[LMC] SetNewPrice: using default amount");
          _newPrice = Plugin.Configuration.DefaultAmount;
          _newPriceFromUniversalis = false;
          _newPriceFromCache = false;
          _newPriceIsOwnListing = false;
          _newPriceCompetingMarket = -1;
          usedDefaultAmount = true;
          Communicator.PrintUsingDefaultAmountWarning(itemName, _newPrice.Value);
        }

        // The candidate as it arrived is what the board says: the gate judges it and the cache keeps it.
        // The per-item min/max limits shape only the price that is written.
        var boardPrice = _newPrice.Value;
        var limitedPrice = ApplyItemPriceLimits(itemName, rawItemName, boardPrice);
        var wasLimited = limitedPrice != boardPrice;
        if (wasLimited)
          Svc.Log.Debug($"[LMC] {itemName}: price limit adjusted {boardPrice} to {limitedPrice}");
        var toWrite = PostComparePrice.ToWrite(PostCompareVerdict.Accept, boardPrice, limitedPrice, limitedPrice);

        // 0.2.8.34 / 0.2.8.37: live-board backstop (PostCompareGate). Before confirming a home-world
        // Compare Prices result, verify the competing market price against both the PriceLow vendor
        // floor and the per-listing-capped value-gate threshold. Rejected enrolled Auto-Market
        // listings (including equippable items with PriceLow > 0) are cancelled, withdrawn after the
        // pinch pass, and handed to the vendor leg (or held if unvendorable).
        var matchedRule = resolvedItemId != 0 ? AutoMarketService.FindEnabledRule(resolvedItemId, itemHq) : null;
        if (matchedRule == null || matchedRule.FixedPrice <= 0)
        {
          var isLiveHomeWorld = !_newPriceFromUniversalis && !usedDefaultAmount;
          var sheetPriceLow = resolvedItemId != 0 ? AutoMarketService.VendorPrices(resolvedItemId).PriceLow : 0u;
          var hasExplicitMin = AutoMarketService.HasExplicitMinPrice(resolvedItemId);
          // 0.2.8.37: cap threshold quantity at one full listing (MarketGate.ThresholdQuantity) so
          // owning multiple stacks of sub-threshold junk (e.g. 3x99 Bass Ball @ 7g) cannot bypass the
          // per-slot threshold while valuable multi-stack stock (e.g. 500 @ 500g -> capped 99 = 47k)
          // still stays protected against mass-vendoring from a small partial listing.
          long totalSellableQty = listingQty;
          if (resolvedItemId != 0 && matchedRule != null)
          {
            long listedTotalForItem = 0;
            foreach (var ms in marketSnapshot)
              if (ms.ItemId == resolvedItemId && ms.HQ == itemHq && ms.Quantity > 0)
                listedTotalForItem += ms.Quantity;
            var unlistedSellable = MarketGate.PotentialSellable(
              matchedRule,
              AutoMarketService.SnapshotStock(),
              Plugin.Configuration.AutoMarketListPartialStacks);
            totalSellableQty = MarketGate.ThresholdQuantity(
              Math.Max(listingQty, listedTotalForItem) + unlistedSellable,
              MarketGate.ListingCapFor(matchedRule));
          }

          // Reserve the destination now: a price update may only be cancelled for a pull that can happen.
          PullTarget? pullTarget = null;
          if (_inAutoMarketSession && mappedSlot >= 0 && resolvedItemId != 0 && listingQty > 0
              && !_noPullSlots.Contains(mappedSlot))
          {
            var queuedPull = _postPinchPulls.FirstOrDefault(p => p.Slot == mappedSlot);
            pullTarget = queuedPull?.Target ?? PostComparePull.ChooseTarget(
              matchedRule,
              AutoMarketService.RetainerPageFreeSlot() - _postPinchPulls.Count(p => p.Target == PullTarget.RetainerInventory),
              _postPinchPulls.Any(p => p.Target == PullTarget.PlayerBags),
              AutoMarketService.HasFreeBagSlot());
          }

          var limitedFloorPrice = ApplyItemPriceLimits(itemName, rawItemName, (int)ItemVendorPrice.MarketBreakEvenUnitPrice(sheetPriceLow));
          PostCompareDecision Judge(int unitPrice, bool referenceIsOwnListing, int limitedUnitPrice) => PostCompareGate.Evaluate(
            valueGateEnabled: Plugin.Configuration.AutoMarketValueGateEnabled,
            thresholdGil: Math.Max(Plugin.Configuration.AutoMarketValueGateThresholdGil, 0),
            isAutoMarketSession: _inAutoMarketSession,
            isPlaceholder: isPlaceholder,
            isLiveHomeWorldPrice: isLiveHomeWorld,
            candidateUnitPrice: unitPrice,
            totalSellableQuantity: totalSellableQty,
            sheetPriceLow: sheetPriceLow,
            isEquippable: false,
            hasEnabledRule: matchedRule != null,
            sellFromRetainer: matchedRule?.SellFromRetainer ?? false,
            hasExplicitMinLimit: hasExplicitMin,
            canPull: pullTarget != null,
            referenceIsOwnListing: referenceIsOwnListing,
            limitedUnitPrice: limitedUnitPrice);

          var (judgeBoardPrice, judgeOwnOnly) = PostComparePrice.PriceToJudge(boardPrice, _newPriceCompetingMarket, _newPriceIsOwnListing);
          var postGate = Judge(
            unitPrice: PostComparePrice.ToJudge(judgeBoardPrice, limitedPrice),
            referenceIsOwnListing: judgeOwnOnly,
            limitedUnitPrice: wasLimited ? limitedPrice : 0);
          toWrite = PostComparePrice.ToWrite(postGate.Verdict, boardPrice, limitedPrice, limitedFloorPrice);

          // Persist real live home-world competing prices in LiveBoardQuoteMemory (0.2.8.37) so
          // stale Universalis uploads do not force repeat blind-listings across sessions.
          if (isLiveHomeWorld && resolvedItemId != 0 && !judgeOwnOnly && judgeBoardPrice > 0)
          {
            AutoMarketService.RecordLiveBoardQuote(resolvedItemId, itemHq, judgeBoardPrice);
            if (!ItemVendorPrice.Vendorable(sheetPriceLow) && Plugin.Configuration.AutoMarketValueGateEnabled)
            {
              var gateThreshold = Math.Max(Plugin.Configuration.AutoMarketValueGateThresholdGil, 0);
              var liveBelowThreshold = gateThreshold > 0
                && totalSellableQty > 0
                && MarketGate.NetRevenue(judgeBoardPrice, totalSellableQty) <= gateThreshold;
              if (postGate.Verdict == PostCompareVerdict.CancelPullAndHold || liveBelowThreshold)
                AutoMarketService.RecordUnvendorableHold(resolvedItemId, itemHq, judgeBoardPrice);
              else if (postGate.Verdict == PostCompareVerdict.Accept && gateThreshold > 0 && totalSellableQty > 0)
                AutoMarketService.ClearUnvendorableHold(resolvedItemId, itemHq);
            }
          }

          // Judged on the limited price alone, ignoring whose listing it is, this would have pulled.
          var onLimitedPrice = Judge(limitedPrice, referenceIsOwnListing: false, limitedUnitPrice: 0);
          if (PostComparePrice.PreventedPull(onLimitedPrice.Verdict, postGate.Verdict))
            Svc.Log.Information($"[LMC] post-compare gate: kept {itemName} (item {resolvedItemId}, slot #{mappedSlot}, x{listingQty}) - not pulled: board price {judgeBoardPrice:N0} gil{(judgeOwnOnly ? " is taken from an own listing" : string.Empty)}, price after limits {limitedPrice:N0} gil");

          if (postGate.Verdict == PostCompareVerdict.AcceptAtVendorFloor)
          {
            // Cache the board price, not the floor: every other listing of the item is judged on the board.
            _cachedPrices.TryAdd(itemName, new CachedPrice(boardPrice, _newPriceFromUniversalis, _newPriceIsOwnListing, _newPriceCompetingMarket));
            Svc.Log.Information($"[LMC] post-compare gate: {itemName} (item {resolvedItemId}, slot #{mappedSlot}, x{listingQty}) - {postGate.Reason}; placeholder is not being withdrawn, pricing it at {limitedFloorPrice:N0} gil (just above the vendor payout)");
          }

          if (toWrite == null)
          {
            _cachedPrices.TryAdd(itemName, new CachedPrice(boardPrice, _newPriceFromUniversalis, _newPriceIsOwnListing, _newPriceCompetingMarket));
            if (mappedSlot >= 0)
              _newOnlyPendingSlots.Remove(mappedSlot);

            var rejectedCutPct = ((float)limitedPrice - _oldPrice.Value) / _oldPrice.Value * 100f;
            MarketTelemetry.RecordDecision(
              itemName, rawItemName,
              _oldPrice.Value, boardPrice, limitedPrice,
              _newPriceFromUniversalis, _newPriceFromCache, usedDefaultAmount,
              wasLimited, isPlaceholder, aborted: true, rejectedCutPct,
              log: Plugin.Configuration.DecisionTelemetry);

            var actionText = postGate.Verdict switch
            {
              PostCompareVerdict.CancelPullAndVendor => "cancelling price, pulling listing to vendor",
              PostCompareVerdict.CancelPullAndHold => "cancelling placeholder and pulling back to inventory (held)",
              _ => "cancelling price update to avoid selling at a loss",
            };
            Svc.Log.Information($"[LMC] post-compare gate: {itemName} (item {resolvedItemId}, slot #{mappedSlot}, x{listingQty}) - {postGate.Reason}; {actionText}");
            if (Plugin.Configuration.ShowAutoMarketMessages)
              Communicator.PrintInfo($"post-compare gate: {itemName} ({postGate.Reason}) - {actionText}");

            if ((postGate.Verdict is PostCompareVerdict.CancelPullAndVendor or PostCompareVerdict.CancelPullAndHold)
                && pullTarget is { } reservedTarget
                && !_postPinchPulls.Any(p => p.Slot == mappedSlot))
            {
              _postPinchPulls.Add(new PostPinchPull(
                mappedSlot,
                resolvedItemId,
                itemHq,
                listingQty,
                _oldPrice.Value,
                boardPrice,
                postGate.Verdict == PostCompareVerdict.CancelPullAndVendor,
                matchedRule,
                postGate.Reason,
                reservedTarget));
            }

            ECommons.Automation.Callback.Fire(&retainerSell->AtkUnitBase, true, 1); // cancel
            ui->Close(true);
            return true;
          }
        }

        var priceToWrite = toWrite!.Value; // a null already left through the cancel path
        var cutPercentage = ((float)priceToWrite - _oldPrice.Value) / _oldPrice.Value * 100f;
        // A placeholder listing is always allowed to drop to the real price; the max-cut guard is for real listings.
        var priceAccepted = isPlaceholder || cutPercentage >= -Plugin.Configuration.MaxUndercutPercentage;
        if (priceAccepted)
        {
          Svc.Log.Debug("[LMC] setting new price");
          // Never cache the configured default: read back from the cache it would pass for a live board
          // price, and the post-compare gate could pull and vendor on it.
          if (!usedDefaultAmount)
            _cachedPrices.TryAdd(itemName, new CachedPrice(boardPrice, _newPriceFromUniversalis, _newPriceIsOwnListing, _newPriceCompetingMarket));
          retainerSell->AskingPrice->SetValue(priceToWrite);

          // 0.2.5.0: one unconditional Information line per price the pass actually writes -
          // item, the price it replaced, the price it set, and where the price came from. Until
          // now the only per-decision record was the optional MT| decision tap (DecisionTelemetry
          // flag), so with the flag off a placeholder listing that never repriced was almost
          // traceless and "did the placeholder->market reprice land?" was unanswerable from the
          // plugin log. Id is best-effort; 0 prints as-is.
          ItemNameResolver.TryGetItemId(itemName, rawItemName, out var repriceItemId);
          var repriceSource = usedDefaultAmount ? PinchRepriceLog.SourceDefault
            : _newPriceFromCache ? PinchRepriceLog.SourceCache
            : _newPriceFromUniversalis ? PinchRepriceLog.SourceUniversalis
            : PinchRepriceLog.SourceComparePrices;
          Svc.Log.Information($"[LMC] {PinchRepriceLog.Format(repriceItemId, itemName, _oldPrice.Value, priceToWrite, repriceSource, isPlaceholder)}");

          if (isPlaceholder)
            Communicator.PrintNewListingPriced(itemName, priceToWrite, _newPriceFromUniversalis);
          else
            Communicator.PrintPriceUpdate(itemName, _oldPrice.Value, priceToWrite, cutPercentage, _newPriceFromUniversalis);
        }
        else
          Communicator.PrintAboveMaxCutError(itemName);

        // Decision tap. With the flag ON the MT| line is logged with the resolved item id; with it OFF
        // (the default) a light copy - item id and quantity 0, so no Item-sheet scan - is kept only in
        // the in-memory ring a problem report dumps (2026-09-21). One line per price decision, never
        // per frame. Both outcomes are recorded - an abort writes no price and is otherwise almost
        // traceless, which makes it the single most interesting line in the plugin.
        MarketTelemetry.RecordDecision(
          itemName, rawItemName,
          _oldPrice.Value, boardPrice, priceToWrite,
          _newPriceFromUniversalis, _newPriceFromCache, usedDefaultAmount,
          wasLimited, isPlaceholder, aborted: !priceAccepted, cutPercentage,
          log: Plugin.Configuration.DecisionTelemetry);

        ECommons.Automation.Callback.Fire(&retainerSell->AtkUnitBase, true, 0); // confirm
        ui->Close(true);
        return true;
      }
      return false;
    }
    finally
    {
      // 0.2.8.14: while the sale-history lookup is pending the candidate (-1, "board empty") must
      // survive the retry. Clearing it here made the early `!_newPrice.HasValue` return win on every
      // later tick, so the 6 s deadline above was unreachable and a lost answer waited out the task
      // manager's hard limit, which clears the whole chain.
      if (_holdPriceState)
        _holdPriceState = false;
      else
      {
        _oldPrice = null;
        _newPrice = null;
        _newPriceFromUniversalis = false;
        _newPriceFromCache = false;
        _newPriceIsOwnListing = false;
        _newPriceCompetingMarket = -1;
        _skipCurrentItem = false;
      }
    }
  }

  private bool _holdPriceState;

  private void MBHandler_NewPriceReceived(object? sender, NewPriceEventArgs e)
  {
    Svc.Log.Debug($"[LMC] new price received: {e.NewPrice}");
    _newPrice = e.NewPrice;
    _newPriceFromUniversalis = false;
    _newPriceFromCache = false;
    _newPriceIsOwnListing = e.OwnListing;
    _newPriceCompetingMarket = e.CompetingMarketPrice;
  }

  private static unsafe string GetRetainerSellItemName(AddonRetainerSell* addon) => addon->ItemName->NodeText.GetText();

  private static unsafe string GetRetainerSellRawItemName(AddonRetainerSell* addon) => addon->ItemName->NodeText.ToString();

  private static int ApplyItemPriceLimits(string itemName, string rawItemName, int price)
  {
    if (!ItemNameResolver.TryGetItemId(itemName, rawItemName, out var itemId))
      return price;
    return ApplyItemPriceLimitsById(itemId, price);
  }

  private static int ApplyItemPriceLimitsById(uint itemId, int price)
  {
    var limit = Plugin.Configuration.GetItemPriceLimit(itemId);
    return limit?.Apply(price) ?? price;
  }

  private void StartUniversalisPriceRequest(string itemName, string rawItemName)
  {
    CancelUniversalisPriceRequest();

    var requestId = ++_universalisPriceRequestId;
    _newPriceFromUniversalis = false;
    _newPriceIsOwnListing = false;
    _newPriceCompetingMarket = -1;
    _universalisPriceRequestCts = new CancellationTokenSource();
    _ = CompleteUniversalisPriceRequest(itemName, rawItemName, requestId, _universalisPriceRequestCts.Token);
  }

  private async Task CompleteUniversalisPriceRequest(string itemName, string rawItemName, int requestId, CancellationToken cancellationToken)
  {
    var price = -1;
    try
    {
      price = await _universalisPriceProvider.GetNewPrice(itemName, rawItemName, cancellationToken).ConfigureAwait(false);
    }
    // 0.2.8.14: only OUR cancel returns silently. The HttpClient's own 8 s timeout is also an
    // OperationCanceledException; swallowing it delivered no answer at all and left the row step
    // waiting out the task manager's hard limit (the GateWait lesson of 0.1.19.0, missed here).
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
    catch (Exception ex) { Svc.Log.Warning(ex, $"[LMC] failed to fetch Universalis price for {itemName}"); }

    await Svc.Framework.RunOnFrameworkThread(() =>
    {
      if (_disposed || requestId != _universalisPriceRequestId)
        return;
      Svc.Log.Debug($"[LMC] Universalis price received: {price}");
      _newPrice = price;
      _newPriceFromUniversalis = price > 0;
      _newPriceFromCache = false;
      _newPriceIsOwnListing = false;
      _newPriceCompetingMarket = -1;
    });
  }

  /// <summary>
  /// Fires the empty-board recent-sales lookup. Mirrors <see cref="StartUniversalisPriceRequest"/> - same
  /// request-id guard, same framework-thread handoff - and lands in the same <c>_newPrice</c>, so a
  /// history price is written, cached, limited and logged exactly like any other candidate.
  /// </summary>
  private void StartSaleHistoryRequest(string itemName, string rawItemName)
  {
    CancelUniversalisPriceRequest();

    var requestId = ++_universalisPriceRequestId;
    _newPriceFromUniversalis = false;
    _newPriceIsOwnListing = false;
    _newPriceCompetingMarket = -1;
    _universalisPriceRequestCts = new CancellationTokenSource();
    var token = _universalisPriceRequestCts.Token;

    _ = Task.Run(async () =>
    {
      var price = -1;
      try
      {
        price = await _universalisPriceProvider.GetSaleHistoryPrice(itemName, rawItemName, token).ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
      catch (Exception ex) { Svc.Log.Warning(ex, $"[LMC] failed to fetch the recent-sales price for {itemName}"); }

      await Svc.Framework.RunOnFrameworkThread(() =>
      {
        if (_disposed || requestId != _universalisPriceRequestId)
          return;
        Svc.Log.Debug($"[LMC] recent-sales price received: {price}");
        _newPrice = price;
        _newPriceFromUniversalis = price > 0;
        _newPriceFromCache = false;
        _newPriceIsOwnListing = false;
        _newPriceCompetingMarket = -1;
        _historyRequestDone = true;
        _lastUniversalisRefusalReason = price > 0 ? null
          : UniversalisPriceProvider.LastHistoryRefusal ?? "Universalis returned no usable sale history";
      });
    }, token);
  }

  private void CancelUniversalisPriceRequest()
  {
    _universalisPriceRequestId++;
    _universalisPriceRequestCts?.Cancel();
    _universalisPriceRequestCts?.Dispose();
    _universalisPriceRequestCts = null;
  }

  private unsafe void SkipRetainerDialog(AddonEvent type, AddonArgs args)
  {
    if (!_taskManager.IsBusy)
      RemoveTalkAddonListeners();
    else if (((AtkUnitBase*)args.Addon.Address)->IsVisible)
      new AddonMaster.Talk(args.Addon).Click();
  }

  private void RetainerSellPostSetup(AddonEvent type, AddonArgs args)
  {
    if (_taskManager.IsBusy)
      return;

    // Fresh prices for a manual post (upstream Dagobert 1c4877485): the previous session's
    // cached board prices, in-flight lookups and per-run gates must not leak into this one.
    ClearState();

    if (Plugin.Configuration.EnablePostPinchkey && Plugin.KeyState[Plugin.Configuration.PostPinchKey])
    {
      _taskManager.Enqueue(() => Bounded("ClickComparePrice", -1, StallPolicy.RowStepSoftMs, "the price dialog (RetainerSell) to be ready", ClickComparePrice), "ClickComparePricePosted");
      _taskManager.DelayNext(Plugin.Configuration.MarketBoardKeepOpenMS);
      _taskManager.Enqueue(() => Bounded("SetNewPrice", -1, StallPolicy.PriceStepSoftMs, "a market price (board reply or sale-history answer)", SetNewPrice, lastOfRow: true), "SetNewPricePosted");
    }
  }

  private void RemoveTalkAddonListeners()
  {
    Svc.AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "Talk", SkipRetainerDialog);
    Svc.AddonLifecycle.UnregisterListener(AddonEvent.PostUpdate, "Talk", SkipRetainerDialog);
  }

  private static unsafe Vector2 GetNodePosition(AtkResNode* node)
  {
    var pos = new Vector2(node->X, node->Y);
    var par = node->ParentNode;
    while (par != null)
    {
      pos *= new Vector2(par->ScaleX, par->ScaleY);
      pos += new Vector2(par->X, par->Y);
      par = par->ParentNode;
    }
    return pos;
  }

  /// <summary>
  /// What the overlay must keep clear of (issue #12): the window's visible header buttons (close,
  /// config, help), read from the window component, and the game's own visible content in the
  /// anchor's header slot (the anchor node, its children and its siblings: on the retainer list the
  /// venture count and its icon). A header button read off-window (not laid out yet) is not trusted;
  /// when the close button is not read, its box comes from the window's own geometry.
  /// </summary>
  private static unsafe (List<OverlayPlacement.Box> Buttons, List<OverlayPlacement.Box> Content, bool CloseRead, float TitleRight) KeepClear(AtkUnitBase* addon, AtkResNode* anchor, float scale)
  {
    var buttons = new List<OverlayPlacement.Box>();
    var content = new List<OverlayPlacement.Box>();

    AddDrawnContent(content, anchor);
    for (var child = anchor->ChildNode; child != null; child = child->PrevSiblingNode)
      AddDrawnContent(content, child);
    var parent = anchor->ParentNode;
    if (parent != null && parent != addon->RootNode)
      for (var sibling = parent->ChildNode; sibling != null; sibling = sibling->PrevSiblingNode)
        if (sibling != anchor)
          AddDrawnContent(content, sibling);

    var window = addon->WindowNode;
    if (window == null)
      return (buttons, content, false, float.NaN);

    var frame = &window->AtkResNode;
    var framePos = GetNodePosition(frame);
    var frameBox = new OverlayPlacement.Box(
      new System.Numerics.Vector2(framePos.X, framePos.Y),
      new System.Numerics.Vector2(frame->Width * scale, frame->Height * scale));

    var closeRead = false;
    var titleRight = float.NaN;
    var component = window->Component;
    if (component != null)
    {
      // The window's title and subtitle (window component nodes 3 and 4): the overlay grows left
      // toward them, so their right edge is logged with the overlay's left edge.
      foreach (var id in OverlayPlacement.TitleNodeIds)
      {
        var text = component->GetNodeById(id);
        if (text == null || !text->IsVisible() || text->Type != NodeType.Text || ((AtkTextNode*)text)->NodeText.ToString().Trim().Length == 0)
          continue;
        var box = new OverlayPlacement.Box(
          new System.Numerics.Vector2(text->ScreenX, text->ScreenY),
          new System.Numerics.Vector2(text->Width * scale, text->Height * scale));
        if (OverlayPlacement.Inside(box, frameBox))
          titleRight = float.IsNaN(titleRight) ? box.Right : MathF.Max(titleRight, box.Right);
      }

      foreach (var id in OverlayPlacement.HeaderButtonNodeIds)
      {
        var button = component->GetNodeById(id);
        if (button == null || !button->IsVisible())
          continue;
        var box = new OverlayPlacement.Box(
          new System.Numerics.Vector2(button->ScreenX, button->ScreenY),
          new System.Numerics.Vector2(button->Width * scale, button->Height * scale));
        if (!OverlayPlacement.Inside(box, frameBox))
          continue;
        buttons.Add(box);
        closeRead |= id == OverlayPlacement.HeaderButtonNodeIds[0];
      }
    }

    if (!closeRead)
      buttons.Add(OverlayPlacement.FallbackClose(frameBox, scale));
    return (buttons, content, closeRead, titleRight);
  }

  /// <summary>Adds a node's box when the game draws it with something in it: an image, a component, or non-empty text.</summary>
  private static unsafe void AddDrawnContent(List<OverlayPlacement.Box> boxes, AtkResNode* node)
  {
    if (node == null || node->Width == 0 || node->Height == 0)
      return;
    for (var p = node; p != null; p = p->ParentNode)
      if (!p->IsVisible())
        return;
    var isContent = node->Type == NodeType.Image
      || (ushort)node->Type >= 1000
      || (node->Type == NodeType.Text && ((AtkTextNode*)node)->NodeText.ToString().Trim().Length > 0);
    if (!isContent)
      return;
    var pos = GetNodePosition(node);
    var nodeScale = GetNodeScale(node);
    boxes.Add(new OverlayPlacement.Box(
      new System.Numerics.Vector2(pos.X, pos.Y),
      new System.Numerics.Vector2(node->Width * nodeScale.X, node->Height * nodeScale.Y)));
  }

  private readonly Dictionary<string, string> _overlayPlacementLogged = new();

  /// <summary>
  /// One log line per change in what an overlay keeps clear of and by how much (whole UI-scaled
  /// pixels): its right edge against the header buttons and the game's content, and its left edge
  /// (this frame's window position) against the window title it grows toward.
  /// </summary>
  private void LogOverlayPlacement(string addonName, float anchorLeft, float anchorRight, float right, float left, float scale,
    (List<OverlayPlacement.Box> Buttons, List<OverlayPlacement.Box> Content, bool CloseRead, float TitleRight) keepClear)
  {
    static float Clearance(List<OverlayPlacement.Box> boxes, float anchorLeft, float right)
    {
      var c = float.PositiveInfinity;
      foreach (var b in boxes)
        if (b.Right > anchorLeft)
          c = MathF.Min(c, b.Left - right);
      return c;
    }
    var buttonClear = Clearance(keepClear.Buttons, anchorLeft, right);
    var contentClear = Clearance(keepClear.Content, anchorLeft, right);
    var titleClear = float.IsNaN(keepClear.TitleRight) ? float.NaN : left - keepClear.TitleRight;
    var pulled = right < anchorRight - 0.5f;
    var key = $"{keepClear.Buttons.Count}|{keepClear.Content.Count}|{keepClear.CloseRead}|{pulled}|{MathF.Round(buttonClear / scale)}|{MathF.Round(contentClear / scale)}|{MathF.Round(titleClear / scale)}";
    if (_overlayPlacementLogged.TryGetValue(addonName, out var last) && last == key)
      return;
    _overlayPlacementLogged[addonName] = key;
    static string Px(float v) => float.IsPositiveInfinity(v) ? "none to its right" : $"{v:0} px clear";
    var title = float.IsNaN(titleClear) ? "no window title read" : titleClear >= 0 ? $"left edge {titleClear:0} px clear of the window title" : $"left edge OVERLAPS the window title by {-titleClear:0} px";
    Svc.Log.Information($"[LMC] overlay {addonName}: right edge {anchorRight - right:0} px left of its anchor; header buttons {Px(buttonClear)} ({keepClear.Buttons.Count}, close button {(keepClear.CloseRead ? "read from the window" : "from window geometry")}); game content {Px(contentClear)} ({keepClear.Content.Count}); {title}");
  }

  private static unsafe Vector2 GetNodeScale(AtkResNode* node)
  {
    if (node == null) return new Vector2(1, 1);
    var scale = new Vector2(node->ScaleX, node->ScaleY);
    while (node->ParentNode != null)
    {
      node = node->ParentNode;
      scale *= new Vector2(node->ScaleX, node->ScaleY);
    }
    return scale;
  }

  /// <summary>
  /// The run's closing chat line, plus the announce-then-fail guard (0.1.15.0): a run that announced
  /// vendoring and then executed none of it (the leg never ran - chain died, menu never came back)
  /// says the shortfall in chat, not just in the log.
  /// </summary>
  /// <summary>0.2.6.0: stamps the run boundary in the log (DoneLine.RunStartLogLine, case 156).</summary>
  private void BeginRun() => Svc.Log.Information($"[LMC] {AutoMarket.DoneLine.RunStartLogLine(++_runSeq)}");

  private void AnnounceRunDone()
  {
    _chainOpen = false;
    // 0.1.15.1: with the leg running inside each retainer's session, counters at zero here mean the
    // leg genuinely never executed (chain died before the trigger) - the per-retainer trail is in
    // the log either way.
    if (_vendorPlannedCount > 0 && _vendoredThisRun == 0 && _vendorFailedThisRun == 0)
    {
      Svc.Log.Error($"[LMC] vendor: planned {_vendorPlannedCount} op(s) but the leg never executed");
      if (Plugin.Configuration.ShowAutoMarketMessages)
        Communicator.PrintInfo($"value gate: 0 of {_vendorPlannedCount} planned stack(s) were vendored - the leg did not run (see log)");
    }
    Communicator.PrintSweepDone(_listedTotal, _listingFailures, _vendoredThisRun, 0, _vendorFailedThisRun, _pulledThisRun, _unconfirmedThisRun, _routingMovedOk, _runSeq);
  }

  /// <summary>
  /// 0.1.44.0: the settle gate as a retry step. False (retry next framework tick) while the
  /// session for expectedName is still swapping containers; true once settled OR at the 6s soft
  /// deadline (proceed with a WARN - per-move identity checks still guard every fire). Must never
  /// pend past the task manager's 10s per-step limit, hence the internal deadline.
  /// 0.1.48.0: records the outcome in _routingSessionSettled - true on a clean settle, false on
  /// the deadline path. The routing-move entry points fail closed on false (skip moves, stock
  /// stays put); pulls and listings still proceed.
  /// </summary>
  private bool? WaitRoutingSettled(string expectedName)
  {
    if (_settleDeadline == 0)
      _settleDeadline = Environment.TickCount64 + 6000;
    if (AutoMarketService.RetainerSessionSettled(expectedName))
    {
      _settleDeadline = 0;
      _routingSessionSettled = true;
      return true;
    }
    if (Environment.TickCount64 >= _settleDeadline)
    {
      _settleDeadline = 0;
      _routingSessionSettled = false;
      Svc.Log.Warning($"[LMC] routing move: retainer session for '{expectedName}' did not settle within 6s (pages still loading or switching); proceeding - per-move identity checks still guard every fire");
      return true;
    }
    return false;
  }

  /// <summary>
  /// 0.1.52.0: disk persistence for the reconciliation ledger. The in-memory ledger proved
  /// insufficient on its own: locally-OK routing moves that never stick server-side are
  /// skipped only while the entry lives, and a plugin reload wipes every entry - so the
  /// first sweep after a reload re-planned the identical pull-outs an earlier sweep had
  /// already moved OK (bags filled to zero free slots mid-run). The file holds the same
  /// session-qualified keys with last-OK UTC stamps; entries older than
  /// RoutingMove.ReconcileLedgerMaxAge are dropped on load, and the ordinary per-sweep
  /// prune keeps dropping landed stock afterwards - so genuinely new misplaced stock still
  /// routes, and a reload only ever costs the quarantine, never a throw. All IO is
  /// best-effort: a missing, half-written, or unloadable file degrades to an empty ledger
  /// (today's behavior), never to a failed sweep.
  /// </summary>
  private static string ReconcileLedgerPath()
    => Path.Combine(Plugin.PluginInterface.ConfigDirectory.FullName, "lmc_routing_reconcile.txt");

  private void LoadReconcileLedger()
  {
    try
    {
      var path = ReconcileLedgerPath();
      if (!File.Exists(path))
        return;
      var text = File.ReadAllText(path);
      // 0.1.55.0: a ledger written before the relay-reuse fix is discarded once instead of
      // migrated. Its entries were recorded when a slot the mover itself re-filled still counted
      // as a move the server refused, so the file mostly holds stacks that were never stuck (173
      // of 179 entries on the 2026-09-16 sweeps) and, because a present entry is never pruned,
      // held them permanently. The reset happens once: the file is rewritten with the marker.
      // 0.1.56.0: the marker moved on again, because a ledger written by 0.1.55.0 still holds one
      // entry per move that landed - the state that made the following sweep skip 96 stacks.
      if (!string.IsNullOrWhiteSpace(text)
          && !text.StartsWith(RoutingMove.LedgerFormatMarker, StringComparison.Ordinal))
      {
        Svc.Log.Information("[LMC] routing reconcile: the saved ledger was written before quarantine was narrowed to refused moves and is discarded once - every stack it held re-plans normally from now on");
        SaveReconcileLedger();
        return;
      }
      var loaded = RoutingMove.ParseReconcileLedger(text, DateTime.UtcNow);
      foreach (var entry in loaded)
        if (!_routingReconcileSkip.TryGetValue(entry.Key, out var existing) || entry.Value > existing)
          _routingReconcileSkip[entry.Key] = entry.Value;
      if (loaded.Count > 0)
        Svc.Log.Information($"[LMC] routing reconcile: restored {loaded.Count} previously-moved stack(s) from the saved ledger - stacks a previous session moved OK but found still in place stay put instead of re-moving");
    }
    catch (Exception ex)
    {
      Svc.Log.Warning($"[LMC] routing reconcile: saved ledger unreadable, starting empty ({ex.Message})");
    }
  }

  private void SaveReconcileLedger()
  {
    try
    {
      File.WriteAllText(ReconcileLedgerPath(), RoutingMove.SerializeReconcileLedger(_routingReconcileSkip));
    }
    catch (Exception ex)
    {
      Svc.Log.Warning($"[LMC] routing reconcile: saved ledger unwritable, quarantine lasts this session only ({ex.Message})");
    }
  }

  /// <summary>
  /// 0.1.50.0: drops this session's reconciliation-ledger entries whose stack no longer appears
  /// in a fresh snapshot (the move landed, or the stock otherwise moved on) so the ledger only
  /// ever skips stacks that are STILL sitting where a previous sweep moved them from. Only keys
  /// for this session are considered - retainer page containers are the same InventoryType
  /// values for every retainer, so another session's snapshot cannot speak for this one's slots.
  /// Called before every routing plan; the planner itself does the skipping from the ledger.
  /// 0.1.51.0: absence alone no longer prunes - the 0.1.50.0 log showed rollbacks propagating
  /// slower than the prune (verified empty, pruned as landed, back two minutes later, re-fired).
  /// An absent entry is pruned only once it is older than ReconcileStickyWindow; present entries
  /// are still never pruned (see RoutingMove.ShouldPruneReconcileEntry, pinned by harness
  /// cases 103-105).
  /// 0.1.53.0: live 24-hour expiry - entries at or past RoutingMove.ReconcileLedgerMaxAge are
  /// dropped ledger-wide even when the stack is still in place, so a quarantined stack gets one
  /// visible re-attempt per window instead of sitting skipped forever (the 0.1.52.0 cap only ran
  /// on load). A re-attempt that still does not stick re-records with a fresh stamp, bounding a
  /// permanently failing move to one retry per window, never every sweep. Dropped keys are
  /// remembered in _retriedReconcileKeys so the post-execution reconcile line can report the
  /// retry outcome (landed vs still stuck).
  /// </summary>
  /// <summary>
  /// 0.1.57.0: grades the previous session's routing moves for this retainer, now that the
  /// session has closed and the game has re-sent its pages. Every earlier probe read the move
  /// within a second of firing, while the client still showed its own optimistic result, so every
  /// move graded landed and the ledger stayed empty - which is what made the mover re-fire the
  /// same pull-outs and deposits sweep after sweep with nothing ever staying put. A move that did
  /// not survive the session boundary is quarantined under the same ledger key the planner
  /// already skips on, so the stack stops shuttling, shows up in the in-game Quarantined moves
  /// list, and gets its one bounded retry per 24-hour window like any other held stack.
  /// Runs only on a settled session: on an unsettled one the loaded pages can still be the
  /// previous retainer's, and grading against those would quarantine correctly-placed stock.
  /// </summary>
  private void VerifyRoutingPersistence(string session)
  {
    var name = session?.Trim() ?? string.Empty;
    if (name.Length == 0 || _routingPendingVerify.Count == 0 || !_routingSessionSettled)
      return;
    var mine = _routingPendingVerify
      .Where(p => CategoryRouter.RetainerNamesEqual(p.SessionRetainer, name))
      .ToList();
    if (mine.Count == 0)
      return;
    _routingPendingVerify.RemoveAll(p => CategoryRouter.RetainerNamesEqual(p.SessionRetainer, name));
    var lost = AutoMarketService.GradeRoutingMovePersistence(mine);
    if (lost.Count == 0)
    {
      Svc.Log.Information($"[LMC] routing persistence: all {mine.Count} move(s) from the previous '{name}' session are still in place now that its pages have been sent again");
      return;
    }
    var now = DateTime.UtcNow;
    foreach (var key in lost)
      _routingReconcileSkip[key] = now;
    SaveReconcileLedger();
    Svc.Log.Warning($"[LMC] routing persistence: {lost.Count} of {mine.Count} move(s) made in the previous '{name}' session did NOT survive that session closing - the game did not keep them. Those stacks are quarantined (visible in the Quarantined moves list) instead of being moved again every sweep: {string.Join(", ", lost.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
    if (Plugin.Configuration.ShowAutoMarketMessages && !_routingPersistenceAnnounced)
    {
      _routingPersistenceAnnounced = true;
      Communicator.PrintInfo($"routing: {lost.Count} move(s) did not stay on {name} once the session closed - held, and listed under Quarantined moves");
    }
  }

  private void PruneReconcileSkip(string session)
  {
    if (_routingReconcileSkip.Count == 0)
      return;
    var now = DateTime.UtcNow;
    var expired = _routingReconcileSkip.Where(k => RoutingMove.IsReconcileEntryExpired(k.Value, now)).ToList();
    if (expired.Count > 0)
    {
      var retried = 0;
      foreach (var entry in expired)
        if (_routingReconcileSkip.Remove(entry.Key))
        {
          _retriedReconcileKeys.Add(entry.Key);
          retried++;
        }
      Svc.Log.Information($"[LMC] routing reconcile: {retried} quarantined stack(s) reached the 24-hour retry age - re-planning them once this sweep (the retry outcome lands in the reconcile line after execution): {string.Join(", ", expired.Select(e => e.Key.Substring(e.Key.IndexOf('|') + 1)))}");
      SaveReconcileLedger();
      if (_routingReconcileSkip.Count == 0)
        return;
    }
    var prefix = (session?.Trim() ?? string.Empty) + "|";
    var mine = _routingReconcileSkip.Where(k => k.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
    if (mine.Count == 0)
      return;
    var present = new HashSet<string>(AutoMarketService.SnapshotStock()
      .Select(s => $"{s.Container}:{s.Slot}:{s.ItemId}:{(s.HQ ? "hq" : "nq")}"));
    var pruned = 0;
    foreach (var entry in mine)
      if (RoutingMove.ShouldPruneReconcileEntry(entry.Value, present.Contains(entry.Key.Substring(prefix.Length)), now))
        if (_routingReconcileSkip.Remove(entry.Key))
          pruned++;
    if (pruned > 0)
    {
      Svc.Log.Information($"[LMC] routing reconcile: {pruned} previously-moved stack(s) for '{session}' are no longer in place (landed or moved on) - back in the routing plan");
      // 0.1.52.0: keep the saved ledger consistent with the live one, or a reload would
      // resurrect entries this sweep already proved landed.
      SaveReconcileLedger();
    }
  }

  /// <summary>
  /// 0.1.53.0: sorted snapshot of the live reconciliation ledger for the quarantined-moves list
  /// in the config UI (wired in Plugin.cs). Key order matches the ledger file, so the in-game
  /// list and the on-disk file read the same way.
  /// </summary>
  internal IReadOnlyList<(string Key, DateTime RecordedAtUtc)> GetReconcileLedgerSnapshot()
    => _routingReconcileSkip.OrderBy(k => k.Key, StringComparer.Ordinal)
      .Select(k => (k.Key, k.Value)).ToList();

  /// <summary>
  /// 0.1.58.0: releases one quarantined stack from the in-game Quarantined moves list, so a hold
  /// left over from a transient condition does not have to sit out its whole 24-hour window before
  /// it is tried again. Only the skip entry goes; nothing is moved here. The released key is put
  /// into the retry set, so the next sweep's reconcile line reports whether the re-attempt landed
  /// or went straight back into quarantine, exactly as a 24-hour retry does.
  /// </summary>
  internal bool ReleaseReconcileEntry(string key)
  {
    if (string.IsNullOrEmpty(key) || !_routingReconcileSkip.Remove(key))
      return false;
    _retriedReconcileKeys.Add(key);
    SaveReconcileLedger();
    Svc.Log.Information($"[LMC] routing reconcile: 1 quarantined stack released from the config window - it re-plans on the next sweep: {key.Substring(key.IndexOf('|') + 1)}");
    return true;
  }

  /// <summary>0.1.58.0: releases every quarantined stack at once. See <see cref="ReleaseReconcileEntry"/>.</summary>
  internal int ReleaseAllReconcileEntries()
  {
    if (_routingReconcileSkip.Count == 0)
      return 0;
    var keys = _routingReconcileSkip.Keys.ToList();
    foreach (var key in keys)
      _retriedReconcileKeys.Add(key);
    _routingReconcileSkip.Clear();
    SaveReconcileLedger();
    Svc.Log.Information($"[LMC] routing reconcile: {keys.Count} quarantined stack(s) released from the config window - they re-plan on the next sweep: {string.Join(", ", keys.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
    return keys.Count;
  }

  /// <summary>
  /// 0.1.58.0: a retainer page slot this run emptied on purpose stops being evidence about the
  /// move that filled it. The deferred probe grades a deposit by whether its page slot still holds
  /// the stack, so a stack the value gate vendors at the retainer, or a listing moves onto the
  /// market board, read on the next session as moves the game refused - and their bag slots were
  /// quarantined with a warning although the transfer had landed. Decision is pure
  /// (RoutingMove.DropPendingVerifyAtRetainerSlot, harness case 119); this only logs it.
  /// </summary>
  private void ReleasePendingVerifyAt(int container, int slot, string why)
  {
    var dropped = RoutingMove.DropPendingVerifyAtRetainerSlot(_routingPendingVerify, container, slot);
    if (dropped.Count == 0)
      return;
    var place = $"{AutoMarketService.NameOfContainer((InventoryType)container)}#{slot}";
    Svc.Log.Information($"[LMC] routing persistence: {dropped.Count} move(s) into {place} will not be graded on the next session - this run {why} that stack itself, so the page slot being empty is no evidence the game refused the move: {string.Join(", ", dropped.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
  }

  /// <summary>
  /// 0.1.50.0: records every routing move that reported OK in the cross-sweep reconciliation
  /// ledger, then re-reads their source slots once (VerifyRoutingMovesLanded) for the
  /// per-session landed/stuck evidence. A move whose stack is still in place did not stick
  /// server-side despite rc=0 - the ledger entry makes the next sweep skip it instead of
  /// re-moving it, and the WARN names the stacks so the log alone shows what the server
  /// refused to keep. Runs inside the existing RouteMoveSummary steps: no new step, no added
  /// sweep latency, one synchronous container re-read.
  /// 0.1.55.0: the ledger key aliases on the slot, and the mover's own relay re-fills slots it
  /// just emptied, so "still in place" was being read off this plugin's own moves - permanently,
  /// since a present entry is never pruned. Every slot this execution filled is now excluded from
  /// the stuck grade AND released from the ledger whichever session recorded it, so only a slot
  /// nothing here touched can stand as evidence that the server refused a move.
  /// 0.1.56.0: the ledger holds ONLY the moves graded stuck. Recording every OK move as well made
  /// the skip list a "moved recently" list: the 18:26-18:48 ET sweeps recorded 179 entries, graded
  /// all 179 landed, and the next sweep skipped 96 stacks on them, which is what "nothing moves"
  /// looked like in the inventory. See the recording block below for why the sticky window on a
  /// landed move cannot be told apart from the mover's own relay.
  /// </summary>
  private void RecordRoutingReconciled(List<RoutingMoveOp> okOps)
  {
    if (okOps.Count == 0)
      return;
    var now = DateTime.UtcNow;
    // 0.1.55.0: the slots this execution filled itself. Anything sitting in one of them is there
    // because the mover put it there, never because the server refused an earlier move.
    var relaySlots = okOps.Where(o => o.DstSlot >= 0)
      .Select(o => RoutingMove.ReconcileSlotSuffix(o.DstContainer, o.DstSlot, o.ItemId, o.HQ))
      .Distinct(StringComparer.Ordinal)
      .ToList();
    var stuck = AutoMarketService.VerifyRoutingMovesLanded(okOps);
    // 0.1.55.0: a source slot that reads occupied because a LATER move in this same batch relayed
    // the same item back into it landed fine - it must not be graded as a refused move.
    var relayReused = stuck.Where(k => relaySlots.Any(sfx => RoutingMove.ReconcileKeyMatchesSlot(k, sfx))).ToList();
    if (relayReused.Count > 0)
    {
      stuck = stuck.Where(k => !relayReused.Contains(k)).ToList();
      Svc.Log.Information($"[LMC] routing reconcile: {relayReused.Count} move(s) read still-in-place only because this sweep relayed the same item back into the source slot - graded landed, not quarantined: {string.Join(", ", relayReused.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
    }
    // 0.1.56.0: only a move graded stuck goes into the quarantine ledger. Until now every move
    // that reported OK was recorded and the planner skipped any stack matching one of those keys
    // for the sticky window, so the ledger was a "moved recently" list rather than a quarantine:
    // the 18:26-18:48 ET sweeps recorded 179 entries, graded every one of them landed, and the
    // next sweep skipped 96 stacks on them. The sticky window was there to catch a move the
    // server rolled back after the re-read, but the same key is what the mover's own relay
    // rebuilds legitimately (a deposit frees a slot, a later pull-out of that item takes it), so
    // it produced false holds only. A stack that really comes back is caught by the re-read on
    // the sweep that moves it again, which is the one piece of evidence that a move did not stick.
    foreach (var key in stuck)
      _routingReconcileSkip[key] = now;
    // 0.1.57.0: every move that got past the immediate probe is only PROVISIONALLY landed - the
    // client cannot yet tell its own optimistic view apart from a move the game kept. Queue the
    // retainer side of each one for the deferred probe on this retainer's next session.
    foreach (var op in okOps)
    {
      var pendKey = RoutingMove.ReconcileKey(op.SessionRetainer, op.SrcContainer, op.SrcSlot, op.ItemId, op.HQ);
      if (stuck.Contains(pendKey))
        continue;
      var retContainer = op.Leg == MoveLeg.BagsToRetainer ? op.DstContainer : op.SrcContainer;
      var retSlot = op.Leg == MoveLeg.BagsToRetainer ? op.DstSlot : op.SrcSlot;
      if (retContainer < 0 || retSlot < 0)
        continue;
      _routingPendingVerify.RemoveAll(p => string.Equals(p.Key, pendKey, StringComparison.Ordinal));
      _routingPendingVerify.Add(new RoutingMovePending(pendKey, op.Leg, op.SessionRetainer, retContainer, retSlot, op.ItemId, op.HQ));
    }
    // 0.1.59.0: THE FIX for the two live stacks that sat in the bags for a day. A pending probe
    // records its verdict under the move's SOURCE slot, but it does not grade until the retainer's
    // next session, and by then the mover has refilled that slot several times over. When the
    // stack sitting there is another stack of the same item at the same quality, the quarantine
    // falls on stock that was never moved. A slot this sweep filled itself therefore cancels the
    // probe that named it, exactly as DropReconcileKeysAtSlots already releases the ledger entry
    // (decision is pure: RoutingMove.DropPendingVerifyAtSlots, harness case 120).
    var aliased = RoutingMove.DropPendingVerifyAtSlots(_routingPendingVerify, relaySlots);
    if (aliased.Count > 0)
      Svc.Log.Information($"[LMC] routing persistence: {aliased.Count} move(s) will not be graded on the next session - this sweep pulled another stack of the same item into the slot their ledger key names, so a hold recorded there would stop the new stack instead: {string.Join(", ", aliased.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
    // 0.1.55.0: release every quarantine entry naming a slot this execution filled, whichever
    // session recorded it (see RoutingMove.DropReconcileKeysAtSlots for the evidence). This is
    // what stops the quarantine growing until the sweep appears to move nothing at all.
    var released = RoutingMove.DropReconcileKeysAtSlots(_routingReconcileSkip, relaySlots);
    if (released.Count > 0)
      Svc.Log.Information($"[LMC] routing reconcile: {released.Count} quarantine entry(ies) released - this sweep's own moves filled those slots, so they were never refused moves: {string.Join(", ", released.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
    // 0.1.52.0: persist the ledger with the new stamps, or a reload before the next sweep
    // loses the quarantine and re-fires everything at once.
    SaveReconcileLedger();
    var landed = okOps.Count - stuck.Count;
    // 0.1.53.0: retry-outcome evidence - of this execution's moves, which ones were 24-hour
    // retries, and whether each retry landed or is back in quarantine with a fresh stamp.
    var opKeys = okOps.Select(o => RoutingMove.ReconcileKey(o.SessionRetainer, o.SrcContainer, o.SrcSlot, o.ItemId, o.HQ)).ToList();
    var retriedLanded = opKeys.Count(k => _retriedReconcileKeys.Contains(k) && !stuck.Contains(k));
    var retriedStuck = stuck.Where(k => _retriedReconcileKeys.Contains(k)).ToList();
    foreach (var k in opKeys)
      _retriedReconcileKeys.Remove(k);
    var retryNote = (retriedLanded > 0 || retriedStuck.Count > 0)
      ? $" (24-hour retry outcome: {retriedLanded} landed, {retriedStuck.Count} still stuck and back in quarantine)"
      : string.Empty;
    if (stuck.Count == 0)
    {
      Svc.Log.Information($"[LMC] routing reconcile: {landed}/{okOps.Count} move(s) reported OK and their source slots read empty - whether the game KEPT them is graded on this retainer's next session (0.1.57.0 persistence probe){retryNote}");
      return;
    }
    Svc.Log.Warning($"[LMC] routing reconcile: {landed}/{okOps.Count} move(s) landed - {stuck.Count} still in place (the move did not stick server-side; those stacks stay put next sweep instead of re-moving){retryNote}: {string.Join(", ", stuck.Select(k => k.Substring(k.IndexOf('|') + 1)))}");
  }

  /// <summary>
  /// 0.2.8.30: everything that decides what ONE retainer lists, pulls, prices or vendors starts fresh
  /// here. AutoRetainer hands over one retainer per run, so ClearState did this for it; the retainer
  /// list's sweep walks every retainer in one run and carried this state along - the held (vendor)
  /// rules of the first retainer were still on the list at the second. Run totals do not belong here.
  /// </summary>
  private void BeginRetainerSession()
  {
    // Own listings are recognised by retainer id. The sweep and AutoRetainer paths never filled the
    // list, so a retainer not seen by a single-retainer run read as another seller.
    _mbHandler.PopulateRetainerCache();
    _cachedPrices = [];
    _cachedPricesUseUniversalisDataCenterPrices = Plugin.Configuration.UseUniversalisDataCenterPrices;
    _gateRetryDone = false;
    _routingPulledThisRun.Clear();
    _vendorPlan = null;
    _vendorPlanPlaced = false;
    _inAutoMarketSession = false;
    _postPinchPulls.Clear();
    _noPullSlots.Clear();
    _placeholderSlotsThisRetainer.Clear();
    _missingSellListStalls.Clear();
    AutoMarketService.ResetGateHeld();
  }

  private void ClearState()
  {
    BeginRetainerSession();
    _newPrice = null;
    _newPriceFromUniversalis = false;
    _newPriceFromCache = false;
    _newPriceIsOwnListing = false;
    _newPriceCompetingMarket = -1;
    _skipCurrentItem = false;
    _listedThisRetainer.Clear();
    _expectedRowItems.Clear();
    _rowSlots.Clear();
    _newOnlyPendingSlots.Clear();
    _gateRetryQuotesDone = false;
    _gateRetryCts?.Cancel();
    _gateRetryCts?.Dispose();
    _gateRetryCts = null;
    _currentPinchRow = -1;
    _listedTotal = 0;
    _listingFailures = 0;
    _vendoredThisRun = 0;
    _vendorFailedThisRun = 0;
    _pulledThisRun = 0;
    _routingMovedOk = 0;
    _routingMovedFail = 0;
    _reviewMovedOk = 0;
    _reviewMovedFail = 0;
    _reviewLeftForSpace = 0;
    _reviewSkippedEnrolled = 0;
    _reviewSkippedIneligible = 0;
    _reviewMovedLines.Clear();
    _reviewBagsFull = false;
    _settleDeadline = 0;
    _routingSessionSettled = true;
    _unroutedBagsAnnounced = false;
    _routingPersistenceAnnounced = false;
    _unconfirmedThisRun = 0;
    // 0.1.26.0: the planned count is per-run state too. It was the one vendor counter NOT reset
    // here, so after a retainer planned N ops every later retainer's AnnounceRunDone re-tested
    // retainer one's count against its own zeroed counters and printed a FALSE "vendor: planned N
    // op(s) but the leg never executed" ERROR (and the matching chat line) for a run that vendored
    // N/N - each of the three retainers after the 2026-09-07 18:50 session claimed 0 of 5.
    _vendorPlannedCount = 0;
    _vendorStopRequested = false;
    _vendorStopReason = null;
    _deferredAbortRequested = false;
    _preListPrice = null;
    _preListDone = false;
    CancelPreflightLookup();
    CancelGateLookup();
    CancelUniversalisPriceRequest();
    _retainerCloseSent = false;
    _retainerCloseTicks = 0;
    _buybackConfirmed = false;
    _stall.Clear();
    _missingSellListStalls.Clear();
    _deferredAbortReason = null;
    _arRowsQueued = 0;
    _lastStage = "run start";
    _sweepActive = false;
  }

  private void CancelPreflightLookup()
  {
    _preflightRequestId++;
    _preflightDecisions = null;
    _preflightDone = false;
    _preflightCts?.Cancel();
    _preflightCts?.Dispose();
    _preflightCts = null;
  }

  private void ClearCachedPricesIfUniversalisSettingChanged()
  {
    var useUniversalisDataCenterPrices = Plugin.Configuration.UseUniversalisDataCenterPrices;
    if (_cachedPricesUseUniversalisDataCenterPrices == useUniversalisDataCenterPrices)
      return;

    _cachedPrices.Clear();
    _cachedPricesUseUniversalisDataCenterPrices = useUniversalisDataCenterPrices;
  }

  public string DebugState()
  {
    return $"busy={_taskManager.IsBusy} queued={_taskManager.NumQueuedTasks} arSession={_arRetainer ?? "-"} listedTotal={_listedTotal} failures={_listingFailures} " +
           $"marketLoaded={AutoMarketService.IsMarketContainerLoaded()} occupied={AutoMarketService.OccupiedSlotCount()} arInstalled={AutoRetainerIPC.Installed} arSuppressed={AutoRetainerIPC.Suppressed()}";
  }

  private readonly record struct CachedPrice(int Value, bool FromUniversalis, bool OwnListing, int CompetingMarketPrice = -1);
}

