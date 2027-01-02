// Fork (Fight Brain 1a): the forecast's data model and its pure merge/drop rules.
// Deliberately free of Dalamud and ECommons types so the offline harness
// (tests/GluttonyCombo.FightBrainHarness) compiles THIS file and asserts the
// exact semantics that ship — the Fight Brain rules:
// duplicate entries for the same hit within 3 s merge and the most specific
// source sets the time; anything 3 s overdue is dropped.

namespace GluttonyCombo.AutoRotation;

using System;
using System.Collections.Generic;

/// <summary> One forecast hit: what will land, when, and where the answer came from. </summary>
/// <param name="Kind">Raidwide, tankbuster, knockback, or a named enemy cast.</param>
/// <param name="AtMs">Unix milliseconds of the moment the hit lands.</param>
/// <param name="Source">Where the entry came from, for the log: timeline, hints, or the cast's action name.</param>
/// <param name="Specificity">Which source wins a merge: 0 most specific (a named cast), 1 a typed hint, 2 a timeline state hint.</param>
/// <param name="SourceId">The action id when the entry came from a cast scan, else 0.</param>
internal readonly record struct FightBrainHit(
    FightBrainHitKind Kind,
    long AtMs,
    string Source,
    int Specificity,
    uint SourceId = 0)
{
    /// <summary> Entries nearer than this to each other describe the same hit and merge. </summary>
    internal const long MergeWindowMs = 3000;

    /// <summary> An entry this far past its time (and still unread) is untrustworthy and dropped. </summary>
    internal const long OverdueMs = 3000;

    /// <summary> How far past its moment an entry may be and still render on the strip: the strip is stricter than the drop rule. </summary>
    internal const long StripGraceMs = 1000;

    internal string Countdown(long nowMs) => $"{(AtMs - nowMs) / 1000.0:F1}s";
}

internal enum FightBrainHitKind
{
    Raidwide,
    Tankbuster,
    Knockback,
    CastHit,
    Downtime,
}

internal static class FightBrainForecastCore
{
    /// <summary>
    ///     The forecast-aware cast gate, shadow (page: a hard cast cannot start when its end, plus
    ///     0.5 s, comes after the moment the player must move): <paramref name="standingInZone"/>
    ///     says the danger zone under the player is already drawn over the player, <paramref name="zoneIn"/>
    ///     is its activation in seconds, <paramref name="castEndIn"/> is cast end + the gate's 0.5 s,
    ///     and <paramref name="walkOut"/> is the time to step clear.
    /// </summary>
    internal static bool WouldBlockCast(double castEndIn, double zoneIn, bool standingInZone, double walkOut) =>
        standingInZone && zoneIn > 0 && castEndIn > zoneIn - walkOut;

    /// <summary>
    ///     The merged forecast: <paramref name="incoming"/> folded into <paramref name="current"/>,
    ///     newest first. Two entries of the same kind within <see cref="FightBrainHit.MergeWindowMs"/>
    ///     are one hit; the more specific source keeps (and re-times) the entry, a cast hint always
    ///     beats a timeline guess. Entries more than <see cref="FightBrainHit.OverdueMs"/> past their
    ///     time are dropped. The list is capped to <paramref name="cap"/> nearest hits.
    /// </summary>
    internal static List<FightBrainHit> Merge(
        IReadOnlyList<FightBrainHit> current, IReadOnlyList<FightBrainHit> incoming, long nowMs, int cap = 12)
    {
        List<FightBrainHit> all = [.. current, .. incoming];
        all.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));
        List<FightBrainHit> merged = [];
        foreach (var hit in all)
        {
            if (hit.AtMs < nowMs - FightBrainHit.OverdueMs)
                continue;
            var twin = merged.FindIndex(m => m.Kind == hit.Kind
                                             && Math.Abs(m.AtMs - hit.AtMs) <= FightBrainHit.MergeWindowMs);
            if (twin >= 0)
            {
                if (hit.Specificity < merged[twin].Specificity)
                    merged[twin] = hit;
                continue;
            }
            merged.Add(hit);
        }
        if (merged.Count > cap)
            merged.RemoveRange(cap, merged.Count - cap);
        return merged;
    }

    /// <summary>
    ///     The strip's view of a kept forecast: entries still ahead of <paramref name="nowMs"/>
    ///     (up to <see cref="FightBrainHit.StripGraceMs"/> of grace), nearest first, capped to
    ///     <paramref name="cap"/> entries with their countdowns in seconds. An entry whose moment
    ///     has passed is not a forecast and must not render. Pure; harness-tested.
    /// </summary>
    internal static List<(FightBrainHit Hit, double Seconds)> Strip(
        IReadOnlyList<FightBrainHit> hits, long nowMs, int cap = 6)
    {
        List<(FightBrainHit Hit, double Seconds)> entries = [];
        foreach (var hit in hits)
        {
            if (hit.AtMs < nowMs - FightBrainHit.StripGraceMs)
                continue;
            entries.Add((hit, (hit.AtMs - nowMs) / 1000.0));
        }

        entries.Sort(static (a, b) => a.Hit.AtMs.CompareTo(b.Hit.AtMs));
        if (entries.Count > cap)
            entries.RemoveRange(cap, entries.Count - cap);
        return entries;
    }
}

/// <summary>
///     Tracks active status ids per party member keyed by stable <c>GameObjectId</c> so
///     <see cref="FightBrainParty"/> logs each watched mitigation once on gain, re-logs after
///     it drops and is reapplied, and forgets departed members without wiping active ones.
/// </summary>
internal sealed class FightBrainPartyTracker
{
    private readonly Dictionary<ulong, HashSet<uint>> _seen = new();
    private readonly HashSet<ulong> _active = new();

    internal int TrackedMemberCount => _seen.Count;

    internal void BeginTick() => _active.Clear();

    internal List<uint> DiffMember(ulong objectId, IReadOnlySet<uint> currentStatusIds)
    {
        _active.Add(objectId);
        if (!_seen.TryGetValue(objectId, out var known))
            _seen[objectId] = known = new HashSet<uint>();

        List<uint> gained = [];
        foreach (var id in currentStatusIds)
        {
            if (id == 0)
                continue;
            if (known.Add(id))
                gained.Add(id);
        }

        known.RemoveWhere(id => !currentStatusIds.Contains(id));
        return gained;
    }

    internal void EndTick()
    {
        if (_seen.Count == _active.Count)
        {
            var allActive = true;
            foreach (var k in _seen.Keys)
            {
                if (!_active.Contains(k))
                {
                    allActive = false;
                    break;
                }
            }
            if (allActive)
                return;
        }

        List<ulong> gone = [];
        foreach (var k in _seen.Keys)
            if (!_active.Contains(k))
                gone.Add(k);
        foreach (var k in gone)
            _seen.Remove(k);
    }
}
