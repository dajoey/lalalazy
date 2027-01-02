using System;
using System.Collections.Generic;
using System.Linq;

namespace LazyFateAutomation;

/// <summary>
/// Pure, Dalamud-free FATE chain lookup and follow-up watch state machine.
///
/// Why a curated table alongside the same-Location fallback:
/// - In FFXIV's Fate Excel sheet, >95% of real sequential chains use distinct Location (EventRange)
///   IDs even when Part 2 spawns on the exact same spot (e.g., Domo Arigato 1950 -> Mr. Roboto 1951,
///   It's Super Defective 1942 -> Running of the Katobleps 1943, Salty Showdown 1891 -> A Valiant Duel 1892,
///   Stabbing Gutward 1903 -> Trial by Firedance 1904, Serpentlord Stirs 1867 -> Speaks 1868 -> Sires 1869),
///   and several older chains even step backwards in RowId (e.g. Once Upon a Time 1495 -> Twice Upon a Time 1492).
/// - Conversely, 24-72 h rare world-boss FATEs (FATEChain != 0: Mascot Murder 1922, The Serpentlord Seethes 1871,
///   Omicron Recall: Killing Order 1855, Devout Pilgrims vs. Daivadipa 1763, A Finale Most Formidable 1464,
///   Archaeotania 1432, Foxy Lady 1106, Ixion 1103-1105, plus ARR/HW Behemoth 506 / Coeurlregina 905) are RNG
///   cooldown rolls rather than immediate follow-ups and are intentionally omitted so the bot never stalls on them.
/// - Same-Location fallback remains for future patch chains while filtering out Location == 0, seasonal
///   AdventEvent/MoonFaireEvent FATEs, SpecialFate/FATEChain world bosses, Firmament (Rule 7), and Cosmic (Rule 9).
/// </summary>
public static class FateChainLogic {
    /// <summary>Maximum time (ms) to wait at the chain site for the expected follow-up FATE to spawn.</summary>
    public const long DefaultFollowUpWaitMs = 45_000;

    /// <summary>Highest Fate Excel RowId audited into <see cref="KnownFollowUps"/> (through patch 7.4+ Dawntrail). Same-Location fallback only applies above this ID so legacy ARR–DT seasonal/duplicate Location collisions never cause false 45s waits.</summary>
    public const uint CuratedMaxFateRowId = 2110;

    /// <summary>Time-remaining threshold (seconds) below which a vanished, unfinished FATE is treated as timed out rather than completed.</summary>
    public const float TimeoutThresholdSeconds = 2f;

    /// <summary>Negative time-remaining threshold below which StartTimeEpoch is uninitialized (0 - UnixNow) rather than normal clock skew / server despawn latency on a timed-out FATE.</summary>
    public const float UninitializedTimeThresholdSeconds = -3600f;

    /// <summary>Progress threshold at or above which a vanished FATE is treated as completed even near 0s remaining.</summary>
    public const int NearCompleteProgress = 95;

    /// <summary>
    /// Minimal projection of a Lumina Fate sheet row for pure same-Location fallback resolution
    /// (compiled without Lumina/Dalamud dependencies in tests/LazyFateAutomation.Harness).
    /// </summary>
    public readonly record struct FateSheetCandidate(
        uint RowId,
        uint Location,
        byte Rule,
        uint FateChain,
        bool SpecialFate,
        bool AdventEvent,
        bool MoonFaireEvent);

