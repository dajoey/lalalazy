using System.Text.RegularExpressions;
using LazyFateAutomation.Helpers.Utils;
using Newtonsoft.Json;

namespace LazyFateAutomation.Harness;

/// <summary>
///     Offline assertions for the 0.0.3.3 features:
///     1. zone classification + currency mapping (FateZoneLogic) against real TerritoryType/Aetheryte
///        fixtures (xivapi v2, pulled 2026-10-05),
///     2. the FATE-type filter decision (FateEligibility) that FateToolKit.FateConditions delegates to,
///     3. config migration: an old (pre-0.0.3.3) config deserializes with the new fields defaulted,
///        so existing installs load with unchanged behavior.
///     4. the server info bar (DTR) toggle decision (FateDtrLogic): the click action (stop /
///        arm / confirm / none), the 10-second confirm window, and the entry text.
///     5. the BossMod Reborn preset the grind creates and activates (FateBossModPreset): its own name, only
///        MiscAI movement/targeting modules (never a job rotation that would run beside Gluttony Combo), and
///        every module FateGrind sets a transient strategy on.
///     6. releasing that preset: only BMR's stock Presets.GetActive/SetActive/ClearActive are used, the active
///        preset is cleared only when it is the plugin's own (never AutoDuty's or the player's), and a BMR IPC
///        endpoint that is not registered is reported once and skipped, never once per loop iteration.
///     7. approaching FATE mobs: the preset carries BMR's move-to-target module (MiscAI.StayCloseToTarget) with a
///        role range in BMR's option format, and the vnavmesh stuck fallback stays armed as a backstop while
///        the preset is active.
///     8. sort-order parity: the settings window's "Reset to Default" list equals the shipped default
///        sort order (same entries, same order, same directions) - the pre-fix reset dropped the
///        TimeRemaining criterion and sorted TimeRemainingUrgent ascending (urgent FATEs last).
///     9. the level rule (0.0.3.10): a FATE above the player's level is never eligible — level sync
///        only works downwards (consolegameswiki "Level Sync"), so a higher-level FATE cannot be
///        contributed to and walking to it is a wasted trip.
/// </summary>
internal static class Program {
    private static int _pass;
    private static int _fail;

    private static void Check(string name, bool condition, string detail = "") {
        if (condition) {
            _pass++;
            Console.WriteLine($"PASS  {name}");
        }
        else {
            _fail++;
            Console.WriteLine($"FAIL  {name}{(detail.Length > 0 ? $"  [{detail}]" : "")}");
        }
    }

    /// <summary>Real TerritoryType rows (id, name, intendedUse, exVersion, mount, pvp, inUse, hasPrimaryAetheryte). xivapi v2, 2026-10-05.</summary>
    private static readonly (uint Id, string Name, uint Use, uint ExVersion, int Mount, int Pvp, int InUse, int Aetheryte)[] Fixture =
    [
        (134, "Middle La Noscea", 1, 0, 1, 0, 1, 1),
        (135, "Lower La Noscea", 1, 0, 1, 0, 1, 1),
        (137, "Eastern La Noscea", 1, 0, 1, 0, 1, 1),
        (138, "Western La Noscea", 1, 0, 1, 0, 1, 1),
        (139, "Upper La Noscea", 1, 0, 1, 0, 1, 1),
        (140, "Western Thanalan", 1, 0, 1, 0, 1, 1),
        (141, "Central Thanalan", 1, 0, 1, 0, 1, 1),
        (145, "Eastern Thanalan", 1, 0, 1, 0, 1, 1),
        (146, "Southern Thanalan", 1, 0, 1, 0, 1, 1),
        (147, "Northern Thanalan", 1, 0, 1, 0, 1, 1),
        (148, "Central Shroud", 1, 0, 1, 0, 1, 1),
        (152, "East Shroud", 1, 0, 1, 0, 1, 1),
        (153, "South Shroud", 1, 0, 1, 0, 1, 1),
        (154, "North Shroud", 1, 0, 1, 0, 1, 1),
        (155, "Coerthas Central Highlands", 1, 0, 1, 0, 1, 1),
        (156, "Mor Dhona", 1, 0, 1, 0, 1, 1),
        (180, "Outer La Noscea", 1, 0, 1, 0, 1, 1),
        (250, "Wolves' Den Pier", 1, 0, 0, 1, 1, 1),
        (397, "Coerthas Western Highlands", 1, 1, 1, 0, 1, 1),
        (398, "The Dravanian Forelands", 1, 1, 1, 0, 1, 1),
        (399, "The Dravanian Hinterlands", 1, 1, 1, 0, 1, 0),
        (400, "The Churning Mists", 1, 1, 1, 0, 1, 1),
        (401, "The Sea of Clouds", 1, 1, 1, 0, 1, 1),
        (402, "Azys Lla", 1, 1, 1, 0, 1, 1),
        (612, "The Fringes", 1, 2, 1, 0, 1, 1),
        (613, "The Ruby Sea", 1, 2, 1, 0, 1, 1),
        (614, "Yanxia", 1, 2, 1, 0, 1, 1),
        (619, "Kugane (unresolvable PlaceName in fixture)", 0, 0, 0, 0, 0, 0),
        (620, "The Peaks", 1, 2, 1, 0, 1, 1),
        (621, "The Lochs", 1, 2, 1, 0, 1, 1),
        (622, "The Azim Steppe", 1, 2, 1, 0, 1, 1),
        (732, "Eureka Anemos", 41, 2, 1, 0, 1, 0),
        (813, "Lakeland", 1, 3, 1, 0, 1, 1),
        (814, "Kholusia", 1, 3, 1, 0, 1, 1),
        (815, "Amh Araeng", 1, 3, 1, 0, 1, 1),
        (816, "Il Mheg", 1, 3, 1, 0, 1, 1),
        (817, "The Rak'tika Greatwood", 1, 3, 1, 0, 1, 1),
        (818, "The Tempest", 1, 3, 1, 0, 1, 1),
        (901, "The Diadem", 47, 1, 1, 0, 1, 0),
        (920, "Bozjan Southern Front", 48, 3, 1, 0, 1, 0),
        (956, "Labyrinthos", 1, 4, 1, 0, 1, 1),
        (957, "Thavnair", 1, 4, 1, 0, 1, 1),
        (958, "Garlemald", 1, 4, 1, 0, 1, 1),
        (959, "Mare Lamentorum", 1, 4, 1, 0, 1, 1),
        (960, "Ultima Thule", 1, 4, 1, 0, 1, 1),
        (961, "Elpis", 1, 4, 1, 0, 1, 1),
        (1187, "Urqopacha", 1, 5, 1, 0, 1, 1),
        (1188, "Kozama'uka", 1, 5, 1, 0, 1, 1),
        (1189, "Yak T'el", 1, 5, 1, 0, 1, 1),
        (1190, "Shaaloani", 1, 5, 1, 0, 1, 1),
        (1191, "Heritage Found", 1, 5, 1, 0, 1, 1),
        (1192, "Living Memory", 1, 5, 1, 0, 1, 1),
        (1237, "Sinus Ardorum", 60, 4, 1, 0, 1, 0),
        (1252, "South Horn", 61, 5, 1, 0, 1, 0),
    ];

    private static FateZoneLogic.ZoneClass Classify((uint Id, string Name, uint Use, uint ExVersion, int Mount, int Pvp, int InUse, int Aetheryte) row)
        => FateZoneLogic.ClassifyZone(row.InUse != 0, row.Mount != 0, row.Pvp != 0, row.Use, row.Aetheryte != 0);

    private static int Main() {
        ZoneClassificationTests();
        CurrencyMappingTests();
        FateEligibilityTests();
        FocusFallbackTests();
        ConfigMigrationTests();
        DtrToggleTests();
        BossModPresetTests();
        BossModReleaseTests();
        BossModV2Tests();
        ApproachTests();
        SortOrderResetTests();
        MappingTheRealmRoutingTests();
        Issue53MtrLandingAndLegacyIpcTests();
        AutoRetainerPauseResumeTests();
        MtrStopToNavmeshHandoffTests();
        ChainFateFollowUpTests();

        Console.WriteLine($"{_pass} pass, {_fail} fail");
        if (_fail == 0) Console.WriteLine("OK");
        return _fail == 0 ? 0 : 1;
    }

    private static void ZoneClassificationTests() {
        Console.WriteLine("-- zone classification (real TerritoryType fixtures) --");

        var classes = Fixture.ToDictionary(r => r.Id, Classify);
        var fateZones = classes.Where(kv => kv.Value == FateZoneLogic.ZoneClass.FateZone).Select(kv => kv.Key).ToHashSet();
        var noTeleport = classes.Where(kv => kv.Value == FateZoneLogic.ZoneClass.NoTeleportFateZone).Select(kv => kv.Key).ToHashSet();
        var foray = classes.Where(kv => kv.Value == FateZoneLogic.ZoneClass.ForayZone).Select(kv => kv.Key).ToHashSet();
        var notFate = classes.Where(kv => kv.Value == FateZoneLogic.ZoneClass.NotAFateZone).Select(kv => kv.Key).ToHashSet();

        Check("fixture covers 54 real rows", Fixture.Length == 54, Fixture.Length.ToString());
        Check("46 overworld FATE zones have a teleport aetheryte", fateZones.Count == 46, string.Join(",", fateZones));
        Check("exactly one FATE zone is aethernet-only (Dravanian Hinterlands)",
            noTeleport.SetEquals([399]), string.Join(",", noTeleport));
        Check("foray zones (Eureka, Diadem, Bozja, cosmic, Occult Crescent) are a class of their own",
            foray.SetEquals([732, 901, 920, 1237, 1252]), string.Join(",", foray));
        Check("PvP arena and towns/unused rows are not FATE zones", notFate.SetEquals([250, 619]), string.Join(",", notFate));

        // Bozja/Zadnor are ExVersion 3 (Shadowbringers content) but reward no standard currency.
        Check("Bozja (use 48, exv 3) never classifies as a currency zone",
            Classify(Fixture.Single(r => r.Id == 920)) == FateZoneLogic.ZoneClass.ForayZone
            && FateZoneLogic.ZoneCurrency(3, FateZoneLogic.ZoneClass.ForayZone) == null);
        Check("aethernet-only zone carries no currency pool entry",
            FateZoneLogic.ZoneCurrency(1, FateZoneLogic.ZoneClass.NoTeleportFateZone) == null);
        Check("unused/mount-less territory rows classify as not-FATE",
            FateZoneLogic.ClassifyZone(false, true, false, FateZoneLogic.UseOverworld, true) == FateZoneLogic.ZoneClass.NotAFateZone
            && FateZoneLogic.ClassifyZone(true, false, false, FateZoneLogic.UseOverworld, true) == FateZoneLogic.ZoneClass.NotAFateZone);
    }

