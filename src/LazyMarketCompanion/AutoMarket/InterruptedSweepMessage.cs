using System;
using System.Collections.Generic;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free; exercised by tests/LazyMarketCompanion.Harness (case 169).
//
// 0.2.8.31: the interrupted-sweep chat text in one place. When the run stops while a yes/no
// window is still open on screen - the buyback confirm a failed run leaves to the player -
// the message says so, and the no-sweep variant stops claiming "its dialogs were closed",
// which would be false. The caller decides whether a window is open; this class never
// touches the game.

/// <summary>Builds the interrupted-sweep message (see MarketAutomation.ReportInterruptedSweep).</summary>
public static class InterruptedSweepMessage
{
  /// <summary>Appended when a yes/no window is still open on screen.</summary>
  public const string YesNoOpenSentence =
    " A yes/no window is still open: answer it to get back to the retainer list.";

  /// <summary>
  /// The message for the stage and reason a run stopped at. <paramref name="sweepActive"/> false
  /// means no sweep was in flight; otherwise <paramref name="notRun"/> names the planned
  /// retainers that did not run (empty: every planned retainer had finished). A yes/no window
  /// still open (<paramref name="yesnoOpen"/>) appends <see cref="YesNoOpenSentence"/>, and the
  /// no-sweep variant drops "its dialogs were closed", which would be false.
  /// </summary>
  public static string Build(
    string stage, string reason, bool sweepActive, IReadOnlyList<string> notRun, bool yesnoOpen)
  {
    string text;
    if (!sweepActive)
      text = yesnoOpen
        ? $"Auto-Market stopped at {stage} ({reason})."
        : $"Auto-Market stopped at {stage} ({reason}); its dialogs were closed.";
    else if (notRun.Count == 0)
      text = $"Auto-Market stopped at {stage} ({reason}); every planned retainer had finished.";
    else
      text = $"Auto-Market stopped at {stage} ({reason}). Did not run: {string.Join(", ", notRun)}. Start the sweep again within 30 minutes and it runs only those.";
    if (yesnoOpen)
      text += YesNoOpenSentence;
    return text;
  }
}