    /// <summary>
    /// Verified guaranteed sequential overworld FATE chains (predecessor FateId -> successor FateId(s)),
    /// cross-checked against Console Games Wiki Semantic MediaWiki (Has next FATE / Has internal ID) and
    /// live Lumina Fate sheet rows (xivapi v2). Excludes 24-72 h rare world-boss RNG spawns and seasonal events.
    /// </summary>
    public static readonly IReadOnlyDictionary<uint, uint[]> KnownFollowUps = new Dictionary<uint, uint[]> {
        // ---- A Realm Reborn ----
        [158] = [168],           // The Negotiators -> Hide and Seek (South Shroud)
        [159] = [160],           // Breaching the Hive -> Clearing the Hive
        [160] = [161],           // Clearing the Hive -> Defending the Hive
        [161] = [162],           // Defending the Hive -> Keeping the Hive
        [168] = [164],           // Hide and Seek -> The Coeurl King
        [191] = [192],           // Attack on Highbridge: Prelude -> Act I (Eastern Thanalan)
        [192] = [193],           // Attack on Highbridge: Act I -> Act II
        [193] = [194],           // Attack on Highbridge: Act II -> Act III
        [233] = [238],           // The Boy Who Cried Jackal -> The Truth Is out There (Middle La Noscea)
        [264] = [265],           // Enter Beastman -> One Pickman Enters (Lower La Noscea)
        [451] = [452],           // Poor Maid's Mess -> Poor Maid's Mishap (Upper La Noscea)
        [452] = [453],           // Poor Maid's Mishap -> Poor Maid's Misfortune
        [456] = [419],           // Bump and Grind -> Adventures in Throat Slitting (Southern Thanalan)
        [501] = [502],           // Svara's Flight -> Svara's Fear (Coerthas Central Highlands)
        [502] = [503, 504],      // Svara's Fear -> Svara's Fall / Svara's Fury
        [568] = [569],           // Gauging North Tidegate -> Breaching North Tidegate (Western La Noscea)
        [570] = [571],           // Gauging South Tidegate -> Breaching South Tidegate
        [610] = [611],           // The Enemy of My Enemy -> The Enmity of My Enemy (East Shroud)
        [643] = [644],           // Dark Devices - The Plea -> The Bait (Northern Thanalan)
        [644] = [645],           // Dark Devices - The Bait -> The Switch
        [645] = [646],           // Dark Devices - The Switch -> The End

        // ---- Heavensward ----
        [736] = [737],           // Say it Tulihand -> Vouivre Believre (The Churning Mists)
        [740] = [741],           // How to Cane Your Dragon -> Aevis Has Left the Building
        [756] = [757],           // Metal Gears Rising -> Metal Gears Revengeance (The Dravanian Hinterlands)
        [757] = [758],           // Metal Gears Revengeance -> Metal Gears Revengeance 2
        [766] = [767],           // Pop Goes the Whizzle -> Revenge of the Vengeful Revengeance
        [767] = [756],           // Revenge of the Vengeful Revengeance -> Metal Gears Rising
        [791] = [792],           // Dawn of the Mylodons -> Don of the Mylodons (Coerthas Western Highlands)
        [809] = [810],           // Panic Rheum -> Sugar, Sugar
        [811] = [812],           // Unsilent Vigil -> Pico de Gallows
        [815] = [816],           // No Ifs, Ands, or Butts -> Null and Void
        [827] = [828],           // The Whole Truth -> Nothing but the Truth (The Dravanian Forelands)
        [840] = [841],           // Saved the Nests for Last -> One Turned Over the Cloudkin's Nest (The Sea of Clouds)
        [853] = [854],           // The Fugitive -> Zuns on the Run
        [861] = [862],           // Bismarcking Time -> Let There Be Acolytes
        [862] = [863],           // Let There Be Acolytes -> A Disturbing Lack of Faith
        [868] = [869],           // Darkscale Descendeth -> Darkscale Disappeareth (The Churning Mists)
        [869] = [870],           // Darkscale Disappeareth -> Darkscale Devoureth
        [870] = [871],           // Darkscale Devoureth -> Vedrfolnir Devoteth
        [889] = [890],           // Put the Knives Down -> Scared Sylla (Azys Lla)
        [902] = [903],           // Long Live the Coeurl -> Coeurls Chase Boys (The Dravanian Forelands)

        // ---- Stormblood ----
        // Freedom Flies (1110) / More to Offer (1111) -> Outfoxed (1109) omitted: requires both prereqs + 2h cooldown.
        [1112] = [1113],         // Showing the Recruits What For -> Officers (The Fringes)
        [1113] = [1114],         // Showing the Officers What For -> Commanders
        [1135] = [1139],         // Pop the Trunk -> Raisin' Hell
        [1159] = [1160],         // Bilge-hold Jin -> Days of Plunder (The Ruby Sea)
        [1160] = [1161],         // Days of Plunder -> Forever Younglier
        [1167] = [1168],         // Another One Bites the Dust -> Turtle Power
        [1173] = [1174],         // A New Leaf -> Salad Days (The Peaks)
        [1174] = [1175],         // Salad Days -> A Bone to Pick
        [1205] = [1194],         // Mouth for Water -> Rattle and Humbaba
        [1208] = [1209],         // A Tisket, a Tasket -> A Fish to Fry (Yanxia)
        [1209] = [1210],         // A Fish to Fry -> Falling Drown
        [1211] = [1212],         // Scared Straightheart -> Wolves of a Feather
        [1212] = [1213],         // Wolves of a Feather -> Goodwill Hunterling
        [1214] = [1215],         // Stay of Eggsecution -> Get Ready for a Nu Wave
        [1216] = [1217],         // Deep Red Sea -> To Catch a Weasel
        [1250] = [1251],         // A Good Day to Die -> Wooly Boys (The Azim Steppe)
        [1269] = [1270],         // They Shall Not Want -> A Walk Through the Valley
        [1291] = [1292],         // Enemy Territory -> One Bad Mother Chukwa (The Lochs)
        [1293] = [1298],         // Give Bees a Chance -> Fate No Morpho
        [1303] = [1304],         // Ancelot's Fear -> Ancelot's Folly
        [1304] = [1305],         // Ancelot's Folly -> Ancelot's Finale
        [1306] = [1307],         // The Dataqi Chronicles: Departures -> Distractions (The Azim Steppe)
        [1307] = [1308],         // Distractions -> Duty
        [1308] = [1309],         // Duty -> Deprivation
        [1309] = [1310],         // Deprivation -> Deterrence
        [1310] = [1311],         // Deterrence -> Desperation
        [1311] = [1312],         // Desperation -> Distress
        [1312] = [1313],         // Distress -> Displacement
        [1313] = [1315],         // Displacement -> Diplomacy
        [1315] = [1316],         // Diplomacy -> Decimation
        [1316] = [1318],         // Decimation -> Divergence
        [1318] = [1319],         // Divergence -> Declarations
        [1319] = [1320],         // Declarations -> Dominion

        // ---- Shadowbringers ----
        [1426] = [1427],         // Where Has the Dagon -> Ondo of Blood (The Tempest; Archaeotania 1432 omitted)
        [1427] = [1428],         // Ondo of Blood -> Lookin' Back on the Track
        [1428] = [1429],         // Lookin' Back on the Track -> Coral Support
        [1429] = [1430],         // Coral Support -> Low Coral Fiber
        [1430] = [1431],         // Low Coral Fiber -> Nothing Like a Trappin' Life
        [1441] = [1442],         // Barking Mad -> Creepy Crawlers (The Rak'tika Greatwood)
        [1442] = [1443],         // Creepy Crawlers -> Pluck of the Draw
        [1443] = [1444],         // Pluck of the Draw -> The End of the Sentry
        [1444] = [1445],         // The End of the Sentry -> Tojil War
        [1445] = [1446, 1447],   // Tojil War -> Tojil Annihilation
        [1446] = [1448, 1449, 1528, 1529], // Tojil Annihilation -> Tojil Carnage
        [1447] = [1448, 1449, 1528, 1529],
        [1448] = [1450, 1530],   // Tojil Carnage -> Tojil Eclipse
        [1449] = [1450, 1530],
        [1528] = [1450, 1530],
        [1529] = [1450, 1530],
        [1462] = [1463],         // Foes Most Formidable -> A Family Most Formidable (Kholusia; Finale 1464 omitted)
        [1477] = [1478],         // Ironbeard Builders - Rebuilt -> Resist (Kholusia)
        [1478] = [1479],         // Ironbeard Builders - Resist -> Revolt
        [1480] = [1481, 1531],   // Frog Standard -> Great Daens (Il Mheg)
        [1481] = [1482, 1532],   // Great Daens -> Fuath of Habit
        [1531] = [1482, 1532],
        [1482] = [1483, 1533],   // Fuath of Habit -> Back and Fuath
        [1532] = [1483, 1533],
        [1483] = [1484],         // Back and Fuath -> Brute Fuath
        [1533] = [1484],
        [1484] = [1485],         // Brute Fuath -> Breaking the Fuath Wall
        [1485] = [1486],         // Breaking the Fuath Wall -> Go Fuath a Conqueror
        [1486] = [1487],         // Go Fuath a Conqueror -> Fuath to Be Reckoned With
        [1495] = [1492],         // Once Upon a Time -> Twice Upon a Time (Il Mheg; note RowId steps backwards)
        [1492] = [1494],         // Twice Upon a Time -> Thrice Upon a Time
        [1497] = [1496],         // Creeping Nightshade -> Looming Nightshade (Lakeland; RowId steps backwards)
        [1496] = [1502],         // Looming Nightshade -> Subtle Nightshade
        [1500] = [1501],         // Pick-up Sticks -> Flowering Nightshade
        [1501] = [1502],         // Flowering Nightshade -> Subtle Nightshade
        [1502] = [1503],         // Subtle Nightshade -> Toxic Nightshade
        [1503] = [1504],         // Toxic Nightshade -> Deadly Nightshade
        [1509] = [1510],         // Behind Anemone Lines -> Calm a Chameleon
        [1511] = [1512],         // Scavengers Hunted -> Reptilian Roadblock (Amh Araeng)
        [1512] = [1513],         // Reptilian Roadblock -> Cactus Makes Perfect
        [1513] = [1514],         // Cactus Makes Perfect -> Theft from Above
        // Theft from Above (1514) -> Sand and Deliver (1515) omitted: spawns ~15m later across the zone.
        [1515] = [1516],         // Sand and Deliver -> This Time, It's Personal
        [1516] = [1517],         // This Time, It's Personal -> Armadillo Peccadillo
        [1517] = [1518],         // Armadillo Peccadillo -> The Elderblade

        // ---- Endwalker ----
        [1772] = [1779],         // Devout Pilgrims vs. the Jungle Lizards -> the Apalala (Thavnair; Daivadipa 1763 omitted)
        [1783] = [1784],         // Artificial Malevolence: 15 Minutes to Comply -> The Drone Army (Garlemald)
        [1784] = [1791],         // The Drone Army -> Unmanned Aerial Villains
        [1791] = [1792],         // Unmanned Aerial Villains -> Mighty Metatron
        [1803] = [1804],         // Lepus Lamentorum: Dynamite Disaster -> Cleaner Catastrophe (Mare Lamentorum)
        [1804] = [1805],         // Cleaner Catastrophe -> Crazy Contraption
        [1843] = [1844],         // Omicron Recall: Comms Expansion -> Secure Connection (Ultima Thule; Chi 1855 omitted)

        // ---- Dawntrail ----
        [1867] = [1868],         // The Serpentlord Stirs -> The Serpentlord Speaks (Shaaloani; Seethes 1871 omitted)
        [1868] = [1869],         // The Serpentlord Speaks -> The Serpentlord Sires
        [1869] = [1870],         // The Serpentlord Sires -> The Serpentlord Suffers
        [1889] = [1890],         // Gust Stop Already -> Big Storm Coming (Urqopacha)
        [1891] = [1892],         // Salty Showdown -> A Valiant Duel (Urqopacha)
        [1895] = [1896],         // Could've Found Something Bigger -> La Selva se lo Llevó (Yak T'el)
        [1903] = [1904],         // Stabbing Gutward -> Trial by Firedance (Yak T'el)
        [1914] = [1915],         // Plumbers Don't Fear Slimes -> Slime to Die (Living Memory)
        [1917] = [1918],         // Scattered Memories -> Critical Corruption (Living Memory)
        [1920] = [1921],         // Mascot March -> Mascot Mayhem (Living Memory; Mascot Murder 1922 omitted)
        [1936] = [1937],         // Mole Patrol -> Borne on the Backs of Burrowers (Kozama'uka)
        [1940] = [1941],         // Putting the Fun in Fungicide -> Caphunter, Mushroom Muncher (Kozama'uka)
        [1942] = [1943],         // It's Super Defective -> Running of the Katobleps (Heritage Found)
        [1950] = [1951],         // Domo Arigato -> Mr. Roboto (Heritage Found)
    };

