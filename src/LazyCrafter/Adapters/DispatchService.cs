using System.Diagnostics;
using Dalamud.Plugin.Services;
using LazyCrafter.Adapters.Dispatch;
using LazyCrafter.Catalog;
using LazyCrafter.Core;
using LazyCrafter.Core.Model;

namespace LazyCrafter.Adapters;

/// <summary>
/// Runs a cart's dispatch plan against the live plugins (Plan A-Phase 5 task 6).
/// <para>
/// <b>0.1.4.0 (card t_efde145c, option A):</b> a dispatch is now a LOOP of waves, not one pass. A wave is
/// retrieve (one batch Artisan bell session first, then per-item) -> ventures (ARC) -> gather (GBR) -> crafts (Artisan,
/// depth-first). After every wave the cart's remaining lines are re-assessed against the LIVE bags and re-planned
/// (<see cref="DispatchLoop"/>, decision logic in Core so the harness proves it). While the fresh plan has work the
/// plugin can do on its own and the last wave moved something, the next wave runs. When nothing is runnable the run
/// ends <see cref="Phase.Blocked"/> - a terminal state distinct from Done and Failed - with ONE red block naming
/// exactly what the player has to buy / fetch (market list with est. gil, vendor map flags, manual sources) and the
/// words "then press Resume". <see cref="Resume"/> re-plans from the bags and continues the same cart. This is the
/// fix for the Alpine Chandelier run (0.1.3.1): the ore was gathered and one nugget crafted, then the run ended
/// silently with four crafts never attempted - deferrals were decided at plan-build time and never revisited.
/// </para>
/// <para>
/// Every wait is bounded: GBR stall guard (no change in its status text or the gathered items' bag counts for 10 min
/// -> stop GBR, Blocked), per-craft 10-min cap (Artisan stop request + Failed with reason), plus the existing 4/10-min
/// retainer watchdogs. While any wait is in flight a heartbeat chat line fires every 3 minutes ("still working:
/// gathering 2/5 (Titanium Ore), 7:12 elapsed") so a 16-minute gather never looks dead again.
/// </para>
/// <para>
/// Vendor / market items are printed as shopping lists with map links; the per-leaf buttons do the teleport -
/// teleporting in the middle of a cart run would fight GBR (and option A says: no teleporting or walking for him
/// unattended). Everything happens on <see cref="IFramework.Update"/> in small steps; nothing blocks, nothing runs
/// in Draw. The UI never reads game state from Draw: it reads <see cref="Snapshot"/>, an immutable
/// <see cref="RunSnapshot"/> replaced on every phase change / status update (contract v1 with card t_c360953f).
/// <c>/lcraft stop</c> aborts (retainer queue aborted, GBR off, Artisan stop request).
/// </para>
/// <para>
/// <b>0.1.7.0 (card t_5191608a, the related support thread):</b> sequential
/// resume-mode. When <see cref="Configuration.SequentialInterventionMode"/> is on, a cart run
/// runs the user-intervention-requiring parts FIRST as explicit stages - the shopping stops
/// (vendors, market board, currency shops, manual sources) - then the gather plan, then the
/// craft queue, and kicks into unattended mode (this file's pre-0.1.7.0 behavior, no popups)
/// once the stage controller believes the rest needs no human. Each blocked stage shows ONE
/// modal (title "LazyCrafter", the what-to-do message, a single Resume button) exactly once -
/// never one popup per frame. Resume continues from recorded state: the same re-plan-from-bags
/// path every Resume in this file already uses, never a plan restart. The setting off makes
/// <see cref="_stages"/> null and every stage call a no-op: the monolithic run, unchanged.
/// </para>
/// </summary>
public sealed class DispatchService : IDisposable
{
    public enum Phase { Idle, Retrieve, WaitRetrieve, Ventures, Gathers, WaitGather, Crafts, WaitClientFree, WaitCraftStart, WaitCraftEnd, Knightshopper, Done, Failed, BatchRetrieve, BatchWait, Blocked, Catches, WaitCatch, Hunts, WaitHunt }

    private readonly Plugin _plugin;
    private readonly IFramework _framework;
    private readonly IChatGui _chat;
    private readonly IPluginLog _log;

    public ArtisanDispatch Artisan { get; }
    /// <summary>
    /// "Can the client accept a command right now, and what is holding it?" (card t_0b4d8b2c). Observation only -
    /// it never waits, retries or stops; whether the craft path should do any of those is a design decision.
    /// </summary>
    public ClientReadiness Readiness { get; }
    public GbrDispatch Gbr { get; }
    /// <summary>WahTools' Feesh (fish) and Hunter (monster drops) over IPC (0.1.7.14).</summary>
    public WahToolsDispatch WahTools { get; }
    public ArcDispatch Arc { get; }
    public LifestreamDispatch Lifestream { get; }
    public PriceMatchDispatch PriceMatch { get; }
    public RetainerFetch Fetch { get; }
    public ReflectionGuard Guard { get; }
    /// <summary>
    /// The Knightshopper IPC (0.1.7.7): the buy channel for vendor items during an explicit dispatch.
    /// Constructed on first use, so a setup without Knightshopper never pays for the subscription.
    /// </summary>
    public KnightshopperDispatch Knightshopper => _ks ??= new KnightshopperDispatch(Plugin.Pi, _log);

    private DispatchCore? _core;
    private RecipeGraph? _graph => _core?.Graph;
    private VendorLocator? _vendors;
    private VendorContextProvider? _vendorCtx;

    private DispatchPlan.Plan? _plan;
    // ---- Knightshopper leg (0.1.7.7): the buy channel. State lives only inside a wave start.
    private KnightshopperDispatch? _ks;
    private KnightshopperRouting.KsPlan? _ksPlan;
    private int _ksGroupIndex;
    private (Guid Operation, DateTime Deadline, string Describe)? _ksActive;
    private readonly List<KnightshopperRouting.KsGroup> _ksFailedGroups = new();
    private Queue<DispatchPlan.Craft> _crafts = new();
    private DispatchPlan.Craft? _current;
    private readonly List<(uint ItemId, int Quantity)> _made = new();
    /// <summary>Crafts refused at execution time by the bags guard, reported in the summary alongside the plan's own deferrals.</summary>
    private readonly List<DispatchPlan.Deferral> _deferredAtRun = new();
    /// <summary>Bag count of the current craft's result immediately before <c>Artisan.CraftItem</c>, and how many units we expect it to add.</summary>
    private int _madeBefore, _expected, _craftMadePeak;
    /// <summary>
    /// Crafts the GAME refused because a UI window owned the client's input, and which window it was
    /// (card t_0b4d8b2c). Reset per run by <see cref="StartRun"/>.
    /// <para>
    /// This is the fact the old code threw away. <c>Artisan.CraftItem</c> is fire-and-forget: with the market board
    /// open the game answers "Unable to execute command while occupied", Artisan bounces instantly, and the bags
    /// then show zero made - identical to a genuine shortage. On the next pass <c>BagsShortfall</c> read that hole
    /// in the bags and correctly emitted "not in your bags, retrieve from elsewhere", which was a lie: the material
    /// was never made and is not anywhere. Membership here is what lets the two be told apart.
    /// </para>
    /// </summary>
    private readonly CraftDiagnosis.BlockedCrafts _blockedCrafts = new();
    /// <summary>The window that owned the client's input at the instant <c>Artisan.Craft</c> was called, or <c>null</c>. Sampled per craft.</summary>
    private string? _busyAtCraft;
    /// <summary>The window the craft gate is currently holding the cart for (card t_ee6f7bf5, Phase.WaitClientFree).</summary>
    private string? _waitingOn;

    // ---- retrieval state (card t_63b845ad)
    /// <summary>The cart this run came from, so the loop can re-plan against live bags between waves (null for single-item runs).</summary>
    private CatalogSnapshot? _snap;
    private Queue<DispatchPlan.Retrieve> _retrievals = new();
    private DispatchPlan.Retrieve? _fetching;
    /// <summary>Materials we could not get into the bags, reported once at the end with the reason.</summary>
    private readonly List<(DispatchPlan.Retrieve Item, string Why)> _unfetched = new();
    /// <summary>
    /// The last run's blocked-listing answer, kept AFTER the run ends so <c>/lcraft blocked</c> can print the full
    /// detail on demand (card t_35be7be5). Survives <see cref="Finish"/> / <see cref="FinishBlocked"/> deliberately -
    /// it is cleared only by the next <see cref="StartRun"/>. Volatile: written on the framework thread, read from
    /// the command handler.
    /// </summary>
    private volatile BlockedListings.Summary _lastBlockedListings = BlockedListings.Summary.Empty;
    /// <summary>What the last run was ("cart", an item name), kept alongside <see cref="_lastBlockedListings"/> so the detail line reads the same after the run.</summary>
    private string _lastBlockedWhat = "the cart";
    private readonly Dictionary<uint, int> _fetchTries = new();
    private int _fetchBefore, _fetchedOk, _retrievalsPlanned;
    // ---- 0.1.3.0: the one batch session that runs before the per-item fallback.
    /// <summary>Recipe rows queued into the batch <c>RestockFromRetainers(NewCraftingList)</c> session.</summary>
    private IReadOnlyList<uint> _batchCrafts = Array.Empty<uint>();
    /// <summary>Bags per demanded item immediately before the batch session, so <see cref="BatchWait"/> measures the delta.</summary>
    private readonly Dictionary<uint, int> _batchBefore = new();
    /// <summary>How many materials the batch session actually delivered into the bags (measured, counted like <see cref="_fetchedOk"/>).</summary>
    private int _batchFetched;

    // ---- 0.1.6.12 (card t_034884f4): the queue-time summoning-bell gate ----

    /// <summary>What <see cref="BellGateAtQueue"/> decided this tick: queue the fetch, hold for the bell walk, or dead-end refusal (already printed).</summary>
    private enum BellGate { Proceed, Hold, Refused }

    /// <summary>
    /// Last market-board-walk launch time (queue-time bell gate, card t_034884f4). Persisted across waves so a
    /// re-plan that still needs a bell does not re-fire the walk every wave: at most one launch per 30 s, and at
    /// most three refused launches per hold before the walk stops trying (the 3-minute cap still ends the wait).
    /// </summary>
    private DateTime _bellWalkAt = DateTime.MinValue;
    private int _bellWalkFails;

    // ---- 0.1.6.15 (the related support thread): the board the bell WALK opened is ours; one the player
    // opened on top of the errand is not. Set true exactly when the walk itself opened a board on a plan
    // with market shopping - the dismissal path closes it and hands the cart straight to the bell without
    // a five-minute wait the plan's own logic says is pointless (market=[] can never make the line right).
    private bool _boardOurs;
    private string? _lastResumedWindow;
    // ---- 0.1.6.16 (card t_68532446): the wave-start gate ----
    /// <summary>When StartWave last sent the character somewhere (vendor teleport, market or inn trip) -
    /// MinValue when this wave has not navigated. Lifestream.Teleport returns the moment it is ACCEPTED, so
    /// IsBusy() reading false says nothing about whether the character has arrived: the 0.1.6.15 pass-2 run
    /// queued the batch fetch 0.07 s after the teleport line, mid-flight, and the session then answered
    /// Busy()==false with nothing moved. Until this timestamp is older than ShoppingStopGate.SettleWindow -
    /// or Lifestream reports busy - the fetch phases hold.</summary>
    private DateTime _navFiredUtc = DateTime.MinValue;

    /// <summary>A navigation this wave fired is still plausibly in flight: Lifestream busy, or the trip so
    /// recent the IsBusy poll cannot have seen it yet. Framework thread.</summary>
    private bool TripActive() =>
        Lifestream.IsBusy() == true || DateTime.UtcNow < _navFiredUtc.Add(ShoppingStopGate.SettleWindow);

    // ---- 0.1.6.13 (card t_3161fa75): the fetch holds ----

    /// <summary>Batch-session stall guard (card t_3161fa75): <c>Busy()</c> with zero change in every
    /// demanded material's bag count for <see cref="FetchGatePolicy.BatchStallLimit"/> aborts the session
    /// and stops the run with the reason, instead of idling until the player presses Stop.</summary>
    private readonly StallGuard _batchStall = new(FetchGatePolicy.BatchStallLimit);
    /// <summary>The window currently holding the fetch phases (card t_3161fa75) - the fetch twin of <see cref="_waitingOn"/>; the close-it line is said once per distinct window.</summary>
    private string? _fetchWaitingOn;
    /// <summary>When the current fetch hold began, so its five-minute cap measures the hold, not the phase.</summary>
    private DateTime? _fetchHoldSince;

    // ---- 0.1.4.0: the wave loop, the stall guards, the heartbeat, the snapshot.
    private DispatchLoop? _loop;
    private readonly StallGuard _gatherStall = new(TimeSpan.FromMinutes(10));
    private readonly StallGuard _craftStall = new(TimeSpan.FromMinutes(10));
    private readonly Stopwatch _runClock = new();
    private DateTime _runStartUtc;
    private DateTime? _endedUtc;
    private string _what = "";
    private readonly List<string> _cartNames = new();
    private readonly List<RunStep> _steps = new();
    private List<BlockedItem> _blockedItems = new();
    private string? _stoppedReason;
    private bool _waveProgress;
    /// <summary>This wave's gather list (ids + quantities) and the bag counts when GBR started, for the stall signal, the heartbeat and the landed count.</summary>
    private List<(uint ItemId, int Quantity)> _gatherList = new();
    private Dictionary<uint, int> _gatherBefore = new();
    /// <summary>GBR's last per-item report and the item it is working on, for the live gather steps (<see cref="TrackGatherProgress"/>).</summary>
    private IReadOnlyList<GbrGatherRun.Item> _gatherItems = [];
    private uint? _gatherCurrent;

    // ---- 0.1.7.14: the WahTools legs (fish, then monster drops), run after GBR and before Artisan ----
    /// <summary>Items WahTools refused or gave up on this run; the re-plan sends them down the old routes.</summary>
    private readonly HashSet<uint> _farmExcluded = new();
    private WahToolsSpawnLevels? _spawnLevels;
    private Queue<DispatchPlan.Catch> _catchQueue = new();
    private Queue<DispatchPlan.Hunt> _huntQueue = new();
    /// <summary>The catch in flight: item, quantity wanted, bag count when it started.</summary>
    private (uint ItemId, int Need, int Before)? _catching;
    private HuntRun? _hunt;
    /// <summary>WahTools holds the fish it caught for this run until released; released when the run ends.</summary>
    private bool _heldFish;
    // Two hours: Feesh sits out weather and time windows itself and ends its own job when no spot can be fished,
    // so this guard is only the backstop for a Feesh that stopped answering.
    private readonly StallGuard _catchStall = new(TimeSpan.FromHours(2));
    /// <summary>When the current wait for WahTools to finish its previous job began (null = not waiting).</summary>
    private DateTime? _wahIdleWaitSince;
    private static readonly TimeSpan WahIdleWaitCap = TimeSpan.FromSeconds(60);
    private readonly StallGuard _huntStall = new(TimeSpan.FromMinutes(15));

    /// <summary>One monster-drop item being hunted in batches (<see cref="HuntLoop"/>).</summary>
    private sealed class HuntRun(DispatchPlan.Hunt hunt, int before)
    {
        public DispatchPlan.Hunt Hunt { get; } = hunt;
        public int Before { get; } = before;
        public int Batches { get; set; }
        public int DryBatches { get; set; }
        public int BestGained { get; set; }
        /// <summary>Kills asked for so far; with the items gained it gives the drop rate the next batch is sized by.</summary>
        public int Kills { get; set; }
        public int MobIndex { get; set; }
    }
    private DateTime _nextHeartbeat = DateTime.MinValue;
    private string? _lastHeartbeat;
    private volatile RunSnapshot _snapshot = RunSnapshot.Empty;

    // ---- 0.1.7.0 (card t_5191608a): the sequential resume-mode stage machine ----
    /// <summary>
    /// The staged-run coordinator, or null when <see cref="Configuration.SequentialInterventionMode"/>
    /// is off (the pre-0.1.7.0 monolithic run) or the run is a single-channel one (CraftOne, GatherOne,
    /// RetrieveOne, RetrieveOnly - no cart, no stages). Created by <see cref="DispatchCart"/> on the
    /// framework thread; read here and from the draw thread (immutable reference, thread-safe).
    /// </summary>
    private volatile RunStageController? _stages;

    private readonly Stopwatch _phaseClock = new();
    private DateTime _nextPoll = DateTime.MinValue;
    private int _craftsDone, _craftsFailed;

    public Phase Current { get; private set; } = Phase.Idle;
    public string Status { get; private set; } = "idle";
    public bool Running => Current is not (Phase.Idle or Phase.Done or Phase.Failed or Phase.Blocked);

    /// <summary>Immutable picture of the current / last run, replaced on every phase change and status update. Safe to read from Draw.</summary>
    public RunSnapshot Snapshot => _snapshot;

    /// <summary>Blocked or Failed with the cart still held - <see cref="Resume"/> will re-plan and continue.</summary>
    public bool CanResume => !Running && _loop is not null && _snap is not null;

    // ---- 0.1.7.0 (card t_5191608a): the stage popup surface the draw thread reads ----

    /// <summary>
    /// The one-shot popup emission that is due right now, or null. The draw thread
    /// (<see cref="Plugin.DrawStageModal"/>) reads this every frame; the stage controller arms it
    /// exactly once per blocked-stage transition, so a blocked run shows ONE modal, never a popup
    /// per frame. Null when the setting is off, the run is not staged, or nothing is blocked.
    /// </summary>
    public string? StagePopupDue() => _stages?.Popup;

    /// <summary>The modal text of the currently blocked stage (or null) - what is on screen, not what is due.</summary>
    public string? StagePopupShowing() => _stages?.PopupShowing;

    /// <summary>
    /// The draw thread accepted the popup emission (the modal opened for it). Consumes the
    /// one-shot; the blocked state itself stays until Resume, so <see cref="StagePopupShowing"/>
    /// keeps describing it for the Run tab.
    /// </summary>
    public void StagePopupAccepted() => _stages?.PopupSurfaced();

    /// <summary>
    /// The consolidated what-to-do message for a blocked wave's modal (0.1.7.0, card t_5191608a):
    /// one popup line naming what to buy and where - never the per-item wall. Vendor stops say
    /// their NPC and items; the market list says the board; currency shops and manual sources say
    /// their own line. The chat block already printed the full detail; this is the popup's one
    /// line, built from the same blocked-plan fields so the two can never disagree.
    /// </summary>
    private string StagePopupMessage(DispatchPlan.Plan plan)
    {
        var parts = new List<string>();
        if (plan.Vendor.Count > 0)
        {
            var groups = Vendors.Plan(plan.Vendor.Select(p => (p.ItemId, p.Quantity)).ToList(), out _, Here());
            var first = groups.Count > 0 ? groups[0] : default;
            var npc = first.Where is { } w ? $"{w.NpcName} ({w.TerritoryName})" : "the gil vendor";
            parts.Add($"buy {plan.Vendor.Count} vendor item(s) at {npc}");
        }
        if (plan.Market.Count > 0)
            parts.Add($"buy {plan.Market.Count} market-board item(s) at the board");
        if (plan.CurrencyShop.Count > 0)
            parts.Add($"buy {plan.CurrencyShop.Count} currency-shop item(s)");
        if (plan.Manual.Count > 0)
            parts.Add($"fetch {plan.Manual.Count} manual item(s)");
        var what = parts.Count == 0 ? "the missing materials" : string.Join(" and ", parts);
        return $"Shopping stop: {what}. Buy what is missing, then press Resume.";
    }