    private static void CurrencyMappingTests() {
        Console.WriteLine("-- currency mapping (mirrors FateZones.CurrencyZones over the real fixture) --");

        var classes = Fixture.ToDictionary(r => r.Id, Classify);
        var sealPool = Fixture
            .Where(r => classes[r.Id] == FateZoneLogic.ZoneClass.FateZone && FateZoneLogic.ZoneCurrency(r.ExVersion, classes[r.Id]) == FateCurrency.CompanySeals)
            .Select(r => r.Id).ToHashSet();
        var gemPool = Fixture
            .Where(r => classes[r.Id] == FateZoneLogic.ZoneClass.FateZone && FateZoneLogic.ZoneCurrency(r.ExVersion, classes[r.Id]) == FateCurrency.BicolorGemstones)
            .Select(r => r.Id).ToHashSet();

        // ARR 17 + HW 5 (Hinterlands aethernet-only) + SB 6 = 28 seals zones; ShB/EW/DT 6+6+6 = 18 gemstone zones.
        Check("seals pool = 28 zones (ARR/HW/SB, reachable)", sealPool.Count == 28, string.Join(",", sealPool.OrderBy(x => x)));
        Check("gemstone pool = 18 zones (ShB/EW/DT)", gemPool.Count == 18, string.Join(",", gemPool.OrderBy(x => x)));
        Check("pools are disjoint and cover every reachable FATE zone",
            sealPool.Count + gemPool.Count == 46 && !sealPool.Overlaps(gemPool));
        Check("the aethernet-only zone is in neither pool", !sealPool.Contains(399) && !gemPool.Contains(399));
        Check("Bozja (exv 3) is in neither pool", !sealPool.Contains(920) && !gemPool.Contains(920));

        Check("zone currency split matches the sheet evidence",
            FateZoneLogic.ZoneCurrency(0, FateZoneLogic.ZoneClass.FateZone) == FateCurrency.CompanySeals
            && FateZoneLogic.ZoneCurrency(2, FateZoneLogic.ZoneClass.FateZone) == FateCurrency.CompanySeals
            && FateZoneLogic.ZoneCurrency(3, FateZoneLogic.ZoneClass.FateZone) == FateCurrency.BicolorGemstones
            && FateZoneLogic.ZoneCurrency(5, FateZoneLogic.ZoneClass.FateZone) == FateCurrency.BicolorGemstones);
    }

    private static void FateEligibilityTests() {
        Console.WriteLine("-- FATE-type filter (FateEligibility) --");

        var allRules = new[] { FateRule.Normal, FateRule.Collect, FateRule.Escort, FateRule.Defend, FateRule.EventFate, FateRule.Chase, FateRule.ConcertedWorks, FateRule.Fete };
        var empty = new HashSet<FateRule>();

        foreach (var rule in allRules) {
            var ok = FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, rule, empty);
            Check($"default config (empty exclusion set) allows {rule}", ok);
        }