    /// <summary>
    /// Resolves expected follow-up FATE IDs for a completed FATE.
    /// Uses <see cref="KnownFollowUps"/> first (which handles distinct-Location and backward-RowId chains
    /// while excluding 24-72 h rare world bosses), and falls back to filtered same-Location rows ONLY
    /// for post-curated future patch chains (<c>RowId &gt; CuratedMaxFateRowId</c>) so legacy ARR–DT
    /// seasonal/crossover and duplicate-variant Location collisions (e.g. Tojil Eclipse 1450/1530) never stall.
    /// </summary>
    public static IReadOnlyList<uint> GetExpectedFollowUpIds(
        uint completedFateId,
        uint completedLocation,
        IEnumerable<FateSheetCandidate>? sameLocationCandidates = null) {
        if (KnownFollowUps.TryGetValue(completedFateId, out var known))
            return known;

        if (completedFateId <= CuratedMaxFateRowId || completedLocation == 0 || sameLocationCandidates is null)
            return [];

        List<uint>? fallback = null;
        foreach (var row in sameLocationCandidates) {
            if (row.RowId <= completedFateId) continue;
            if (row.Location != completedLocation) continue;
            if (row.AdventEvent || row.MoonFaireEvent) continue;
            if (row.SpecialFate || row.FateChain != 0) continue;
            if (row.Rule is 5 or 7 or 8 or 9) continue; // EventFate / ConcertedWorks / Firmament Fete / Cosmic Exploration
            fallback ??= [];
            fallback.Add(row.RowId);
        }
        return fallback ?? (IReadOnlyList<uint>)[];
    }