    public DispatchService(Plugin plugin, IFramework framework, IChatGui chat, IPluginLog log)
    {
        _plugin = plugin;
        _framework = framework;
        _chat = chat;
        _log = log;
        Guard = new ReflectionGuard(Plugin.Pi, chat, log);
        Artisan = new ArtisanDispatch(Plugin.Pi, log);
        Readiness = new ClientReadiness(Plugin.Condition, Plugin.GameGui, log);
        Gbr = new GbrDispatch(Plugin.Pi, Guard, chat, log);
        WahTools = new WahToolsDispatch(Plugin.Pi, log);
        Arc = new ArcDispatch(Plugin.Pi, Guard, chat, log);
        // 0.1.7.16: shared soft dependency on Mapping the Realm for the cross-zone legs; every refusal falls back to Lifestream.
        Mtr = new Lalalazy.MtrNav.MtrNav(Plugin.Pi, log, Plugin.ClientState, Plugin.Objects, () => _plugin.Config.UseMappingTheRealm);
        Lifestream = new LifestreamDispatch(Plugin.Pi, Plugin.GameGui, chat, log, Mtr, Plugin.Objects, Plugin.Targets, Plugin.Condition);
        PriceMatch = new PriceMatchDispatch(Plugin.Pi, chat);
        Fetch = new RetainerFetch(Guard, log);
        _framework.Update += Tick;
    }

    /// <summary>Shared Mapping the Realm navigation wrapper (soft dependency).</summary>
    public Lalalazy.MtrNav.MtrNav Mtr { get; }

    private string _lastMtrStatus = "";

    public void Dispose()
    {
        _framework.Update -= Tick;
        Lifestream.StopMtr();
        Mtr.Dispose();
        // Unloading mid-run: WahTools saves its holds, so leaving them set would protect those fish indefinitely.
        StopWahToolsIfRunning();
        ReleaseWahTools();
        Gbr.StopOrphan();
        _ks?.Dispose();
    }

    private string Name(uint itemId) => _plugin.GameData?.ItemName(itemId) ?? $"#{itemId}";

    /// <summary>Own Core instances: <see cref="CatalogService"/>'s are worker-private and not thread-safe; game data is immutable once loaded.</summary>
    private bool EnsureCore()
    {
        var gd = _plugin.GameData;
        if (gd is null) { Say("game data is still loading; try again in a moment.", error: true); return false; }
        _core ??= new DispatchCore(gd);
        return true;
    }

    /// <summary>Recipe yielding <paramref name="itemId"/>, preferring <paramref name="preferJob"/> (dictionary lookup; safe from Draw).</summary>
    public RecipeRow? RecipeFor(uint itemId, uint preferJob)
    {
        var gd = _plugin.GameData;
        if (gd is null) return null;
        _core ??= new DispatchCore(gd);
        return _core.Graph.RecipeFor(itemId, preferJob);
    }

    public VendorLocator Vendors => _vendors ??= new VendorLocator(Plugin.Data.GameData, line => _log.Information("{Line}", line), line => _log.Warning("{Line}", line));

    /// <summary>The locator only if it has already been created - so the Settings tab can report its data health
    /// without forcing the ~50 ms index build from the draw thread (t_1a91db8f).</summary>
    public VendorLocator? VendorsIfBuilt => _vendors;

    /// <summary>
    /// Where the player is standing and what a teleport costs, for the vendor ranking (card t_731ea0e7).
    /// EVERY vendor call site passes this, which is what stops the cart-run path and the per-item buttons
    /// answering differently for the same item; falls back to <see cref="VendorContext.Unknown"/> off-line.
    /// </summary>
    public VendorContext Here() =>
        (_vendorCtx ??= new VendorContextProvider(Plugin.ClientState, Plugin.Objects, Plugin.Data, _log)).Current();

    /// <summary>
    /// What this plan may hand to WahTools (0.1.7.14). <see cref="FarmContext.None"/> unless WahTools is loaded and a
    /// WahTools setting is on, so a setup without WahTools routes exactly as before.
    /// </summary>
    private FarmContext Farm()
    {
        var gd = _plugin.GameData;
        var cfg = _plugin.Config;
        if (gd is null || !(cfg.CatchFishWithWahTools || cfg.HuntDropsWithWahTools) || !WahTools.Installed) return FarmContext.None;
        // 0.1.7.15 (WahTools finding 4): LazyCrafter has no monster levels; the ones embedded in the installed
        // WahTools order the list so the character is offered the highest monster it can already beat first.
        _spawnLevels ??= new WahToolsSpawnLevels(Plugin.Pi, _log);
        return new FarmContext(cfg.CatchFishWithWahTools, cfg.HuntDropsWithWahTools,
            id => FarmContext.OrderMobs(gd.MobsFor(id), _spawnLevels.Get, _plugin.Player.CombatLevel()), _farmExcluded);
    }

    /// <summary>
    /// The special-shop context every plan build passes (card t_b431de3a): resolved currency-vendor offers, the
    /// player's currency balances, and the user's reroute toggle.
    /// <para>
    /// Built fresh per plan because all three inputs move - the player walks, spends seals, and can flip the
    /// setting between waves. The offer resolution is lazy (the <c>Offers</c> delegate runs only for leaves the
    /// plan actually classifies as special-shop), so a cart with no currency-shop material pays nothing for it
    /// beyond the closure.
    /// </para>
    /// </summary>
    private SpecialShopContext Shops()
    {
        var gd = _plugin.GameData;
        if (gd is null) return SpecialShopContext.None;
        var where = Here();
        return new SpecialShopContext(
            itemId => Vendors.SpecialShopCandidates(itemId, gd.SpecialShopOffers(itemId)),
            _plugin.Inventory.CurrencyBalance,
            _plugin.Config.PreferCurrencyShops,
            where);
    }

    /// <summary>
    /// The "or buy it from X for Y" clause for one market item, <b>read back off the plan</b> rather than
    /// recomputed (card t_b431de3a part C).
    /// <para>
    /// Reading it back matters. A second resolution here would be a second opinion, and this repo has already paid
    /// for that once: up to 0.1.6.1 the cart path and the per-item buttons ranked gil vendors by different metrics
    /// and named different NPCs for the same item minutes apart, so whichever printed last won the map flag (card
    /// t_731ea0e7). The plan already decided; the renderer's only job is to say what it decided.
    /// </para>
    /// </summary>
    private static string MarketClause(DispatchPlan.Plan plan, uint itemId) =>
        plan.Market.FirstOrDefault(p => p.ItemId == itemId)?.Where ?? "";

    /// <summary>
    /// Build the plan for the cart as it is RIGHT NOW, without executing it (cart panel preview /
    /// <c>/lcraft plan</c>). Deliberately parameterless (t_9f646f4c): it used to take the window's snapshot and
    /// planned against a cart that could lag a just-made edit by a whole catalog pass.
    /// </summary>
    public DispatchPlan.Plan? PlanFor()
    {
        if (!EnsureCore()) return null;
        var (cart, totals) = _plugin.Catalog.LiveCart();
        var lines = cart.Select(l => new DispatchPlan.Line(l.Assessment, l.Crafts)).ToList();
        return DispatchPlan.Build(lines, totals.Totals, _graph!, _core!.Ventures, _plugin.Player.Retainers, _plugin.Player.GatheredItems, _plugin.Inventory, Shops(), Farm());
    }

    // ------------------------------------------------------------- entry points

