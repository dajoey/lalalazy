using System;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Exercises by tests/LazyMarketCompanion.Harness (case 127).
//
// After "Have Retainer Sell Items" vendoring, closing the retainer bell menu surfaces a
// SelectYesno: "Your retainer will be unable to process item buyback requests once recalled.
// Are you sure you wish to proceed?" Yes leaves and abandons the buyback list; No / ESC
// returns to the menu. AutoRetainer names the same gate WillBeUnableToProcessBuyback /
// ConfirmCantBuyback. Without handling it, CloseRetainer completes (or stalls) while the
// confirm stays up and the automarket chain cannot leave the retainer cleanly.
//
// Safeguards pinned here:
//   * Match ONLY this buyback-abandon confirm (distinctive prompt text), never any other
//     SelectYesno and never a Shop / Buy Back purchase UI.
//   * ConfirmLeave answers Yes (0.2.8.30, design §7): the same answer AutoRetainer gives after its
//     own session. What gets vendored is guarded upstream, by the bounded junk path. There is no
//     path that opens buyback or re-purchases vendored stock.

/// <summary>What CloseRetainer should do when a SelectYesno may be on screen.</summary>
public enum BuybackConfirmDecision
{
  /// <summary>No SelectYesno text to judge - continue closing the bell menu.</summary>
  None,
  /// <summary>The buyback confirm - click Yes and leave the retainer.</summary>
  ConfirmLeave,
  /// <summary>Some other SelectYesno - do not click; leave it alone.</summary>
  IgnoreOther,
}

/// <summary>
/// Matches the post-vendoring retainer leave confirm. Kept Dalamud-free so the harness can
/// pin the text match and the "never generic dismiss / never buyback-accept" rules.
/// </summary>
public static class BuybackConfirmGate
{
  /// <summary>
  /// Distinctive English substring of the live SelectYesno prompt (Addon sheet text; OCR'd
  /// from the in-game dialog and corroborated by AutoRetainer's WillBeUnableToProcessBuyback
  /// naming). Matching requires this phrase so a generic YesAlready-style dismiss is impossible
  /// through this gate.
  /// </summary>
  public const string PromptMarker = "unable to process item buyback";

  /// <summary>
  /// Decides whether a SelectYesno prompt is the retainer buyback-abandon confirm.
  /// Null/empty text is <see cref="BuybackConfirmDecision.None"/> (addon not readable yet).
  /// <para><paramref name="sheetText"/> (0.2.8.31) is the client's own text for this confirm,
  /// retainer-call sheet custom/000/CmnDefRetainerCall_00010 row 215 (ASK_RETURN_WITH_BUYBACK),
  /// read by CloseRetainer. It matches when it equals the prompt after removing ALL whitespace
  /// from both sides (full equality, ordinal, never a substring), which covers the line-break and
  /// no-break-space differences between languages. The English phrase rule below applies whatever
  /// the sheet says, so a moved or wrong row cannot break English clients.</para>
  /// </summary>
  public static BuybackConfirmDecision Decide(string? promptText, string? sheetText = null)
  {
    if (string.IsNullOrWhiteSpace(promptText))
      return BuybackConfirmDecision.None;

    // Rule 1 (0.2.8.31, design §7): the client's own sheet text for this confirm, in any language.
    if (!string.IsNullOrWhiteSpace(sheetText) && EqualIgnoringWhitespace(promptText, sheetText))
      return BuybackConfirmDecision.ConfirmLeave;

    // Rule 2 (0.2.8.30, unchanged): the distinctive English phrase. Matching requires this phrase
    // so a generic YesAlready-style dismiss stays impossible through this gate.
    var normalized = promptText.Replace('\n', ' ').Trim();
    if (normalized.IndexOf(PromptMarker, StringComparison.OrdinalIgnoreCase) >= 0)
      return BuybackConfirmDecision.ConfirmLeave;
    return BuybackConfirmDecision.IgnoreOther;
  }

  /// <summary>
  /// Ordinal equality after removing every whitespace character (char.IsWhiteSpace, so line
  /// breaks and the no-break space count) from both sides. Full equality, never "contains".
  /// </summary>
  private static bool EqualIgnoringWhitespace(string left, string right)
  {
    int i = 0, j = 0;
    while (i < left.Length)
    {
      if (char.IsWhiteSpace(left[i]))
      {
        i++;
        continue;
      }
      while (j < right.Length && char.IsWhiteSpace(right[j])) j++;
      if (j >= right.Length || left[i] != right[j])
        return false;
      i++;
      j++;
    }
    while (j < right.Length && char.IsWhiteSpace(right[j])) j++;
    return j >= right.Length;
  }

  /// <summary>
  /// True only for the buyback-abandon confirm. Negative control for the harness: shop
  /// "Buy Back" labels and unrelated yes/no prompts must never pass.
  /// </summary>
  public static bool IsBuybackAbandonConfirm(string? promptText) =>
    Decide(promptText) == BuybackConfirmDecision.ConfirmLeave;
}