    /// <summary>
    /// True when a FATE that just disappeared from the map should be treated as completed (not timed out).
    /// Handles the common FFXIV case where Progress jumps from &lt;100 directly to CurrentFate == null on the final kill,
    /// while rejecting timed-out FATEs whose TimeRemaining drifted slightly negative (-1s..-3s) from server despawn latency.
    /// </summary>
    public static bool ShouldTreatAsCompletedForChain(float lastTimeRemainingSeconds, int lastProgress) {
        if (lastProgress >= NearCompleteProgress)
            return true;
        return lastTimeRemainingSeconds > TimeoutThresholdSeconds
            || lastTimeRemainingSeconds < UninitializedTimeThresholdSeconds;
    }

    /// <summary>
    /// True when at least one expected follow-up FATE passes the user's eligibility filter
    /// (so we never stall 45s waiting for a Defend/Collect/blacklisted follow-up the bot would skip).
    /// </summary>
    public static bool HasEligibleFollowUp(IReadOnlyList<uint> expectedFollowUpIds, Func<uint, bool> isEligible)
        => expectedFollowUpIds.Count > 0 && expectedFollowUpIds.Any(isEligible);
}

public enum ChainWatchAction {
    Idle,
    Wait,
    FollowUpSpawned,
    TimedOut,
}

