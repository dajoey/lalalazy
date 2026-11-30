using System;
using System.Collections.Generic;
using System.Linq;

namespace LazyMarketCompanion.AutoMarket;

// Dalamud-free. Everything in this file is exercised by tests/LazyMarketCompanion.Harness (cases 188-193).

/// <summary>
/// The search box and quick filters on the main window's "Auto-Market entries" list (0.2.8.29): which of
/// the entries already on the Auto-Market list to show. Pure data in, pure data out - the window owns the
/// ImGui controls and the live name / category lookups (it passes them in as delegates).
///
/// The filter only decides which rows are DRAWN. It never edits, reorders in config, or removes an entry:
/// rows are the live <see cref="AutoMarketItem"/> objects of <c>Configuration.AutoMarketItems</c>, so every
/// per-row control edits the real entry exactly as the unfiltered table does.
///
/// Matching rules: the text is a case-insensitive substring of the resolved item name (ordinal, so
/// non-Latin names match the same way); On / Off is the entry's Enabled flag; quality is the entry's HQ
/// flag (HQ and NQ are separate entries); category is the item's market-board search category.
/// </summary>
public static class AutoMarketEntriesFilter
{
  public enum StateFilter { Any = 0, On = 1, Off = 2 }

  public enum QualityFilter { Any = 0, Hq = 1, Nq = 2 }

  /// <summary>The window's filter choices. <see cref="CategoryId"/> 0 = every category.</summary>
  public sealed record Criteria(string Text, StateFilter State, QualityFilter Quality, uint CategoryId)
  {
    public static readonly Criteria Default = new(string.Empty, StateFilter.Any, QualityFilter.Any, 0);

    /// <summary>True when any control narrows the list (a whitespace-only text does not).</summary>
    public bool Active => !string.IsNullOrWhiteSpace(Text) || State != StateFilter.Any || Quality != QualityFilter.Any || CategoryId != 0;
  }

  /// <summary>Does one entry pass the filter? <paramref name="name"/> and <paramref name="categoryId"/> are the entry's resolved values.</summary>
  public static bool Matches(AutoMarketItem entry, string name, uint categoryId, Criteria f)
  {
    if (f.State == StateFilter.On && !entry.Enabled) return false;
    if (f.State == StateFilter.Off && entry.Enabled) return false;
    if (f.Quality == QualityFilter.Hq && !entry.HQ) return false;
    if (f.Quality == QualityFilter.Nq && entry.HQ) return false;
    if (f.CategoryId != 0 && categoryId != f.CategoryId) return false;
    var text = f.Text?.Trim() ?? string.Empty;
    if (text.Length > 0 && name.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) return false;
    return true;
  }

  /// <summary>
  /// The entries that pass, in the table's order (name, then NQ before HQ - the order the unfiltered table
  /// has always drawn). Nothing is removed from <paramref name="entries"/>.
  /// </summary>
  public static List<AutoMarketItem> Apply(
    IEnumerable<AutoMarketItem> entries,
    Func<uint, string> nameOf,
    Func<uint, uint> categoryOf,
    Criteria f)
  {
    var rows = new List<(AutoMarketItem Entry, string Name)>();
    foreach (var e in entries)
    {
      var name = nameOf(e.ItemId);
      if (Matches(e, name, f.CategoryId != 0 ? categoryOf(e.ItemId) : 0, f))
        rows.Add((e, name));
    }
    return rows.OrderBy(r => r.Name).ThenBy(r => r.Entry.HQ).Select(r => r.Entry).ToList();
  }

  /// <summary>The card header's count: "N entries" with no filter, "showing N of M" while any filter narrows the list.</summary>
  public static string CountText(Criteria f, int shown, int total)
    => f.Active ? $"showing {shown} of {total}" : $"{total} entries";

  /// <summary>
  /// The log line written when the filter changes, so a passive log read proves the filter ran:
  /// <c>[LMC] entries filter -> text="..." on=any hq=any cat=any showing=N of M</c>.
  /// </summary>
  public static string LogLine(Criteria f, string categoryLabel, int shown, int total)
  {
    var on = f.State switch { StateFilter.On => "on", StateFilter.Off => "off", _ => "any" };
    var hq = f.Quality switch { QualityFilter.Hq => "hq", QualityFilter.Nq => "nq", _ => "any" };
    var cat = f.CategoryId == 0 ? "any" : categoryLabel;
    return $"[LMC] entries filter -> text=\"{f.Text}\" on={on} hq={hq} cat={cat} showing={shown} of {total}";
  }

  /// <summary>
  /// The filtered list, cached. The window asks every frame; the answer is recomputed (names resolved,
  /// rows sorted) only when the criteria, the list or an entry's Enabled flag changed since the last ask -
  /// 1,300+ entries must not be re-resolved and re-sorted sixty times a second. A change made DURING a frame
  /// (a toggle, a Remove) shows from the NEXT ask: the list handed out is never edited in place, so a row
  /// cannot shift under the cursor mid-frame and a second click cannot land on a different entry.
  /// </summary>
  public sealed class View
  {
    private int _signature;
    private Criteria? _criteria;
    private List<AutoMarketItem> _rows = [];
    private List<uint> _categories = [];

    /// <summary>How many times the list was actually rebuilt (the cache's own proof).</summary>
    public int Recomputes { get; private set; }

    /// <summary>The rows to draw, in table order.</summary>
    public IReadOnlyList<AutoMarketItem> Rows => _rows;

    /// <summary>Every entry on the list, filtered or not.</summary>
    public int Total { get; private set; }

    /// <summary>The criteria in force: the asked-for category falls back to 0 when no entry carries it any more.</summary>
    public Criteria Effective { get; private set; } = Criteria.Default;

    /// <summary>Category ids present on the whole list (not just the shown rows), sorted by display name.</summary>
    public IReadOnlyList<uint> Categories => _categories;

    /// <summary>
    /// Bring the view up to date. Returns true when the list was rebuilt on this call (the window logs the
    /// filter line on that edge). <paramref name="categoryName"/> sorts the category choices.
    /// </summary>
    public bool Refresh(
      IReadOnlyList<AutoMarketItem> entries,
      Criteria asked,
      Func<uint, string> nameOf,
      Func<uint, uint> categoryOf,
      Func<uint, string> categoryName)
    {
      var signature = Signature(entries);
      if (_criteria is not null && signature == _signature && asked == _criteria)
        return false;

      var present = entries.Select(e => categoryOf(e.ItemId)).Where(id => id != 0).Distinct().OrderBy(categoryName).ToList();
      var effective = asked.CategoryId != 0 && !present.Contains(asked.CategoryId) ? asked with { CategoryId = 0 } : asked;

      _rows = Apply(entries, nameOf, categoryOf, effective);
      _categories = present;
      Total = entries.Count;
      Effective = effective;
      _signature = signature;
      _criteria = asked;
      Recomputes++;
      return true;
    }

    // Order-sensitive, and identity-sensitive: a reloaded config swaps the entry OBJECTS, and rows that
    // still pointed at the old ones would edit entries nothing saves.
    private static int Signature(IReadOnlyList<AutoMarketItem> entries)
    {
      var h = new HashCode();
      h.Add(entries.Count);
      foreach (var e in entries)
      {
        h.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e));
        h.Add(e.ItemId);
        h.Add(e.HQ);
        h.Add(e.Enabled);
      }
      return h.ToHashCode();
    }
  }
}