    /// <summary>
    /// Dispatch the whole cart as a wave loop (card t_efde145c): run, re-plan from the live bags, repeat until
    /// nothing is runnable, then stop-and-report in <see cref="Phase.Blocked"/> for the player to buy / fetch and
    /// press Resume. Framework thread (button handler / command).
    /// </summary>
    public void DispatchCart()
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return; }
        if (!EnsureCore()) return;
        var (cart, _) = _plugin.Catalog.LiveCart();
        if (cart.Count == 0) { Say("the cart is empty.", error: true); return; }

        var lines = cart
            .Where(l => l.Crafts > 0 && _graph!.Row(l.RecipeId) is not null)
            .Select(l => new DispatchLoop.CartLine(l.RecipeId, _graph!.Row(l.RecipeId)!.ResultItemId, l.Crafts))
            .ToList();
        if (lines.Count == 0) { Say("the cart has no craftable lines.", error: true); return; }

        StartRun("cart", cart.Where(l => l.Row is not null).Select(l => Name(l.Row!.ResultItemId)).ToList());
        _snap = _plugin.Catalog.Snapshot;   // run-liveness token only; the loop re-assesses from the live bags every wave
        _loop = new DispatchLoop(lines, Replan, FingerprintOf);
        // 0.1.7.0 (card t_5191608a): the user-intervention-requiring part runs FIRST. ShoppingTrip is
        // the stage a wave can block on; GatherPlan and CraftQueue are the automation's own stages
        // (they auto-continue, no popups); Unattended is the tail once the run believes the rest needs
        // no human. Setting off: no controller, the run is unattended from the first tick.
        _stages = _plugin.Config.SequentialInterventionMode
            ? new RunStageController(RunStage.ShoppingTrip, RunStage.GatherPlan, RunStage.CraftQueue, RunStage.Unattended)
            : null;
        TakeDecision(_loop.Begin());
    }

    /// <summary>
    /// Continue a Blocked (or Failed-with-cart) run: re-assess the cart's remaining lines against the live bags and
    /// carry on where the last plan left off. With nothing runnable it prints the same blocked block again - never
    /// silence. Returns false when there was nothing to resume.
    /// </summary>
    public bool Resume()
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return false; }
        if (_loop is null || _snap is null) { Say("nothing to resume - dispatch a cart first.", error: true); return false; }
        // Card t_ee6f7bf5: the gate applies to Resume too. His 11:59:11 Resume re-entered the identical
        // blocked state because nothing re-checked readiness - the cart he was resuming was held by the same
        // still-open window. If the client is busy at resume time the wave holds in WaitClientFree first,
        // exactly like a mid-cart block, instead of bouncing crafts off a closed door.
        if (Readiness.BusyBecause() is { } resumeBlockedBy)
        {
            // 0.1.6.15 (the related support thread): do not ask the player to close a window he ALREADY closed.
            // If this run already held on exactly this window and then reported it closed, the game state
            // read back here (visibility flags settle a frame behind the close click) is stale - say the
            // truthful line and go on instead of printing the close-it ask a second time.
            if (_lastResumedWindow == resumeBlockedBy)
            {
                _log.Information("resume: {Window} reads busy again but this run already closed it - carrying on", resumeBlockedBy);
            }
            else
            {
                _waitingOn = resumeBlockedBy;
                Say(ClientWaitPolicy.WaitLine(resumeBlockedBy), error: false);
                SetStatus(ClientWaitPolicy.WaitStatus(resumeBlockedBy, TimeSpan.Zero));
            }
            Enter(Phase.WaitClientFree);
            return true;
        }
        Say("resuming - re-checking your bags.");
        _endedUtc = null;
        _stoppedReason = null;
        _unfetched.Clear();
        // 0.1.7.0 (card t_5191608a): the modal's Resume button lands here, same as the Run tab and
        // /lcraft resume. Advance() moves the stage machine on from the satisfied stop; the
        // re-plan below decides what is still short - if the player did not buy everything, the
        // next Blocked wave re-blocks the shopping stage with an honest, NEW message (one popup).
        _stages?.Advance();
        TakeDecision(_loop.Resume());
        return Current is Phase.Blocked || Running;
    }

    /// <summary>One sub-craft from the ingredient tree: Artisan only, single wave, no loop.</summary>
    public void CraftOne(uint recipeId, int crafts)
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return; }
        if (!EnsureCore()) return;
        var row = _graph!.Row(recipeId);
        if (row is null) { Say($"unknown recipe {recipeId}.", error: true); return; }
        StartRun(Name(row.ResultItemId), []);
        _loop = null;
        _snap = null;
        StartWave(new DispatchPlan.Plan([], [], [new DispatchPlan.Craft(recipeId, row.ResultItemId, crafts, 0, false)], [], [], [], []));
    }

    /// <summary>One gather from the ingredient tree: GBR only, single wave, no loop.</summary>
    public void GatherOne(uint itemId, int quantity)
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return; }
        StartRun(Name(itemId), []);
        _loop = null;
        _snap = null;
        StartWave(new DispatchPlan.Plan([], [new DispatchPlan.Gather(itemId, quantity, SourceKind.RegularNode)], [], [], [], [], []));
    }

    /// <summary>One venture from the ingredient tree: ARC only (no state machine needed - it is synchronous).</summary>
    public void VentureOne(uint itemId, int quantity)
    {
        if (!EnsureCore()) return;
        var match = _core!.Ventures.ResolveBest(itemId, _plugin.Player.Retainers, _plugin.Player.GatheredItems);
        if (match is null) { Say($"no managed retainer qualifies for a {Name(itemId)} venture.", error: true); return; }
        Arc.Dispatch(new Dictionary<uint, int> { [itemId] = quantity }, _plugin.Player.ContentId, Name);
    }

    /// <summary>
    /// Fetch one material out of the retainers into the bags, on its own (the ingredient tree's Retrieve button).
    /// Same machinery as a cart run, just a one-item plan.
    /// </summary>
    public void RetrieveOne(uint itemId, int quantity)
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return; }
        StartRun(Name(itemId), []);
        _loop = null;
        _snap = null;
        // PlacesFor, not the raw StoredWhere list: it puts reachable places first, so the line names the retainer
        // holding the stock rather than a bigger market-board listing of the same item (card t_05e6722b).
        var where = DispatchPlan.PlacesFor(_plugin.Inventory.StoredWhere(itemId), quantity);
        StartWave(new DispatchPlan.Plan([], [], [], [], [], [], [], [new DispatchPlan.Retrieve(itemId, quantity, where)]));
    }

    /// <summary>Fetch a whole set of materials and stop there - no ventures, no gathers, no crafts (<c>/lcraft fetch</c>).</summary>
    public void RetrieveOnly(IReadOnlyList<DispatchPlan.Retrieve> retrievals)
    {
        if (Running) { Say($"a dispatch is already running ({Status}); /lcraft stop first.", error: true); return; }
        if (retrievals.Count == 0) { Say("nothing to fetch."); return; }
        StartRun($"{retrievals.Count} material{(retrievals.Count == 1 ? "" : "s")}", []);
        _loop = null;
        _snap = null;
        StartWave(new DispatchPlan.Plan([], [], [], [], [], [], [], retrievals));
    }

    /// <summary>Teleport to the nearest vendor of the item and flag it (Lifestream).</summary>
    public void VendorOne(uint itemId, int quantity)
    {
        var where = Vendors.Find(itemId, Here());
        if (where is null) { Say($"no placed gil vendor found for {Name(itemId)} (it may be a special-currency or unplaced shop).", error: true); return; }
        Lifestream.GoToVendor(where, [(itemId, quantity)], Name);
    }

    public void MarketOne(uint itemId, int quantity) =>
        Lifestream.GoToMarket([(itemId, quantity)], Name, _plugin.Catalog.UnitCost);

    public void Stop(string why = "stopped by user")
    {
        Lifestream.StopMtr();   // 0.1.7.16: a Stop also cancels an in-flight Mapping the Realm trip (never falls back to Lifestream)
        if (!Running && _plan is null) { Say("nothing is running."); return; }
        if (Current is Phase.BatchRetrieve or Phase.BatchWait or Phase.Retrieve or Phase.WaitRetrieve) Fetch.Abort();
        if (Current is Phase.WaitGather or Phase.Gathers) Gbr.Stop();
        if (Current is Phase.WaitClientFree or Phase.WaitCraftStart or Phase.WaitCraftEnd or Phase.Crafts) Artisan.Stop();
        // 0.1.7.7: stop the Knightshopper leg too - an item already being bought may still land, so this is a
        // cancel REQUEST, and the run does not wait for the answer.
        if (Current is Phase.Knightshopper && _ksActive is { } ksRun)
        {
            Knightshopper.Cancel(ksRun.Operation);
            Say("Knightshopper purchase cancel requested - an item already being bought may still finish.");
        }
        _loop = null;   // a manual stop is not resumable - the player chose to end it
        _snap = null;
        Finish(Phase.Failed, why);
    }

    // ------------------------------------------------------------- run / wave plumbing

    /// <summary>Cross-run reset: timers, counters, step list, snapshot. Called by every entry point.</summary>
    private void StartRun(string what, IReadOnlyList<string> cartNames)
    {
        _what = what;
        _cartNames.Clear();
        _cartNames.AddRange(cartNames);
        _made.Clear();
        _deferredAtRun.Clear();
        _unfetched.Clear();
        // Card t_0b4d8b2c: the blocked-craft record is per run. A window that was open during the LAST run must
        // not suppress a genuine retrieval in this one.
        _blockedCrafts.Clear();
        _busyAtCraft = null;
        _waitingOn = null;
        _fetchWaitingOn = null;
        _fetchHoldSince = null;
        // The /lcraft blocked stash belongs to the LAST run and is deliberately kept past Finish/FinishBlocked;
        // a new run is the one thing that invalidates it (card t_35be7be5).
        _lastBlockedListings = BlockedListings.Summary.Empty;
        _lastBlockedWhat = string.IsNullOrEmpty(what) ? "the cart" : what;
        _fetchTries.Clear();
        _batchBefore.Clear();
        _steps.Clear();
        _blockedItems = new List<BlockedItem>();
        _stoppedReason = null;
        _craftsDone = _craftsFailed = 0;
        _madeBefore = _expected = _craftMadePeak = 0;
        _fetchBefore = _fetchedOk = 0;
        _batchFetched = 0;
        _batchCrafts = Array.Empty<uint>();
        _bellWalkFails = 0;
        _boardOurs = false;
        _lastResumedWindow = null;
        _navFiredUtc = DateTime.MinValue;   // 0.1.6.16: a new run starts with no navigation in flight (card t_68532446)
        _current = null;
        _fetching = null;
        _farmExcluded.Clear();
        _catchQueue = new Queue<DispatchPlan.Catch>();
        _huntQueue = new Queue<DispatchPlan.Hunt>();
        _catching = null;
        _hunt = null;
        _wahIdleWaitSince = null;
        ReleaseWahTools();   // a previous run that ended Blocked kept its fish held
        _runClock.Restart();
        _runStartUtc = DateTime.UtcNow;
        _endedUtc = null;
        _nextHeartbeat = DateTime.MinValue;
        _lastHeartbeat = null;
        _loop = null;
        _snap = null;
        _stages = null;   // 0.1.7.0: a new run starts with no stage machine; DispatchCart rebuilds it
        Current = Phase.Idle;
        // Widen the inventory debounce for the whole run (t_410dee8a): gathering/crafting routes move inventory
        // every few seconds and at the idle 2 s window that is one catalog counts pass per node. The window
        // returns to 2 s in Finish / FinishBlocked, on every exit path (Stop routes through Finish).
        _plugin.Inventory.SetDispatchRunning(true);
    }

    /// <summary>One wave of the loop: the Knightshopper buy leg first (0.1.7.7), then queue the plan's work and enter the retrieve-first channel (0.1.3.0 logic, unchanged).</summary>
    private void StartWave(DispatchPlan.Plan plan)
    {
        // 0.1.7.7: what a vendor sells is bought through Knightshopper when the setting is on and it is
        // available - BEFORE any walk, flag or market trip, because Knightshopper steers the character too
        // and two drivers must never run at once. The leg ends by queueing this wave with what is left.
        plan = BeginKnightshopperIfAny(plan);
        if (Current == Phase.Knightshopper) return;
        QueueWave(plan);
    }

    /// <summary>
    /// 0.1.7.7: split the wave's buy list into what Knightshopper buys (its purchase IPC, target inventory
    /// totals) and what keeps the flag-and-name path. Runs only inside an explicit dispatch - the single-channel
    /// entry points build plans with no vendor rows, so they never reach the purchase IPC. The list and its
    /// estimated cost are printed BEFORE anything is spent; one attempt per group (target totals make a re-run
    /// ask for the same target at most, so nothing can be bought twice); any refusal merges the items back
    /// into the stops below.
    /// </summary>
    private DispatchPlan.Plan BeginKnightshopperIfAny(DispatchPlan.Plan plan)
    {
        if (!_plugin.Config.BuyVendorItemsWithKnightshopper) return plan;

        // Probe with the routing enabled: if even a fully-available Knightshopper would take nothing,
        // this wave has no buy leg and says nothing - the pre-0.1.7.7 behaviour, unchanged.
        var probe = KnightshopperRouting.Partition(plan, enabled: true, GilPrice);
        if (probe.Groups.Count == 0) return plan;

        if (!Knightshopper.Ready)
        {
            Say("Knightshopper is not available (not loaded, too old for item purchases, or its IPC permission is off), so the vendor buys stay manual - buy them at the stops below.");
            return plan;
        }

        _ksPlan = probe;
        _ksGroupIndex = 0;
        _ksActive = null;
        _ksFailedGroups.Clear();

        // The run plan, before anything is spent: per group, the currency, the items and the estimated cost.
        foreach (var line in KnightshopperRouting.PurchaseLines(probe, Name, GilPrice))
            Say(line);
        Say("Knightshopper will buy the list above during this dispatch - nothing is spent before this line, and the other shopping stops wait until it finishes. A refused or failed purchase puts those items back on the shopping list below; a repeat dispatch never asks for more than the same target totals.");
        foreach (var g in probe.Groups)
        foreach (var item in g.Items)
            TrackStep(item.Vendor is not null ? StepKind.Vendor : StepKind.CurrencyShop, item.ItemId, item.Quantity,
                StepState.Pending, $"Knightshopper ({KnightshopperCurrencies.Name(g.Currency)})");

        _plan = probe.Fallback;   // the wave's plan from here on; failed groups are merged back at the end
        Enter(Phase.Knightshopper);
        return probe.Fallback;
    }

    /// <summary>The sheet's gil price for an item, or null when unreadable - the KS cost line's input.</summary>
    private long? GilPrice(uint itemId) => _plugin.GameData?.IsGilVendor(itemId, out var gil) == true ? gil : null;

    /// <summary>The Knightshopper part of a /lcraft plan preview: what a dispatch WOULD buy, availability aside.</summary>
    public IReadOnlyList<string> KnightshopperPlanLines(DispatchPlan.Plan plan) =>
        _plugin.Config.BuyVendorItemsWithKnightshopper
            ? KnightshopperRouting.PurchaseLines(KnightshopperRouting.Partition(plan, enabled: true, GilPrice), Name, GilPrice)
            : Array.Empty<string>();

    /// <summary>Bounded wait for the whole Knightshopper leg: a purchase that outlives this is cancelled and failed.</summary>
    private static readonly TimeSpan KnightshopperWaitCap = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The Knightshopper phase: one StartItems per currency group, in plan order. Waits on the Finished event
    /// (Knightshopper keeps recent results, so an outcome that fired between ticks is not lost) with a 500 ms
    /// status poll as the safety net. Success keeps the items out of the flag-and-name lists; ANY failure -
    /// refusal, error, timeout, unknown operation - merges the group back. One attempt per group: no retries,
    /// because a retry that half-landed would spend twice.
    /// </summary>
    private void KnightshopperTick()
    {
        var ksPlan = _ksPlan;
        if (ksPlan is null || _ksGroupIndex >= ksPlan.Groups.Count) { EndKnightshopper(); return; }
        var group = ksPlan.Groups[_ksGroupIndex];
        var describe = $"{KnightshopperCurrencies.Name(group.Currency)} ({group.Items.Count} item{(group.Items.Count == 1 ? "" : "s")})";

        if (_ksActive is null)
        {
            var response = Knightshopper.StartItems(group.Currency, group.Items);
            if (!response.Started) { FailGroup(group, KnightshopperMessages.Start(response.Result, response.Message)); return; }
            _ksActive = (response.OperationId, DateTime.UtcNow + KnightshopperWaitCap, describe);
            TrackRunning(group);
            SetStatus($"Knightshopper is buying the {describe} group");
            return;
        }

        if (!Poll(500)) return;
        var (operation, deadline, _) = _ksActive.Value;

        // The Finished event first - it may have fired between ticks, and Knightshopper keeps recent results
        // exactly so a late subscriber still learns the outcome. The status poll is the safety net.
        if (Knightshopper.TakeFinished(operation) is { } finished)
        {
            if (finished.State == KnightshopperPurchaseState.Succeeded) DoneGroup(group);
            else FailGroup(group, KnightshopperMessages.Poll(finished.State, finished.Message));
            return;
        }

        if (Knightshopper.Status(operation) is not { } status)
        {
            // The IPC answered with nothing readable - treat as unknown rather than spinning.
            FailGroup(group, KnightshopperMessages.Poll(KnightshopperPurchaseState.Unknown, ""));
            return;
        }
        switch (status.State)
        {
            case KnightshopperPurchaseState.Succeeded: DoneGroup(group); return;
            case KnightshopperPurchaseState.Failed:
            case KnightshopperPurchaseState.Cancelled:
            case KnightshopperPurchaseState.Unknown:
                FailGroup(group, KnightshopperMessages.Poll(status.State, status.Message));
                return;
        }

        Heartbeat($"Knightshopper is buying the {describe} group ({Math.Min(status.CurrentIndex + 1, Math.Max(status.TotalItems, 1))}/{Math.Max(status.TotalItems, 1)})");
        if (DateTime.UtcNow >= deadline)
        {
            Knightshopper.Cancel(operation);   // best effort - an item already being bought may still land
            FailGroup(group, KnightshopperMessages.Timeout(KnightshopperWaitCap));
        }
    }

    private void TrackRunning(KnightshopperRouting.KsGroup group)
    {
        foreach (var item in group.Items)
            TrackStep(item.Vendor is not null ? StepKind.Vendor : StepKind.CurrencyShop, item.ItemId, item.Quantity, StepState.Running);
    }

    private void DoneGroup(KnightshopperRouting.KsGroup group)
    {
        foreach (var item in group.Items)
            TrackStep(item.Vendor is not null ? StepKind.Vendor : StepKind.CurrencyShop, item.ItemId, item.Quantity, StepState.Done);
        Say($"Knightshopper bought the {KnightshopperCurrencies.Name(group.Currency)} group: {string.Join(", ", group.Items.Select(i => $"{Name(i.ItemId)} x{i.Quantity}"))}.");
        AdvanceGroup();
    }

    private void FailGroup(KnightshopperRouting.KsGroup group, string why)
    {
        _ksFailedGroups.Add(group);
        foreach (var item in group.Items)
            TrackStep(item.Vendor is not null ? StepKind.Vendor : StepKind.CurrencyShop, item.ItemId, item.Quantity, StepState.Blocked, Readable(ReadableBlocked("buy", item.ItemId, item.Quantity)));
        Say($"Knightshopper could not buy the {KnightshopperCurrencies.Name(group.Currency)} group ({why}) - those items are back on the shopping list below; buy them there and the run continues.", error: true);
        AdvanceGroup();
    }

    private void AdvanceGroup()
    {
        _ksActive = null;
        _ksGroupIndex++;
    }

    private void EndKnightshopper()
    {
        var ksPlan = _ksPlan;
        var failed = _ksFailedGroups.ToList();
        _ksPlan = null;
        _ksFailedGroups.Clear();
        _ksActive = null;
        if (ksPlan is null) { QueueWave(_plan!); return; }
        Say(failed.Count == 0
            ? "Knightshopper finished every purchase - those stops are done."
            : $"Knightshopper finished with {failed.Count} group{(failed.Count == 1 ? "" : "s")} not bought - the run continues with those items on the shopping list.");
        QueueWave(KnightshopperRouting.MergeFailures(ksPlan.Fallback, failed));
    }

    private void QueueWave(DispatchPlan.Plan plan)
    {
        _plan = plan;
        _crafts = new Queue<DispatchPlan.Craft>(plan.Crafts);
        _catchQueue = new Queue<DispatchPlan.Catch>(plan.Catches);
        _huntQueue = new Queue<DispatchPlan.Hunt>(plan.Hunts);
        _catching = null;
        _hunt = null;
        _retrievals = new Queue<DispatchPlan.Retrieve>(plan.Retrievals);
        _retrievalsPlanned = plan.Retrievals.Count;
        _batchFetched = 0;
        _fetchTries.Clear();
        _waveProgress = false;
        foreach (var p in plan.Ventures) TrackStep(StepKind.Venture, p.ItemId, p.Quantity, StepState.Pending);
        foreach (var g in plan.Gathers) TrackStep(StepKind.Gather, g.ItemId, g.Quantity, StepState.Pending);
        foreach (var c in plan.Catches) TrackStep(StepKind.Catch, c.ItemId, c.Quantity, StepState.Pending);
        foreach (var h in plan.Hunts) TrackStep(StepKind.Hunt, h.ItemId, h.Quantity, StepState.Pending);
        foreach (var c in plan.Crafts) TrackStep(StepKind.Craft, c.ResultItemId, c.Crafts, StepState.Pending, recipeId: c.RecipeId);
        foreach (var v in plan.Vendor) TrackStep(StepKind.Vendor, v.ItemId, v.Quantity, StepState.Blocked, Readable(ReadableBlocked("buy", v.ItemId, v.Quantity)));
        foreach (var m in plan.Market) TrackStep(StepKind.Market, m.ItemId, m.Quantity, StepState.Blocked, Readable(ReadableBlocked("market", m.ItemId, m.Quantity)));
        foreach (var c in plan.CurrencyShop) TrackStep(StepKind.CurrencyShop, c.ItemId, c.Quantity, StepState.Blocked, Readable(ReadableBlocked("currency shop", c.ItemId, c.Quantity)));
        foreach (var m in plan.Manual) TrackStep(StepKind.Manual, m.ItemId, m.Quantity, StepState.Blocked, Readable(ReadableBlocked("manual", m.ItemId, m.Quantity)));
        foreach (var r in plan.Retrievals) TrackStep(StepKind.Retrieve, r.ItemId, r.Quantity, StepState.Pending);

        Say($"dispatching {_what}{(_loop is { Pass: > 1 } l ? $" (pass {l.Pass})" : "")}: {plan.Ventures.Count} venture, {plan.Gathers.Count} gather, {(plan.Catches.Count + plan.Hunts.Count > 0 ? $"{plan.Catches.Count} WahTools catch, {plan.Hunts.Count} WahTools hunt, " : "")}{plan.Crafts.Count} craft, {plan.Vendor.Count} vendor, {plan.Market.Count} market, {plan.CurrencyShop.Count} currency shop, {plan.Manual.Count} manual, {plan.Deferred.Count} deferred, {plan.Retrievals.Count} to retrieve.");
        _log.Information("dispatch plan for {What} pass {Pass}: ventures=[{V}] gathers=[{G}] crafts=[{C}] vendor=[{Ve}] market=[{M}] currency=[{Cu}] manual=[{Ma}] deferred=[{D}]", _what, _loop?.Pass ?? 1,
            string.Join(",", plan.Ventures.Select(v => $"{v.ItemId}x{v.Quantity}@{v.Match.Retainer.Name}")),
            string.Join(",", plan.Gathers.Select(g => $"{g.ItemId}x{g.Quantity}")),
            string.Join(",", plan.Crafts.Select(c => $"r{c.RecipeId}x{c.Crafts}d{c.Depth}{(c.AfterGather ? "g" : "")}")),
            string.Join(",", plan.Vendor.Select(p => $"{p.ItemId}x{p.Quantity}")),
            string.Join(",", plan.Market.Select(p => $"{p.ItemId}x{p.Quantity}")),
            string.Join(",", plan.CurrencyShop.Select(p => $"{p.ItemId}x{p.Quantity}@{p.Offer.Where.NpcId}")),
            string.Join(",", plan.Manual.Select(p => $"{p.ItemId}x{p.Quantity}")),
            string.Join(",", plan.Deferred.Select(d => $"r{d.RecipeId}:{d.Reason}")));
        if (plan.Catches.Count + plan.Hunts.Count > 0)
            _log.Information("dispatch WahTools: catches=[{C}] hunts=[{H}]",
                string.Join(",", plan.Catches.Select(c => $"{c.ItemId}x{c.Quantity}")),
                string.Join(",", plan.Hunts.Select(h => $"{h.ItemId}x{h.Quantity}@{string.Join("/", h.Mobs.Take(5))}")));
        if (plan.Retrievals.Count > 0)
            _log.Information("dispatch retrievals: [{R}]", string.Join(",", plan.Retrievals.Select(r => $"{r.ItemId}x{r.Quantity}@{r.Places}")));

        // ---- Retrieve: the step that has to happen before anything else can.
        //
        // Up to 0.1.1.0 this printed "retrieve before crafting: ..." and stopped, which meant pressing Dispatch again
        // produced the identical lecture forever (V2 run 4 in testing). Now we try to actually fetch it; only when we
        // genuinely cannot do we fall back to naming it - once, with the reason and what to do about it.
        //
        // 0.1.3.0: the fetch itself is ONE batch session, not one bell trip per material (the live test run: four
        // materials from one retainer became four separate ~5.5 s Artisan sessions). Artisan's batch overload takes
        // whole recipe rows and re-computes each ingredient's shortfall from the bags itself at session time, so the
        // queue is primed with the wave's recipes - the queued crafts plus deferred crafts whose blockers include a
        // retrieval (<see cref="RetainerBatch.Queue"/>). Items with no recipe row, and anything left over afterwards,
        // fall back to the per-item path.
        //
        // 0.1.6.12 (card t_034884f4): a press-time preflight only answers "can the fetch start THIS SECOND", and the
        // bell is walkable - so the bell-only refusal no longer decides anything here (Testing notes: "there's no point in
        // telling me that i'm not next to a retainer if the automation is going to put me there"). BellWalkGate
        // returns null for that one blocker and the fetch phases below walk the character to the bell and retry;
        // only a dead end (the toggle off, Artisan missing, the AllaganTools gate) still refuses at press time.
        var fetchBlocker = plan.Retrievals.Count == 0 ? null : BellWalkGate();
        if (plan.Retrievals.Count > 0 && fetchBlocker is not null)
        {
            foreach (var r in plan.Retrievals)
                Say($"retrieve before crafting: {Name(r.ItemId)} x{r.Quantity} from {r.Places} ({r.Detail}).");
            RefuseRetrievals($"cannot fetch it automatically: {fetchBlocker}.", fetchBlocker);
        }

        if (_retrievals.Count > 0)
        {
            _batchCrafts = RetainerBatch.Queue(plan.Crafts, plan.Deferred, id => _graph?.Row(id) is not null);
            _plugin.Inventory.DropMemo();
            foreach (var id in _batchCrafts)
            {
                var row = _graph!.Row(id)!;
                foreach (var (itemId, _) in row.Ingredients)
                    _batchBefore[itemId] = _plugin.Inventory.CountInBags(itemId);
            }
        }

        // Shopping lists and blockers are informational; print them up front so the player can start buying while the
        // wave runs. Deferrals caused purely by a retrieval we are about to perform are NOT printed here - the loop
        // re-plans after the wave and reports what is still stuck, so the player is not told a craft is blocked and
        // then told it ran.
        //
        // 0.1.6.15 (the related support thread): the plan's own sentence is the run's promise. The 0.1.6.14 run
        // fired the bell walk from the fetch gate and then hit the vendor stop here with the bell errand already
        // steering - "first trip wins" degenerated into "the bell wins", and the vendor stop was never walked
        // (no "vendor walk:" line exists in the whole run). Both senders now check the same helper, so the two
        // navigations CANNOT both fire: whichever sees the character free walks; the other prints its note and
        // leaves the trip to the next resume. When both need the character (shopping AND a fetch), the vendor
        // stop goes first - the fetch phase re-fires its walk when it reaches the bell gate.
        if (plan.Retrievals.Count > 0 && _bellWalkAt == DateTime.MinValue)
            Say("after the shopping stops, a trip to the summoning bell follows to fetch materials from your retainers.");
        if (plan.Vendor.Count > 0)
        {
            var groups = Vendors.Plan(plan.Vendor.Select(p => (p.ItemId, p.Quantity)).ToList(), out var unlocated, Here());
            // 0.1.6.14 (the related support thread, the design): "walk to vendor - stop - wait for resume -
            // walk to next vendor - stop - wait for resume." 0.1.6.15 (the related support thread): shopping
            // stops take the character FIRST - the fetch phases walk too, and when both want the character the
            // one that saw it free goes; the other prints its note and re-fires on the next wave. The old
            // "wave has no retrievals/gathers" pre-check fired the walk from a state snapshot while the fetch
            // gate walked from a live one, so both could believe they were first - the 0.1.6.14 run's exact
            // freeze. Gating both on the same live question (is Lifestream free RIGHT NOW) is what makes
            // "first trip wins" actually single-winner.
            StartVendorWalk(groups);
            if (unlocated.Count > 0) Say("gil-vendor items with no placed vendor: " + string.Join(", ", unlocated.Select(u => $"{Name(u.ItemId)} x{u.Quantity}")));
        }
        // Currency shops before the market list, because when both are present the currency vendor is the cheaper
        // stop and the player should hear it first (card t_b431de3a). Flag + chat line only - never the trade.
        foreach (var c in plan.CurrencyShop)
            Lifestream.GoToCurrencyShop(c.Offer.Where.TerritoryId, c.Offer.Where.MapId, c.Offer.Where.MapX, c.Offer.Where.MapY,
                $"{c.Offer.NpcName} ({c.Offer.TerritoryName} {c.Offer.Where.MapX:0.0}, {c.Offer.Where.MapY:0.0}): {Name(c.ItemId)} x{c.Quantity} for {c.Offer.PriceFor(c.Quantity)}");
        foreach (var line in PlanReport.CurrencyLines(plan, Name)) Say(line);
        // The market list now NAMES the currency vendors it knows about, even the ones the routing declined to use
        // (part C). This is the actual complaint from the 11:43 test run: "needs market Emery" with no mention that
        // the Ixali vendor sells it, when the sheets knew all along.
        if (plan.Market.Count > 0)
        {
            // The board is OUR destination now: a board already open from a previous stop is closed so the
            // player is standing in front of a clear counter, not an error about an occupied client (this is
            // also what re-enables Lifestream's own Player.Interactable gate for any later trip).
            if (Lifestream.IsMarketBoardOpen()) Lifestream.CloseMarketBoard();
            if (Lifestream.GoToMarket(plan.Market.Select(p => (p.ItemId, p.Quantity)).ToList(), Name, _plugin.Catalog.UnitCost, teleport: false, also: id => MarketClause(plan, id)) is null) _navFiredUtc = DateTime.UtcNow;   // 0.1.6.16: the trip fired - the fetch gate waits it out (t_68532446)
        }
        if (PlanReport.ManualLine(plan, Name) is { } manualLine) Say(manualLine);
        var willRetrieve = _retrievals.Count > 0;
        if (!willRetrieve)
        {
            // 0.1.6.12 (card t_034884f4): on a cart run the loop re-plans after every wave and the ending reports
            // whatever is still stuck, so the press-time copy was a premature duplicate of reporting that happens
            // anyway - red over a state the very next wave could fix (Testing notes: "you don't know the instant the button
            // is pressed that these are problems"). The line stays at normal level and the Run tab still tracks
            // every deferral; single-channel runs have no re-plan, so they keep the red line.
            var deferRed = _loop is null;
            foreach (var d in plan.Deferred)
                Say($"not crafting {Name(d.ResultItemId)} x{d.Crafts} yet - {Readable(d.Reason)}.", error: deferRed);
        }

        if (!plan.HasWork && !willRetrieve)
        {
            // A wave with nothing to hand off still reaches here through single-channel entry points (RetrieveOnly
            // with every fetch refused). Cart runs never do - TakeDecision screened them.
            Finish(Phase.Done, "nothing to hand off");
            return;
        }
        // 0.1.7.0 (card t_5191608a): the automated stages auto-continue. A wave that reaches the
        // fetch/gather channels with no shopping work left means the shopping stage is satisfied
        // (the player bought, or there never was any): record Done - no popup, no human needed.
        // The gather and craft stages are recorded the moment their channels start, because the
        // automation owns them from that point on (GBR / ARC / Artisan); the wave end and the
        // loop's Blocked/Done decision finish the run as before.
        if (plan.Vendor.Count == 0 && plan.Market.Count == 0 && plan.CurrencyShop.Count == 0 && plan.Manual.Count == 0)
            _stages?.Record(RunStage.ShoppingTrip, StageOutcome.Done);
        var farms = plan.Catches.Count + plan.Hunts.Count > 0;
        if (willRetrieve || plan.Ventures.Count > 0 || plan.Gathers.Count > 0 || farms)
            _stages?.Record(RunStage.GatherPlan, StageOutcome.Done);
        if (plan.Crafts.Count > 0 && !willRetrieve && plan.Ventures.Count == 0 && plan.Gathers.Count == 0 && !farms)
            _stages?.Record(RunStage.CraftQueue, StageOutcome.Done);
        Enter(willRetrieve ? (_batchCrafts.Count > 0 ? Phase.BatchRetrieve : Phase.Retrieve) : Phase.Ventures);
    }

    /// <summary>
    /// Why we will not even try to fetch, or <c>null</c> when we will. One sentence the player can act on.
    /// <para>0.1.3.0 also fixes the config gate: the pre-0.1.3 nested <c>if</c> made
    /// <c>RetrieveFromRetainers</c> a no-op (switching it off changed an error message but the fetch still ran),
    /// so the toggle now actually gates every fetch path, batch and per-item alike.</para>
    /// </summary>
    private string? WhyNoFetch()
    {
        if (!_plugin.Config.RetrieveFromRetainers)
            return "retrieval from retainers is switched off in the settings - turn it on, or move the materials by hand";
        if (!Fetch.Installed)
            return "Artisan is not installed or not loaded, and LazyCrafter drives its retainer withdrawal to do the fetching";
        return Fetch.SessionPreflight();
    }

    /// <summary>True when a preflight refusal is ONLY the reachable-bell miss - the one blocker the automation can walk off (card t_034884f4).</summary>
    private static bool BellOnly(string why) => why.Contains("summoning bell", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The press-time fetch gate (card t_034884f4, 0.1.6.12): the same checks as <see cref="RetainerFetch.SessionPreflight"/>,
    /// except that when the ONLY blocker is a reachable-bell miss - a state the automation can fix by walking - and
    /// the walk is enabled, it returns <c>null</c> so <see cref="StartWave"/> queues the wave with its retrievals
    /// intact and lets the fetch phases walk. Every other refusal is a dead end and returns unchanged: those still
    /// refuse at press time, red, exactly as before.
    /// </summary>
    private string? BellWalkGate()
    {
        var why = WhyNoFetch();
        if (why is null) return null;
        var walkable = _plugin.Config.WalkToBellWhenBlocked && Lifestream.Installed;
        return BellOnly(why) && walkable ? null : why;
    }

    /// <summary>
    /// The queue-time gate the fetch phases tick against (card t_034884f4; 0.1.6.13 card t_3161fa75).
    /// Proceed: a bell is reachable, Lifestream is idle and the preflight answered - queue the fetch. Hold:
    /// Lifestream is mid-trip (queueing before the trip lands is the blind mid-teleport queue that idled the
    /// 2026-09-07 13:01 run at 0/7), or the preflight threw - an un-inspectable Artisan state is exactly when
    /// nothing may be queued blind - or the only blocker is a reachable-bell miss. In every hold
    /// <see cref="FireBellWalkIfDue"/> keeps the walk due (at most one launch per 30 s) and the heartbeat keeps
    /// the wait visible; the 3-minute cap (the phase clock) ends any hold with one red refusal carrying the real
    /// reason. Refused: the wait is over or the walk is impossible - the refusal has been printed once, red,
    /// every still-queued retrieval is recorded in <see cref="_unfetched"/> with the live reason, and the caller
    /// must leave the fetch path. The decision table itself lives in Core (<c>FetchGatePolicy</c>) so the harness
    /// can pin it. Framework thread.
    /// </summary>
    private BellGate BellGateAtQueue()
    {
        var held = _phaseClock.Elapsed;
        // 0.1.6.13 (defect 2): mid-trip the preflight is not even asked - the trip is what produced its
        // NRE in the field - and the walk is not re-fired (Lifestream refuses while busy anyway).
        if (Lifestream.IsBusy() == true)
        {
            if (held >= FetchGatePolicy.HoldCap)
            {
                var tripWhy = FetchGatePolicy.GaveUpOnTrip(FetchGatePolicy.HoldCap);
                RefuseRetrievals(tripWhy, tripWhy);
                return BellGate.Refused;
            }
            SetStatus(FetchGatePolicy.TripStatus());
            Heartbeat(FetchGatePolicy.TripHeartbeat());
            return BellGate.Hold;
        }
        var pre = Fetch.SessionPreflight();
        switch (FetchGatePolicy.Decide(pre, lifestreamBusy: false, held, walkPossible: _plugin.Config.WalkToBellWhenBlocked && Lifestream.Installed))
        {
            case FetchGatePolicy.FetchVerdict.Queue:
                return BellGate.Proceed;
            case FetchGatePolicy.FetchVerdict.Hold:
                // 0.1.6.13 (defect 1): a thrown preflight is an un-inspectable Artisan state - exactly when
                // nothing may be queued blind. Hold with the (throttled) bell walk and the heartbeat; in the
                // field the throw happened mid-trip, and the walk is what gets the character somewhere the
                // preflight can answer. The cap below bounds it either way.
                FireBellWalkIfDue();
                SetStatus(FetchGatePolicy.TripStatus());
                Heartbeat(FetchGatePolicy.TripHeartbeat());
                return BellGate.Hold;

            case FetchGatePolicy.FetchVerdict.RefuseNoWalk:
                RefuseRetrievals($"cannot fetch it automatically: {pre}.", pre);
                return BellGate.Refused;
            default:   // RefuseCap - the 3-minute cap, refusing with the live preflight reason
                RefuseRetrievals(FetchGatePolicy.GaveUp(pre, FetchGatePolicy.HoldCap), pre);
                return BellGate.Refused;
        }
    }

    /// <summary>
    /// Fire the summoning-bell walk for a standing-by fetch, at most once every 30 s and at most three refused
    /// launches per hold (card t_034884f4). 0.1.6.15 (the related support thread): the destination is the inn
    /// (<c>/li inn</c>, the bell in the inn room) - NOT the market board. The old destination was the exact
    /// defect of the 0.1.6.14 run: Lifestream's <c>mb</c> shortcut ends by interacting with the board (its own
    /// Uldah alias, final command Kind 6), so the "bell" walk OPENED the market board and the fetch then held
    /// on the player closing it. A board the walk opens on a plan WITH market shopping is ours
    /// (<see cref="_boardOurs"/>): the hold waits it out for a bounded beat, then the dismissal path closes it
    /// and hands the cart straight to the bell. A board open on a plan with NO market shopping is a wrong-NPC
    /// state and is closed immediately with one logged line - the "close the market board" wait the 0.1.6.14
    /// run sat in for 49 s could never be right by the plan's own logic.
    /// </summary>
    private void FireBellWalkIfDue()
    {
        if (DateTime.UtcNow < _bellWalkAt.AddSeconds(30) || _bellWalkFails >= 3) return;
        _bellWalkAt = DateTime.UtcNow;
        var err = Lifestream.GoToSummoningBell(closeBoardFirst: true);
        if (err is not null)
        {
            _bellWalkFails++;
            _log.Information("summoning-bell walk did not start: {Why}", err);
            return;
        }
        _bellWalkFails = 0;
        // Classify the board state the walk now rides on. Only a plan with market shopping can ever have a
        // board of ours; the inn trip opens nothing, so this flag exists purely to keep the hold's wording
        // truthful if a board shows up mid-walk on a market stop plan.
        _boardOurs = _plan is { Market.Count: > 0 };
    }

    /// <summary>The once-per-state collapse of the old per-material wall (card t_034884f4): one red line, every still-queued retrieval recorded with the live reason, queue emptied.</summary>
    private void RefuseRetrievals(string line, string why)
    {
        Say(line, error: true);
        foreach (var r in _retrievals) _unfetched.Add((r, why));
        _retrievals.Clear();
    }

    /// <summary>
    /// The close-the-window hold for the fetch phases (0.1.6.13, card t_3161fa75): the same hold
    /// <c>Phase.Crafts</c> takes before a craft, applied at every queue/wait point of the retainer fetch - a
    /// bell session cannot run while a window owns the client. Says the close-it line once per distinct
    /// window, resumes BY ITSELF with a line the moment the window is gone, and after the five-minute cap
    /// stops the run cleanly (cart held, Resume re-plans). Windows and states a WORKING session opens or
    /// rides on are excluded - gating on them would deadlock the dispatcher against its own session, the
    /// crafting-flag lesson of card t_ee6f7bf5 applied to the fetch. Framework thread.
    /// </summary>
    private bool FetchClientHold()
    {
        var busy = Readiness.BusyBecause();
        if (busy is null)
        {
            if (_fetchWaitingOn is not null)
            {
                if (_boardOurs && _fetchWaitingOn is not null && _fetchWaitingOn.Contains("market board", StringComparison.Ordinal))
                {
                    // The board the WALK opened is gone (closed by hand or by the auto-close below). No wait
                    // was ever asked of the player - the 0.1.6.14 run asked for one the plan's own logic
                    // forbade - so the resume line says the cart carried on by itself, and the next tick
                    // walks the character the rest of the way to the bell.
                    Say("the market board from the bell trip is out of the way - the fetch carries on.");
                }
                else
                {
                    Say(ClientWaitPolicy.ResumedLine(_fetchWaitingOn));
                }
                _fetchWaitingOn = null;
                _fetchHoldSince = null;
                _boardOurs = false;
                _phaseClock.Restart();   // the bell-walk cap measures the walk wait, not the window wait
            }
            return false;
        }
        if (!FetchGatePolicy.ShouldHoldFetch(busy)) return false;   // a working session's own windows

        // 0.1.6.15 (the related support thread): a market board in the way of the fetch is TWO different
        // states. A board the WALK itself opened (only possible on a plan with market shopping - the flag
        // was set by FireBellWalkIfDue) is OUR window: wait it out for one bounded beat, then close it with
        // the game's own close path and carry on - never a five-minute ask the plan's own logic forbids.
        // A board with NO market shopping in the plan is the wrong-NPC state the 0.1.6.14 run froze in
        // ("close the market board" while market=[]): close it immediately with one logged line and carry
        // on - a wait could never be right there. Any OTHER window the player opened keeps the plain
        // 0.1.6.13 close-it hold, unchanged.
        if (busy.Contains("market board", StringComparison.Ordinal))
        {
            if (!_boardOurs && (_plan is null || _plan.Market.Count == 0))
            {
                _log.Information("wrong-NPC board: closing the market board - the plan has no market stop to wait on ({Why})", busy);
                Lifestream.CloseMarketBoard();
                _phaseClock.Restart();   // measure the walk wait from the correction, not from the wrong state
                return false;            // re-read next tick: the board is gone, the hold was never entered
            }
            if (_boardOurs)
            {
                _fetchHoldSince ??= DateTime.UtcNow;
                var oursHeld = DateTime.UtcNow - _fetchHoldSince.Value;
                SetStatus(FetchGatePolicy.BoardGateStatus());
                Heartbeat($"waiting out the market board the bell trip passed ({oursHeld:m\\:ss}) - closing it and carrying on shortly");
                if (oursHeld >= FetchGatePolicy.HoldCap)
                {
                    // One bounded beat, then act. Not the red timeout line - nothing here is a dead end:
                    // close the board with the game's own close path and carry on to the bell.
                    _log.Information("bell-trip board still open after {Beat} - closing it and carrying on", oursHeld);
                    Lifestream.CloseMarketBoard();
                    _boardOurs = false;
                    _fetchWaitingOn = null;
                    _fetchHoldSince = null;
                    _phaseClock.Restart();
                    return false;
                }
                return true;
            }
        }

        _fetchHoldSince ??= DateTime.UtcNow;
        var held = DateTime.UtcNow - _fetchHoldSince.Value;
        if (_fetchWaitingOn is null || !busy.Equals(_fetchWaitingOn, StringComparison.Ordinal))
        {
            _fetchWaitingOn = busy;
            Say(ClientWaitPolicy.WaitLine(busy), error: false);
        }
        SetStatus(ClientWaitPolicy.WaitStatus(busy, held));
        Heartbeat($"waiting - close {busy} to continue ({held:m\\:ss})");
        if (ClientWaitPolicy.TimedOut(held))
        {
            var why = FetchGatePolicy.FetchTimeoutReason(busy, ClientWaitPolicy.WaitCap);
            Say(FetchGatePolicy.FetchTimeoutLine(busy, ClientWaitPolicy.WaitCap), error: true);
            _fetchWaitingOn = null;
            _fetchHoldSince = null;
            Fetch.Abort();
            FinishBlocked(why, _plan);
        }
        return true;
    }

    /// <summary>Re-assess the cart's remaining lines against the LIVE bags and build the next wave's plan. Fresh leaves, fresh totals - never the snapshot's stale ones.</summary>
    private DispatchPlan.Plan? Replan(IReadOnlyList<DispatchLoop.CartLine> remaining)
    {
        if (_snap is null || !EnsureCore()) return null;
        _plugin.Inventory.DropMemo();
        var assessed = _core!.TieringFor(_plugin.Player.Retainers, _plugin.Player.GatheredItems).AssessCart(remaining.Select(l => (l.RecipeId, l.Crafts)), _plugin.Inventory);
        var lines = assessed.Lines
            .Select(a => new DispatchPlan.Line(a, remaining.First(r => r.RecipeId == a.RecipeId).Crafts))
            .ToList();
        return DispatchPlan.Build(lines, assessed.Totals, _graph!, _core!.Ventures, _plugin.Player.Retainers, _plugin.Player.GatheredItems, _plugin.Inventory, Shops(), Farm());
    }

    /// <summary>The distinct ingredient ids the queued batch session demands - the stall guard's progress signal.</summary>
    private IEnumerable<uint> BatchDemandItems()
    {
        var ids = new List<uint>();
        foreach (var id in _batchCrafts)
        {
            var row = _graph?.Row(id);
            if (row is null) continue;
            foreach (var ing in row.Ingredients)
                ids.Add(ing.ItemId);
        }
        return ids.Distinct().OrderBy(i => i);
    }

    /// <summary>The bag counts of everything this wave could move, folded into one string - "did anything change?".</summary>
    private string FingerprintOf(IEnumerable<uint> ids)
    {
        _plugin.Inventory.DropMemo();
        return string.Join("|", ids.OrderBy(i => i).Select(i => $"{i}:{_plugin.Inventory.CountInBags(i)}"));
    }

    /// <summary>Act on a <see cref="DispatchLoop.Decision"/>: run the next wave, finish done, or stop-and-report blocked.</summary>
    private void TakeDecision(DispatchLoop.Decision dec)
    {
        switch (dec.Outcome)
        {
            case DispatchLoop.Outcome.Wave:
                StartWave(dec.Plan);
                break;

            case DispatchLoop.Outcome.Done:
                Finish(Phase.Done, null);
                break;

            case DispatchLoop.Outcome.Blocked:
                _blockedItems = BuildBlocked(dec.Plan);
                // 0.1.7.0 (card t_5191608a): a blocked wave is the NeedsUser boundary of the staged
                // run. The shopping stop's own line was already said in chat (StartVendorWalk /
                // the market list); the stage controller turns it into ONE modal - the what-to-do
                // message plus the single Resume button - emitted at this transition and never
                // per frame. A wave with NO shopping work that blocks anyway (a fetch dead end, a
                // refused hand-off) does not stage-block: the chat block already says everything,
                // and a popup naming nothing to do would be noise, not a stop.
                if (dec.Plan is { } p && (p.Vendor.Count > 0 || p.Market.Count > 0 || p.CurrencyShop.Count > 0 || p.Manual.Count > 0))
                    _stages?.Record(RunStage.ShoppingTrip, StageOutcome.NeedsUser, StagePopupMessage(p));
                FinishBlocked(dec.Why ?? "nothing left the plugin can do on its own");
                break;
        }
    }

    /// <summary>The blocked shopping list for the snapshot (names resolved; est. gil for market items; vendor NPC + coords where placed).</summary>
    private List<BlockedItem> BuildBlocked(DispatchPlan.Plan plan)
    {
        // Market, currency shop and manual come from Core (PlanReport) so the SNAPSHOT - the Run tab, /lcraft
        // status, the Copy report button - carries the same detail as the chat block and the harness can pin it.
        // A vendor named only in chat is a vendor the player loses the moment the message scrolls.
        var list = new List<BlockedItem>(PlanReport.BlockedFrom(plan, Name, _plugin.Catalog.UnitCost));
        // One grouping for the whole vendor list, shared with the chat block (card t_731ea0e7). Resolving each row
        // on its own would put a DIFFERENT vendor in the Run tab than the one the chat line and the map flag named,
        // because grouping trades a little distance for fewer stops - which is exactly the split this card removes.
        if (plan.Vendor.Count > 0)
        {
            var whereByItem = new Dictionary<uint, string>();
            foreach (var (loc, items) in Vendors.Plan(plan.Vendor.Select(p => (p.ItemId, p.Quantity)).ToList(), out _, Here()))
                foreach (var (itemId, _) in items)
                    whereByItem[itemId] = $"{loc.NpcName} ({loc.TerritoryName} {loc.MapCoords.X:0.0}, {loc.MapCoords.Y:0.0})";
            foreach (var v in plan.Vendor)
                list.Add(new BlockedItem(StepKind.Vendor, v.ItemId, Name(v.ItemId), v.Quantity, null,
                    whereByItem.GetValueOrDefault(v.ItemId)));
        }
        foreach (var v in plan.Ventures)
            list.Add(new BlockedItem(StepKind.Venture, v.ItemId, Name(v.ItemId), v.Quantity, null, v.Match.Retainer.Name));
        foreach (var r in plan.Retrievals)
            list.Add(new BlockedItem(StepKind.Retrieve, r.ItemId, Name(r.ItemId), r.Quantity, null, r.Places));
        return list;
    }

    private static string ReadableBlocked(string verb, uint itemId, int quantity) => $"needs {verb} #{itemId} x{quantity}";

    // ---------------------------------------------------------------- the run

    private void Enter(Phase p)
    {
        Current = p;
        _phaseClock.Restart();
        _nextPoll = DateTime.MinValue;
        if (p is Phase.WaitGather or Phase.BatchWait or Phase.WaitRetrieve or Phase.WaitCraftEnd or Phase.WaitCraftStart or Phase.WaitClientFree or Phase.WaitCatch or Phase.WaitHunt)
            _nextHeartbeat = DateTime.UtcNow.AddMinutes(3);
        Snap();
    }

    private void SetStatus(string status)
    {
        Status = status;
        Snap();
    }

    /// <summary>One heartbeat line per wait, at most every 3 minutes, deduped - "still working", never silence.</summary>
    private void Heartbeat(string line)
    {
        if (DateTime.UtcNow < _nextHeartbeat || _lastHeartbeat == line) return;
        _lastHeartbeat = line;
        _nextHeartbeat = DateTime.UtcNow.AddMinutes(3);
        Say($"still working: {line}, {RunSnapshot.FormatElapsed(_runClock.Elapsed)} elapsed.");
    }

    private void Tick(IFramework _)
    {
        // MTR trips outlive a run (the bell trip fires after one ends), so this runs before the Running gate.
        try
        {
            Lifestream.Tick();
            var mtrLine = Lifestream.MtrStatusLine;
            if (mtrLine != _lastMtrStatus)
            {
                _lastMtrStatus = mtrLine;
                if (mtrLine.Length > 0) Say(mtrLine);
            }
        }
        catch (Exception ex) { _log.Debug("MTR tick failed: {Msg}", ex.Message); }
        if (_plan is null || !Running) return;
        try
        {
            switch (Current)
            {
                // ------------------------------------------------------ Knightshopper: the buy leg (0.1.7.7)
                case Phase.Knightshopper:
                    KnightshopperTick();
                    break;

                // ------------------------------------------------------ Retrieve: one batch pass, then per-item
                case Phase.BatchRetrieve:
                    if (!Poll(400)) break;
                    if (Fetch.Busy()) { SetStatus("waiting for Artisan's retainer queue"); break; }

                    // 0.1.6.13 (card t_3161fa75, defect 3): a window owning the client holds the queue exactly
                    // as the craft path is held - a bell session cannot run under a window.
                    if (FetchClientHold()) break;

                    // 0.1.6.12 (card t_034884f4): the bell gate lives at QUEUE time, not press time. A bell-only
                    // preflight miss holds here while the character is walked to the bell - the preflight itself is
                    // the completion signal, so nothing is assumed about Lifestream's or Artisan's timing - and the
                    // 3-minute cap ends the wait with the refusal the press-time path used to print.
                    // 0.1.6.16 (card t_68532446): StartWave may have just sent the character to a vendor or the
                    // market board. Queueing a bell session while that trip is in flight is the 0.1.6.15 collapse:
                    // three contradictory lines in one second, and a fetch that "moved 0 materials" because it
                    // never stood at a bell. Hold until the trip is over AND a settle beat has passed; the
                    // 3-minute cap ends the wait and lets the fetch's own gates answer.
                    var stopGate = ShoppingStopGate.Decide(
                        TripActive(), Readiness.BusyBecause(),
                        DateTime.UtcNow - _navFiredUtc, _phaseClock.Elapsed);
                    if (stopGate == ShoppingStopGate.Verdict.Hold)
                    {
                        SetStatus(ShoppingStopGate.HoldStatus(_phaseClock.Elapsed));
                        Heartbeat(ShoppingStopGate.HoldHeartbeat());
                        break;
                    }
                    var gate = BellGateAtQueue();
                    if (gate == BellGate.Hold) break;
                    if (gate == BellGate.Refused) { _batchCrafts = Array.Empty<uint>(); Enter(Phase.Retrieve); break; }

                    // Queue the whole wave's demand as one session. A refusal here (unavailable overload, nothing
                    // queued) just falls through to the per-item path, which still moves what it can.
                    var batchErr = Fetch.BeginBatch(_batchCrafts);
                    if (batchErr is not null)
                    {
                        _log.Information("batch retainer fetch not queued: {Why}", batchErr);
                        Enter(Phase.Retrieve);
                        break;
                    }
                    _batchStall.Reset();   // 0.1.6.13 (card t_3161fa75): the stall clock starts when the session is accepted
                    Say("fetching the cart's materials from your retainers in one pass - stay by the bell.");
                    Enter(Phase.BatchWait);
                    break;

                case Phase.BatchWait:
                    if (!Poll(500)) break;
                    if (_phaseClock.ElapsedMilliseconds < 1500) break;
                    if (Fetch.Busy())
                    {
                        SetStatus($"retainers: batch fetch ({_phaseClock.Elapsed:m\\:ss})");
                        Heartbeat("retainer session under way - stay by the bell");
                        // 0.1.6.13 (card t_3161fa75, defect 4): busy but moving nothing. The bag deltas of
                        // every demanded material are the progress signal; two minutes unchanged while
                        // Artisan still reports busy is a jammed session (a dialogue it cannot click, an
                        // interrupted bell) - stop with the reason instead of idling until the player
                        // presses Stop. A session that IS withdrawing resets the guard with every delta.
                        _plugin.Inventory.DropMemo();
                        var batchSignal = string.Join("|", BatchDemandItems()
                            .Select(i => $"{i}:{Math.Max(0, _plugin.Inventory.CountInBags(i) - _batchBefore.GetValueOrDefault(i))}"));
                        if (_batchStall.Observe(batchSignal, DateTime.UtcNow))
                        {
                            Fetch.Abort();
                            var stallWhy = FetchGatePolicy.BatchStallLine(FetchGatePolicy.BatchStallLimit);
                            foreach (var r in _retrievals) _unfetched.Add((r, stallWhy));
                            _retrievals.Clear();
                            _batchStall.Reset();
                            FinishBlocked(stallWhy, _plan);
                            break;
                        }
                        if (_phaseClock.ElapsedMilliseconds > 600_000)
                        {
                            Fetch.Abort();
                            var timeoutWhy = "Artisan's batch retainer session ran for 10 minutes without finishing (a dialogue may be waiting, or the bell was interrupted)";
                            Say($"gave up the batch fetch: {timeoutWhy}.", error: true);
                            foreach (var r in _retrievals) _unfetched.Add((r, timeoutWhy));
                            _retrievals.Clear();
                            Enter(Phase.Retrieve);
                        }
                        break;
                    }

                    // 0.1.6.13 (card t_3161fa75, defect 3): the session ended but a window owns the client -
                    // hold with the close-it line before settling the wave against the bags.
                    if (FetchClientHold()) break;

                    // Artisan going idle is not proof anything moved - count the bags. Artisan withdrew
                    // "recipe demand minus what the bags held at session time"; the delta per demanded item is
                    // what actually arrived. Anything still short stays in the per-item queue (trimmed to the
                    // remainder); demand the plan had not flagged (stock moved between plan and session) is
                    // appended to it.
                    _plugin.Inventory.DropMemo();
                    var batchDemand = new Dictionary<uint, int>();
                    foreach (var id in _batchCrafts)
                    {
                        var row = _graph?.Row(id);
                        if (row is null) continue;
                        foreach (var (itemId, amount) in row.Ingredients)
                            batchDemand[itemId] = batchDemand.GetValueOrDefault(itemId) + amount;
                    }
                    foreach (var (itemId, need) in batchDemand)
                    {
                        var arrived = Math.Max(0, _plugin.Inventory.CountInBags(itemId) - _batchBefore.GetValueOrDefault(itemId));
                        if (arrived > 0) _batchFetched++;
                        var left = need - _plugin.Inventory.CountInBags(itemId);
                        if (left <= 0) { _retrievals = new Queue<DispatchPlan.Retrieve>(_retrievals.Where(r => r.ItemId != itemId)); continue; }
                        var planned = _retrievals.FirstOrDefault(r => r.ItemId == itemId);
                        if (planned is not null)
                            _retrievals = new Queue<DispatchPlan.Retrieve>(
                                _retrievals.Where(r => r.ItemId != itemId)
                                    .Prepend(planned with { Quantity = Math.Min(planned.Quantity, left) }));
                        else
                            _retrievals.Enqueue(new DispatchPlan.Retrieve(itemId, left, DispatchPlan.PlacesFor(_plugin.Inventory.StoredWhere(itemId), left)));
                    }
                    // 0.1.7.4: measure FIRST, then judge. The zero-move exit used to sit above the
                    // bag-delta measurement with _batchFetched still 0 from wave start, so EVERY batch
                    // session ended as "moved nothing" without counting the bags and the per-item
                    // fallback never ran (the 0.1.7.3 test runs, 2026-09-11 and 2026-09-14).
                    // 0.1.6.16 (card t_68532446, defect B): the 0.1.6.13 stall guard only catches a HUNG
                    // session (2-min zero-change while Busy). A session that ends INSTANTLY with zero
                    // materials moved - Busy false 1.5 s after the queue, mid-teleport in the field - sailed
                    // through it, the run read "no progress this pass", and the vendor stop re-emitted on top.
                    // A batch pass that could not move anything is a dead bell, not a slow one: stop with the
                    // bell named, cart held, Resume re-plans.
                    if (_batchFetched == 0 && _retrievals.Count > 0)
                    {
                        Fetch.Abort();
                        var zeroWhy = ShoppingStopGate.BatchMovedNothing(_retrievals.Count);
                        foreach (var r in _retrievals) _unfetched.Add((r, zeroWhy));
                        _retrievals.Clear();
                        _batchCrafts = Array.Empty<uint>();
                        FinishBlocked(zeroWhy, _plan);
                        break;
                    }
                    _log.Information("batch retainer pass done: {Fetched} material(s) moved, {Left} left for the per-item pass", _batchFetched, _retrievals.Count);
                    if (_batchFetched > 0) _waveProgress = true;
                    if (_retrievals.Count > 0)
                        Say($"retainer pass done - {_retrievals.Count} material{(_retrievals.Count == 1 ? "" : "s")} still short, checking the retainers again.");
                    _batchCrafts = Array.Empty<uint>();
                    Enter(Phase.Retrieve);
                    break;

                case Phase.Retrieve:
                    if (_retrievals.Count == 0) { AfterRetrieve(); break; }
                    if (!Poll(400)) break;
                    if (Fetch.Busy()) { SetStatus("waiting for Artisan's retainer queue"); break; }

                    // 0.1.6.13 (card t_3161fa75, defect 3): the same close-the-window hold as the batch path.
                    if (FetchClientHold()) break;

                    // 0.1.6.12 (card t_034884f4): the same queue-time bell gate as the batch path - the character is
                    // walked to the bell BEFORE anything is dequeued, and a dead end empties the queue (the next
                    // tick falls through to the channels).
                    // 0.1.6.16 (card t_68532446): the same wave-start gate as the batch path.
                    var itemStopGate = ShoppingStopGate.Decide(
                        TripActive(), Readiness.BusyBecause(),
                        DateTime.UtcNow - _navFiredUtc, _phaseClock.Elapsed);
                    if (itemStopGate == ShoppingStopGate.Verdict.Hold)
                    {
                        SetStatus(ShoppingStopGate.HoldStatus(_phaseClock.Elapsed));
                        Heartbeat(ShoppingStopGate.HoldHeartbeat());
                        break;
                    }
                    var itemGate = BellGateAtQueue();
                    if (itemGate == BellGate.Hold) break;
                    if (itemGate == BellGate.Refused) { Enter(Phase.Retrieve); break; }

                    _fetching = _retrievals.Dequeue();
                    _plugin.Inventory.DropMemo();

                    // Only the retainers are reachable this way: the saddlebag, the armoury and the glamour dresser
                    // are not summoning-bell inventories. Ask Artisan what it can actually see before promising.
                    var onRetainers = Fetch.Available(_fetching.ItemId);
                    if (onRetainers <= 0)
                    {
                        var why = $"no retainer is holding any in its bags ({_fetching.Detail}) - a summoning bell cannot reach a market-board listing, the saddlebag, the armoury chest or the glamour dresser";
                        // The twelve-line wall (card t_35be7be5): this used to print the whole multi-clause `why` at
                        // ERROR level once per short material, so a 12-material cart produced twelve near-identical
                        // red paragraphs and the actual instruction was nowhere. Now one short line at normal level -
                        // silence during a long run reads as a hang, so the per-item line stays - and the actionable
                        // "pull N off retainer X" instruction is printed ONCE at the end by ReportBlockedListings.
                        // The full `why` is still what lands in _unfetched, so /lcraft blocked and the Run tab keep it.
                        Say(BlockedListings.RefusalLine(Name(_fetching.ItemId), _fetching));
                        TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Failed, why);
                        _unfetched.Add((_fetching, why));
                        _fetching = null;
                        break;
                    }

                    var want = Math.Min(_fetching.Quantity, onRetainers);
                    _fetchBefore = _plugin.Inventory.CountInBags(_fetching.ItemId);
                    var ferr = Fetch.Begin(_fetching.ItemId, want);
                    if (ferr is not null)
                    {
                        Say($"could not start the retainer fetch for {Name(_fetching.ItemId)}: {ferr}.", error: true);
                        TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Failed, ferr);
                        _unfetched.Add((_fetching, ferr));
                        _fetching = null;
                        break;
                    }
                    Say($"fetching {Name(_fetching.ItemId)} x{want} from {_fetching.Places} - stay by the bell.");
                    TrackStep(StepKind.Retrieve, _fetching.ItemId, want, StepState.Running, ext: "retainer session");
                    SetStatus($"retainer: {Name(_fetching.ItemId)} x{want}");
                    Enter(Phase.WaitRetrieve);
                    break;

                case Phase.WaitRetrieve:
                    if (!Poll(500)) break;
                    if (_phaseClock.ElapsedMilliseconds < 1500) break;      // let Artisan's queue spin up before believing !IsBusy
                    if (Fetch.Busy())
                    {
                        SetStatus($"retainer: {Name(_fetching!.ItemId)} ({_phaseClock.Elapsed:m\\:ss})");
                        Heartbeat($"retainer session ({Name(_fetching.ItemId)})");
                        if (_phaseClock.ElapsedMilliseconds > 240_000)
                        {
                            Fetch.Abort();
                            var why = "Artisan's retainer session ran for 4 minutes without finishing (a dialogue may be waiting, or the bell was interrupted)";
                            Say($"gave up fetching {Name(_fetching.ItemId)}: {why}.", error: true);
                            TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Failed, why);
                            _unfetched.Add((_fetching, why));
                            _fetching = null;
                            Enter(Phase.Retrieve);
                        }
                        break;
                    }

                    // 0.1.6.13 (card t_3161fa75, defect 3): the session ended but a window owns the client -
                    // hold before settling, exactly as the batch path does.
                    if (FetchClientHold()) break;

                    // Artisan going idle proves nothing (the same lesson as the craft loop): count the bags.
                    _plugin.Inventory.DropMemo();
                    var got = Math.Max(0, _plugin.Inventory.CountInBags(_fetching!.ItemId) - _fetchBefore);
                    if (got >= _fetching.Quantity)
                    {
                        _fetchedOk++;
                        _waveProgress = true;
                        Say($"retrieved {Name(_fetching.ItemId)} x{got} into your bags.");
                        TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Done);
                    }
                    else
                    {
                        // RestockFromRetainers stops as soon as one retainer's pass satisfies its own bag check, so a
                        // partial pull is expected across several retainers. Go back for the remainder, bounded.
                        var tries = _fetchTries.GetValueOrDefault(_fetching.ItemId) + 1;
                        _fetchTries[_fetching.ItemId] = tries;
                        var left = _fetching.Quantity - got;
                        if (got > 0 && tries < 4)
                        {
                            _waveProgress = true;
                            Say($"retrieved {Name(_fetching.ItemId)} x{got}, {left} still to go - going back to the retainers.");
                            TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Running);
                            _retrievals.Enqueue(_fetching with { Quantity = left });
                        }
                        else
                        {
                            var why = got > 0
                                ? $"only {got} of {_fetching.Quantity} came back after {tries} attempt{(tries == 1 ? "" : "s")} (bag space? the rest may be in {_fetching.Places})"
                                : $"nothing came back from the retainers (bags full, or the stock is in {_fetching.Places} rather than on a retainer)";
                            Say($"could not fully retrieve {Name(_fetching.ItemId)}: {why}.", error: true);
                            TrackStep(StepKind.Retrieve, _fetching.ItemId, _fetching.Quantity, StepState.Failed, why);
                            _unfetched.Add((_fetching with { Quantity = left }, why));
                        }
                    }
                    _fetching = null;
                    Enter(Phase.Retrieve);
                    break;

                // ------------------------------------------------------------------ the original channels
                case Phase.Ventures:
                    if (_plan.Ventures.Count > 0)
                    {
                        SetStatus("ARC ventures");
                        var n = Arc.Dispatch(_plan.VentureDictionary(), _plugin.Player.ContentId, Name);
                        if (n < 0) Say("continuing without the venture hand-off.");
                        else foreach (var v in _plan.Ventures) TrackStep(StepKind.Venture, v.ItemId, v.Quantity, StepState.Pending, "queued with ARControl (returns in hours)");
                    }
                    Enter(Phase.Gathers);
                    break;

                case Phase.Gathers:
                    if (_plan.Gathers.Count > 0)
                    {
                        SetStatus("GBR gather list");
                        _plugin.Inventory.DropMemo();
                        // The NQ-only count, never the NQ + HQ total: GBR stops at an NQ-only count, so HQ
                        // stock must not inflate the target (card t_9e2fce96). The landed-check below keeps
                        // CountInBags - it compares with its own hand-off value, never with the target.
                        var n = Gbr.Dispatch(_plan.GatherTargets(_plugin.Inventory.CountNqInBags), Name);
                        if (n > 0)
                        {
                            _plugin.Inventory.DropMemo();
                            _gatherList = _plan.Gathers.Select(g => (g.ItemId, g.Quantity)).ToList();
                            _gatherBefore = _gatherList.ToDictionary(g => g.ItemId, g => _plugin.Inventory.CountInBags(g.ItemId));
                            foreach (var g in _plan.Gathers) TrackStep(StepKind.Gather, g.ItemId, g.Quantity, StepState.Running);
                            _gatherItems = [];
                            _gatherCurrent = null;
                            _gatherStall.Reset();
                            Enter(Phase.WaitGather);
                            SetStatus("waiting for GBR");
                            break;
                        }
                        if (n < 0)
                        {
                            var refused = "GBR hand-off refused" + (Gbr.Refusal is { } gbrRefusal ? $" ({gbrRefusal})" : "");
                            foreach (var g in _plan.Gathers) TrackStep(StepKind.Gather, g.ItemId, g.Quantity, StepState.Failed, refused);
                            Finish(Phase.Failed, refused + " - crafts that needed those materials would fail");
                            return;
                        }
                    }
                    Enter(Phase.Catches);
                    break;

                case Phase.WaitGather:
                    if (!Poll(1000)) break;
                    if (_phaseClock.ElapsedMilliseconds < 3000) break;      // let GBR flip Enabled on
                    var gather = Gbr.Poll();
                    if (gather.Running)
                    {
                        var s = gather.StatusText;
                        TrackGatherProgress(gather.Items);
                        SetStatus("GBR: " + (string.IsNullOrEmpty(s) ? (gather.Waiting ? "waiting for a node window" : "gathering") : s));
                        // Stall guard (card t_efde145c): GBR's own status text PLUS the gathered items' bag counts,
                        // unchanged for 10 minutes while not merely waiting for a timed node = stuck. Before this the
                        // wait looped on "auto-gather enabled" forever with no timeout.
                        _plugin.Inventory.DropMemo();
                        var signal = s + "|" + string.Join(",", _gatherList.Select(g => $"{g.ItemId}:{_plugin.Inventory.CountInBags(g.ItemId)}"));
                        if (_gatherStall.Observe(signal, DateTime.UtcNow, paused: gather.Waiting))
                        {
                            Gbr.Stop();
                            var why = $"GBR made no progress for 10 minutes ({(_gatherList.Count == 0 ? "" : "gathering " + Name(_gatherCurrent ?? _gatherList[0].ItemId) + ", ")}{s})".TrimEnd(' ', ',');
                            foreach (var g in _gatherList) TrackStep(StepKind.Gather, g.ItemId, g.Quantity, StepState.Failed, "GBR made no progress for 10 min");
                            FinishBlocked(why, _plan);
                            return;
                        }
                        Heartbeat(GatherHeartbeat());
                        break;
                    }

                    var ended = Gbr.End();
                    _plugin.Inventory.DropMemo();
                    var landed = _gatherList.Count(g => _plugin.Inventory.CountInBags(g.ItemId) > _gatherBefore.GetValueOrDefault(g.ItemId));
                    if (landed > 0) _waveProgress = true;
                    foreach (var g in _gatherList)
                    {
                        var arrived = _plugin.Inventory.CountInBags(g.ItemId) > _gatherBefore.GetValueOrDefault(g.ItemId);
                        TrackStep(StepKind.Gather, g.ItemId, g.Quantity, arrived ? StepState.Done : StepState.Failed,
                            GbrGatherRun.WhyShort(ended, Gbr.Rejected, g.ItemId) ?? (arrived ? null : "GBR finished without delivering it (list skipped, node unreachable, or bags full)"));
                    }
                    Say(landed == _gatherList.Count
                        ? $"GBR auto-gather finished - all {_gatherList.Count} item{(_gatherList.Count == 1 ? "" : "s")} landed in your bags."
                        : $"GBR auto-gather finished - {landed} of {_gatherList.Count} gathered item{(landed == 1 ? "" : "s")} landed in your bags.");
                    if (ended?.Items.Where(i => i.Remaining > 0).ToList() is { Count: > 0 } shortItems)
                        Say($"GBR stopped before the full amount{(ended.Reason is { } gbrWhy ? $" ({gbrWhy})" : "")}: {string.Join(", ", shortItems.Select(i => $"{Name(i.ItemId)} {i.Describe()}"))}.");
                    Enter(Phase.Catches);
                    break;

                // ------------------------------------------------------------------ WahTools (0.1.7.14)
                case Phase.Catches:
                    StartNextCatch();
                    break;

                case Phase.WaitCatch:
                    if (!Poll(1000)) break;
                    if (_phaseClock.ElapsedMilliseconds < 3000) break;      // let Feesh take control
                    WaitCatchTick();
                    break;

                case Phase.Hunts:
                    StartNextHunt();
                    break;

                case Phase.WaitHunt:
                    if (!Poll(1000)) break;
                    if (_phaseClock.ElapsedMilliseconds < 3000) break;      // let Hunter take control
                    WaitHuntTick();
                    break;

                case Phase.Crafts:
                    if (_crafts.Count == 0) { WaveDone(); return; }
                    if (!Artisan.Installed) { Finish(Phase.Failed, "Artisan is not installed or not loaded"); return; }
                    if (!Poll(500)) break;
                    if (Artisan.IsBusy() == true) { SetStatus("waiting for Artisan to go idle"); if (_phaseClock.ElapsedMilliseconds > 120_000) Finish(Phase.Failed, "Artisan stayed busy for 2 minutes"); break; }

                    // Card t_ee6f7bf5 (the wait-and-resume decision): never hand Artisan a craft while a window
                    // owns the client's input. Artisan.Craft() is fire-and-forget - the game's "Unable to execute
                    // command while occupied" never comes back to us - and with the market board open it bounces
                    // in milliseconds and disables its own crafting mode after five tries (his 11:58 run). Ask
                    // BEFORE the call, hold here, and resume by ourselves when the window is gone. Nothing is
                    // dequeued yet, so nothing has to be re-queued - the cart survives a shopping trip untouched.
                    if (Readiness.BusyBecause() is { } blockedBy)
                    {
                        _waitingOn = blockedBy;
                        Say(ClientWaitPolicy.WaitLine(blockedBy), error: false);
                        SetStatus(ClientWaitPolicy.WaitStatus(blockedBy, TimeSpan.Zero));
                        _log.Information("craft gate: holding the cart - {Window} is holding the client's input", blockedBy);
                        Enter(Phase.WaitClientFree);
                        break;
                    }

                    _current = _crafts.Dequeue();

                    // Guard: never hand Artisan a craft whose materials are not physically in the bags. The plan was
                    // built minutes ago and "owned" counts retainers / saddlebag / armoury; Artisan can only consume
                    // the bags, and it fails silently - the craft simply never starts and we would have called it done.
                    _plugin.Inventory.DropMemo();
                    var recipeRow = _graph?.Row(_current.RecipeId);
                    if (recipeRow is not null && DispatchPlan.BagsShortfall(recipeRow, _current.Crafts, _plugin.Inventory) is { Count: > 0 } shortfall)
                    {
                        _craftsFailed++;
                        // Card t_0b4d8b2c: a material that is absent ONLY because a craft of it was refused while the
                        // client was busy is NOT "elsewhere" and is NOT on the market board. Splitting the shortfall
                        // here is what keeps a phantom out of the retrieve wording, out of RetainerBatch's bell
                        // session (it selects deferrals containing "retrieve #"), and out of the unlist path.
                        var split = CraftDiagnosis.SplitShortfall(shortfall, _blockedCrafts);
                        foreach (var line in CraftDiagnosis.RefusalLines(Name(_current.ResultItemId), split, Name))
                            Say(line, error: true);
                        var reason = CraftDiagnosis.DeferralReason(split);
                        TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed, Readable(reason), recipeId: _current.RecipeId);
                        _deferredAtRun.Add(new DispatchPlan.Deferral(_current.RecipeId, _current.ResultItemId, _current.Crafts, reason));
                        _current = null;
                        break;
                    }

                    // Measure, don't assume: remember what the bags hold now so WaitCraftEnd can tell whether
                    // anything was actually made.
                    _madeBefore = _plugin.Inventory.CountCrafted(_current.ResultItemId);
                    _expected = _current.Crafts * Math.Max(1, recipeRow?.ResultAmount ?? 1);

                    SetStatus($"Artisan: {Name(_current.ResultItemId)} x{_current.Crafts}");
                    // Card t_0b4d8b2c: sample WHY the game might refuse this, at the instant we ask for it. Artisan's
                    // CraftItem is fire-and-forget over IPC - the game's "Unable to execute command while occupied"
                    // never comes back to us - so if the answer is only read after the fact the window may already be
                    // closed. Observation only: the craft still fires either way. Whether it should instead WAIT or
                    // STOP is a design decision deliberately not taken here.
                    _busyAtCraft = Readiness.BusyBecause();
                    var err = Artisan.Craft(_current.RecipeId, _current.Crafts);
                    if (err is not null) { _craftsFailed++; Say($"Artisan refused {Name(_current.ResultItemId)}: {err}", error: true); TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed, err, recipeId: _current.RecipeId); _current = null; break; }
                    Say($"Artisan: crafting {Name(_current.ResultItemId)} x{_current.Crafts} ({_craftsDone + 1}/{_craftsDone + _craftsFailed + _crafts.Count + 1}).");
                    TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Running, recipeId: _current.RecipeId, ext: "Artisan");
                    _craftStall.Reset();
                    _craftMadePeak = 0;
                    Enter(Phase.WaitCraftStart);
                    break;

                // Card t_ee6f7bf5: the hold. Entered from Phase.Crafts with the fresh BusyBecause() sample in
                // _waitingOn and the entry line already said. Poll the same question every 500 ms: the moment
                // nothing is holding the client, resume BY ITSELF - no button, no re-plan - and carry on with
                // the crafts queue exactly where it was. The one repeated line is the STATUS (with the hold's
                // age), never a chat line per poll; a DIFFERENT window taking over re-says the close-it line
                // once (closing the board into a retainer menu must not leave the run silent about what now
                // holds it). Five minutes and the run stops cleanly: Blocked, cart held, Resume re-plans.
                case Phase.WaitClientFree:
                    if (!Poll(500)) break;
                    var busyNow = Readiness.BusyBecause();
                    if (busyNow is null)
                    {
                        // 0.1.6.15: remember what this run already resumed past. A Resume pressed while the
                        // game still reports the (just-closed) window re-reads this and skips the duplicate
                        // close-it line - the 0.1.6.14 run's "was closed" then "close it" pair read as a lie.
                        _lastResumedWindow = _waitingOn;
                        Say(ClientWaitPolicy.ResumedLine(_waitingOn));
                        _waitingOn = null;
                        Enter(Phase.Crafts);
                        break;
                    }
                    if (_waitingOn is null || !busyNow.Equals(_waitingOn, StringComparison.Ordinal))
                    {
                        // 0.1.6.15 (the related support thread): wording split. A market board while the run is
                        // WAITING to shop is the run's own errand - the line says so instead of asking the
                        // player to close the thing the run itself opened. Any other window (or any window
                        // while the plan has no market shopping) keeps the plain close-it line, whose wording
                        // is pinned by ClientWaitTests.
                        if (busyNow.Contains("market board", StringComparison.Ordinal) && _plan is { Market.Count: > 0 })
                        {
                            Say("the market board is open for the run's shopping stops - buy the items, then close it to continue.");
                        }
                        else
                        {
                            _waitingOn = busyNow;
                            Say(ClientWaitPolicy.WaitLine(busyNow), error: false);
                        }
                    }
                    SetStatus(ClientWaitPolicy.WaitStatus(busyNow, _phaseClock.Elapsed));
                    Heartbeat($"waiting - close {busyNow} to continue ({_phaseClock.Elapsed:m\\:ss})");
                    if (ClientWaitPolicy.TimedOut(_phaseClock.Elapsed))
                    {
                        var why = ClientWaitPolicy.TimeoutReason(busyNow, ClientWaitPolicy.WaitCap);
                        Say(ClientWaitPolicy.TimeoutLine(busyNow, ClientWaitPolicy.WaitCap), error: true);
                        _waitingOn = null;
                        FinishBlocked(why, _plan);
                    }
                    break;

                case Phase.WaitCraftStart:
                    if (!Poll(250)) break;
                    if (Artisan.IsBusy() == true) { Enter(Phase.WaitCraftEnd); break; }
                    if (_phaseClock.ElapsedMilliseconds > 15_000)
                    {
                        _craftsFailed++;
                        // Card t_0b4d8b2c: "did not start" and "the game would not accept the command" look identical
                        // from here. Re-sample as well as using the dispatch-time reading - the window may have opened
                        // after we asked - and record the cause so the NEXT pass does not read the hole in the bags as
                        // a missing material.
                        var busyStart = _busyAtCraft ?? Readiness.BusyBecause();
                        if (busyStart is not null)
                        {
                            _blockedCrafts.Note(_current!.ResultItemId, busyStart);
                            Say(CraftDiagnosis.BusyCraftLine(Name(_current.ResultItemId), _expected, 0, busyStart), error: true);
                            TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed,
                                CraftDiagnosis.StepReason(CraftDiagnosis.Cause.ClientBusy, _expected, 0, busyStart), recipeId: _current.RecipeId);
                        }
                        else
                        {
                            Say($"Artisan did not start {Name(_current!.ResultItemId)} within 15 s (crafting log blocked? wrong job gear set?) - skipping.", error: true);
                            TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed, "Artisan did not start within 15 s", recipeId: _current.RecipeId);
                        }
                        _current = null;
                        Enter(Phase.Crafts);
                    }
                    break;

                case Phase.WaitCraftEnd:
                    if (!Poll(500)) break;
                    if (Artisan.StopRequested()) { Finish(Phase.Failed, "Artisan received a stop request"); return; }
                    if (Artisan.IsBusy() == true)
                    {
                        SetStatus($"Artisan: {Name(_current!.ResultItemId)} x{_current.Crafts} ({_phaseClock.Elapsed:m\\:ss})");
                        Heartbeat($"crafting {Name(_current!.ResultItemId)} x{_current.Crafts} ({_phaseClock.Elapsed:m\\:ss})");
                        // Stall guard (card t_efde145c): an Artisan that never goes idle must not hold the dispatcher
                        // forever. The signal is the number made so far, clamped and monotonic so neither a bag drop
                        // nor runaway output past _expected can reset the clock forever. CountCrafted reads the
                        // client directly (no DropMemo), so 500 ms polling never clears unrelated inventory caches.
                        var madeSoFar = Math.Max(0, _plugin.Inventory.CountCrafted(_current!.ResultItemId) - _madeBefore);
                        if (_craftStall.Observe(DispatchLoop.CraftProgressSignal(madeSoFar, _expected, ref _craftMadePeak), DateTime.UtcNow))
                        {
                            Artisan.Stop();
                            _craftsFailed++;
                            if (madeSoFar > 0)
                            {
                                _made.Add((_current.ResultItemId, madeSoFar));
                                _waveProgress = true;
                            }
                            if (_current.Depth == 0)
                            {
                                var stallResultAmount = Math.Max(1, _graph?.Row(_current.RecipeId)?.ResultAmount ?? 1);
                                var credited = DispatchLoop.CreditedCrafts(madeSoFar, stallResultAmount, _current.Crafts);
                                if (credited > 0) _loop?.CraftDone(_current.RecipeId, credited);
                            }
                            var why = $"Artisan made no {Name(_current.ResultItemId)} for 10 minutes";
                            Say($"{why} - sending a stop request and stopping the run.", error: true);
                            TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed, why, recipeId: _current.RecipeId);
                            Finish(Phase.Failed, why);
                        }
                        break;
                    }

                    // Artisan going idle is not proof it made anything. Count the result in the bags and compare.
                    _plugin.Inventory.DropMemo();
                    var after = _plugin.Inventory.CountCrafted(_current!.ResultItemId);
                    var made = Math.Max(0, after - _madeBefore);
                    // Units per craft, from the same row _expected was built from; 1 when the row is unknown.
                    var resultAmount = Math.Max(1, _graph?.Row(_current.RecipeId)?.ResultAmount ?? 1);
                    if (made >= _expected)
                    {
                        _craftsDone++;
                        _made.Add((_current.ResultItemId, made));
                        _waveProgress = true;
                        if (_current.Depth == 0)
                        {
                            var credited = DispatchLoop.CreditedCrafts(made, resultAmount, _current.Crafts);
                            if (credited > 0) _loop?.CraftDone(_current.RecipeId, credited);
                        }
                        TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Done, recipeId: _current.RecipeId);
                        // A first-time craft is exactly when the crafting-log flag flips (t_410dee8a): re-read
                        // THAT one flag on the framework thread and patch the cached log set in place, so the
                        // LogComplete column and the not-crafted filter update without a relog and without
                        // rescanning all 13,892 recipes.
                        _plugin.Catalog.NoteCraftCompleted(_current.RecipeId);
                    }
                    else
                    {
                        _craftsFailed++;
                        // Card t_0b4d8b2c: a zero-made craft is evidence of a shortage ONLY if the game was accepting
                        // input. Use the reading taken at dispatch time first (Artisan bounces in milliseconds, and by
                        // the time we get here the window may be gone); fall back to a fresh sample. Recording the
                        // cause is the whole fix - the next pass's BagsShortfall reads this to know the material is
                        // absent because we blocked ourselves, not because it is sitting on a retainer.
                        var busyEnd = made == 0 ? _busyAtCraft ?? Readiness.BusyBecause() : null;
                        if (busyEnd is not null)
                        {
                            _blockedCrafts.Note(_current.ResultItemId, busyEnd);
                            Say(CraftDiagnosis.BusyCraftLine(Name(_current.ResultItemId), _expected, made, busyEnd), error: true);
                            TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed,
                                CraftDiagnosis.StepReason(CraftDiagnosis.Cause.ClientBusy, _expected, made, busyEnd), recipeId: _current.RecipeId);
                        }
                        else
                        {
                            Say($"Artisan: {Name(_current.ResultItemId)} - expected {_expected}, made {made}.", error: true);
                            if (made > 0)
                            {
                                _made.Add((_current.ResultItemId, made));
                                _waveProgress = true;
                            }
                            // Partly finished craft (card t_9e2fce96): credit what did land so the re-plan
                            // makes only the rest - not the whole line again.
                            if (_current.Depth == 0)
                            {
                                var credited = DispatchLoop.CreditedCrafts(made, resultAmount, _current.Crafts);
                                if (credited > 0) _loop?.CraftDone(_current.RecipeId, credited);
                            }
                            TrackStep(StepKind.Craft, _current.ResultItemId, _current.Crafts, StepState.Failed,
                                CraftDiagnosis.StepReason(CraftDiagnosis.Cause.Shortfall, _expected, made, null), recipeId: _current.RecipeId);
                        }
                    }
                    _busyAtCraft = null;
                    _current = null;
                    Enter(Phase.Crafts);
                    break;
            }
        }
        catch (Exception ex)
        {
            _log.Error(ex, "dispatch tick failed in {Phase}", Current);
            Finish(Phase.Failed, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    // ------------------------------------------------------------- WahTools legs (0.1.7.14)

    /// <summary>
    /// Hand an item back to the old routes for the rest of the run. The re-plan only happens when the wave counts as
    /// progress, so this marks it: the routing changed, and another pass can now use GBR or the market board.
    /// <para>
    /// 0.1.7.15 (WahTools finding 1): the current wave's craft queue still holds every craft that needs this item,
    /// and each would run into the <see cref="DispatchPlan.BagsShortfall"/> guard - a red line plus a failed count -
    /// even though the re-plan was about to remake them all. They are pulled out here instead and their run rows go
    /// back to <see cref="StepState.Pending"/> with the reason; the re-plan rebuilds them, so they never enter
    /// <c>_deferredAtRun</c> and nothing prints as failed for them.
    /// </para>
    /// </summary>
    private void ExcludeFromWahTools(uint itemId)
    {
        if (!_farmExcluded.Add(itemId)) return;
        _waveProgress = true;
        if (_graph is null || _crafts.Count == 0) return;
        var needing = DispatchPlan.CraftsNeeding(_crafts, itemId, _graph);
        if (needing.Count == 0) return;
        var keep = new List<DispatchPlan.Craft>(_crafts.Count);
        while (_crafts.Count > 0)
        {
            var c = _crafts.Dequeue();
            if (needing.Contains(c.RecipeId))
                TrackStep(StepKind.Craft, c.ResultItemId, c.Crafts, StepState.Pending,
                    $"waiting for the next pass ({Name(itemId)} re-routed)", c.RecipeId);
            else
                keep.Add(c);
        }
        foreach (var c in keep) _crafts.Enqueue(c);
    }

    /// <summary>
    /// True while WahTools is still busy with an earlier job (a stopped catch or hunt winds down over a few frames,
    /// and any request made before then is refused). Holds the caller for up to <see cref="WahIdleWaitCap"/>; after
    /// that the request goes ahead and a refusal is taken at its word.
    /// </summary>
    private bool WaitForWahToolsIdle()
    {
        if (WahTools.IsBusy() != true) { _wahIdleWaitSince = null; return false; }
        _wahIdleWaitSince ??= DateTime.UtcNow;
        if (DateTime.UtcNow - _wahIdleWaitSince.Value > WahIdleWaitCap) { _wahIdleWaitSince = null; return false; }
        SetStatus("waiting for WahTools to finish its last job");
        return true;
    }

    private void StartNextCatch()
    {
        if (_catchQueue.Count == 0) { Enter(Phase.Hunts); return; }
        if (!Poll(500) || WaitForWahToolsIdle()) return;
        var c = _catchQueue.Dequeue();
        _plugin.Inventory.DropMemo();
        var before = _plugin.Inventory.CountInBags(c.ItemId);
        if (WahTools.Catch(c.ItemId, c.Quantity))
        {
            _catching = (c.ItemId, c.Quantity, before);
            _heldFish = true;
            _catchStall.Reset();
            TrackStep(StepKind.Catch, c.ItemId, c.Quantity, StepState.Running, ext: "WahTools Feesh");
            Say($"WahTools: catching {Name(c.ItemId)} x{c.Quantity}.");
            Enter(Phase.WaitCatch);
            SetStatus("waiting for WahTools Feesh");
            return;
        }
        var why = WahTools.CatchStatus();
        ExcludeFromWahTools(c.ItemId);
        TrackStep(StepKind.Catch, c.ItemId, c.Quantity, StepState.Failed, "WahTools refused the catch" + (why.Length > 0 ? $" ({why})" : ""));
        Say($"WahTools would not catch {Name(c.ItemId)}{(why.Length > 0 ? $" ({why})" : "")}; the next pass hands it to GatherBuddyReborn.");
        // Stay in Phase.Catches: the next tick takes the next fish.
    }

    private void WaitCatchTick()
    {
        if (_catching is not { } c) { Enter(Phase.Catches); return; }
        _plugin.Inventory.DropMemo();
        var got = _plugin.Inventory.CountInBags(c.ItemId) - c.Before;
        if (WahTools.IsBusy() == true)
        {
            var s = WahTools.CatchStatus();
            SetStatus("WahTools: " + (s.Length > 0 ? s : "fishing"));
            // Stall guard: Feesh's status line plus the bag count unchanged for two hours (see _catchStall).
            if (_catchStall.Observe(s + "|" + got, DateTime.UtcNow))
            {
                WahTools.StopFeesh();
                if (got > 0) _waveProgress = true;
                ExcludeFromWahTools(c.ItemId);
                TrackStep(StepKind.Catch, c.ItemId, c.Need, StepState.Failed, $"WahTools made no progress for 2 hours ({Math.Max(0, got)} of {c.Need})");
                Say($"WahTools made no progress on {Name(c.ItemId)} for 2 hours - stopped it; the next pass hands the rest to GatherBuddyReborn.", error: true);
                _catching = null;
                Enter(Phase.Catches);
                return;
            }
            Heartbeat($"WahTools catching {Name(c.ItemId)} {Math.Max(0, got)}/{c.Need}");
            return;
        }

        _catching = null;
        if (got > 0) _waveProgress = true;
        if (got >= c.Need)
        {
            TrackStep(StepKind.Catch, c.ItemId, c.Need, StepState.Done);
            Say($"WahTools caught {Name(c.ItemId)} x{got}.");
        }
        else
        {
            ExcludeFromWahTools(c.ItemId);
            var s = WahTools.CatchStatus();
            TrackStep(StepKind.Catch, c.ItemId, c.Need, StepState.Failed, $"WahTools stopped at {Math.Max(0, got)} of {c.Need}" + (s.Length > 0 ? $" ({s})" : ""));
            Say($"WahTools stopped with {Name(c.ItemId)} at {Math.Max(0, got)} of {c.Need}; the next pass hands the rest to GatherBuddyReborn.");
        }
        Enter(Phase.Catches);
    }

    private void StartNextHunt()
    {
        if (_hunt is null)
        {
            if (_huntQueue.Count == 0)
            {
                // 0.1.7.15 (WahTools finding 2): Hunter's after-hunt travel can still be running when the queue
                // empties. Handing the character to Artisan at that moment gets Craft() refused, so pass the same
                // idle gate every other WahTools hand-off uses, then hand over with one log line for the run log.
                if (!Poll(500) || WaitForWahToolsIdle()) return;
                _log.Information("WahTools idle; handing crafts to Artisan");
                Enter(Phase.Crafts);
                return;
            }
            if (!Poll(500) || WaitForWahToolsIdle()) return;
            var h = _huntQueue.Dequeue();
            _plugin.Inventory.DropMemo();
            _hunt = new HuntRun(h, _plugin.Inventory.CountInBags(h.ItemId));
            TrackStep(StepKind.Hunt, h.ItemId, h.Quantity, StepState.Running, ext: "WahTools Hunter");
        }
        StartHuntBatch(_hunt);
    }

    /// <summary>
    /// Ask Hunter for one batch of kills, trying the item's monsters in order until one is accepted. A monster
    /// Hunter refuses (no known spawn, unreachable) is skipped for the rest of this item.
    /// </summary>
    private void StartHuntBatch(HuntRun run)
    {
        // A batch that just ended (or was stopped early) may still be winding down: hold in Phase.Hunts until idle.
        if (WaitForWahToolsIdle()) { if (Current != Phase.Hunts) Enter(Phase.Hunts); return; }
        _plugin.Inventory.DropMemo();
        var gained = _plugin.Inventory.CountInBags(run.Hunt.ItemId) - run.Before;
        var kills = HuntLoop.KillsFor(run.Hunt.Quantity - Math.Max(0, gained), gained, run.Kills);
        while (run.MobIndex < run.Hunt.Mobs.Count)
        {
            var mob = run.Hunt.Mobs[run.MobIndex];
            if (WahTools.Hunt(mob, kills))
            {
                run.Batches++;
                run.Kills += kills;
                _huntStall.Reset();
                Say($"WahTools: hunting up to {kills} for {Name(run.Hunt.ItemId)} ({Math.Max(0, gained)} of {run.Hunt.Quantity}, batch {run.Batches}).");
                Enter(Phase.WaitHunt);
                SetStatus("waiting for WahTools Hunter");
                return;
            }
            _log.Information("WahTools Hunter refused monster {Mob} for item {Item}: {Why}", mob, run.Hunt.ItemId, WahTools.HuntStatus());
            run.MobIndex++;
        }
        EndHunt(run, StepState.Failed, run.Batches == 0 ? "WahTools Hunter refused every known monster" : $"WahTools Hunter stopped at {Math.Max(0, gained)} of {run.Hunt.Quantity}");
    }

    private void WaitHuntTick()
    {
        if (_hunt is not { } run) { Enter(Phase.Hunts); return; }
        _plugin.Inventory.DropMemo();
        var gained = _plugin.Inventory.CountInBags(run.Hunt.ItemId) - run.Before;
        if (WahTools.IsBusy() == true)
        {
            var s = WahTools.HuntStatus();
            SetStatus("WahTools: " + (s.Length > 0 ? s : "hunting"));
            // Enough already: end the batch early; the next tick sees Hunter idle and closes the item.
            if (gained >= run.Hunt.Quantity) { WahTools.StopHunter(); return; }
            if (_huntStall.Observe(s + "|" + gained, DateTime.UtcNow))
            {
                WahTools.StopHunter();
                EndHunt(run, StepState.Failed, $"WahTools Hunter made no progress for 15 min ({Math.Max(0, gained)} of {run.Hunt.Quantity})");
                return;
            }
            Heartbeat($"WahTools hunting for {Name(run.Hunt.ItemId)} {Math.Max(0, gained)}/{run.Hunt.Quantity}");
            return;
        }

        run.DryBatches = gained > run.BestGained ? 0 : run.DryBatches + 1;
        run.BestGained = Math.Max(run.BestGained, gained);
        if (gained > 0) _waveProgress = true;
        switch (HuntLoop.Next(run.Hunt.Quantity, gained, run.Batches, run.DryBatches))
        {
            case HuntLoop.Step.Done:
                EndHunt(run, StepState.Done, null);
                break;
            case HuntLoop.Step.HuntMore:
                StartHuntBatch(run);
                break;
            default:
                EndHunt(run, StepState.Failed, $"WahTools Hunter gave up at {Math.Max(0, gained)} of {run.Hunt.Quantity} after {run.Batches} batch{(run.Batches == 1 ? "" : "es")}");
                break;
        }
    }

    private void EndHunt(HuntRun run, StepState state, string? why)
    {
        _hunt = null;
        if (state == StepState.Done)
        {
            TrackStep(StepKind.Hunt, run.Hunt.ItemId, run.Hunt.Quantity, StepState.Done);
            Say($"WahTools hunt finished - {Name(run.Hunt.ItemId)} x{run.Hunt.Quantity} in the bags.");
        }
        else
        {
            ExcludeFromWahTools(run.Hunt.ItemId);
            TrackStep(StepKind.Hunt, run.Hunt.ItemId, run.Hunt.Quantity, StepState.Failed, why);
            Say($"{why} for {Name(run.Hunt.ItemId)}; the next pass lists the rest on the market board or as manual.");
        }
        Enter(Phase.Hunts);
    }

    private void StopWahToolsIfRunning()
    {
        if ((Current is Phase.WaitCatch or Phase.Catches) && _catching is not null) WahTools.StopFeesh();
        if ((Current is Phase.WaitHunt or Phase.Hunts) && _hunt is not null) WahTools.StopHunter();
    }

    /// <summary>Run end: let WahTools treat this run's fish like any other fish again.</summary>
    private void ReleaseWahTools()
    {
        if (!_heldFish) return;
        _heldFish = false;
        WahTools.ReleaseHeldFish();
    }

    /// <summary>
    /// Show GBR's per-item counts on the gather steps. An older GBR reports none, and the steps then stay as the
    /// hand-off left them. The running item goes last: <see cref="TrackStep"/> puts any other running gather back to pending.
    /// </summary>
    private void TrackGatherProgress(IReadOnlyList<GbrGatherRun.Item> items)
    {
        if (items.Count == 0) return;
        _gatherCurrent = GbrGatherRun.Current(_gatherItems, items, _gatherCurrent);
        _gatherItems = items;
        foreach (var (itemId, quantity) in _gatherList.OrderBy(g => g.ItemId == _gatherCurrent))
        {
            if (items.FirstOrDefault(i => i.ItemId == itemId) is not { } item) continue;
            if (itemId == _gatherCurrent) TrackStep(StepKind.Gather, itemId, quantity, StepState.Running, ext: item.Describe());
            else TrackStep(StepKind.Gather, itemId, quantity, item.Remaining == 0 ? StepState.Done : StepState.Pending, item.Describe());
        }
    }

    /// <summary>The gather heartbeat line: how many of the wave's items have landed, and the first one still short.</summary>
    private string GatherHeartbeat()
    {
        var done = 0;
        uint? current = null;
        foreach (var (itemId, qty) in _gatherList)
        {
            var have = _plugin.Inventory.CountInBags(itemId);
            if (have >= _gatherBefore.GetValueOrDefault(itemId) + qty) done++;
            else if (current is null) current = itemId;
        }
        return $"gathering {done}/{_gatherList.Count}{(current is { } c ? $" ({Name(c)})" : "")}";
    }

    /// <summary>
    /// The wave is finished. Single-channel runs end here as Done; cart runs hand the measured progress to the loop,
    /// which re-plans from the live bags and either runs the next wave or stops-and-reports (card t_efde145c).
    /// </summary>
    private void WaveDone()
    {
        if (_loop is null || _snap is null) { Finish(Phase.Done, null); return; }
        var dec = _loop.Next(_waveProgress);
        TakeDecision(dec);
    }

    /// <summary>The retrieval queue is empty - straight into the channels; the loop's re-plan at wave end is what picks up deferred-now-runnable crafts.</summary>
    private void AfterRetrieve() => Enter(Phase.Ventures);

    /// <summary>Blocker text with raw <c>#itemId</c> references swapped for item names.</summary>
    private string Readable(string reason) =>
        System.Text.RegularExpressions.Regex.Replace(reason, "#(\\d+)", m => Name(uint.Parse(m.Groups[1].Value)));

    private bool Poll(int everyMs)
    {
        var now = DateTime.UtcNow;
        if (now < _nextPoll) return false;
        _nextPoll = now.AddMilliseconds(everyMs);
        return true;
    }

    // ---------------------------------------------------------------- steps + snapshot

    /// <summary>Add or update one step row (keyed by kind + item + recipe); Running demotes siblings of the same kind back to Pending.</summary>
    private void TrackStep(StepKind kind, uint itemId, int quantity, StepState state, string? reason = null, uint recipeId = 0, string? ext = null)
    {
        var idx = _steps.FindIndex(s => s.Kind == kind && s.ItemId == itemId && s.RecipeId == recipeId);
        if (state == StepState.Running)
            for (var i = 0; i < _steps.Count; i++)
                if (_steps[i].Kind == kind && _steps[i].State == StepState.Running && i != idx)
                    _steps[i] = _steps[i] with { State = StepState.Pending, ExternalStatus = null };
        var step = new RunStep(kind, itemId, Name(itemId), quantity, state, reason, state == StepState.Running ? ext : null, recipeId);
        if (idx < 0) _steps.Add(step);
        else _steps[idx] = step;
    }

    private static string PhaseLabelOf(Phase p) => p switch
    {
        Phase.Idle => "Idle",
        Phase.Retrieve or Phase.WaitRetrieve or Phase.BatchRetrieve or Phase.BatchWait => "Retrieving",
        Phase.Ventures => "Ventures",
        Phase.Gathers or Phase.WaitGather => "Gathering",
        Phase.Catches or Phase.WaitCatch => "Fishing (WahTools)",
        Phase.Hunts or Phase.WaitHunt => "Hunting (WahTools)",
        Phase.Crafts or Phase.WaitCraftStart or Phase.WaitCraftEnd or Phase.WaitClientFree => "Crafting",
        Phase.Knightshopper => "Knightshopper",
        Phase.Done => "Done",
        Phase.Failed => "Failed",
        Phase.Blocked => "Blocked",
        _ => p.ToString(),
    };

    private void Snap()
    {
        var state = Current switch
        {
            Phase.Idle => RunState.Idle,
            Phase.Done => RunState.Done,
            Phase.Failed => RunState.Failed,
            Phase.Blocked => RunState.Blocked,
            _ => RunState.Running,
        };
        var elapsed = _runClock.IsRunning ? _runClock.Elapsed : (_endedUtc ?? DateTime.UtcNow) - (_runStartUtc == default ? DateTime.UtcNow : _runStartUtc);
        _snapshot = new RunSnapshot(
            state, Current.ToString(), PhaseLabelOf(Current), Status, _what, _cartNames,
            _runStartUtc, _endedUtc, elapsed, _loop?.Pass == 0 && Current != Phase.Idle ? 1 : _loop?.Pass ?? 0,
            _steps, _blockedItems, _stoppedReason, CanResume);
    }

    // ---------------------------------------------------------------- endings

    /// <summary>Stop-and-report (card t_efde145c option A): the run is Blocked, the plan is held for <see cref="Resume"/>, and the red block is printed here, once, at the END of the run.</summary>
    private void FinishBlocked(string why, DispatchPlan.Plan? blockedPlan = null)
    {
        // Stop any GBR run LazyCrafter started so an abnormal block restores the player's own gather lists.
        Gbr.Stop();
        // Held fish stay held: a blocked run can be resumed, and the cart still needs them.
        _stoppedReason = Readable(why);
        // Defect A (card t_35be7be5): the merge lives in Core now and BOTH endings call it - this path used to
        // carry its own inline copy while Finish carried none at all.
        // Card t_0b4d8b2c: phantoms are stripped first, so the Run tab's "needs you:" list cannot name a place
        // for a material that was never made and is not anywhere.
        _blockedItems = BlockedListings.MergeIntoBlocked(_blockedItems, CraftDiagnosis.WithoutPhantoms(_unfetched, _blockedCrafts), Name).ToList();
        for (var i = 0; i < _steps.Count; i++)
            if (_steps[i].State is StepState.Pending or StepState.Running)
                _steps[i] = _steps[i] with { State = StepState.Blocked, ExternalStatus = null };
        Current = Phase.Blocked;
        Status = $"blocked: {Readable(why)}";
        PrintBlockedBlock(blockedPlan ?? _plan ?? new DispatchPlan.Plan([], [], [], [], [], [], []), why);
        // Defect A (card t_35be7be5): the SAME actionable summary on both endings. This path already named the
        // retainers via _blockedItems above; the summary adds the "how many units to pull off sale, grouped by
        // retainer" instruction and the bell walk, and is the one place either path prints them.
        ReportBlockedListings();
        _plan = null;
        _current = null;
        _fetching = null;
        _waitingOn = null;
        _ksPlan = null;   // 0.1.7.7: no Knightshopper leg outlives its run (both endings, Finish and FinishBlocked)
        _ksActive = null;
        _ksFailedGroups.Clear();
        _crafts.Clear();
        _retrievals.Clear();
        _batchCrafts = Array.Empty<uint>();
        _gatherList.Clear();
        _gatherItems = [];
        _gatherCurrent = null;
        _runClock.Stop();
        _endedUtc = DateTime.UtcNow;
        _plugin.Inventory.DropMemo();
        // Blocked run over: restore the idle 2 s debounce (t_410dee8a), same as Finish. Blocked does NOT route
        // through Finish - the player is meant to press Resume - so this exit path restores the window itself.
        _plugin.Inventory.SetDispatchRunning(false);
        // No forced catalog recompute at run end (t_9f646f4c): the debounced AllaganTools inventory event
        // refreshes the catalog a couple of seconds later without freezing the window. Only the Degraded
        // fallback (no AllaganTools -> no event path at all) still invalidates explicitly.
        if (_plugin.Inventory.Degraded) _plugin.Catalog.Invalidate();
        Snap();
    }

    /// <summary>The one red block at the END of a blocked run (card t_efde145c option A): what to buy, where, then "press Resume". Called from <see cref="FinishBlocked"/> only - never twice.</summary>
    private void PrintBlockedBlock(DispatchPlan.Plan plan, string why)
    {
        Say($"stopped - {Readable(why)} ({Summarise()}).", error: true);
        if (plan.Market.Count > 0)
            Lifestream.GoToMarket(plan.Market.Select(p => (p.ItemId, p.Quantity)).ToList(), Name, _plugin.Catalog.UnitCost, teleport: false, also: id => MarketClause(plan, id));
        // Both endings name the currency vendors, for the same reason Defect A of card t_35be7be5 existed: a
        // detail that only one of two ending paths prints is a detail that gets lost on the path the run actually takes.
        foreach (var line in PlanReport.CurrencyLines(plan, Name)) Say(line, error: true);
        if (plan.Vendor.Count > 0)
        {
            var groups = Vendors.Plan(plan.Vendor.Select(p => (p.ItemId, p.Quantity)).ToList(), out var unlocated, Here());
            // The vendor stop-and-resume queue (0.1.6.14, the related support thread): this Blocked stop walks
            // to the first vendor group still short in the bags; the purchase plus the Resume re-plan walks to
            // the next. When the run is ALSO blocked on the player's own market listings the vendor stop goes
            // out first and the bell walk below degrades to its busy line - first trip wins, never both.
            StartVendorWalk(groups);
            if (unlocated.Count > 0) Say("gil-vendor items with no placed vendor: " + string.Join(", ", unlocated.Select(u => $"{Name(u.ItemId)} x{u.Quantity}")), error: true);
        }
        if (PlanReport.ManualLine(plan, Name) is { } manualBlocked) Say(manualBlocked, error: true);
        if (plan.Ventures.Count > 0)
            Say("still out with a retainer (ventures take hours): " + string.Join(", ", plan.Ventures.Select(v => $"{Name(v.ItemId)} x{v.Quantity} ({v.Match.Retainer.Name})")), error: true);
        if (plan.Retrievals.Count > 0)
            foreach (var r in plan.Retrievals) Say($"retrieve by hand: {Name(r.ItemId)} x{r.Quantity} from {r.Places} ({r.Detail}).", error: true);
        Say("then press Resume (or /lcraft resume) to continue the same cart.", error: true);
    }

    /// <summary>The wave loop said the cart is finished (or a single-channel run ended on its own).</summary>
    private void Finish(Phase end, string? why)
    {
        // Every ending of a run passes here (Stop, a failure, a tick exception): leave WahTools idle/unheld and stop any active GBR run.
        StopWahToolsIfRunning();
        ReleaseWahTools();
        Gbr.Stop();
        var plan = _plan;
        _stoppedReason = why;
        Current = end;
        Status = end == Phase.Done ? "done" : $"stopped: {why}";
        for (var i = 0; i < _steps.Count; i++)
            if (_steps[i].State is StepState.Pending or StepState.Running)
                _steps[i] = _steps[i] with { State = end == Phase.Done ? StepState.Done : StepState.Failed, ExternalStatus = null };
        // Defect A (card t_35be7be5): this path used to render ONLY ", N could not be retrieved" while the retainer
        // names, item ids and quantities sat in _unfetched and were discarded - the 2026-09-05 22:44 test run FINISHED
        // (0 manual, 20 deferred) and took exactly this branch. Same Core merge FinishBlocked calls, so the two
        // endings cannot drift apart again; /lcraft status and the Run tab now agree with the chat block. Rendered
        // under "still outstanding:" rather than "blocked - to continue:" because the run did finish (RunReport).
        // Card t_0b4d8b2c: same phantom strip as FinishBlocked - both endings, one rule.
        _blockedItems = BlockedListings.MergeIntoBlocked(_blockedItems, CraftDiagnosis.WithoutPhantoms(_unfetched, _blockedCrafts), Name).ToList();
        if (plan is not null)
        {
            foreach (var d in _deferredAtRun)
                Say($"not crafted: {Name(d.ResultItemId)} x{d.Crafts} - {Readable(d.Reason)}.", error: true);

            // "crafts finished M/N" is measured, not assumed: M counted only the crafts whose result actually
            // appeared in the bags (see WaitCraftEnd), and "retrieved M/N" only the fetches whose material actually
            // appeared in the bags (see BatchWait / WaitRetrieve). A refusal or a silent no-op lands in the failed
            // counters.
            var retrieved = _retrievalsPlanned > 0 ? $"retrieved {_fetchedOk}/{_retrievalsPlanned}, " : "";
            var stuck = _unfetched.Count > 0 ? $", {_unfetched.Count} could not be retrieved" : "";
            if (end == Phase.Done && _loop is not null)
            {
                var lines = _loop.Lines.Count;
                Say($"done - {lines} cart line{(lines == 1 ? "" : "s")} finished, {plan.Ventures.Count} venture item{(plan.Ventures.Count == 1 ? "" : "s")} to ARC, {plan.Gathers.Count} to GBR, {retrieved}{_craftsDone} craft{( _craftsDone == 1 ? "" : "s")} made{(_craftsFailed > 0 ? $", {_craftsFailed} failed" : "")}{stuck}.",
                    error: _craftsFailed > 0 || _unfetched.Count > 0);
            }
            else if (end == Phase.Done)
                Say($"done - {plan.Ventures.Count} venture item{(plan.Ventures.Count == 1 ? "" : "s")} to ARC, {plan.Gathers.Count} to GBR, {retrieved}crafts finished {_craftsDone}/{plan.Crafts.Count}{(_craftsFailed > 0 ? $", {_craftsFailed} failed" : "")}{stuck}.",
                    error: _craftsFailed > 0 || _unfetched.Count > 0);
            else
                Say($"dispatch stopped: {why} ({retrieved}crafts finished {_craftsDone}/{plan.Crafts.Count}).", error: true);
            if (_made.Count > 0 && _plugin.Config.PriceMatchAfterCraft && _plugin.GameData is { } gd)
                PriceMatch.AfterCraft(_made, Name, gd.IsMarketable);
        }
        // Defect A: the actionable summary, same call as FinishBlocked. Outside the `plan is not null` block so a
        // run that ended without a plan still reports what it could not fetch. Silent when nothing was blocked.
        ReportBlockedListings();
        _plan = null;
        _current = null;
        _fetching = null;
        _ksPlan = null;   // 0.1.7.7: no Knightshopper leg outlives its run
        _ksActive = null;
        _ksFailedGroups.Clear();
        if (end == Phase.Done || _loop is null) { _loop = null; _snap = null; }   // Failed keeps them for Resume
        _crafts.Clear();
        _retrievals.Clear();
        _batchCrafts = Array.Empty<uint>();
        _gatherList.Clear();
        _gatherItems = [];
        _gatherCurrent = null;
        _runClock.Stop();
        _endedUtc = DateTime.UtcNow;
        _plugin.Inventory.DropMemo();
        // Run over: restore the idle 2 s debounce (t_410dee8a). SetDispatchRunning also snaps a pending
        // deadline forward so the post-run refresh is not held an extra few seconds by the 10 s window.
        _plugin.Inventory.SetDispatchRunning(false);
        // Same as FinishBlocked: let the debounced inventory event refresh the catalog; force it only when the
        // AllaganTools event path does not exist (Degraded).
        if (_plugin.Inventory.Degraded) _plugin.Catalog.Invalidate();
        Snap();
    }

    private string Summarise() =>
        $"{_craftsDone} craft{(_craftsDone == 1 ? "" : "s")} made{(_craftsFailed > 0 ? $", {_craftsFailed} failed" : "")}{(_loop is not null ? $", pass {_loop.Pass}" : "")}";

    // ---------------------------------------------------------------- blocked listings (card t_35be7be5, Tier 1)

    /// <summary>
    /// The last run's blocked-listing summary, for <c>/lcraft blocked</c>. Kept after the run ends.
    /// </summary>
    public BlockedListings.Summary LastBlockedListings => _lastBlockedListings;

    /// <summary>What the last run was, for the <c>/lcraft blocked</c> wording.</summary>
    public string LastBlockedWhat => _lastBlockedWhat;

    /// <summary>
    /// The one actionable end-of-run block, printed identically by <see cref="Finish"/> and
    /// <see cref="FinishBlocked"/> (Defect A: the finishing path used to render only a bare count while the retainer
    /// names sat in <see cref="_unfetched"/> and were discarded). Also stashes the summary for
    /// <c>/lcraft blocked</c>, and fires the summoning-bell walk when there is actually something to unlist.
    /// <para>
    /// Called exactly once per run, on whichever path ends it. Silent on a clean run: no summary, no bell walk.
    /// </para>
    /// </summary>
    private void ReportBlockedListings()
    {
        _lastBlockedWhat = string.IsNullOrEmpty(_what) ? "the cart" : _what;
        // Card t_0b4d8b2c: strip phantoms - materials that are absent only because a craft of them was refused
        // while the client was busy - BEFORE summarising. They are not listed for sale by anybody, so naming a
        // retainer for them would be a factual error, and the bell walk fires off HasListings.
        var real = CraftDiagnosis.WithoutPhantoms(_unfetched, _blockedCrafts);
        var summary = BlockedListings.Summarise(real, Name);
        _lastBlockedListings = summary;

        // The truthful replacement for the errand the old code invented. Printed whether or not there is anything
        // genuine to unlist, because "some crafts never ran and nothing is missing" is the answer he needs.
        if (CraftDiagnosis.EndOfRunLine(_blockedCrafts) is { } busyLine)
        {
            Say(busyLine, error: true);
            _log.Information("crafts refused by a busy client: {Windows}", string.Join(", ", _blockedCrafts.Windows));
        }

        if (summary.IsEmpty) return;

        // Not an error-channel line: it is the answer, not a failure, and the twelve near-identical red warnings
        // are exactly what this collapses.
        foreach (var line in BlockedListings.Lines(summary, _lastBlockedWhat)) Say(line);
        _log.Information("blocked listings: {Retainers} retainer group(s), {Units} unit(s), {Others} other blocked item(s)",
            summary.Retainers.Count, summary.TotalUnits, summary.Others.Count);

        WalkToBell(summary);
    }

    /// <summary>
    /// Send the player to the nearest summoning bell so the pull can actually happen (card t_35be7be5).
    /// <para>
    /// Gated by <see cref="Configuration.WalkToBellWhenBlocked"/> (default ON). Fired from
    /// <see cref="ReportBlockedListings"/> - only when the run has ended AND there is a non-empty listing-blocked
    /// summary - and, since 0.1.6.12 (card t_034884f4), at fetch-queue time from <see cref="FireBellWalkIfDue"/>
    /// whenever a fetch is standing by for a reachable bell. Never mid-craft, never on a clean run, never when the
    /// only trouble was a timeout. Since 0.1.6.15 the trip goes to the inn room's bell, not the market board.
    /// </para>
    /// <para>
    /// 0.1.6.15 (the related support thread): the destination is <c>Lifestream.ExecuteCommand("inn")</c>
    /// (= <c>/li inn</c>, "go to inn"), which ends at the inn keeper WITHOUT interacting - and a summoning
    /// bell stands in every inn room. The old destination, <c>/li mb</c>, was never a bell trip: Lifestream's
    /// own <c>mb</c> alias ends by interacting with the market board NPC, i.e. by OPENING the board - the
    /// exact wrong ending for "go and pull your listings off the board" (the 0.1.6.14 run walked the
    /// character into the board mid-run through this path). Still no vnavmesh: the trip is Lifestream's own,
    /// and the print-only fallback below survives for a Lifestream without the command.
    /// </para>
    /// </summary>
    private void WalkToBell(BlockedListings.Summary summary)
    {
        if (!summary.HasListings) return;
        if (!_plugin.Config.WalkToBellWhenBlocked)
        {
            Say("(walk to a summoning bell is switched off in the settings - go to one yourself.)");
            return;
        }
        if (!Lifestream.Installed)
        {
            Say("Lifestream is not installed - walk to a summoning bell yourself (they stand in every inn room and at any aetheryte plaza).");
            return;
        }
        if (Lifestream.IsBusy() == true)
        {
            Say("Lifestream is busy, so no walk - head to a summoning bell yourself (they stand in every inn room).");
            return;
        }
        // 0.1.6.15 (the related support thread): the bell destination is the INN, not the market board - the
        // board trip ENDS by opening the board (Lifestream's own mb alias interacts with it), which is the
        // exact wrong ending for "go and pull your listings off the board". A board left open from the
        // shopping stops is closed first so the trip can actually start.
        if (Lifestream.IsMarketBoardOpen()) Lifestream.CloseMarketBoard();
        var err = Lifestream.GoToSummoningBell(closeBoardFirst: false);
        if (err is not null) { Say($"{err}", error: true); return; }
        Say("heading to the summoning bell in the inn room so you can pull those listings.");
    }

    /// <summary>
    /// The cart-run vendor walk (0.1.6.14, the related support thread). The designed cadence: "walk to vendor - stop -
    /// wait for resume - walk to next vendor - stop - wait for resume." ONE group is walked to per call - the
    /// first - through the same hand-off the per-item button uses (Lifestream teleport to the aetheryte nearest
    /// the NPC, map flag, shopping list with a clickable link); every remaining group gets ONE chat line naming
    /// its NPC and items. The player buys and presses Resume, the re-plan measures the bags, the vendor whose
    /// items arrived drops out of the plan, and the next call walks to the next NPC - no arrival detection and
    /// no per-group state, because the bags moving is the signal every other Resume in this file already uses.
    /// <para>
    /// Called from <see cref="StartWave"/> (only when the wave has no retrievals and no gathers - those phases
    /// steer the character themselves, via the bell walk and GBR) and from <see cref="PrintBlockedBlock"/> (the
    /// main cadence: each Blocked stop walks to the next vendor).
    /// </para>
    /// <para>
    /// Gated by <see cref="Configuration.WalkToVendorsOnCart"/> (default ON). A refused walk (Lifestream missing
    /// or busy, teleport refused, not attuned) degrades to exactly the pre-0.1.6.14 behaviour for that stop -
    /// the map flag and the shopping line, which the hand-off prints before it even tries the teleport - so a
    /// cart is never stranded by the walk. It is a convenience, not a dependency.
    /// </para>
    /// </summary>
    private void StartVendorWalk(IReadOnlyList<(VendorLocator.Location Where, IReadOnlyList<(uint ItemId, int Quantity)> Items)> groups)
    {
        if (groups.Count == 0) return;
        if (!_plugin.Config.WalkToVendorsOnCart)
        {
            foreach (var (where, items) in groups) Lifestream.GoToVendor(where, items, Name, teleport: false);
            Say("vendor walk is switched off in the settings - every vendor is flagged on the map; buy at each, then press Resume.");
            return;
        }
        var (first, firstItems) = groups[0];
        if (Lifestream.Installed && Lifestream.IsBusy() != true)
        {
            var err = Lifestream.GoToVendor(first, firstItems, Name);
            if (err is null)
            {
                _navFiredUtc = DateTime.UtcNow;   // 0.1.6.16: the teleport was accepted - the fetch gate waits it out (card t_68532446)
                Say($"vendor stop 1 of {groups.Count}: buy here, then press Resume{(groups.Count > 1 ? $" - {groups.Count - 1} more vendor stop{(groups.Count == 2 ? "" : "s")} after this one" : "")}.");
                _log.Information("vendor walk: heading to {Npc} ({Territory}) for {Items} item(s); {Left} stop(s) after it", first.NpcName, first.TerritoryName, firstItems.Count, groups.Count - 1);
            }
            else
            {
                // Refused: the hand-off already printed the map flag, the shopping line and the refusal itself,
                // which IS the pre-0.1.6.14 behaviour for this stop - nothing more to do for the first group.
                _log.Information("vendor walk to {Npc} refused: {Why} - flagging only", first.NpcName, err);
            }
        }
        else
        {
            // Lifestream missing or busy: the old behaviour for the first stop too.
            Lifestream.GoToVendor(first, firstItems, Name, teleport: false);
        }
        for (var i = 1; i < groups.Count; i++)
        {
            var (where, items) = groups[i];
            Say($"next vendor stop: {where.NpcName} ({where.TerritoryName} {where.MapCoords.X:0.0}, {where.MapCoords.Y:0.0}): {string.Join(", ", items.Select(it => $"{Name(it.ItemId)} x{it.Quantity}"))}.");
        }
    }

    private void Say(string text, bool error = false)
    {
        var line = "[LazyCrafter] " + text;
        if (error) { _log.Warning("{Line}", line); _chat.PrintError(line); }
        else { _log.Information("{Line}", line); _chat.Print(line); }
    }
}