public readonly record struct ChainWatchStep(ChainWatchAction Action, uint? SpawnedFollowUpId = null, long RemainingMs = 0);

/// <summary>
/// Pure state machine tracking a post-FATE chain wait window so FateGrind stays on-site for expected
/// sequential follow-up FATEs and immediately prioritizes them when they spawn.
/// </summary>
public sealed class FateChainWatchState {
    public uint? CompletedFateId { get; private set; }
    public IReadOnlyList<uint> ExpectedFollowUpIds { get; private set; } = [];
    public long WatchUntilMs { get; private set; }

    public bool IsActive(long nowMs) => CompletedFateId is not null && nowMs < WatchUntilMs;

    public void Arm(uint completedFateId, IReadOnlyList<uint> expectedFollowUpIds, long nowMs, long waitLimitMs = FateChainLogic.DefaultFollowUpWaitMs) {
        if (expectedFollowUpIds.Count == 0 || waitLimitMs <= 0) {
            Clear();
            return;
        }
        CompletedFateId = completedFateId;
        ExpectedFollowUpIds = expectedFollowUpIds;
        WatchUntilMs = nowMs + waitLimitMs;
    }

    public void Clear() {
        CompletedFateId = null;
        ExpectedFollowUpIds = [];
        WatchUntilMs = 0;
    }

    public ChainWatchStep Step(long nowMs, IReadOnlyList<uint> activeEligibleFateIds) {
        if (CompletedFateId is null)
            return new(ChainWatchAction.Idle);

        for (var i = 0; i < ExpectedFollowUpIds.Count; i++) {
            var expectedId = ExpectedFollowUpIds[i];
            for (var j = 0; j < activeEligibleFateIds.Count; j++) {
                if (activeEligibleFateIds[j] == expectedId) {
                    Clear();
                    return new(ChainWatchAction.FollowUpSpawned, expectedId);
                }
            }
        }

        if (nowMs >= WatchUntilMs) {
            Clear();
            return new(ChainWatchAction.TimedOut);
        }

        return new(ChainWatchAction.Wait, RemainingMs: WatchUntilMs - nowMs);
    }
}
