using LazyFateAutomation.Helpers.Utils;

namespace LazyFateAutomation;

/// <summary>
///     Pure zone classification + currency mapping, derived from the game sheets so the pools extend
///     to future zones without per-zone code. No Dalamud references: the offline test harness
///     compiles this file and asserts it against real TerritoryType/Aetheryte fixtures.
///
///     Evidence (xivapi v2, 2026-10-05, see task tasks-20261005-lazyfate-all-zones-filters-currency-ui-01):
///     - 47 territories have FATEs: IsInUse && Mount && !IsPvpZone && TerritoryIntendedUse == 1 (Overworld),
///       grouped ARR 17 / HW 6 / SB 6 / ShB 6 / EW 6 / DT 6.
///     - 46/47 have a primary aetheryte (IsAetheryte && !Invisible); The Dravanian Hinterlands (399) is
///       aethernet-only (reachable on foot from Idyllshire), so zone swaps cannot teleport into it.
///     - Bozja (41/48), Eureka (41), Occult Crescent (61), Cosmic Exploration (60) and The Diadem have
///       NO aetheryte rows at all and are not Overworld; TeleportTo cannot route there.
///     - Bicolor Gemstones are the Shared FATE currency introduced in Shadowbringers ("Each FATE completed
///       with a Gold Medal rating will reward Bicolor Gemstones ... 16 Dawntrail / 14 Endwalker /
///       12 Shadowbringers zones", consolegameswiki Bicolor_Gemstone) => ExVersion >= 3.
///       Grand Company seals: FATEs in ARR/HW/SB zones => ExVersion <= 2.
/// </summary>
public static class FateZoneLogic {
    // TerritoryIntendedUse sheet row ids == FFXIVClientStructs FFXIV.Client.Enums.TerritoryIntendedUse values.
    public const uint UseTown = 0;
    public const uint UseOverworld = 1;
    public const uint UseEureka = 41;
    public const uint UseDiadem = 47;
    public const uint UseBozja = 48;
    public const uint UseCosmicExploration = 60;
    public const uint UseOccultCrescent = 61;

    public enum ZoneClass {
        NotAFateZone, // towns, instances, pvp, unused
        FateZone, // overworld FATE zone with a teleport aetheryte
        NoTeleportFateZone, // overworld FATE zone with no in-zone aetheryte (e.g. Dravanian Hinterlands)
        ForayZone, // Bozja/Eureka/Occult Crescent/Cosmic Exploration: no aetheryte teleport target
    }

    /// <summary>Classifies one TerritoryType row from the columns the zone rules depend on.</summary>
    public static ZoneClass ClassifyZone(bool isInUse, bool mount, bool isPvpZone, uint intendedUse, bool hasPrimaryAetheryte) {
        if (!isInUse || !mount || isPvpZone) return ZoneClass.NotAFateZone;
        return intendedUse switch {
            UseOverworld => hasPrimaryAetheryte ? ZoneClass.FateZone : ZoneClass.NoTeleportFateZone,
            UseEureka or UseDiadem or UseBozja or UseCosmicExploration or UseOccultCrescent => ZoneClass.ForayZone,
            _ => ZoneClass.NotAFateZone,
        };
    }

    /// <summary>
    ///     Currency rewarded by FATEs in a zone; null when the zone class carries no standard currency
    ///     (NoTeleportFateZone cannot be swapped into; ForayZone fates reward no standard currency).
    /// </summary>
    public static FateCurrency? ZoneCurrency(uint exVersion, ZoneClass zoneClass, bool mtrAvailable = false) {
        if (!IsSwapTarget(zoneClass, mtrAvailable)) return null;
        return exVersion >= 3 ? FateCurrency.BicolorGemstones : FateCurrency.CompanySeals;
    }

    /// <summary>
    ///     Whether automatic zone swaps may pick a zone of this class. A FateZone always can (aetheryte
    ///     teleport). A NoTeleportFateZone (The Dravanian Hinterlands) can only be entered on a route
    ///     Mapping the Realm plans through a neighbouring zone, so it is a swap target ONLY while MTR is
    ///     loaded and enabled; without it it stays excluded exactly as before. Foray zones never are.
    /// </summary>
    public static bool IsSwapTarget(ZoneClass zoneClass, bool mtrAvailable)
        => zoneClass == ZoneClass.FateZone || (zoneClass == ZoneClass.NoTeleportFateZone && mtrAvailable);

    /// <summary>How a cross-zone leg (zone swap, return after a revive) travels.</summary>
    public enum CrossZoneRoute {
        Mtr,      // Mapping the Realm plans and drives the whole route
        Teleport, // the legacy aetheryte teleport (MTR absent, off, or it just failed)
        Skip,     // no way in: MTR is out and the zone has no teleport aetheryte; do not call TeleportTo (it would stop the task)
    }

    /// <summary>
    ///     MTR first when it is available; otherwise (or after MTR failed: pass <c>false</c>) the aetheryte
    ///     teleport, which is today's behaviour untouched; a zone with no teleport aetheryte and no MTR is skipped.
    /// </summary>
    public static CrossZoneRoute ChooseCrossZoneRoute(bool mtrAvailable, bool canTeleportInto)
        => mtrAvailable ? CrossZoneRoute.Mtr
            : canTeleportInto ? CrossZoneRoute.Teleport
            : CrossZoneRoute.Skip;

