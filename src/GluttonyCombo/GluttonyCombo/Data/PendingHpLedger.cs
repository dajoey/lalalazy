using System;
using System.Collections.Generic;

namespace GluttonyCombo.Data;

/// <summary>
///     One hit or heal seen on the wire whose HP change the game has not applied yet.
///     <paramref name="addedAtMs"/> is <see cref="Environment.TickCount64"/> when it was recorded; it is required
///     because an entry without it would be pruned on the next tick.
/// </summary>
public record struct PendingHPChange(ulong gameObjectId, int value, bool positiveChange, long addedAtMs, uint globalSequence = 0);

/// <summary>
///     The pure half of the predicted-HP tracker (<see cref="SimpleTargetState"/>), with no Dalamud
///     or game types, so <c>tests/GluttonyCombo.PendingHpHarness</c> runs the exact code that ships.
///     Predicted HP = the game's current HP plus every in-flight change on that object. The
///     auto-rotation's enemy filter (<c>DPSTargeting.Query</c>) drops an enemy whose predicted HP is 0,
///     so an entry that is never cleared keeps subtracting damage the game has already applied.
/// </summary>
internal static class PendingHpLedger
{
    /// <summary>
    ///     An entry stops counting this long after it was recorded, whether or not the packet that
    ///     resolves it was recognised. In-flight damage lands well inside this window; the existing
    ///     unresolved-heal timeout uses the same 1.5 s.
    /// </summary>
    public const long MaxAgeMs = 1500;

    /// <summary> Removes every entry recorded <see cref="MaxAgeMs"/> or more before <paramref name="nowMs"/>. Returns how many went. </summary>
    public static int Prune(List<PendingHPChange> pending, long nowMs) =>
        pending.RemoveAll(x => nowMs - x.addedAtMs >= MaxAgeMs);

    /// <summary> The game's current HP plus the in-flight changes on <paramref name="gameObjectId"/>, clamped to 0..max. </summary>
    public static uint PredictedHp(IReadOnlyList<PendingHPChange> pending, ulong gameObjectId, long currentHp, long maxHp)
    {
        long delta = 0;
        for (var i = 0; i < pending.Count; i++)
        {
            var x = pending[i];
            if (x.gameObjectId == gameObjectId)
                delta += x.positiveChange ? x.value : -(long)x.value;
        }

        return (uint)Math.Clamp(currentHp + delta, 0L, Math.Max(0L, maxHp));
    }
}