        var excludeCollect = new HashSet<FateRule> { FateRule.Collect };
        Check("excluding Collect blocks a Collect FATE",
            !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Collect, excludeCollect));
        Check("excluding Collect still allows a kill & boss FATE",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, excludeCollect));
        Check("excluding Collect still allows an escort FATE",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Escort, excludeCollect));

        var excludeNormal = new HashSet<FateRule> { FateRule.Normal };
        Check("excluding Normal blocks the foray-classified skirmish FATEs",
            !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, excludeNormal));

        var failed = new List<string>();
        FateEligibility.AppendFailedConditions(failed, 900, 900, 0, 90, 300, 120, false, false, FateRule.Collect, excludeCollect);
        Check("the details report names the excluded type",
            failed.Count == 1 && failed[0] == "Collect FATEs are excluded in settings", string.Join("; ", failed));

        // the other eligibility conditions must behave exactly as before the refactor
        Check("duration cap still applies", !FateEligibility.IsEligible(901, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty));
        Check("progress cap still applies", !FateEligibility.IsEligible(900, 900, 91, 90, 300, 120, false, false, FateRule.Normal, empty));
        Check("time-remaining floor still applies (and unactivated fates pass)",
            !FateEligibility.IsEligible(900, 900, 0, 90, 100, 120, false, false, FateRule.Normal, empty)
            && FateEligibility.IsEligible(900, 900, 0, 90, -1, 120, false, false, FateRule.Normal, empty));
        Check("blacklist and pending still apply",
            !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, true, false, FateRule.Normal, empty)
            && !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, true, FateRule.Normal, empty));

        // Level rule (0.0.3.10): the automation must never select a FATE above the player's level.
        // Level sync only works downwards (consolegameswiki "Level Sync", fetched 2026-10-31), so a
        // higher-level FATE cannot be contributed to and is a wasted trip.
        Check("a FATE above the player's level is never eligible",
            !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 50, playerLevel: 30));
        Check("the level rule also applies to collect FATEs",
            !FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Collect, empty, fateLevel: 50, playerLevel: 30));
        Check("a FATE at the player's level stays eligible",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 30, playerLevel: 30));
        Check("a FATE below the player's level stays eligible (that is what level sync is for)",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 5, playerLevel: 30));
        Check("an unknown player level (0: not logged in / zoning) keeps the old behavior",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 50, playerLevel: 0));
        Check("a FATE without a level row (0) is not filtered by the level rule",
            FateEligibility.IsEligible(900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 0, playerLevel: 30));

        var levelFailed = new List<string>();
        FateEligibility.AppendFailedConditions(levelFailed, 900, 900, 0, 90, 300, 120, false, false, FateRule.Normal, empty, fateLevel: 50, playerLevel: 30);
        Check("the details report names the level gap",
            levelFailed.Count == 1 && levelFailed[0] == "FATE level 50 is above your level 30", string.Join("; ", levelFailed));
    }

    /// <summary>
    ///     The currency-focus fallback decision (FateFocusSwap.Decide, the function
    ///     FateGrind.HandleNoFates defers to): the two fallback options must actually diverge once
    ///     the focused pool is exhausted — the 0.0.3.3 bug was that both settings rotated the pool
    ///     identically, so neither option changed anything.
    /// </summary>
    private static void FocusFallbackTests() {
        Console.WriteLine("-- currency-focus fallback decision (FateFocusSwap) --");

        Check("exhausted pool + Continue normally leaves the pool for the usual chain",
            FateFocusSwap.Decide(focusSteersPool: true, effectivePoolHasZones: true, poolExhausted: true,
                CurrencyFocusFallback.NormalSelection) == FocusSwapAction.LeavePool);
        Check("exhausted pool + Idle in zone stays and waits",
            FateFocusSwap.Decide(true, true, true, CurrencyFocusFallback.Idle) == FocusSwapAction.IdleAndWait);
        Check("unexhausted pool keeps rotating under Continue normally",
            FateFocusSwap.Decide(true, true, false, CurrencyFocusFallback.NormalSelection) == FocusSwapAction.RotateInPool);
        Check("unexhausted pool keeps rotating under Idle in zone",
            FateFocusSwap.Decide(true, true, false, CurrencyFocusFallback.Idle) == FocusSwapAction.RotateInPool);
        Check("every focused zone excluded (empty effective pool) + Continue normally leaves the pool",
            FateFocusSwap.Decide(true, false, true, CurrencyFocusFallback.NormalSelection) == FocusSwapAction.LeavePool);
        Check("every focused zone excluded (empty effective pool) + Idle in zone waits",
            FateFocusSwap.Decide(true, false, true, CurrencyFocusFallback.Idle) == FocusSwapAction.IdleAndWait);
        Check("mode zone list wins over the focus fallback",
            FateFocusSwap.Decide(false, true, true, CurrencyFocusFallback.Idle) == FocusSwapAction.RotateInPool);
        Check("focus without zones does not steer the swap",
            FateFocusSwap.Decide(false, false, true, CurrencyFocusFallback.Idle) == FocusSwapAction.RotateInPool);
    }

    private static void ConfigMigrationTests() {
        Console.WriteLine("-- config migration (old config -> new defaults) --");

        // A 0.0.3.2-era config: no ExcludedFateRules / CurrencyFocus / CurrencyFocusFallback keys.
        const string oldConfig = """
            {
              "Version": 0,
              "MaxDuration": 900,
              "MinTimeRemaining": 120,
              "MaxProgress": 90,
              "SwapZones": true,
              "DisplayNameFormat": "[{Level}] {Name}",
              "BarColour": { "X": 0.404, "Y": 0.259, "Z": 0.541, "W": 1.0 },
              "Blacklist": { "2": [1234] },
              "SortOrder": [
                { "Criteria": 0, "Descending": true },
                { "Criteria": 1, "Descending": true },
                { "Criteria": 2, "Descending": true },
                { "Criteria": 3, "Descending": true },
                { "Criteria": 5, "Descending": false },
                { "Criteria": 4, "Descending": false }
              ],
              "SelectedSwapZones": [148, 152],
              "ExcludedSwapZones": [],
              "SelectedModeId": "Gemstones",
              "PrioritizeForlornMaidens": true,
              "LastSeenChangelogVersion": "0.0.3.2"
            }
            """;

        var migrated = JsonConvert.DeserializeObject<Configuration>(oldConfig);
        Check("old config deserializes", migrated != null);
        if (migrated == null) return;

        Check("old values survive: selected zones", migrated.SelectedSwapZones.SetEquals([148, 152]));
        Check("old values survive: mode id + durations", migrated.SelectedModeId == "Gemstones" && migrated.MaxDuration == 900);
        Check("old values survive: blacklist", migrated.Blacklist.TryGetValue(FateType.MechaEvent, out var bl) && bl.SetEquals([1234u]));
        Check("old values survive: forlorn + changelog gate", migrated.PrioritizeForlornMaidens && migrated.LastSeenChangelogVersion == "0.0.3.2");

        Check("new FATE-type filter defaults to empty (every type runs)", migrated.ExcludedFateRules.Count == 0);
        Check("new currency focus defaults to None", migrated.CurrencyFocus == FateCurrency.None);
        Check("new currency fallback defaults to NormalSelection", migrated.CurrencyFocusFallback == CurrencyFocusFallback.NormalSelection);

        Check("SortOrder is exactly the 6 saved entries (ObjectCreationHandling.Replace guard)",
            migrated.SortOrder.Count == 6, migrated.SortOrder.Count.ToString());

        // New-shape roundtrip through the same serializer path.
        var updated = JsonConvert.DeserializeObject<Configuration>(oldConfig)!;
        updated.ExcludedFateRules = [FateRule.Collect, FateRule.Escort];
        updated.CurrencyFocus = FateCurrency.BicolorGemstones;
        updated.CurrencyFocusFallback = CurrencyFocusFallback.Idle;
        var serialized = JsonConvert.SerializeObject(updated);
        Check("new fields serialize (enums as ints, Newtonsoft default)",
            Regex.IsMatch(serialized, "\"ExcludedFateRules\":\\[\\s*2,\\s*3\\s*\\]")
            && Regex.IsMatch(serialized, "\"CurrencyFocus\":\\s*2")
            && Regex.IsMatch(serialized, "\"CurrencyFocusFallback\":\\s*1"),
            serialized.Length.ToString());

        var roundtripped = JsonConvert.DeserializeObject<Configuration>(serialized)!;
        Check("new fields roundtrip", roundtripped.ExcludedFateRules.SetEquals([FateRule.Collect, FateRule.Escort])
            && roundtripped.CurrencyFocus == FateCurrency.BicolorGemstones
            && roundtripped.CurrencyFocusFallback == CurrencyFocusFallback.Idle);
        Check("roundtrip keeps old values", roundtripped.SelectedSwapZones.SetEquals([148, 152]) && roundtripped.MaxDuration == 900);

        // DedupeSortOrder still cleans a list grown by the pre-0.0.3.1 append bug.
        var grown = JsonConvert.DeserializeObject<Configuration>(oldConfig)!;
        grown.SortOrder.AddRange([.. grown.SortOrder, .. grown.SortOrder]); // simulate 72-entry drift
        Check("DedupeSortOrder still collapses a grown list", grown.DedupeSortOrder() && grown.SortOrder.Count == 6);
    }

    private static void DtrToggleTests() {
        Console.WriteLine("-- server bar (DTR) toggle: click decision, confirm window, entry text --");

        // Click decision: stop a running bot; arm-then-confirm to start; nothing without a character.
        Check("running bot: a click stops it", FateDtrLogic.DecideClick(true, confirmPending: false, playerAvailable: true) == FateDtrLogic.ClickAction.Stop);
        Check("running bot: a click stops it even with a stale armed start", FateDtrLogic.DecideClick(true, confirmPending: true, playerAvailable: true) == FateDtrLogic.ClickAction.Stop);
        Check("stopped bot, first click arms the start", FateDtrLogic.DecideClick(false, confirmPending: false, playerAvailable: true) == FateDtrLogic.ClickAction.ArmStart);
        Check("stopped bot, second click confirms the start", FateDtrLogic.DecideClick(false, confirmPending: true, playerAvailable: true) == FateDtrLogic.ClickAction.StartNow);
        Check("no character: clicks never arm or start", FateDtrLogic.DecideClick(false, confirmPending: false, playerAvailable: false) == FateDtrLogic.ClickAction.None);
        Check("no character: an armed start cannot be confirmed", FateDtrLogic.DecideClick(false, confirmPending: true, playerAvailable: false) == FateDtrLogic.ClickAction.None);
        Check("Ctrl+click on a running bot arms the soft stop", FateDtrLogic.DecideClick(true, confirmPending: false, playerAvailable: true, ctrlHeld: true) == FateDtrLogic.ClickAction.StopWhenSafe);
        Check("Ctrl is ignored while stopped (a Ctrl+click still arms the start)", FateDtrLogic.DecideClick(false, confirmPending: false, playerAvailable: true, ctrlHeld: true) == FateDtrLogic.ClickAction.ArmStart);

        // Confirm window: live inside it, expired at and past it, never live when unarmed.
        Check("armed start is live right after arming", FateDtrLogic.IsConfirmLive(true, 1000, 1000));
        Check("armed start is live just inside the window", FateDtrLogic.IsConfirmLive(true, 1000, 1000 + FateDtrLogic.ConfirmSeconds * 1000L - 1));
        Check("armed start expires exactly at the window end", !FateDtrLogic.IsConfirmLive(true, 1000, 1000 + FateDtrLogic.ConfirmSeconds * 1000L));
        Check("armed start expires well past the window", !FateDtrLogic.IsConfirmLive(true, 1000, 1000 + FateDtrLogic.ConfirmSeconds * 1000L * 60));
        Check("an unarmed start is never live", !FateDtrLogic.IsConfirmLive(false, 1000, 1000));

        // Entry text: Off / confirm prompt / On, with the soft-stop and live state annotations.
        Check("stopped entry reads ': Off'", FateDtrLogic.EntryText(false, stopWhenSafePending: false, confirmPending: false, currentState: "Idle") == ": Off");
        Check("armed entry asks for the confirming click", FateDtrLogic.EntryText(false, false, true, "Idle") == ": Start? (click again)");
        Check("running entry reads ': On'", FateDtrLogic.EntryText(true, false, false, "Idle") == ": On");
        Check("soft stop pending reads ': On (stopping)'", FateDtrLogic.EntryText(true, true, false, "Idle") == ": On (stopping)");
        Check("a live non-idle state is shown", FateDtrLogic.EntryText(true, false, false, "Paused (in instance)") == ": On (Paused (in instance))");
        Check("the stopping annotation wins over the state text", FateDtrLogic.EntryText(true, true, false, "Paused (in instance)") == ": On (stopping)");
        Check("a null state reads ': On'", FateDtrLogic.EntryText(true, false, false, null!) == ": On");

        // Icon: unsheathed while running, sheathed while stopped (the sibling entries' pair).
        Check("the entry shows the boss FATE icon while running", FateDtrLogic.IconGlyph == FateDtrIcon.FateBoss);
        Check("the entry shows the same boss FATE icon while stopped - the state lives in the text, no icon pair", FateDtrLogic.IconGlyph == FateDtrIcon.FateBoss);
        Check("the boss glyph carries Dalamud's BitmapFontIcon.FateBoss value 90, not a None cast", (int)FateDtrLogic.IconGlyph == 90);
    }
    private static void BossModPresetTests() {
        Console.WriteLine("-- BossMod Reborn preset: own name, MiscAI modules only, covers every module FateGrind drives --");

        using var doc = System.Text.Json.JsonDocument.Parse(FateBossModPreset.Json);
        var root = doc.RootElement;
        var name = root.TryGetProperty("Name", out var n) ? n.GetString() : null;
        var modules = root.TryGetProperty("Modules", out var m) ? m.EnumerateObject().Select(p => p.Name).ToList() : [];

        Check("preset JSON names the preset FateGrind activates", name == FateBossModPreset.Name, name ?? "<none>");
        Check("preset has its own name, not the shared \"Gluttony\" preset", !string.Equals(FateBossModPreset.Name, "Gluttony", StringComparison.OrdinalIgnoreCase), FateBossModPreset.Name);

        var notMiscAi = modules.Where(k => !k.StartsWith(FateBossModPreset.MiscAiPrefix, StringComparison.Ordinal)).ToList();
        Check("preset holds no module outside BossMod.Autorotation.MiscAI (no job rotations)", notMiscAi.Count == 0,
            $"{notMiscAi.Count} offending: {string.Join(", ", notMiscAi.Take(6))}{(notMiscAi.Count > 6 ? ", ..." : "")}");

        // BMR's AddTransientStrategy only applies to a module the preset already contains
        // (IPCProvider.cs addTransientStrategy: Modules.Find(m => m.Type == mt) == null -> false).
        var grindSrc = File.ReadAllText(FindSource("FateGrind.cs"));
        var driven = Regex.Matches(grindSrc, "\"(BossMod\\.Autorotation\\.[A-Za-z0-9_.]+)\"").Select(x => x.Groups[1].Value).Distinct().ToList();
        var missing = driven.Where(k => !modules.Contains(k)).ToList();
        Check("FateGrind drives at least the AutoTarget and NormalMovement modules", driven.Contains("BossMod.Autorotation.MiscAI.AutoTarget") && driven.Contains("BossMod.Autorotation.MiscAI.NormalMovement"), string.Join(", ", driven));
        Check("every module FateGrind sets a transient strategy on is in the preset", missing.Count == 0, string.Join(", ", missing));

        // The MiscAI settings the grind relied on are kept: FATE mob priority, FATE level sync, pathfinding.
        string? Option(string module, string track) {
            if (!root.GetProperty("Modules").TryGetProperty(module, out var arr)) return null;
            foreach (var e in arr.EnumerateArray())
                if (e.GetProperty("Track").GetString() == track) return e.GetProperty("Option").GetString();
            return null;
        }
        Check("AutoTarget prioritizes FATE mobs", Option("BossMod.Autorotation.MiscAI.AutoTarget", "FATE") == "Enabled");
        Check("FateUtils keeps FATE level sync on", Option("BossMod.Autorotation.MiscAI.FateUtils", "Sync") == "Enable");
        Check("NormalMovement pathfinds (dodging + positioning)", Option("BossMod.Autorotation.MiscAI.NormalMovement", "Destination") == "Pathfind");

        // The grind writes this preset itself (overwrite) and activates it by the same name.
        Check("FateGrind no longer embeds its own compressed preset", !grindSrc.Contains("_presetCompressed"));
        Check("FateGrind creates the preset from FateBossModPreset.Json with overwrite", grindSrc.Contains("Create(FateBossModPreset.Json, true)"));
        Check("FateGrind activates the preset by FateBossModPreset.Name (through FateBossModControl)",
            grindSrc.Contains("FateBossModControl.Activate()")
            && File.ReadAllText(FindSource("FateBossModControl.cs")).Contains("SetActive(FateBossModPreset.Name)"));
    }

    private static void BossModReleaseTests() {
        Console.WriteLine("-- BossMod preset release: stock IPC only, clear only our own preset, missing endpoint reported once --");

        // Only clear our own preset: AutoDuty's presets, the player's presets and "nothing active" are left alone.
        Check("our own active preset is cleared", FateBossModRelease.ShouldClearActive(FateBossModPreset.Name));
        Check("AutoDuty's preset is never cleared", !FateBossModRelease.ShouldClearActive("AutoDuty"));
        Check("AutoDuty Passive is never cleared", !FateBossModRelease.ShouldClearActive("AutoDuty Passive"));
        Check("the player's old \"Gluttony\" preset is never cleared", !FateBossModRelease.ShouldClearActive("Gluttony"));
        Check("a player preset with a similar name is never cleared", !FateBossModRelease.ShouldClearActive(FateBossModPreset.Name.ToLowerInvariant()));
        Check("no active preset (null) -> nothing to clear", !FateBossModRelease.ShouldClearActive(null));
        Check("empty active name -> nothing to clear", !FateBossModRelease.ShouldClearActive(""));

        // A BMR endpoint that is not registered (IpcNotReadyError) is reported once and then skipped.
        var latch = new BossModEndpointLatch();
        var reports = 0;
        var calls = 0;
        for (var i = 0; i < 5000; i++) { // 5000 loop iterations against a missing endpoint
            if (!latch.ShouldCall("Presets.Activate")) continue;
            calls++;
            if (latch.ReportFailure("Presets.Activate", endpointMissing: true)) reports++;
        }
        Check("missing endpoint: reported once over 5000 loop iterations", reports == 1, reports.ToString());
        Check("missing endpoint: called once, then skipped", calls == 1, calls.ToString());
        Check("another endpoint is unaffected", latch.ShouldCall("Presets.ClearActive"));

        // Any other failure is reported once but the endpoint keeps being called (it exists; the failure may pass).
        var other = 0;
        for (var i = 0; i < 5000; i++)
            if (latch.ShouldCall("Presets.SetActive") && latch.ReportFailure("Presets.SetActive", endpointMissing: false)) other++;
        Check("other failure: reported once over 5000 calls", other == 1, other.ToString());
        Check("other failure: endpoint is still called", latch.ShouldCall("Presets.SetActive"));

        latch.Reset();
        Check("a new run calls a previously missing endpoint again", latch.ShouldCall("Presets.Activate"));
        Check("a new run reports it again, once", latch.ReportFailure("Presets.Activate", true) && !latch.ReportFailure("Presets.Activate", true));

        // Source: no fork-only Presets.Activate/Deactivate, and every ClearActive goes through the guarded release.
        var srcDir = Path.GetDirectoryName(FindSource("FateGrind.cs"))!;
        var files = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToDictionary(f => Path.GetRelativePath(srcDir, f).Replace('\\', '/'), File.ReadAllText);
        var forkCalls = files.Where(kv => Regex.IsMatch(kv.Value, @"\bBossMod\.(Activate|Deactivate)\(")).Select(kv => kv.Key).ToList();
        Check("no call to BMR's non-stock Presets.Activate/Deactivate", forkCalls.Count == 0, string.Join(", ", forkCalls));
        Check("BossModIPC no longer declares Presets.Activate/Deactivate",
            !Regex.IsMatch(files["Helpers/IPC/BossModIPC.cs"], @"Func<bool>\s+(Activate|Deactivate)\s*;"));
        var directClear = files.Where(kv => kv.Key != "FateBossModControl.cs" && kv.Value.Contains(".ClearActive(")).Select(kv => kv.Key).ToList();
        Check("ClearActive is only called by the guarded release (FateBossModControl)", directClear.Count == 0, string.Join(", ", directClear));
        var control = files.TryGetValue("FateBossModControl.cs", out var c) ? c : "";
        Check("the release asks GetActive and the ownership rule before ClearActive",
            control.Contains("FateBossModRelease.ShouldClearActive(") && control.Contains("GetActive"));
    }

    private static void BossModV2Tests() {
        Console.WriteLine("-- BossModReborn IPCV2 (7.5.8.40+): mode selection, ai.* config mapping, safe release --");

        Check("v2 mode selection: prefers RebornV2 when both present",
            FateBossModV2.SelectMode(hasRebornV2: true, hasLegacyPresets: true) == BossModControlMode.RebornV2);
        Check("v2 mode selection: selects RebornV2 when only v2 present",
            FateBossModV2.SelectMode(hasRebornV2: true, hasLegacyPresets: false) == BossModControlMode.RebornV2);
        Check("v2 mode selection: selects LegacyPresets when only legacy present",
            FateBossModV2.SelectMode(hasRebornV2: false, hasLegacyPresets: true) == BossModControlMode.LegacyPresets);
        Check("v2 mode selection: returns None when neither present (no throws)",
            FateBossModV2.SelectMode(hasRebornV2: false, hasLegacyPresets: false) == BossModControlMode.None);

        var baseMap = FateBossModV2.BaseSettings.ToDictionary(x => x.Path, x => x.Value);
        Check("v2 base settings: owner is LazyFateAutomation (isolated from AutoDuty)",
            FateBossModV2.Owner == FateBossModPreset.Name);
        Check("v2 base settings: Full movement, AllowActions, AutoTarget, FateHelper, FateSync=Enable, StayNearTarget",
            baseMap["ai.MovementMode"] == "Full"
            && baseMap["ai.ForbidMovement"] == "false"
            && baseMap["ai.AllowActions"] == "true"
            && baseMap["ai.PickTargets"] == "false"
            && baseMap["ai.ManualTarget2"] == "true"
            && baseMap["ai.AutoTarget"] == "true"
            && baseMap["ai.TargetFates"] == "true"
            && baseMap["ai.FateHelper"] == "true"
            && baseMap["ai.FateSync"] == "Enable"
            && baseMap["ai.StayNearTarget"] == "true"
            && baseMap["ai.StayNearTargetRange"] == "2.6");

        Check("v2 transient map: AutoTarget.Retarget -> ai.Retarget",
            FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.AutoTarget", "Retarget", "NoTarget") == ("ai.Retarget", "NoTarget"));
        Check("v2 transient map: AutoTarget.FATE -> ai.TargetFates",
            FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.AutoTarget", "FATE", "Enabled") == ("ai.TargetFates", "true")
            && FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.AutoTarget", "FATE", "Disabled") == ("ai.TargetFates", "false"));
        Check("v2 transient map: AutoTarget.MaxTargets -> ai.MaxPulledTargets",
            FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.AutoTarget", "MaxTargets", "3") == ("ai.MaxPulledTargets", "3"));
        Check("v2 transient map: StayCloseToTarget.range -> ai.StayNearTargetRange",
            FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.StayCloseToTarget", "range", "10") == ("ai.StayNearTargetRange", "10"));
        Check("v2 transient map: NormalMovement.Destination=None -> ai.ForbidMovement=true",
            FateBossModV2.MapTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination", "None") == ("ai.ForbidMovement", "true"));
        Check("v2 clear transient: NormalMovement.Destination -> ai.ForbidMovement=false",
            FateBossModV2.MapClearTransient("BossMod.Autorotation.MiscAI.NormalMovement", "Destination") == ("ai.ForbidMovement", "false"));
        Check("v2 release rule: releases only when own overrides are active",
            FateBossModV2.ShouldReleaseV2(true) && !FateBossModV2.ShouldReleaseV2(false));

        var ipcSrc = File.ReadAllText(FindSource(Path.Combine("Helpers", "IPC", "BossModIPC.cs")));
        foreach (var ep in new[] { "BossModReborn.ApiVersion", "BossModReborn.Config.SetTemporary", "BossModReborn.Config.ClearTemporary", "BossModReborn.AI.IsEnabled", "BossModReborn.AI.SetEnabled" })
            Check($"wiring BossModIPC: declares {ep}", ipcSrc.Contains($"\"{ep}\"", StringComparison.Ordinal), ep);
    }

    private static void ApproachTests() {
        Console.WriteLine("-- approach: preset walks to the target (StayCloseToTarget), stuck fallback stays armed --");
        const string stay = "BossMod.Autorotation.MiscAI.StayCloseToTarget";

        using var doc = System.Text.Json.JsonDocument.Parse(FateBossModPreset.Json);
        var mods = doc.RootElement.GetProperty("Modules");
        var hasStay = mods.TryGetProperty(stay, out var stayArr);
        Check("preset contains a move-to-target module (MiscAI.StayCloseToTarget)", hasStay);

        // BMR StayCloseToTarget.cs (origin/main be8ff771c == tag 7.5.6.34 bbfa7192a): track "range", options
        // "OnHitbox" then 1.1..30 in 0.1 steps named with InvariantCulture (so "2.6", "10", never "2.60" or "10.0").
        var options = new HashSet<string> { "OnHitbox" };
        for (var f = 1.1f; f <= 30f; f = MathF.Round(f + 0.1f, 1))
            options.Add(f.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string? baseRange = null;
        if (hasStay)
            foreach (var e in stayArr.EnumerateArray())
                if (e.GetProperty("Track").GetString() == "range") baseRange = e.GetProperty("Option").GetString();
        Check("preset base range is a valid BMR option", baseRange != null && options.Contains(baseRange), baseRange ?? "<none>");
        Check("preset base range is melee reach (2.6, AutoDuty's default), so a failed per-role update never strands melee",
            baseRange == "2.6", baseRange ?? "<none>");

        // Per-role range (AutoDuty BMRoleChecks: Role 1 tank / 2 melee -> 2.6, everything else -> 10).
        Check("tank (Role 1) range 2.6", FateBossModPreset.StayCloseRange(1) == "2.6", FateBossModPreset.StayCloseRange(1) ?? "<null>");
        Check("melee (Role 2) range 2.6", FateBossModPreset.StayCloseRange(2) == "2.6", FateBossModPreset.StayCloseRange(2) ?? "<null>");
        Check("ranged/caster (Role 3) range 10, never melee", FateBossModPreset.StayCloseRange(3) == "10", FateBossModPreset.StayCloseRange(3) ?? "<null>");
        Check("healer (Role 4) range 10, never melee", FateBossModPreset.StayCloseRange(4) == "10", FateBossModPreset.StayCloseRange(4) ?? "<null>");
        Check("every role range is a valid BMR option",
            new byte[] { 0, 1, 2, 3, 4 }.All(r => FateBossModPreset.StayCloseRange(r) is { } v && options.Contains(v)));

        // Line endings normalized: the method-body extraction below matches "\n    }\n", which a CRLF
        // (Windows) checkout of FateGrind.cs never contains.
        var grindSrc = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");
        Check("FateGrind sets the role range on StayCloseToTarget each FATE",
            Regex.IsMatch(grindSrc, @"SetTransient\(\s*""BossMod\.Autorotation\.MiscAI\.StayCloseToTarget""\s*,\s*""range""\s*,\s*FateBossModPreset\.StayCloseRange\("));

        // Stuck fallback: still armed while BossMod drives (a backstop after BMR had time to path/dodge).
        Check("preset active, still for 10 s -> fallback fires", FateStuckBackstop.IsStuck(10_000, bossModDriving: true));
        Check("preset active, still for 2 s -> BossMod gets time first", !FateStuckBackstop.IsStuck(2_000, bossModDriving: true));
        Check("no BossMod, still for 2 s -> fallback fires as before (1.5 s)", FateStuckBackstop.IsStuck(2_000, bossModDriving: false));
        Check("no BossMod, still for 1 s -> not yet", !FateStuckBackstop.IsStuck(1_000, bossModDriving: false));
        // Reach: while BossMod drives, anywhere inside its role range (+1 y slack) is "at the target", so the backstop
        // never drags a ranged job to melee; without BossMod the old max(3, hitbox + 2) rule is unchanged.
        Check("BossMod driving, caster 9 y out (hitbox 1, range 10) counts as at the target",
            9f <= FateStuckBackstop.ReachRange(1f, FateBossModPreset.StayCloseRangeYalms(3)));
        Check("BossMod driving, melee at its goal edge (hitbox 1, 3.5 y) counts as at the target",
            3.5f <= FateStuckBackstop.ReachRange(1f, FateBossModPreset.StayCloseRangeYalms(2)));
        Check("BossMod driving, melee 8 y out is still out of reach (backstop can fire)",
            8f > FateStuckBackstop.ReachRange(1f, FateBossModPreset.StayCloseRangeYalms(2)));
        Check("no BossMod: reach is the old max(3, hitbox + 2)",
            FateStuckBackstop.ReachRange(0.5f, null) == 3f && FateStuckBackstop.ReachRange(4f, null) == 6f);

        var stuckBody = grindSrc.Contains("private async Task HandleCombatStuckDetection")
            ? grindSrc[grindSrc.IndexOf("private async Task HandleCombatStuckDetection", StringComparison.Ordinal)..] : "";
        stuckBody = stuckBody.Length > 0 ? stuckBody[..Math.Max(0, stuckBody.IndexOf("\n    }\n", StringComparison.Ordinal))] : "";
        Check("HandleCombatStuckDetection no longer bails out while the preset is active",
            stuckBody.Length > 0 && !stuckBody.Contains("if (FateBossModControl.IsOwnActive())"));
        Check("HandleCombatStuckDetection decides through FateStuckBackstop.IsStuck", stuckBody.Contains("FateStuckBackstop.IsStuck("));
    }

    /// <summary>
    ///     The settings window's "Reset to Default" must restore exactly the shipped default sort
    ///     order. The shipped default is pinned here as data; the window's reset list is read from
    ///     FateToolKitWindow.cs source - resolved through the shared provider when the reset delegates
    ///     to one (via reflection, so this harness still compiles against a Configuration without it),
    ///     parsed out of the button's inline list otherwise. The pre-fix reset (5 entries, no
    ///     TimeRemaining criterion, TimeRemainingUrgent ascending) fails the parity check.
    /// </summary>
    private static void SortOrderResetTests() {
        Console.WriteLine("-- sort order: window Reset to Default == shipped default --");

        (FateSortCriteria Criteria, bool Descending)[] expected =
        [
            (FateSortCriteria.HasBonusWithTwist, true),
            (FateSortCriteria.Progress, true),
            (FateSortCriteria.HasBonus, true),
            (FateSortCriteria.TimeRemainingUrgent, true),
            (FateSortCriteria.TimeRemaining, false),
            (FateSortCriteria.Distance, false),
        ];

        static string Describe(IEnumerable<(FateSortCriteria Criteria, bool Descending)> list)
            => string.Join(", ", list.Select(e => $"{e.Criteria}:{(e.Descending ? "desc" : "asc")}"));

        var shipped = new Configuration().SortOrder.Select(e => (e.Criteria, e.Descending)).ToList();
        Check("shipped default sort order is the pinned six-entry list",
            shipped.SequenceEqual(expected), Describe(shipped));

        var windowSrc = File.ReadAllText(FindSource("FateToolKitWindow.cs"));
        List<(FateSortCriteria Criteria, bool Descending)>? reset = null;
        var source = "inline list in the reset button";
        if (windowSrc.Contains("DefaultSortOrder")) {
            source = "shared default provider";
            var provider = typeof(Configuration).GetMethod("DefaultSortOrder",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            if (provider?.Invoke(null, null) is List<FateSortOrder> provided)
                reset = provided.Select(e => (e.Criteria, e.Descending)).ToList();
        }
        else {
            var block = Regex.Match(windowSrc, @"Reset to Default""\)\s*\)\s*\{(?<body>.*?)\]\s*;", RegexOptions.Singleline);
            if (block.Success)
                reset = Regex.Matches(block.Groups["body"].Value,
                        @"Criteria\s*=\s*FateSortCriteria\.(?<crit>\w+)\s*,\s*Descending\s*=\s*(?<dir>true|false)")
                    .Select(m => ((FateSortCriteria)Enum.Parse(typeof(FateSortCriteria), m.Groups["crit"].Value),
                        m.Groups["dir"].Value == "true"))
                    .ToList();
        }

        Check("the window's reset list could be read from source", reset != null, source);
        Check("Reset to Default restores exactly the shipped default (same entries, same order, same directions)",
            reset != null && reset.SequenceEqual(expected),
            reset == null ? "<unreadable>" : $"{source}: {Describe(reset)}");
    }

    private static void MappingTheRealmRoutingTests() {
        Console.WriteLine("-- Mapping the Realm routing (0.0.3.15) --");
        var fz = FateZoneLogic.ZoneClass.FateZone;
        var nt = FateZoneLogic.ZoneClass.NoTeleportFateZone;
        var fy = FateZoneLogic.ZoneClass.ForayZone;

        // zone pool: a no-teleport zone is a swap target ONLY while MTR is available
        Check("a teleport-aetheryte zone is a swap target with and without MTR",
            FateZoneLogic.IsSwapTarget(fz, false) && FateZoneLogic.IsSwapTarget(fz, true));
        Check("Dravanian Hinterlands class (no teleport) is pickable only with MTR",
            !FateZoneLogic.IsSwapTarget(nt, false) && FateZoneLogic.IsSwapTarget(nt, true));
        Check("foray / not-a-FATE zones are never swap targets, MTR or not",
            !FateZoneLogic.IsSwapTarget(fy, true) && !FateZoneLogic.IsSwapTarget(FateZoneLogic.ZoneClass.NotAFateZone, true));
        var classes = Fixture.ToDictionary(r => r.Id, Classify);
        Check("real fixtures: 46 swap targets without MTR, 47 with MTR (adds exactly zone 399)",
            classes.Count(kv => FateZoneLogic.IsSwapTarget(kv.Value, false)) == 46
            && classes.Where(kv => FateZoneLogic.IsSwapTarget(kv.Value, true)).Select(kv => kv.Key).Except(
                classes.Where(kv => FateZoneLogic.IsSwapTarget(kv.Value, false)).Select(kv => kv.Key)).SequenceEqual([399u]));
        Check("currency pools: the no-teleport zone is in a pool only with MTR; default (no MTR) unchanged",
            FateZoneLogic.ZoneCurrency(1, nt) == null
            && FateZoneLogic.ZoneCurrency(1, nt, false) == null
            && FateZoneLogic.ZoneCurrency(1, nt, true) == FateCurrency.CompanySeals
            && FateZoneLogic.ZoneCurrency(3, fz) == FateCurrency.BicolorGemstones);

        // cross-zone leg (zone swap / revive): MTR first, then today's teleport, else skip - never an impossible TeleportTo
        Check("MTR available: the cross-zone leg goes through MTR (teleport zone or not)",
            FateZoneLogic.ChooseCrossZoneRoute(true, true) == FateZoneLogic.CrossZoneRoute.Mtr
            && FateZoneLogic.ChooseCrossZoneRoute(true, false) == FateZoneLogic.CrossZoneRoute.Mtr);
        Check("MTR absent / off / failed: a teleport zone falls back to the aetheryte teleport",
            FateZoneLogic.ChooseCrossZoneRoute(false, true) == FateZoneLogic.CrossZoneRoute.Teleport);
        Check("MTR absent / failed and no teleport aetheryte: skip, do not call TeleportTo (it would stop the task)",
            FateZoneLogic.ChooseCrossZoneRoute(false, false) == FateZoneLogic.CrossZoneRoute.Skip);

        // far same-zone leg (allowTeleportIfFaster)
        Check("far leg goes to MTR only when teleports are allowed, the leg is far, and MTR is available",
            FateZoneLogic.RouteFarLegViaMtr(true, true, true)
            && !FateZoneLogic.RouteFarLegViaMtr(false, true, true)   // Twist of Fate / waiting on a collect reward: no teleport, no MTR
            && !FateZoneLogic.RouteFarLegViaMtr(true, false, true)   // short hop: vnavmesh, no planning pause
            && !FateZoneLogic.RouteFarLegViaMtr(true, true, false)); // MTR off/absent: today's aetheryte rule

        // source contracts that keep the rest of the plugin on vnavmesh
        var grind = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");
        var stuck = Regex.Match(grind, @"public MoveStopReason CheckStuck\(.*?var isRunning = Svc\.Navmesh\.IsRunning\(\);", RegexOptions.Singleline);
        Check("the move tracker stands down while MTR plans or travels (3-4 s planning is not stuck)",
            stuck.Success && Regex.IsMatch(stuck.Value, @"Plugin\.Mtr is \{ IsBusy: true \}[\s\S]*return MoveStopReason\.None;"));
        Check("the StuckTeleport escalation still uses the aetheryte teleport, untouched",
            grind.Contains("await TeleportTo(Player.Territory.RowId, currentFate.Position, allowSameZoneTeleport: true);"));
        Check("the zone swap and the revive trip go through TravelTo (MTR first, teleport fallback)",
            grind.Contains("await TravelTo(destination, Vector3.Zero, wholeZone: true)")
            && grind.Contains("await TravelTo(lastZone.RowId, lastPos)"));
        Check("no FateGrind path calls the Mapping the Realm IPC directly (in-fate pathing stays on vnavmesh)",
            !grind.Contains("MappingTheRealmIpc") && !grind.Contains("PathToAsync"));
    }

    private static void Issue53MtrLandingAndLegacyIpcTests() {
        Console.WriteLine("-- issue #53: MappingTheRealm legacy vnavipc & flight landing/dismount --");
        var navIpc = File.ReadAllText(FindSource(Path.Combine("Helpers", "IPC", "vnavmeshIPC.cs"))).Replace("\r\n", "\n");
        var taskBase = File.ReadAllText(FindSource(Path.Combine("Helpers", "TaskSystem", "TaskBase.cs"))).Replace("\r\n", "\n");
        var grind = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");
        var toolkit = File.ReadAllText(FindSource("FateToolKit.cs")).Replace("\r\n", "\n");

        // Root cause 1 (issue #53): MTR's /mtr vnavipc omits Path.SetMovementAllowed, Path.GetTolerance, and Nav.PathfindCancelAll.
        Check("issue #53: NavmeshIPC guards Path.SetMovementAllowed via HasAction (missing in MTR /mtr vnavipc)",
            navIpc.Contains("vnavmesh.Path.SetMovementAllowed") && navIpc.Contains("HasAction")
            && navIpc.Contains("FateNavCompat.SafeSetMovementAllowed"));
        Check("issue #53: NavmeshIPC guards Path.GetTolerance via HasFunction and FateNavCompat.ResolveTolerance (never returns 0f)",
            navIpc.Contains("vnavmesh.Path.GetTolerance") && navIpc.Contains("HasFunction")
            && navIpc.Contains("FateNavCompat.ResolveTolerance"));
        Check("issue #53: NavmeshIPC guards Nav.PathfindCancelAll and exposes StopAndCancel so Stop always runs",
            navIpc.Contains("vnavmesh.Nav.PathfindCancelAll") && navIpc.Contains("StopAndCancel")
            && navIpc.Contains("FateNavCompat.SafeStopAndCancel"));
        Check("issue #53: FateGrind and FateToolKit stop navmesh via StopAndCancel instead of bare PathfindCancelAll()+Stop()",
            !grind.Contains("Svc.Navmesh.PathfindCancelAll();")
            && !toolkit.Contains("Svc.Navmesh.PathfindCancelAll();")
            && grind.Contains("Svc.Navmesh.StopAndCancel()")
            && toolkit.Contains("Svc.Navmesh.StopAndCancel()"));

        // Root cause 2 (issue #53): direct MTR far-leg routing + Dismount() landing/dismount + airborne engaging guard.
        Check("issue #53: TaskBase.MoveTo resolves tolerance via FateNavCompat.ResolveTolerance",
            taskBase.Contains("FateNavCompat.ResolveTolerance(config.Tolerance, Svc.Navmesh.GetTolerance)"));
        Check("issue #53: TaskBase.MoveTo uses NavigateToArea with landAndDismount when MTR 2.0+ handles a far FATE leg",
            taskBase.Contains("FateNavCompat.ShouldUseMtrLandAndDismount")
            && taskBase.Contains("NavigateToArea(")
            && taskBase.Contains("landAndDismount: true"));
        Check("issue #53: TaskBase.Dismount tries MTR 2.0+ NavigateToArea landing, falls back to PointOnFloor, and bounds descent without recursion",
            taskBase.Contains("Svc.Navmesh.PointOnFloor(")
            && taskBase.Contains("FateNavCompat.ShouldEndDismountDescent(")
            && taskBase.Contains("allowTeleportIfFaster: false")
            && !taskBase.Contains("await MoveTo(nearestPoint, MovementConfig.Everything);"));
        Check("issue #53: FateGrind lands before engaging if already airborne inside an active FATE",
            grind.Contains("FateNavCompat.ShouldLandBeforeEngaging("));

        // Behavioral tests for FateNavCompat (issue #53).
        var providerCalled = false;
        Check("issue #53: ResolveTolerance prefers configured positive tolerance without calling IPC",
            FateNavCompat.ResolveTolerance(3f, () => { providerCalled = true; return 0.5f; }) == 3f && !providerCalled);
        Check("issue #53: ResolveTolerance falls back to 0.25f when Path.GetTolerance throws (MTR /mtr vnavipc)",
            FateNavCompat.ResolveTolerance(null, () => throw new InvalidOperationException("IPC channel not ready")) == FateNavCompat.DefaultWaypointTolerance);
        Check("issue #53: ResolveTolerance never returns 0f, negative, or NaN (avoids impossible WithinRange)",
            FateNavCompat.ResolveTolerance(null, () => 0f) == FateNavCompat.DefaultWaypointTolerance
            && FateNavCompat.ResolveTolerance(null, () => -1f) == FateNavCompat.DefaultWaypointTolerance
            && FateNavCompat.ResolveTolerance(null, () => float.NaN) == FateNavCompat.DefaultWaypointTolerance);
        Check("issue #53: ResolveTolerance preserves valid positive provider tolerance",
            FateNavCompat.ResolveTolerance(null, () => 0.4f) == 0.4f);

        var stopCalled = false;
        FateNavCompat.SafeStopAndCancel(() => throw new InvalidOperationException("PathfindCancelAll missing"), () => stopCalled = true);
        Check("issue #53: SafeStopAndCancel still runs Path.Stop when Nav.PathfindCancelAll throws", stopCalled);

        var setAllowedOk = true;
        try {
            FateNavCompat.SafeSetMovementAllowed(_ => throw new InvalidOperationException("SetMovementAllowed missing"), true);
        } catch {
            setAllowedOk = false;
        }
        Check("issue #53: SafeSetMovementAllowed swallows missing-channel exception so MoveTo reaches Dismount()", setAllowedOk);

        Check("issue #53: ShouldEndDismountDescent ends when unmounted or grounded",
            FateNavCompat.ShouldEndDismountDescent(mounted: false, inFlight: false, isAirDismountable: false, withinTarget: false, isRunning: true, isPathfinding: false, idleMs: 0, elapsedMs: 0)
            && FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: false, isAirDismountable: false, withinTarget: false, isRunning: true, isPathfinding: false, idleMs: 0, elapsedMs: 0));
        Check("issue #53: ShouldEndDismountDescent ends when air-dismountable within target",
            FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: true, isAirDismountable: true, withinTarget: true, isRunning: true, isPathfinding: false, idleMs: 0, elapsedMs: 200));
        Check("issue #53: ShouldEndDismountDescent stays active while flying down toward ground",
            !FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: true, isAirDismountable: false, withinTarget: false, isRunning: true, isPathfinding: false, idleMs: 0, elapsedMs: 2000)
            && !FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: true, isAirDismountable: false, withinTarget: false, isRunning: false, isPathfinding: true, idleMs: 0, elapsedMs: 2000));
        Check("issue #53: ShouldEndDismountDescent exits when idle >= 1500ms (empty route or 0.25y hover) or elapsed >= 15s",
            FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: true, isAirDismountable: false, withinTarget: false, isRunning: false, isPathfinding: false, idleMs: 1500, elapsedMs: 2000)
            && FateNavCompat.ShouldEndDismountDescent(mounted: true, inFlight: true, isAirDismountable: false, withinTarget: false, isRunning: true, isPathfinding: false, idleMs: 0, elapsedMs: 15000));

        Check("issue #53: ShouldUseMtrLandAndDismount requires MTR available, v2 support, and Dismount option",
            FateNavCompat.ShouldUseMtrLandAndDismount(true, true, true)
            && !FateNavCompat.ShouldUseMtrLandAndDismount(false, true, true)
            && !FateNavCompat.ShouldUseMtrLandAndDismount(true, false, true)
            && !FateNavCompat.ShouldUseMtrLandAndDismount(true, true, false));

        Check("issue #53: ShouldLandBeforeEngaging lands only while airborne inside an unfinished FATE",
            FateNavCompat.ShouldLandBeforeEngaging(inFate: true, fateProgress: 0, inFlight: true)
            && FateNavCompat.ShouldLandBeforeEngaging(inFate: true, fateProgress: 99, inFlight: true)
            && !FateNavCompat.ShouldLandBeforeEngaging(inFate: true, fateProgress: 100, inFlight: true)
            && !FateNavCompat.ShouldLandBeforeEngaging(inFate: true, fateProgress: 50, inFlight: false)
            && !FateNavCompat.ShouldLandBeforeEngaging(inFate: false, fateProgress: 0, inFlight: true));
    }

    private static void AutoRetainerPauseResumeTests() {
        Console.WriteLine("-- AutoRetainer bell-trip pause/resume (0.0.3.23) --");

        // Config migration: pre-0.0.3.23 JSON loads with PauseForAutoRetainer=true and Auto destination.
        var migrated = JsonConvert.DeserializeObject<Configuration>("""{"MaxDuration":900,"SwapZones":true}""")!;
        Check("pre-0.0.3.23 config defaults PauseForAutoRetainer=true and RetainerBellDestination=Auto",
            migrated.PauseForAutoRetainer && migrated.RetainerBellDestination == RetainerBellDestination.Auto);
        var explicitOff = JsonConvert.DeserializeObject<Configuration>("""{"PauseForAutoRetainer":false,"RetainerBellDestination":5}""")!;
        Check("explicit PauseForAutoRetainer=false and NearestBell round-trip cleanly",
            !explicitOff.PauseForAutoRetainer && explicitOff.RetainerBellDestination == RetainerBellDestination.NearestBell);

        static RetainerTripContext ReadyCtx() => new(
            SettingEnabled: true,
            AutoRetainerLoaded: true,
            HasTravelProvider: true,
            AutoRetainerSuppressed: false,
            InInstance: false,
            ReturnZoneRoutable: true,
            PendingStopWhenSafe: false,
            Unconscious: false,
            InCombat: false,
            InActiveFate: false,
            WaitingForCollectReward: false,
            WaitingForFollowUp: false,
            HasTwistOfFate: false,
            FreeInventorySlots: 20,
            RetainersReady: true,
            NowMs: 10_000,
            CooldownUntilMs: 0);

        Check("ShouldStartBellTrip starts when between FATEs and AutoRetainer reports retainers ready",
            FateRetainerLogic.ShouldStartBellTrip(ReadyCtx()).ShouldStart);
        Check("ShouldStartBellTrip skips when disabled, AR absent, no travel provider, non-routable zone, soft stop pending, or nothing ready",
            !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { SettingEnabled = false }).ShouldStart
            && !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { AutoRetainerLoaded = false }).ShouldStart
            && !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { HasTravelProvider = false }).ShouldStart
            && !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { ReturnZoneRoutable = false }).ShouldStart
            && !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { PendingStopWhenSafe = true }).ShouldStart
            && !FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { RetainersReady = false }).ShouldStart);
        Check("ShouldStartBellTrip defers in combat, active FATE, collect reward wait, follow-up wait, instance/foray, KO, and Twist of Fate",
            FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { InCombat = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { InActiveFate = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { WaitingForCollectReward = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { WaitingForFollowUp = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { InInstance = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { Unconscious = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { HasTwistOfFate = true }).Deferred);
        Check("ShouldStartBellTrip defers when AR is suppressed, inventory is full (<2), or failure cooldown is active",
            FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { AutoRetainerSuppressed = true }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { FreeInventorySlots = 1 }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { NowMs = 5_000, CooldownUntilMs = 10_000 }).Deferred
            && FateRetainerLogic.ShouldStartBellTrip(ReadyCtx() with { NowMs = 10_000, CooldownUntilMs = 10_000 }).ShouldStart);

        // Travel plan ordering & fallbacks.
        var autoPlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.Auto, lifestreamLoaded: true, mtrAvailable: true);
        Check("Auto destination tries Lifestream /li auto then Mapping the Realm nearest bell",
            autoPlan.SequenceEqual([BellTravelStep.Lifestream("auto"), BellTravelStep.Mtr()]));
        var homePlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.PersonalHome, lifestreamLoaded: true, mtrAvailable: true);
        Check("PersonalHome tries /li home, falls back to /li auto then MTR",
            homePlan.SequenceEqual([BellTravelStep.Lifestream("home"), BellTravelStep.Lifestream("auto"), BellTravelStep.Mtr()]));
        var innPlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.Inn, lifestreamLoaded: true, mtrAvailable: true);
        Check("Inn tries /li inn then MTR",
            innPlan.SequenceEqual([BellTravelStep.Lifestream("inn"), BellTravelStep.Mtr()]));
        var aptPlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.Apartment, lifestreamLoaded: true, mtrAvailable: true);
        Check("Apartment tries /li apt, /li inn, then MTR",
            aptPlan.SequenceEqual([BellTravelStep.Lifestream("apt"), BellTravelStep.Lifestream("inn"), BellTravelStep.Mtr()]));
        var fcPlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.FcEstate, lifestreamLoaded: true, mtrAvailable: true);
        Check("FC Estate tries /li fc, /li inn, then MTR",
            fcPlan.SequenceEqual([BellTravelStep.Lifestream("fc"), BellTravelStep.Lifestream("inn"), BellTravelStep.Mtr()]));
        var nearestPlan = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.NearestBell, lifestreamLoaded: true, mtrAvailable: true);
        Check("NearestBell tries MTR first, falls back to /li inn then /li auto",
            nearestPlan.SequenceEqual([BellTravelStep.Mtr(), BellTravelStep.Lifestream("inn"), BellTravelStep.Lifestream("auto")]));
        var lsOnly = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.NearestBell, lifestreamLoaded: true, mtrAvailable: false);
        Check("Without MTR, NearestBell falls back cleanly to Lifestream /li inn then /li auto",
            lsOnly.SequenceEqual([BellTravelStep.Lifestream("inn"), BellTravelStep.Lifestream("auto")]));
        var mtrOnly = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.Auto, lifestreamLoaded: false, mtrAvailable: true);
        Check("Without Lifestream, Auto still falls back cleanly to MTR",
            mtrOnly.SequenceEqual([BellTravelStep.Mtr()]));
        var neither = FateRetainerLogic.ResolveBellTravelPlan(RetainerBellDestination.Auto, lifestreamLoaded: false, mtrAvailable: false);
        Check("Without Lifestream or MTR, plan is empty", neither.Count == 0);

        // Bell object detection.
        Check("IsSummoningBellObject matches housing bell, city/inn bells, and exact name fallback",
            FateRetainerLogic.IsSummoningBellObject(196630u, "")
            && FateRetainerLogic.IsSummoningBellObject(2000401u, "")
            && FateRetainerLogic.IsSummoningBellObject(2000403u, "")
            && FateRetainerLogic.IsSummoningBellObject(2000441u, "")
            && FateRetainerLogic.IsSummoningBellObject(999999u, "Summoning Bell")
            && !FateRetainerLogic.IsSummoningBellObject(999999u, "Market Board"));

        // Wait state machine: multi-retainer happy path with 2 s inter-retainer throttle gap + postprocess + idle reset.
        var happy = new FateRetainerWaitState(startedAtMs: 1_000);
        Check("wait: stays waiting while AR is busy on retainer 1",
            happy.Step(1_200, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait);
        Check("wait: bridges 2 s throttle gap between retainers without exiting early",
            happy.Step(2_000, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && happy.Step(3_900, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait);
        Check("wait: resets settle timer if AR becomes busy again mid-settle",
            happy.Step(4_100, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && happy.Step(5_500, arBusy: true, retainersReady: false, occupiedBell: true, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && happy.Step(10_000, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && happy.Step(11_500, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && happy.Step(12_000, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.CompletedSuccess);

        // Wait state machine: user keeps RetainerList open after AR finishes -> 3.5 s settle window, even if last retainer filled bags.
        var stayOpen = new FateRetainerWaitState(startedAtMs: 1_000);
        stayOpen.Step(1_200, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20);
        Check("wait: when AR leaves RetainerList open with no retainers ready (even with 1 bag slot left), settles 3.5 s then completes",
            stayOpen.Step(5_000, arBusy: false, retainersReady: false, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 1).Action == RetainerWaitAction.Wait
            && stayOpen.Step(8_000, arBusy: false, retainersReady: false, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 1).Action == RetainerWaitAction.Wait
            && stayOpen.Step(8_500, arBusy: false, retainersReady: false, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 1).Action == RetainerWaitAction.CompletedSuccess);

        // Wait state machine: OpenBellBehaviorWithVentures = DoNothing -> sends /autoretainer e once at 1.5 s, then succeeds when AR starts.
        var manualStartOk = new FateRetainerWaitState(startedAtMs: 1_000);
        Check("wait: SendEnableCommand fires only while bell is open, then transitions cleanly to busy and success",
            manualStartOk.Step(2_500, arBusy: false, retainersReady: true, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && manualStartOk.Step(2_600, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.SendEnableCommand
            && manualStartOk.Step(3_000, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && manualStartOk.Step(6_000, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && manualStartOk.Step(8_000, arBusy: false, retainersReady: false, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.CompletedSuccess);

        // Wait state machine: AR never starts within 15 s -> aborts with cooldown.
        var manualStartFail = new FateRetainerWaitState(startedAtMs: 1_000);
        manualStartFail.Step(2_500, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20);
        Check("wait: aborts with cooldown if AR never starts within 15 s",
            manualStartFail.Step(16_000, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.AbortWithCooldown);

        // Wait state machine: bags fill mid-run -> immediate abort with cooldown.
        var fullBags = new FateRetainerWaitState(startedAtMs: 1_000);
        fullBags.Step(1_200, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 2);
        Check("wait: aborts with cooldown when inventory drops below 2 free slots while retainers still ready",
            fullBags.Step(5_000, arBusy: false, retainersReady: true, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 1).Action == RetainerWaitAction.AbortWithCooldown);

        // Wait state machine: bell closed early with retainers still ready (e.g. out of venture coins / ESC).
        var closedEarly = new FateRetainerWaitState(startedAtMs: 1_000);
        closedEarly.Step(1_200, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20);
        Check("wait: aborts with cooldown when bell closes while retainers remain ready",
            closedEarly.Step(5_000, arBusy: false, retainersReady: true, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && closedEarly.Step(8_500, arBusy: false, retainersReady: true, occupiedBell: false, retainerListOpen: false, freeInventorySlots: 20).Action == RetainerWaitAction.AbortWithCooldown);

        // Wait state machine: bell stays open but AR stalls idle for 15 s with retainers still ready.
        var openStall = new FateRetainerWaitState(startedAtMs: 1_000);
        openStall.Step(1_200, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20);
        Check("wait: aborts with cooldown if AR stays idle for 15 s in an open bell with retainers ready",
            openStall.Step(5_000, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && openStall.Step(19_999, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.Wait
            && openStall.Step(20_000, arBusy: false, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.AbortWithCooldown);

        // Wait state machine: hard 15-minute session cap (both busy and idle).
        var busyCap = new FateRetainerWaitState(startedAtMs: 1_000);
        Check("wait: enforces 15 min hard cap even if AR stays busy",
            busyCap.Step(1_000 + FateRetainerLogic.MaxBellSessionMs, arBusy: true, retainersReady: true, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.AbortWithCooldown);
        var idleCap = new FateRetainerWaitState(startedAtMs: 1_000);
        Check("wait: enforces 15 min hard cap while idle",
            idleCap.Step(1_000 + FateRetainerLogic.MaxBellSessionMs, arBusy: false, retainersReady: false, occupiedBell: true, retainerListOpen: true, freeInventorySlots: 20).Action == RetainerWaitAction.AbortWithCooldown);

        // Source contract checks: verified IPC channels and safe teardown/resume wiring.
        var arIpc = File.ReadAllText(FindSource(Path.Combine("Helpers", "IPC", "AutoRetainerIPC.cs"))).Replace("\r\n", "\n");
        var lsIpc = File.ReadAllText(FindSource(Path.Combine("Helpers", "IPC", "LifestreamIPC.cs"))).Replace("\r\n", "\n");
        var grind = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");
        Check("AutoRetainerIPC uses verified AutoRetainer.PluginState and suppression channel names",
            arIpc.Contains("AutoRetainer.PluginState.AreAnyRetainersAvailableForCurrentChara")
            && arIpc.Contains("AutoRetainer.PluginState.IsBusy")
            && arIpc.Contains("AutoRetainer.PluginState.GetInventoryFreeSlotCount")
            && arIpc.Contains("AutoRetainer.GetSuppressed"));
        Check("LifestreamIPC uses verified Lifestream.IsBusy, ExecuteCommand, and Abort channels",
            lsIpc.Contains("Lifestream.IsBusy")
            && lsIpc.Contains("Lifestream.ExecuteCommand")
            && lsIpc.Contains("Lifestream.Abort"));
        Check("FateGrind wires PauseForRetainers, airborne dismount, FateRetainerWaitState, RetainerList close, routable return guard, and no AbortAllTasks",
            grind.Contains("FateRetainerLogic.ShouldStartBellTrip(")
            && grind.Contains("FateZones.IsSwapTarget(Svc.ClientState.TerritoryType)")
            && grind.Contains("PauseForRetainers();")
            && grind.Contains("if (Svc.Condition[ConditionFlag.InFlight])")
            && grind.Contains("new FateRetainerWaitState(")
            && grind.Contains("CloseRetainerListAddon()")
            && grind.Contains("await ReturnToFateZone(returnTerritoryId)")
            && grind.Contains("IsBellInInteractRange(")
            && !grind.Contains("AbortAllTasks"));
    }

    private static void MtrStopToNavmeshHandoffTests() {
        Console.WriteLine("-- MTR stop-to-vnavmesh handoff race & silent-stop resilience (0.0.3.24) --");
        var taskBase = File.ReadAllText(FindSource(Path.Combine("Helpers", "TaskSystem", "TaskBase.cs"))).Replace("\r\n", "\n");
        var grind = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");

        // Regression (2027-01-02 Heritage Found 10:20:27 & 11:04:49):
        // MtrTravel stopped MTR with fire-and-forget mtr.Stop() and immediately returned MtrLeg.Stopped
        // on the same frame, so ActivateFate -> MoveTo called vnavmesh.SimpleMove.PathfindAndMoveTo while
        // MTR's TravelHost.IsPathing was still true (~12 ms before routeQueue.Release), causing
        // LegacyNavigationIpc.CanMove() to return false and killing FateGrind silently.
        Check("MtrTravel drains MTR stop completion via StopMtrAndDrain before returning Stopped",
            taskBase.Contains("StopMtrAndDrain(")
            && taskBase.Contains("mtr.StopAsync()")
            && taskBase.Contains("mtr.IsBackendPathing")
            && taskBase.Contains("FateNavCompat.ShouldContinueMtrStopDrain("));

        Check("TaskBase.MoveTo starts and resumes navmesh via guarded TryStartNavmeshMove and scopes IsNavmeshMoving",
            taskBase.Contains("TryStartNavmeshMove(")
            && taskBase.Contains("FateNavCompat.TryStartPathfindAsync(")
            && taskBase.Contains("protected bool IsNavmeshMoving")
            && taskBase.Contains("IsNavmeshMoving = true;")
            && !taskBase.Contains("ErrorIf(!Svc.Navmesh.PathfindAndMoveTo("));

        Check("TaskBase.Dismount catches NavmeshStartException so local descent start failure falls through to dismount loop",
            taskBase.Contains("catch (NavmeshStartException"));

        Check("FateGrind.MoveTracker suppresses stuck detection during MTR or pre-navmesh phases via ShouldSuppressMoveTrackerStuck",
            grind.Contains("FateNavCompat.ShouldSuppressMoveTrackerStuck(")
            && grind.Contains("progress.CheckStuck(Player.Position, IsNavmeshMoving)"));

        Check("FateGrind.ActivateFate re-validates fate/NPC after MoveTo, preserves cancellation, and checks GetFateById before .State",
            !grind.Contains("Error($\"Something weird happened with the activation npc")
            && grind.Contains("PublicEvent.GetFateById(liveFate.Id) is not { } refreshedFate")
            && grind.Contains("PublicEvent.GetFateById(refreshedFate.Id) is not { } current || current.State == FateState.Running")
            && grind.Contains("catch (OperationCanceledException)")
            && Regex.IsMatch(grind, @"catch \(Exception ex\)\s*\{\s*//[^\n]*\n\s*if \(PublicEvent\.GetFateById\(refreshedFate\.Id\) is not \{ \} current"));

        Check("FateGrind.Execute recovers from transient NavmeshStartException up to MaxConsecutiveNavStartFailures",
            grind.Contains("catch (NavmeshStartException")
            && grind.Contains("FateNavCompat.MaxConsecutiveNavStartFailures"));

        Check("FateGrind.Execute catch-all uses structured logging, prefixed chat error, and sets tweak.Running = false",
            grind.Contains("Svc.Log.Error(ex, \"{Message}\", msg);")
            && grind.Contains("IChatGuiExtensions.PrintError(Svc.Chat,")
            && !Regex.IsMatch(grind, @"Error\(\$""Error: \{ex\}""\);\s*tweak\.Running = false;"));

        // Behavioral tests for FateNavCompat MTR-stop drain, MoveTracker suppression & PathfindAndMoveTo handoff retries.
        Check("ShouldContinueMtrStopDrain waits while stopTask is pending or MTR IsPathing is true under 3s timeout",
            FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: true, mtrBackendPathing: true, elapsedMs: 0)
            && FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: true, mtrBackendPathing: false, elapsedMs: 12)
            && FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: false, mtrBackendPathing: true, elapsedMs: 12)
            && !FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: false, mtrBackendPathing: false, elapsedMs: 12)
            && !FateNavCompat.ShouldContinueMtrStopDrain(stopTaskPending: true, mtrBackendPathing: true, elapsedMs: FateNavCompat.MtrStopDrainTimeoutMs));

        Check("ShouldWaitBeforePathfindStart waits while MTR pathing or vnavmesh pathfinding is active, bounded at 3s",
            FateNavCompat.ShouldWaitBeforePathfindStart(mtrBackendPathing: true, pathfindingInProgress: false, elapsedMs: 0)
            && FateNavCompat.ShouldWaitBeforePathfindStart(mtrBackendPathing: false, pathfindingInProgress: true, elapsedMs: 500)
            && !FateNavCompat.ShouldWaitBeforePathfindStart(mtrBackendPathing: false, pathfindingInProgress: false, elapsedMs: 0)
            && !FateNavCompat.ShouldWaitBeforePathfindStart(mtrBackendPathing: true, pathfindingInProgress: true, elapsedMs: FateNavCompat.MtrStopDrainTimeoutMs));

        Check("ShouldSuppressMoveTrackerStuck stands down during MTR or pre-navmesh phases and engages during active navmesh travel",
            FateNavCompat.ShouldSuppressMoveTrackerStuck(mtrBusy: true, mtrBackendPathing: false, isNavmeshMoving: false)
            && FateNavCompat.ShouldSuppressMoveTrackerStuck(mtrBusy: false, mtrBackendPathing: true, isNavmeshMoving: true)
            && FateNavCompat.ShouldSuppressMoveTrackerStuck(mtrBusy: false, mtrBackendPathing: false, isNavmeshMoving: false)
            && !FateNavCompat.ShouldSuppressMoveTrackerStuck(mtrBusy: false, mtrBackendPathing: false, isNavmeshMoving: true));

        // Simulate the exact 12ms Heritage Found handoff race: MTR IsPathing stays true for 1 tick,
        // then PathfindAndMoveTo rejects once transiently, then succeeds on the next attempt.
        {
            var tick = 0;
            var startCalls = 0;
            var waits = 0;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => tick == 0,
                startPathfind: () => { startCalls++; return tick >= 2; },
                stopCondition: null,
                waitBeforeRetry: () => { waits++; tick++; return Task.CompletedTask; }).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync recovers when MTR clears on next tick and PathfindAndMoveTo succeeds on retry",
                res == FateNavCompat.NavStartResult.Started && startCalls == 2 && waits == 2);
        }

        // Immediate success on first attempt performs zero retry waits.
        {
            var waits = 0;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => false,
                startPathfind: () => true,
                stopCondition: null,
                waitBeforeRetry: () => { waits++; return Task.CompletedTask; }).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync returns Started with zero waits when unblocked",
                res == FateNavCompat.NavStartResult.Started && waits == 0);
        }

        // Stop condition already true on attempt 0 returns Stopped with zero start/wait calls.
        {
            var startCalls = 0;
            var waits = 0;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => false,
                startPathfind: () => { startCalls++; return true; },
                stopCondition: () => true,
                waitBeforeRetry: () => { waits++; return Task.CompletedTask; }).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync returns Stopped immediately when stopCondition is already true on attempt 0",
                res == FateNavCompat.NavStartResult.Stopped && startCalls == 0 && waits == 0);
        }

        // Stop condition firing mid-retry returns Stopped without exhausting retries.
        {
            var stopFired = false;
            var waits = 0;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => true,
                startPathfind: () => true,
                stopCondition: () => stopFired,
                waitBeforeRetry: () => { waits++; stopFired = true; return Task.CompletedTask; }).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync returns Stopped early when stopCondition becomes true during retry",
                res == FateNavCompat.NavStartResult.Stopped && waits == 1);
        }

        // Stop condition flipping to true during the final attempt's startPathfind() returns Stopped (not Exhausted).
        {
            var stopFired = false;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => false,
                startPathfind: () => { stopFired = true; return false; },
                stopCondition: () => stopFired,
                waitBeforeRetry: () => Task.CompletedTask,
                maxAttempts: 1).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync returns Stopped when stopCondition becomes true during the final startPathfind attempt",
                res == FateNavCompat.NavStartResult.Stopped);
        }

        // Permanently failing navigation returns Exhausted cleanly at PathfindStartMaxAttempts.
        {
            var startCalls = 0;
            var waits = 0;
            var res = FateNavCompat.TryStartPathfindAsync(
                isBlocked: () => false,
                startPathfind: () => { startCalls++; return false; },
                stopCondition: null,
                waitBeforeRetry: () => { waits++; return Task.CompletedTask; }).GetAwaiter().GetResult();
            Check("TryStartPathfindAsync returns Exhausted after PathfindStartMaxAttempts",
                res == FateNavCompat.NavStartResult.Exhausted
                && startCalls == FateNavCompat.PathfindStartMaxAttempts
                && waits == FateNavCompat.PathfindStartMaxAttempts - 1);
        }
    }

    private static void ChainFateFollowUpTests() {
        Console.WriteLine("-- chain FATE detection, curated table, filtering & watch state machine (0.0.3.24) --");

        // Dawntrail verified chains (distinct Location IDs previously missed by same-Location check).
        var dawntrailPairs = new (uint Prev, uint Next, string Name)[] {
            (1950, 1951, "Domo Arigato -> Mr. Roboto"),
            (1942, 1943, "It's Super Defective -> Running of the Katobleps"),
            (1914, 1915, "Plumbers Don't Fear Slimes -> Slime to Die"),
            (1917, 1918, "Scattered Memories -> Critical Corruption"),
            (1920, 1921, "Mascot March -> Mascot Mayhem"),
            (1867, 1868, "Serpentlord Stirs -> Speaks"),
            (1868, 1869, "Serpentlord Speaks -> Sires"),
            (1869, 1870, "Serpentlord Sires -> Suffers"),
            (1889, 1890, "Gust Stop Already -> Big Storm Coming"),
            (1891, 1892, "Salty Showdown -> A Valiant Duel"),
            (1895, 1896, "Could've Found Something Bigger -> La Selva se lo Llevo"),
            (1903, 1904, "Stabbing Gutward -> Trial by Firedance"),
            (1936, 1937, "Mole Patrol -> Borne on the Backs of Burrowers"),
            (1940, 1941, "Putting the Fun in Fungicide -> Caphunter, Mushroom Muncher"),
        };
        Check("KnownFollowUps covers all verified Dawntrail sequential chains",
            dawntrailPairs.All(p => FateChainLogic.GetExpectedFollowUpIds(p.Prev, 0).SequenceEqual([p.Next])));

        // Backward-RowId Shadowbringers chains & multi-step Endwalker chains.
        Check("KnownFollowUps handles backward-RowId ShB chains and EW sequential chains",
            FateChainLogic.GetExpectedFollowUpIds(1495, 0).SequenceEqual([1492u])
            && FateChainLogic.GetExpectedFollowUpIds(1492, 0).SequenceEqual([1494u])
            && FateChainLogic.GetExpectedFollowUpIds(1497, 0).SequenceEqual([1496u])
            && FateChainLogic.GetExpectedFollowUpIds(1783, 0).SequenceEqual([1784u])
            && FateChainLogic.GetExpectedFollowUpIds(1784, 0).SequenceEqual([1791u])
            && FateChainLogic.GetExpectedFollowUpIds(1791, 0).SequenceEqual([1792u])
            && FateChainLogic.GetExpectedFollowUpIds(1803, 0).SequenceEqual([1804u])
            && FateChainLogic.GetExpectedFollowUpIds(1804, 0).SequenceEqual([1805u])
            && FateChainLogic.GetExpectedFollowUpIds(1843, 0).SequenceEqual([1844u])
            && FateChainLogic.GetExpectedFollowUpIds(1772, 0).SequenceEqual([1779u]));

        // Branching chains return all valid immediate successors.
        Check("KnownFollowUps returns all branching follow-up IDs (Svara, Tojil)",
            FateChainLogic.GetExpectedFollowUpIds(502, 0).SequenceEqual([503u, 504u])
            && FateChainLogic.GetExpectedFollowUpIds(1446, 0).SequenceEqual([1448u, 1449u, 1528u, 1529u]));

        // 24-72h rare RNG world bosses and non-immediate cooldown chains must NEVER stall for 45s.
        uint[] rareBossPredecessors = [1921, 1870, 1844, 1779, 1463, 1431, 1109, 1110, 1111, 1514];
        uint[] rareBossIds = [1922, 1871, 1855, 1763, 1464, 1432, 1106, 1103, 1104, 1105, 506, 905];
        var allKnownSuccessors = FateChainLogic.KnownFollowUps.Values.SelectMany(x => x).ToHashSet();
        Check("KnownFollowUps omits 24-72h rare world-boss RNG spawns, their terminal precursors, and delayed cooldown chains",
            rareBossPredecessors.All(id => !FateChainLogic.KnownFollowUps.ContainsKey(id))
            && rareBossIds.All(id => !allKnownSuccessors.Contains(id)));

        // Legacy ARR-DT rows (<= CuratedMaxFateRowId) must NEVER fall through to same-Location collisions
        // (e.g. Tojil Eclipse 1450 -> duplicate 1530, ARR FATE 190 -> defunct seasonal row 649).
        var legacyCollisionCandidates = new FateChainLogic.FateSheetCandidate[] {
            new(RowId: 1530, Location: 7967775, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false),
            new(RowId: 649,  Location: 1234567, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false),
        };
        Check("Same-Location fallback is suppressed for curated ARR-DT RowIds (no Tojil 1450->1530 or ARR crossover stalls)",
            FateChainLogic.GetExpectedFollowUpIds(1450, 7967775, legacyCollisionCandidates).Count == 0
            && FateChainLogic.GetExpectedFollowUpIds(190, 1234567, legacyCollisionCandidates).Count == 0
            && FateChainLogic.GetExpectedFollowUpIds(FateChainLogic.CuratedMaxFateRowId, 7967775, [
                new(RowId: FateChainLogic.CuratedMaxFateRowId + 1, Location: 7967775, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false)
            ]).Count == 0);

        // Post-curated same-Location fallback for future 8.x+ chains: excludes Location==0, seasonal, SpecialFate/FateChain, EventFate/ConcertedWorks/Fete/Cosmic.
        var futureCandidates = new FateChainLogic.FateSheetCandidate[] {
            new(RowId: 2500, Location: 99999, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // same RowId -> skip
            new(RowId: 2501, Location: 99999, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: true,  MoonFaireEvent: false), // seasonal -> skip
            new(RowId: 2502, Location: 99999, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: true),  // seasonal -> skip
            new(RowId: 2503, Location: 99999, Rule: 1, FateChain: 5, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // FateChain world boss -> skip
            new(RowId: 2504, Location: 99999, Rule: 1, FateChain: 0, SpecialFate: true,  AdventEvent: false, MoonFaireEvent: false), // SpecialFate -> skip
            new(RowId: 2505, Location: 99999, Rule: 5, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // EventFate -> skip
            new(RowId: 2506, Location: 99999, Rule: 7, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // ConcertedWorks -> skip
            new(RowId: 2507, Location: 99999, Rule: 8, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // Firmament Fete -> skip
            new(RowId: 2508, Location: 99999, Rule: 9, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // Cosmic -> skip
            new(RowId: 2509, Location: 88888, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // different location -> skip
            new(RowId: 2510, Location: 99999, Rule: 1, FateChain: 0, SpecialFate: false, AdventEvent: false, MoonFaireEvent: false), // valid future chain!
        };
        Check("Post-curated same-Location fallback rejects Location==0, seasonal, SpecialFate/FateChain, Rules 5/7/8/9, and matches future chains",
            FateChainLogic.GetExpectedFollowUpIds(2500, 0, futureCandidates).Count == 0
            && FateChainLogic.GetExpectedFollowUpIds(2500, 99999, futureCandidates).SequenceEqual([2510u]));

        // Completion detection when CurrentFate jumps from <100% directly to null.
        // Small negative values (-1s..-3s) are normal server-despawn/clock-skew on timed-out FATEs and must return false!
        Check("ShouldTreatAsCompletedForChain distinguishes real completion from timer expiry and clock-skew negative times",
            FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: 500f, lastProgress: 92)
            && FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: 0.5f, lastProgress: 95)
            && FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: -1_800_000_000f, lastProgress: 0)
            && !FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: -1f, lastProgress: 40)
            && !FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: -2.5f, lastProgress: 80)
            && !FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: 1.5f, lastProgress: 60)
            && !FateChainLogic.ShouldTreatAsCompletedForChain(lastTimeRemainingSeconds: 0f, lastProgress: 80));

        // User eligibility pre-filter prevents stalling for excluded/blacklisted follow-ups.
        Check("HasEligibleFollowUp respects user rule/blacklist/level filters",
            FateChainLogic.HasEligibleFollowUp([1951u], id => id == 1951u)
            && !FateChainLogic.HasEligibleFollowUp([1937u], _ => false)
            && !FateChainLogic.HasEligibleFollowUp([], _ => true));

        // Watch state machine lifecycle: Idle -> Wait -> FollowUpSpawned -> Idle; and TimedOut at 45s.
        {
            var watch = new FateChainWatchState();
            Check("watch starts Idle", !watch.IsActive(1_000) && watch.Step(1_000, []).Action == ChainWatchAction.Idle);

            watch.Arm(completedFateId: 1950, expectedFollowUpIds: [1951u], nowMs: 10_000);
            var wait1 = watch.Step(25_000, activeEligibleFateIds: [1945u, 1948u]);
            Check("watch waits with accurate remaining ms while only unrelated FATEs are up",
                watch.IsActive(25_000)
                && wait1.Action == ChainWatchAction.Wait
                && wait1.RemainingMs == FateChainLogic.DefaultFollowUpWaitMs - 15_000);

            var spawned = watch.Step(32_000, activeEligibleFateIds: [1945u, 1951u]);
            Check("watch immediately returns FollowUpSpawned with spawned ID and clears state",
                spawned.Action == ChainWatchAction.FollowUpSpawned
                && spawned.SpawnedFollowUpId == 1951u
                && !watch.IsActive(32_000)
                && watch.Step(32_100, [1951u]).Action == ChainWatchAction.Idle);

            watch.Arm(completedFateId: 1914, expectedFollowUpIds: [1915u], nowMs: 100_000);
            Check("watch times out cleanly at DefaultFollowUpWaitMs (45s) and clears",
                watch.Step(144_999, []).Action == ChainWatchAction.Wait
                && watch.Step(145_000, []).Action == ChainWatchAction.TimedOut
                && !watch.IsActive(145_000));

            watch.Arm(completedFateId: 1914, expectedFollowUpIds: [], nowMs: 200_000);
            Check("watch stays Idle when armed with empty follow-up list", !watch.IsActive(200_000));
        }

        // Source-contract checks: FateGrind + FateExtensions wiring.
        var grind = File.ReadAllText(FindSource("FateGrind.cs")).Replace("\r\n", "\n");
        var fateExt = File.ReadAllText(FindSource(Path.Combine("Helpers", "Extensions", "Lumina", "FateExtensions.cs"))).Replace("\r\n", "\n");
        var idxTrack = grind.IndexOf("UpdateChainFateTracking();", StringComparison.Ordinal);
        var idxRetainer = grind.IndexOf("if (TryShouldStartRetainerTrip())", StringComparison.Ordinal);
        Check("FateGrind updates chain tracking BEFORE AutoRetainer bell check, clears stale watch on engage/duty, and preserves pending priority follow-ups",
            idxTrack > 0 && idxRetainer > idxTrack
            && grind.Contains("_chainWatch.IsActive(now) || PriorityFollowUpFateId is not null")
            && grind.Contains("FateChainLogic.ShouldTreatAsCompletedForChain(")
            && grind.Contains("TryArmFollowUpWatch(")
            && grind.Contains("PriorityFollowUpFateId is { } followUpId")
            && grind.Contains("PriorityFollowUpFateId is not null && NextFate?.Id == PriorityFollowUpFateId")
            && grind.Contains("PriorityFollowUpFateId is { } pendingFollowUpId")
            && !grind.Contains("else if (_chainWatch.CompletedFateId == current.Id)")
            && Regex.IsMatch(grind, @"private void PauseForDuty\(\)[\s\S]*?WaitForExpiryFateId = null;")
            && Regex.IsMatch(grind, @"case GrindState\.WaitingForFollowUp:\s*await NextFrame\(15\);"));
        Check("FateExtensions delegates follow-up lookup to FateChainLogic and guards CuratedMaxFateRowId",
            fateExt.Contains("FateChainLogic.KnownFollowUps")
            && fateExt.Contains("FateChainLogic.CuratedMaxFateRowId")
            && fateExt.Contains("FateChainLogic.GetExpectedFollowUpIds("));
    }

    private static string FindSource(string file) {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null) {
            var p = Path.Combine(dir.FullName, "src", "LazyFateAutomation", file);
            if (File.Exists(p)) return p;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(file);
    }
}