    /// <summary>
    ///     A long same-zone leg (MoveTo's allowTeleportIfFaster) goes to MTR's shortest-route planner only when the
    ///     caller allows teleports (no Twist of Fate, not waiting on a collect reward), the leg is long enough that
    ///     the aetheryte rule would have teleported, and MTR is available. Anything shorter stays on vnavmesh so
    ///     MTR's planning pause is never paid for a short hop.
    /// </summary>
    public static bool RouteFarLegViaMtr(bool allowTeleportIfFaster, bool teleportRuleSaysFar, bool mtrAvailable)
        => allowTeleportIfFaster && teleportRuleSaysFar && mtrAvailable;
}

/// <summary>
///     Pure FATE eligibility decision, extracted from FateToolKit.FateConditions so the FATE-type
///     filter and the level rule are asserted offline against the same code the game runs.
///     No Dalamud references.
///
///     Level rule (0.0.3.10): a FATE whose level is above the player's is never eligible. Level sync
///     only works downwards ("Level Sync only works downwards, when the character is higher than that
///     of the duty. Level Sync does not increase the level of characters that are too low to enter",
///     consolegameswiki Level Sync, fetched 2026-10-31), so the automation cannot contribute to a
///     higher-level FATE and walking to it is a wasted trip. FATEs at or below the player's level are
///     untouched: syncing down to them is what the sync exists for. Both levels default to 0 = unknown
///     (the game reports 0 for FATEs without a level row and the player object is absent while
///     zoning), and an unknown side leaves the rule inert so behavior is unchanged there.
/// </summary>
public static class FateEligibility {
    public static bool IsEligible(
        int duration, int maxDuration,
        int progress, int maxProgress,
        float timeRemaining, int minTimeRemaining,
        bool blacklisted, bool isPending,
        FateRule rule, IReadOnlySet<FateRule> excludedRules,
        int fateLevel = 0, int playerLevel = 0
    )
        => duration <= maxDuration
        && progress <= maxProgress
        && (timeRemaining < 0 || timeRemaining > minTimeRemaining)
        && !blacklisted
        && !isPending
        && !excludedRules.Contains(rule)
        && (playerLevel <= 0 || fateLevel <= 0 || fateLevel <= playerLevel);

    public static void AppendFailedConditions(
        List<string> failed,
        int duration, int maxDuration,
        int progress, int maxProgress,
        float timeRemaining, int minTimeRemaining,
        bool blacklisted, bool isPending,
        FateRule rule, IReadOnlySet<FateRule> excludedRules,
        int fateLevel = 0, int playerLevel = 0
    ) {
        if (duration > maxDuration)
            failed.Add($"Duration {duration}s > MaxDuration {maxDuration}s");

        if (progress > maxProgress)
            failed.Add($"Progress {progress}% > MaxProgress {maxProgress}%");

        if (timeRemaining >= 0 && timeRemaining <= minTimeRemaining)
            failed.Add($"TimeRemaining {timeRemaining:F0}s <= MinTimeRemaining {minTimeRemaining}s");

        if (blacklisted)
            failed.Add("Blacklisted");

        if (isPending)
            failed.Add("Pending (not yet active / not on map)");

        if (excludedRules.Contains(rule))
            failed.Add($"{rule} FATEs are excluded in settings");

        if (playerLevel > 0 && fateLevel > 0 && fateLevel > playerLevel)
            failed.Add($"FATE level {fateLevel} is above your level {playerLevel}");
    }
}

/// <summary>What the zone swap does while a currency focus steers the pool.</summary>
public enum FocusSwapAction {
    RotateInPool, // swap to the next zone of the focused pool
    LeavePool, // the pool yielded nothing: continue normally (achievement-guided / same-expansion swap)
    IdleAndWait, // the pool yielded nothing: stay put and wait for focused-currency FATEs
}

/// <summary>
///     Pure currency-focus swap decision, extracted from FateGrind.HandleNoFates so the
///     CurrencyFocusFallback behavior is asserted offline against the same code the game runs.
///     No Dalamud references.
///
///     "None is up" means every zone of the effective focused pool has been visited since the last
///     FATE the automation ran, and none had a FATE to start — a full lap of the pool. Only then
///     does the fallback setting apply: NormalSelection leaves the pool for the usual swap chain
///     (achievement-guided / random same-expansion), Idle stays put and waits. While the pool still
///     offers an unvisited zone, rotation continues inside it. When a grind mode supplies its own
///     zone list, or the focus has no zones, the focus is not steering and the caller's normal
///     chain decides.
/// </summary>
public static class FateFocusSwap {
    public static FocusSwapAction Decide(
        bool focusSteersPool,
        bool effectivePoolHasZones,
        bool poolExhausted,
        CurrencyFocusFallback fallback
    )
        => !focusSteersPool || (effectivePoolHasZones && !poolExhausted)
            ? FocusSwapAction.RotateInPool // pool still steering and not exhausted: keep rotating inside it
            : fallback == CurrencyFocusFallback.Idle
                ? FocusSwapAction.IdleAndWait // full lap found nothing: stay put for focused FATEs
                : FocusSwapAction.LeavePool; // full lap found nothing: behave as if no focus was set
}
