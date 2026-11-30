using System;
using System.Collections.Generic;
using System.Linq;

namespace LazyHunt.Core;

public enum FilterMode
{
    /// <summary>Sonar's own A-rank report settings decide which marks count.</summary>
    FollowSonar = 0,

    /// <summary>The plugin's expansion checkboxes and world/data-center choice decide.</summary>
    ChooseHere = 1,
}

public enum HuntScope
{
    ThisWorld = 0,
    DataCenter = 1,
}

/// <summary>The settings the picker reads. A plain copy of the saved configuration.</summary>
public sealed record PickerSettings
{
    public FilterMode Mode { get; init; } = FilterMode.FollowSonar;

    /// <summary>Index 1..6 = A Realm Reborn .. Dawntrail. Index 0 (unknown) is never hunted in Choose-here mode.</summary>
    public bool[] Expansions { get; init; } = { false, true, true, true, true, true, true };

    public HuntScope Scope { get; init; } = HuntScope.DataCenter;

    /// <summary>A mark outside the current zone is skipped below this HP percent: it will be dead before arrival.</summary>
    public float MinHpToTravel { get; init; } = 30f;

    /// <summary>
    ///     Choose-here mode: a mark Sonar has not heard about for longer than this is treated as stale. Matches
    ///     Sonar's own default display time for A and S ranks (DisplayHuntUpdateTimer, 3600 s): an untouched
    ///     mark at 100% gets no updates, yet stays up. Follow-Sonar mode uses Sonar's own list, which already
    ///     applies Sonar's display timers, so it has no staleness check of its own.
    /// </summary>
    public double StaleAfterSeconds { get; init; } = 3600;
}

public enum MarkVerdict
{
    Next,
    Candidate,
    Dead,
    Stale,
    FilteredOut,
    OtherDataCenter,
    TooLow,
    Skipped,
}

public sealed record MarkRow(HuntMark Mark, MarkVerdict Verdict, int Distance);

/// <summary>
///     Decides which Sonar A rank to go after next. Pure: no Dalamud, no Sonar, no clock.
/// </summary>
public static class MarkPicker
{
    /// <summary>Travel distance class: 0 same zone and instance, 1 same zone other instance, 2 same world, 3 other world.</summary>
    public static int DistanceClass(HuntMark m, PlayerPlace p)
    {
        if (m.WorldId != p.WorldId)
            return 3;
        if (m.TerritoryId != p.TerritoryId)
            return 2;
        if (m.Instance != 0 && p.Instance != 0 && m.Instance != p.Instance)
            return 1;
        return 0;
    }

    public static MarkVerdict Judge(HuntMark m, PlayerPlace p, PickerSettings s, Func<uint, bool> sameDataCenter, ISet<string> skipped)
    {
        if (!m.Alive)
            return MarkVerdict.Dead;
        if (s.Mode == FilterMode.ChooseHere && m.LastSeenAgoSeconds > s.StaleAfterSeconds)
            return MarkVerdict.Stale;
        if (m.WorldId != p.WorldId && !sameDataCenter(m.WorldId))
            return MarkVerdict.OtherDataCenter;

        if (s.Mode == FilterMode.FollowSonar)
        {
            if (!m.SonarAllows)
                return MarkVerdict.FilteredOut;
        }
        else
        {
            var exp = m.Expansion;
            if (exp <= 0 || exp >= s.Expansions.Length || !s.Expansions[exp])
                return MarkVerdict.FilteredOut;
            if (s.Scope == HuntScope.ThisWorld && m.WorldId != p.WorldId)
                return MarkVerdict.FilteredOut;
        }

        if (skipped.Contains(m.Key))
            return MarkVerdict.Skipped;
        if (DistanceClass(m, p) >= 2 && m.HpPercent < s.MinHpToTravel)
            return MarkVerdict.TooLow;
        return MarkVerdict.Candidate;
    }

    /// <summary>
    ///     Every mark with its verdict, best candidate first and marked <see cref="MarkVerdict.Next" />.
    ///     Order among candidates: closest travel class, then most HP left (most time to arrive), then key.
    /// </summary>
    public static List<MarkRow> Rank(IEnumerable<HuntMark> marks, PlayerPlace p, PickerSettings s, Func<uint, bool> sameDataCenter, ISet<string> skipped)
    {
        var rows = marks
            .Select(m => new MarkRow(m, Judge(m, p, s, sameDataCenter, skipped), DistanceClass(m, p)))
            .OrderBy(r => r.Verdict == MarkVerdict.Candidate ? 0 : 1)
            .ThenBy(r => r.Distance)
            .ThenByDescending(r => r.Mark.HpPercent)
            .ThenBy(r => r.Mark.Key, StringComparer.Ordinal)
            .ToList();
        if (rows.Count > 0 && rows[0].Verdict == MarkVerdict.Candidate)
            rows[0] = rows[0] with { Verdict = MarkVerdict.Next };
        return rows;
    }

    public static HuntMark? PickNext(IEnumerable<HuntMark> marks, PlayerPlace p, PickerSettings s, Func<uint, bool> sameDataCenter, ISet<string> skipped)
    {
        var rows = Rank(marks, p, s, sameDataCenter, skipped);
        return rows.Count > 0 && rows[0].Verdict == MarkVerdict.Next ? rows[0].Mark : null;
    }

    public static string Describe(MarkVerdict v) => v switch
    {
        MarkVerdict.Next => "Next",
        MarkVerdict.Candidate => "Queued",
        MarkVerdict.Dead => "Dead",
        MarkVerdict.Stale => "No recent report",
        MarkVerdict.FilteredOut => "Filtered out",
        MarkVerdict.OtherDataCenter => "Other data center",
        MarkVerdict.TooLow => "Too low to reach",
        MarkVerdict.Skipped => "Skipped for now",
        _ => v.ToString(),
    };
}
