using System.Numerics;
using LazyHunt.Core;

namespace LazyHunt.Harness;

/// <summary>
///     Offline tests for LazyHunt's decisions (Core/, no Dalamud) and its Sonar dependency.
/// </summary>
internal static class Program
{
    private static int _pass, _fail;

    private const uint Home = 40, SameDcWorld = 41, OtherDcWorld = 90;
    private const uint ZoneA = 1187, ZoneB = 1188;

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Console.WriteLine($"PASS  {name}"); }
        else { _fail++; Console.WriteLine($"FAIL  {name}{(detail.Length > 0 ? "  -- " + detail : "")}"); }
    }

    private static bool SameDc(uint w) => w is Home or SameDcWorld;

    private static readonly HashSet<string> NoSkips = new();

    private static PlayerPlace Here(uint instance = 1) => new(Home, ZoneA, instance, Vector3.Zero);

    private static HuntMark Mark(string key, uint world = Home, uint zone = ZoneA, uint inst = 1, int exp = 6,
        float hp = 100, bool alive = true, bool sonar = true, double seenAgo = 5) => new()
    {
        Key = key,
        NameId = 1000,
        Name = key,
        Expansion = exp,
        WorldId = world,
        TerritoryId = zone,
        Instance = inst,
        Position = new Vector3(10, 0, 10),
        HpPercent = hp,
        Alive = alive,
        SonarAllows = sonar,
        LastSeenAgoSeconds = seenAgo,
    };

    private static readonly PickerSettings FollowSonar = new() { Mode = FilterMode.FollowSonar };
    private static readonly PickerSettings ChooseAll = new() { Mode = FilterMode.ChooseHere };

    private static int Main(string[] args)
    {
        Console.WriteLine("LazyHunt harness (Core/, no Dalamud)");
        Console.WriteLine(new string('-', 72));

        Picker();
        Planner();
        HomeTrips();
        Dtr();
        Mtr();
        Contract(args);

        Console.WriteLine(new string('-', 72));
        Console.WriteLine($"{_pass} passed, {_fail} failed");
        if (_fail == 0) Console.WriteLine("OK");
        return _fail == 0 ? 0 : 1;
    }

    private static MarkVerdict J(HuntMark m, PickerSettings s, PlayerPlace? p = null, ISet<string>? skips = null) =>
        MarkPicker.Judge(m, p ?? Here(), s, SameDc, skips ?? NoSkips);

    private static void Picker()
    {
        Check("01 follow-Sonar: a mark inside Sonar's settings is a candidate",
            J(Mark("a"), FollowSonar) == MarkVerdict.Candidate);
        Check("02 follow-Sonar: a mark Sonar's settings exclude is filtered out, whatever its expansion",
            J(Mark("a", sonar: false), FollowSonar) == MarkVerdict.FilteredOut);

        var noDt = ChooseAll with { Expansions = new[] { false, true, true, true, true, true, false } };
        Check("03 choose-here: an unchecked expansion is filtered out",
            J(Mark("a", exp: 6), noDt) == MarkVerdict.FilteredOut);
        Check("04 choose-here: a checked expansion is a candidate even when Sonar's settings exclude it",
            J(Mark("a", exp: 2, sonar: false), noDt) == MarkVerdict.Candidate);
        Check("05 choose-here: unknown expansion (0) is never hunted",
            J(Mark("a", exp: 0), ChooseAll) == MarkVerdict.FilteredOut);
        Check("06 choose-here + this world only: another world on the data center is filtered out",
            J(Mark("a", world: SameDcWorld), ChooseAll with { Scope = HuntScope.ThisWorld }) == MarkVerdict.FilteredOut);
        Check("07 choose-here + data center: another world on the data center is a candidate",
            J(Mark("a", world: SameDcWorld), ChooseAll) == MarkVerdict.Candidate);

        Check("08 another data center is never hunted (follow-Sonar)",
            J(Mark("a", world: OtherDcWorld), FollowSonar) == MarkVerdict.OtherDataCenter);
        Check("09 another data center is never hunted (choose-here)",
            J(Mark("a", world: OtherDcWorld), ChooseAll) == MarkVerdict.OtherDataCenter);
        Check("10 a dead mark is never a candidate",
            J(Mark("a", alive: false), FollowSonar) == MarkVerdict.Dead);
        Check("11 follow-Sonar: an untouched 100% mark Sonar still lists 40 minutes after its last update is a candidate (Sonar keeps A ranks listed for an hour)",
            J(Mark("a", seenAgo: 40 * 60), FollowSonar) == MarkVerdict.Candidate);
        Check("11b choose-here: a mark not heard about for over an hour (Sonar's own display time) is stale",
            J(Mark("a", seenAgo: 3601), ChooseAll) == MarkVerdict.Stale && J(Mark("a", seenAgo: 40 * 60), ChooseAll) == MarkVerdict.Candidate);

        Check("12 another zone below the HP limit is too low to reach",
            J(Mark("a", zone: ZoneB, hp: 20), FollowSonar) == MarkVerdict.TooLow);
        Check("13 another world below the HP limit is too low to reach",
            J(Mark("a", world: SameDcWorld, hp: 29), FollowSonar) == MarkVerdict.TooLow);
        Check("14 same zone, other instance, low HP is still a candidate (instance hop is quick)",
            J(Mark("a", inst: 2, hp: 5), FollowSonar) == MarkVerdict.Candidate);
        Check("15 same zone and instance, low HP is still a candidate",
            J(Mark("a", hp: 5), FollowSonar) == MarkVerdict.Candidate);
        Check("16 a skipped mark waits out its skip",
            J(Mark("a"), FollowSonar, skips: new HashSet<string> { "a" }) == MarkVerdict.Skipped);

        var marks = new[]
        {
            Mark("otherWorld", world: SameDcWorld),
            Mark("otherZone", zone: ZoneB),
            Mark("otherInst", inst: 2),
            Mark("here", inst: 1),
            Mark("dead", alive: false),
        };
        var rows = MarkPicker.Rank(marks, Here(), FollowSonar, SameDc, NoSkips);
        Check("17 closest first: same zone and instance, then other instance, then other zone, then other world",
            string.Join(",", rows.Take(4).Select(r => r.Mark.Key)) == "here,otherInst,otherZone,otherWorld",
            string.Join(",", rows.Select(r => r.Mark.Key)));
        Check("18 only the first candidate is marked Next",
            rows[0].Verdict == MarkVerdict.Next && rows.Count(r => r.Verdict == MarkVerdict.Next) == 1);
        Check("19 non-candidates sort after candidates",
            rows[^1].Mark.Key == "dead");

        var tie = MarkPicker.Rank(new[] { Mark("low", zone: ZoneB, hp: 40), Mark("high", zone: ZoneB, hp: 90) }, Here(), FollowSonar, SameDc, NoSkips);
        Check("20 same travel distance: the mark with more HP left goes first",
            tie[0].Mark.Key == "high");

        Check("21 nothing to hunt gives no next mark",
            MarkPicker.PickNext(new[] { Mark("a", alive: false), Mark("b", sonar: false) }, Here(), FollowSonar, SameDc, NoSkips) == null);
        Check("22 an instance-less zone (0) matches any instance of the player",
            MarkPicker.DistanceClass(Mark("a", inst: 0), Here(3)) == 0);
    }

    private static TravelInputs In(HuntMark m, PlayerPlace? p = null, bool ready = true, bool busy = false,
        int instances = 3, bool canChange = true, bool visible = false, float gap = 100, float range = 2.5f,
        bool mounted = false, bool inFlight = false, bool markRouteActive = false, bool markRouteFinished = false) => new()
    {
        Player = p ?? Here(),
        Mark = m,
        PlayerReady = ready,
        LifestreamBusy = busy,
        InstanceCount = instances,
        CanChangeInstance = canChange,
        MarkVisible = visible,
        Gap = gap,
        EngageRange = range,
        Mounted = mounted,
        InFlight = inFlight,
        MarkRouteActive = markRouteActive,
        MarkRouteFinished = markRouteFinished,
    };

    private static void Planner()
    {
        var m = Mark("m");
        Check("23 not ready (zone change, cutscene) waits",
            TravelPlanner.Next(In(m with { WorldId = SameDcWorld }, ready: false)) == HuntStep.Wait);
        Check("24 Lifestream busy waits",
            TravelPlanner.Next(In(m with { WorldId = SameDcWorld }, busy: true)) == HuntStep.Wait);
        Check("25 another world comes first, even when the zone id matches",
            TravelPlanner.Next(In(m with { WorldId = SameDcWorld })) == HuntStep.ChangeWorld);
        Check("26 same world, another zone routes to the zone",
            TravelPlanner.Next(In(m with { TerritoryId = ZoneB })) == HuntStep.RouteToZone);
        Check("27 wrong instance next to the aetheryte changes instance",
            TravelPlanner.Next(In(m with { Instance = 2 })) == HuntStep.ChangeInstance);
        Check("28 wrong instance away from the aetheryte goes to the aetheryte first",
            TravelPlanner.Next(In(m with { Instance = 2 }, canChange: false)) == HuntStep.GoToAetheryte);
        Check("29b the mark's instance no longer exists (instance 3 of 2): give up instead of trying to change",
            TravelPlanner.Next(In(m with { Instance = 3 }, instances: 2)) == HuntStep.GiveUp);
        Check("29 zone no longer instanced: no instance change, route to the mark",
            TravelPlanner.Next(In(m with { Instance = 2 }, instances: 0)) == HuntStep.RouteToMark);
        Check("30 mark without an instance: no instance change",
            TravelPlanner.Next(In(m with { Instance = 0 }, p: Here(2))) == HuntStep.RouteToMark);
        Check("31 right place, mark not loaded: route to Sonar's spot",
            TravelPlanner.Next(In(m)) == HuntStep.RouteToMark);
        Check("32 mark loaded but out of reach: approach",
            TravelPlanner.Next(In(m, visible: true, gap: 10)) == HuntStep.Approach);
        Check("33 mark loaded and in reach: fight",
            TravelPlanner.Next(In(m, visible: true, gap: 2)) == HuntStep.Fight);
        Check("34 ranged reach: 15 yalms away is a fight for a ranged job",
            TravelPlanner.Next(In(m, visible: true, gap: 15, range: TravelPlanner.EngageRangeForRole(3))) == HuntStep.Fight);
        Check("35 reach by role: tank and melee 2.5, ranged and healer 20",
            TravelPlanner.EngageRangeForRole(1) == 2.5f && TravelPlanner.EngageRangeForRole(2) == 2.5f
            && TravelPlanner.EngageRangeForRole(3) == 20f && TravelPlanner.EngageRangeForRole(4) == 20f);
        Check("36 while fighting, small drift does not trigger a chase; past the slack it does",
            !TravelPlanner.ShouldFollow(3.5f, 2.5f) && TravelPlanner.ShouldFollow(4.1f, 2.5f));
        Check("36b give up on a mark not reached in time",
            HuntTimers.ShouldGiveUp(HuntTimers.MarkTimeoutMs + 1, engaged: false, inCombat: false)
            && !HuntTimers.ShouldGiveUp(HuntTimers.MarkTimeoutMs - 1, engaged: false, inCombat: false));
        Check("36c never give up mid-fight (engaged and in combat), however long it takes",
            !HuntTimers.ShouldGiveUp(HuntTimers.MarkTimeoutMs * 3, engaged: true, inCombat: true));
        Check("36d an engaged mark that dropped combat (ran off, reset) is still bounded by the clock",
            HuntTimers.ShouldGiveUp(HuntTimers.MarkTimeoutMs + 1, engaged: true, inCombat: false));
        Check("37 Sonar coordinates: Sonar Y is the game's Z and Sonar Z is height",
            SonarContract.ToGame(1, 2, 3) == new Vector3(1, 3, 2));

        // Flight-to-ground handoff (0.1.0.7): keep MarkRoute while airborne/mounted, land via MTR when airborne in Fight,
        // and switch retries while mounted/airborne to a landing route instead of repeating ground-only calls.
        Check("64 mark visible, gap 25, airborne: RouteToMark kept (no mid-air cancel to ground-only Approach)",
            TravelPlanner.Next(In(m, visible: true, gap: 25, range: 2.5f, mounted: true, inFlight: true)) == HuntStep.RouteToMark
            && TravelPlanner.Next(In(m, visible: true, gap: 25, range: 20f, mounted: true, inFlight: true)) == HuntStep.RouteToMark);
        Check("65 mark visible, gap 25, mounted on ground: RouteToMark kept until MarkRoute lands and dismounts",
            TravelPlanner.Next(In(m, visible: true, gap: 25, range: 2.5f, mounted: true, inFlight: false)) == HuntStep.RouteToMark);
        Check("66 mark visible within ranged reach while flying on active MarkRoute: RouteToMark kept; without active MarkRoute: Fight",
            TravelPlanner.Next(In(m, visible: true, gap: 15, range: 20f, mounted: true, inFlight: true, markRouteActive: true)) == HuntStep.RouteToMark
            && TravelPlanner.Next(In(m, visible: true, gap: 15, range: 20f, mounted: true, inFlight: true, markRouteActive: false)) == HuntStep.Fight);
        Check("67 mark visible, gap 25, grounded: Approach; beyond FlyWithin (35) grounded: RouteToMark",
            TravelPlanner.Next(In(m, visible: true, gap: 25, range: 2.5f, mounted: false, inFlight: false)) == HuntStep.Approach
            && TravelPlanner.Next(In(m, visible: true, gap: 25, range: 20f, mounted: false, inFlight: false)) == HuntStep.Approach
            && TravelPlanner.Next(In(m, visible: true, gap: 35, range: 2.5f, mounted: false, inFlight: false)) == HuntStep.RouteToMark);
        Check("68 mark visible, gap 8, grounded-but-mounted after MarkRoute finished: Approach (no loop on older MTR)",
            TravelPlanner.Next(In(m, visible: true, gap: 8, range: 2.5f, mounted: true, inFlight: false, markRouteFinished: true)) == HuntStep.Approach);
        Check("69 Fight while airborne: lands with MTR immediately instead of pressing Dismount in flight",
            TravelPlanner.FightMount(mounted: true, inFlight: true, dismountElapsedMs: 0, dismountFallbackMs: 8_000) == FightMountAction.LandWithMtr);
        Check("70 Fight while grounded-but-mounted: presses Dismount first, falls back to MTR after timeout; unmounted engages",
            TravelPlanner.FightMount(mounted: true, inFlight: false, dismountElapsedMs: 0, dismountFallbackMs: 8_000) == FightMountAction.PressDismount
            && TravelPlanner.FightMount(mounted: true, inFlight: false, dismountElapsedMs: 8_000, dismountFallbackMs: 8_000) == FightMountAction.LandWithMtr
            && TravelPlanner.FightMount(mounted: false, inFlight: false, dismountElapsedMs: 0, dismountFallbackMs: 8_000) == FightMountAction.Engage);
        Check("71 faulted route while airborne/mounted: retries with landing route (not same ground-only call), grounded retries same, 3rd fault skips",
            TravelPlanner.OnRouteFault(failedAttempts: 1, mounted: true, inFlight: true) == RouteRetryAction.LandingRoute
            && TravelPlanner.OnRouteFault(failedAttempts: 2, mounted: true, inFlight: false) == RouteRetryAction.LandingRoute
            && TravelPlanner.OnRouteFault(failedAttempts: 1, mounted: false, inFlight: false) == RouteRetryAction.RetrySame
            && TravelPlanner.OnRouteFault(failedAttempts: 2, mounted: false, inFlight: false) == RouteRetryAction.RetrySame
            && TravelPlanner.OnRouteFault(failedAttempts: 3, mounted: true, inFlight: true) == RouteRetryAction.Skip
            && TravelPlanner.OnRouteFault(failedAttempts: 3, mounted: false, inFlight: false) == RouteRetryAction.Skip);
    }

    private static void HomeTrips()
    {
        const long idle = HomeTrip.IdleBeforeHomeMs;
        Check("50 home: after leaving and a minute with nothing to hunt, the house teleport (Lifestream crosses worlds itself)",
            HomeTrip.ShouldGoHome(true, leftHome: true, idle + 1, ready: true, inCombat: false, lifestreamBusy: false));
        Check("51 home: away means another world or another zone than where the hunt started; same place is not away",
            HomeTrip.LeftHome(40, 339, 41, 339) && HomeTrip.LeftHome(40, 339, 40, 1187) && !HomeTrip.LeftHome(40, 339, 40, 339));
        Check("52 home: not before a minute of nothing to hunt",
            !HomeTrip.ShouldGoHome(true, true, idle - 1, true, false, false));
        Check("53 home: never when the character has not left (Start pressed in the house, mark gone before the teleport landed)",
            !HomeTrip.ShouldGoHome(true, leftHome: false, idle * 10, true, false, false) && !HomeTrip.LeftHome(0, 0, 40, 339));
        Check("54 home: not in combat, not while Lifestream is travelling, not while the character cannot act",
            !HomeTrip.ShouldGoHome(true, true, idle + 1, true, inCombat: true, false)
            && !HomeTrip.ShouldGoHome(true, true, idle + 1, true, false, lifestreamBusy: true)
            && !HomeTrip.ShouldGoHome(true, true, idle + 1, ready: false, false, false));
        Check("55 home: the setting off means never",
            !HomeTrip.ShouldGoHome(false, true, idle * 10, true, false, false));
    }

    private static void Dtr()
    {
        var d = new DtrClick();
        Check("38 server bar: first click while off only arms", d.Click(false, 100) == DtrAction.Arm);
        Check("39 server bar: second click within the window starts", d.Click(false, 102) == DtrAction.Start);
        var e = new DtrClick();
        e.Click(false, 100);
        Check("40 server bar: a second click after the window re-arms instead of starting", e.Click(false, 105) == DtrAction.Arm);
        Check("41 server bar: one click while running stops", new DtrClick().Click(true, 100) == DtrAction.Stop);

        // Umbra DtrBarWidget click-loss regression: HuntDtr must not call DtrBar.Get in its constructor
        // (LoadSync=false runs constructors off the framework thread, racing Umbra's 24 ms OnTick which
        // only attaches node.OnClick once in OnDtrBarEntryAdded). Registration must happen atomically
        // inside Update() on the framework thread with direct OnClick assignment and initial Text/Shown.
        var dtrPath = FindRepoFile("src", "LazyHunt", "HuntDtr.cs");
        var dtrText = dtrPath != null ? File.ReadAllText(dtrPath) : "";
        var ctorIdx = dtrText.IndexOf("public HuntDtr(", StringComparison.Ordinal);
        var updateIdx = dtrText.IndexOf("public void Update(", StringComparison.Ordinal);
        var ctorBody = ctorIdx >= 0 && updateIdx > ctorIdx ? dtrText[ctorIdx..updateIdx] : dtrText;
        var afterUpdate = updateIdx >= 0 ? dtrText[updateIdx..] : "";
        Check("73 server bar: HuntDtr constructor does not call DtrBar.Get off the framework thread",
            dtrPath != null && !ctorBody.Contains("DtrBar.Get(", StringComparison.Ordinal),
            dtrPath == null ? "HuntDtr.cs not found" : "HuntDtr ctor still calls DtrBar.Get off the framework thread");
        Check("74 server bar: HuntDtr registers on the framework thread via DtrRegistration with direct OnClick assignment and initial text",
            dtrPath != null
            && afterUpdate.Contains("DtrBar.Get(", StringComparison.Ordinal)
            && dtrText.Contains("DtrRegistration", StringComparison.Ordinal)
            && dtrText.Contains(".OnClick = OnClick", StringComparison.Ordinal)
            && !dtrText.Contains(".OnClick += OnClick", StringComparison.Ordinal),
            dtrPath == null ? "HuntDtr.cs not found" : "HuntDtr missing framework-thread DtrRegistration / atomic OnClick assignment");

        var reg = new DtrRegistration();
        Check("75 server bar registration: holds back until both MinClearTicks and ClearDelaySeconds pass while absent",
            !reg.ShouldRegister(10.00, titleStillPresent: false)
            && !reg.ShouldRegister(10.10, titleStillPresent: false)
            && !reg.ShouldRegister(10.24, titleStillPresent: false)
            && reg.ShouldRegister(10.25, titleStillPresent: false));
        reg.MarkAttempted();
        Check("76 server bar registration: never retries after MarkAttempted",
            !reg.ShouldRegister(20.0, titleStillPresent: false));

        var lowFps = new DtrRegistration();
        Check("77 server bar registration: even at low FPS (long frame), waits for MinClearTicks before registering",
            !lowFps.ShouldRegister(10.0, titleStillPresent: false)
            && !lowFps.ShouldRegister(11.0, titleStillPresent: false)
            && lowFps.ShouldRegister(12.0, titleStillPresent: false));

        var reload = new DtrRegistration();
        Check("78 server bar registration: waits while old entry is still in DtrBar.Entries, then starts the clear window once purged",
            !reload.ShouldRegister(10.0, titleStillPresent: true)
            && !reload.ShouldRegister(11.0, titleStillPresent: true)
            && !reload.ShouldRegister(11.05, titleStillPresent: false)
            && !reload.ShouldRegister(11.20, titleStillPresent: false)
            && reload.ShouldRegister(11.30, titleStillPresent: false));

        var stuck = new DtrRegistration();
        Check("79 server bar registration: falls through after MaxPurgeWaitSeconds if a previous entry never leaves",
            !stuck.ShouldRegister(10.0, titleStillPresent: true)
            && !stuck.ShouldRegister(13.4, titleStillPresent: true)
            && stuck.ShouldRegister(13.5, titleStillPresent: true));

        Check("80 server bar label formatting covers Off, Armed and On",
            DtrRegistration.FormatText(running: false, armed: false) == "Hunt: Off"
            && DtrRegistration.FormatText(running: false, armed: true) == "Hunt: click to start"
            && DtrRegistration.FormatText(running: true, armed: false) == "Hunt: On");
    }

    private static void Mtr()
    {
        Check("56 MTR absent: reports not installed",
            MtrCompatibility.Problem(available: false, apiVersion: 0, hasV2Endpoint: false) is { } absent
            && absent.Contains("not installed", StringComparison.OrdinalIgnoreCase),
            MtrCompatibility.Problem(false, 0, false) ?? "(null)");
        Check("57 MTR 2.0 (ApiVersion 1 with v2 endpoint): accepted",
            MtrCompatibility.Problem(available: true, apiVersion: 1, hasV2Endpoint: true) == null,
            MtrCompatibility.Problem(true, 1, true) ?? "");
        Check("58 MTR 2.x (ApiVersion 2 with v2 endpoint): accepted",
            MtrCompatibility.Problem(available: true, apiVersion: 2, hasV2Endpoint: true) == null,
            MtrCompatibility.Problem(true, 2, true) ?? "");
        Check("59 MTR 1.x (ApiVersion 6 without v2 endpoint): rejected, its IPC has no LandAndDismount",
            MtrCompatibility.Problem(available: true, apiVersion: 6, hasV2Endpoint: false) is { } v1
            && v1.Contains("2.0", StringComparison.Ordinal),
            MtrCompatibility.Problem(true, 6, false) ?? "(null)");
        Check("59b MTR 2.x with a later ApiVersion (6 with v2 endpoint): accepted",
            MtrCompatibility.Problem(available: true, apiVersion: 6, hasV2Endpoint: true) == null,
            MtrCompatibility.Problem(true, 6, true) ?? "");
        Check("60 MTR 1.x pre-API-6 (ApiVersion 5 without v2 endpoint): rejected as too old",
            MtrCompatibility.Problem(available: true, apiVersion: 5, hasV2Endpoint: false) is { } oldV1
            && oldV1.Contains("too old", StringComparison.OrdinalIgnoreCase),
            MtrCompatibility.Problem(true, 5, false) ?? "(null)");
        Check("60b MTR 1.x API 1 (ApiVersion 1 without v2 endpoint): rejected as too old",
            MtrCompatibility.Problem(available: true, apiVersion: 1, hasV2Endpoint: false) is { } oldApi1
            && oldApi1.Contains("too old", StringComparison.OrdinalIgnoreCase),
            MtrCompatibility.Problem(true, 1, false) ?? "(null)");
        Check("61 MTR invalid ApiVersion 0 even with v2 endpoint: rejected as too old",
            MtrCompatibility.Problem(available: true, apiVersion: 0, hasV2Endpoint: true) is { } zero
            && zero.Contains("too old", StringComparison.OrdinalIgnoreCase),
            MtrCompatibility.Problem(true, 0, true) ?? "(null)");

        // Bundled IPC client contract: MTR 2.0 reset ApiVersion to 1, so RequireVersion(6) would throw on every route call.
        var ipcPath = FindRepoFile("src", "Shared", "MtrNav", "MappingTheRealmIpc.cs");
        var ipcText = ipcPath != null ? File.ReadAllText(ipcPath) : "";
        Check("62 bundled MappingTheRealmIpc.cs accepts API version 1 (no RequireVersion(6) gate)",
            ipcPath != null && !ipcText.Contains("RequireVersion(6)", StringComparison.Ordinal)
            && ipcText.Contains("ApiVersion < 1", StringComparison.Ordinal),
            ipcPath == null ? "MappingTheRealmIpc.cs not found" : "still enforces RequireVersion(6) or missing ApiVersion < 1");

        // HuntService wiring contract: delegates version gating to MtrCompatibility and probes MTR 2.0 endpoints.
        var svcPath = FindRepoFile("src", "LazyHunt", "HuntService.cs");
        var svcText = svcPath != null ? File.ReadAllText(svcPath) : "";
        Check("63 HuntService.cs delegates to MtrCompatibility and probes v2 endpoints (no hardcoded < 6 gate)",
            svcPath != null
            && svcText.Contains("MtrCompatibility.Problem(", StringComparison.Ordinal)
            && svcText.Contains("\"MappingTheRealm.IsReady\"", StringComparison.Ordinal)
            && svcText.Contains("\"MappingTheRealm.StopAsync\"", StringComparison.Ordinal)
            && !svcText.Contains("_mtr.ApiVersion < 6", StringComparison.Ordinal),
            svcPath == null ? "HuntService.cs not found" : "HuntService wiring mismatch");

        // Flight-to-ground handoff wiring contract: MarkRoute lands and dismounts, Approach sets LandAndDismount,
        // Fight lands with MTR while flying (no UseFlight = false on LandRoute), and Route retries while mounted via landing route.
        var landMethodIdx = svcText.IndexOf("private void LandAndDismount(", StringComparison.Ordinal);
        var landMethodBody = landMethodIdx >= 0 ? svcText.Substring(landMethodIdx, Math.Min(1800, svcText.Length - landMethodIdx)) : "";
        Check("72 HuntService.cs wires flight-ground handoff (MarkRoute/Approach/LandRoute LandAndDismount, FightMount, OnRouteFault, no UseFlight=false on LandRoute)",
            svcPath != null
            && svcText.Contains("TravelPlanner.FightMount(", StringComparison.Ordinal)
            && svcText.Contains("TravelPlanner.OnRouteFault(", StringComparison.Ordinal)
            && svcText.Contains("MarkRouteActive =", StringComparison.Ordinal)
            && svcText.Contains("landStart:", StringComparison.Ordinal)
            && svcText.Contains("new MovementOptions { UseMount = false, UseFlight = false, LandAndDismount = true }", StringComparison.Ordinal)
            && svcText.Contains("new MovementOptions { LandAndDismount = true }", StringComparison.Ordinal)
            && landMethodIdx >= 0 && !landMethodBody.Contains("UseFlight = false", StringComparison.Ordinal),
            svcPath == null ? "HuntService.cs not found" : "HuntService missing flight-ground handoff wiring");
    }

    private static string? FindRepoFile(params string[] segments)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
                return candidate;
        }
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static void Contract(string[] args)
    {
        var dir = SonarContractCheck.FindSonarDir(args);
        if (dir == null)
        {
            Console.WriteLine("SKIP  42 Sonar contract: no Sonar build found (set LAZYHUNT_SONAR_DIR to a SonarPlugin version folder)");
            return;
        }
        var missing = SonarContractCheck.Check(dir);
        Check($"42 Sonar contract: every name the reader uses exists in {Path.GetFileName(dir)}",
            missing.Count == 0, string.Join("; ", missing));

        // Live read path: the real reader over real Sonar objects built from the shipped Sonar.dll.
        SonarLiveCheck.Result r;
        try { r = SonarLiveCheck.Run(dir); }
        catch (Exception ex) { r = new SonarLiveCheck.Result(false, ex.ToString(), new(), 0, 0, 0); }
        Check("43 live Sonar objects: the reader binds and reads Sonar's own relay states", r.Ok, r.Detail);
        if (!r.Ok)
            return;
        var live = r.Marks.FirstOrDefault(m => m.NameId == r.ARankId);
        var dead = r.Marks.FirstOrDefault(m => m.NameId == r.DeadARankId);
        Check("44 live Sonar objects: only A ranks come back (the B rank is left out)",
            r.Marks.Count == 2 && live != null && dead != null, $"got {r.Marks.Count}: {string.Join(",", r.Marks.Select(m => m.NameId))}");
        if (live == null || dead == null)
            return;
        Check("45 live Sonar objects: world, instance and expansion come through",
            live.WorldId == 40 && live.Instance == 2 && live.Expansion == r.ARankExpansion && live.TerritoryId != 0,
            $"world {live.WorldId} inst {live.Instance} exp {live.Expansion} zone {live.TerritoryId}");
        Check("46 live Sonar objects: position is converted to game axes (Sonar Y -> game Z)",
            live.Position == new Vector3(100.5f, 12f, -250.25f), live.Position.ToString());
        Check("47 live Sonar objects: HP percent and alive state come through",
            Math.Abs(live.HpPercent - 60f) < 0.01f && live.Alive && !dead.Alive, $"hp {live.HpPercent} alive {live.Alive}/{dead.Alive}");
        Check("48 live Sonar objects: Sonar's own list marks only the mark inside it",
            live.SonarAllows && !dead.SonarAllows);
        Check("49 live Sonar objects: a fresh relay reads as just seen",
            live.LastSeenAgoSeconds >= 0 && live.LastSeenAgoSeconds < 60, live.LastSeenAgoSeconds.ToString("0.###"));
    }
}
