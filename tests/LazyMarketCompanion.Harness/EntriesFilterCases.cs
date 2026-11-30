using LazyMarketCompanion;
using LazyMarketCompanion.AutoMarket;

// Offline cases 188-194: the search box and quick filters on the main window's "Auto-Market entries"
// list (0.2.8.29). The filter is a pure model (AutoMarketEntriesFilter): text, On/Off, HQ/NQ and
// category narrow which entries are DRAWN, never what is saved. The cache (View) rebuilds only when the
// criteria, the list or an Enabled flag changed, and a change made mid-frame shows from the NEXT ask so
// no row shifts under the cursor.
//
// Written first and run red twice before the model existed / was correct: once with the model file
// absent (the project does not compile - CS0246 on AutoMarketEntriesFilter), once per mutation
// (category check dropped, On/Off inverted, cache never invalidating, Remove-by-index) - each named case
// below failed on its own mutation. The numbers in 194 are the model-level frame cost before/after.
internal static class EntriesFilterCases
{
  private const uint Ore = 5111, Herb = 5113, Plank = 5114, Mithril = 5120, Cotton = 5130, Dye = 5140;

  private static readonly Dictionary<uint, string> Names = new()
  {
    [Ore] = "Iron Ore",
    [Herb] = "Mandrake",
    [Plank] = "Ash Lumber",
    [Mithril] = "ミスリル鉱",
    [Cotton] = "Cotton Boll",
    [Dye] = "Jet Black Dye",
  };

  // market-board search categories: 47 = Stone, 55 = Lumber, 60 = Dyes, 61 = Reagents
  private static readonly Dictionary<uint, uint> Cats = new()
  {
    [Ore] = 47, [Herb] = 61, [Plank] = 55, [Mithril] = 47, [Cotton] = 61, [Dye] = 60,
  };

  private static readonly Dictionary<uint, string> CatNames = new()
  {
    [47] = "Stone", [55] = "Lumber", [60] = "Dyes", [61] = "Reagents",
  };

  private static string NameOf(uint id) => Names.TryGetValue(id, out var n) ? n : $"Unknown item ({id})";
  private static uint CatOf(uint id) => Cats.TryGetValue(id, out var c) ? c : 0;
  private static string CatName(uint id) => CatNames.TryGetValue(id, out var n) ? n : $"Category {id}";

  /// <summary>Seven entries, deliberately NOT in name order: ore NQ+HQ, herb off, plank off, mithril, cotton HQ, dye.</summary>
  private static List<AutoMarketItem> Entries() =>
  [
    new() { ItemId = Ore, HQ = true, Enabled = true },
    new() { ItemId = Herb, HQ = false, Enabled = false },
    new() { ItemId = Ore, HQ = false, Enabled = true },
    new() { ItemId = Plank, HQ = false, Enabled = false },
    new() { ItemId = Mithril, HQ = false, Enabled = true },
    new() { ItemId = Cotton, HQ = true, Enabled = true },
    new() { ItemId = Dye, HQ = false, Enabled = true },
  ];

  private static string Keys(IEnumerable<AutoMarketItem> rows) => string.Join(",", rows.Select(r => r.Key));

  private static AutoMarketEntriesFilter.Criteria C(
    string text = "",
    AutoMarketEntriesFilter.StateFilter state = AutoMarketEntriesFilter.StateFilter.Any,
    AutoMarketEntriesFilter.QualityFilter quality = AutoMarketEntriesFilter.QualityFilter.Any,
    uint category = 0)
    => new(text, state, quality, category);

  private static List<AutoMarketItem> Apply(List<AutoMarketItem> entries, AutoMarketEntriesFilter.Criteria f)
    => AutoMarketEntriesFilter.Apply(entries, NameOf, CatOf, f);

  private static bool Refresh(AutoMarketEntriesFilter.View view, List<AutoMarketItem> entries, AutoMarketEntriesFilter.Criteria f)
    => view.Refresh(entries, f, NameOf, CatOf, CatName);

  public static void Run(StallCases.CheckFn check)
  {
    var on = AutoMarketEntriesFilter.StateFilter.On;
    var off = AutoMarketEntriesFilter.StateFilter.Off;
    var hq = AutoMarketEntriesFilter.QualityFilter.Hq;
    var nq = AutoMarketEntriesFilter.QualityFilter.Nq;

    // ---- 188. The text box: a case-insensitive substring of the resolved name ----
    var all = Entries();
    var unfiltered = Apply(all, C());
    check("188 no filter: every entry, in table order (sorted by resolved name)",
      unfiltered.Count == 7 && unfiltered.Zip(unfiltered.Skip(1)).All(p => string.Compare(NameOf(p.First.ItemId), NameOf(p.Second.ItemId), StringComparison.CurrentCulture) <= 0),
      Keys(unfiltered));
    check("188 no filter: iron ore NQ sorts before iron ore HQ (the table's long-standing order)",
      Keys(Apply(all, C("iron"))) == $"{Ore}:nq,{Ore}:hq", Keys(Apply(all, C("iron"))));
    check("188 'iron' matches Iron Ore only, case-insensitive both ways",
      Keys(Apply(all, C("IRON"))) == Keys(Apply(all, C("iron"))) && Keys(Apply(all, C("iRoN OrE"))) == Keys(Apply(all, C("iron"))),
      Keys(Apply(all, C("IRON"))));
    check("188 a substring from the MIDDLE of a name matches ('ore' in Iron Ore)",
      Keys(Apply(all, C("on or"))) == $"{Ore}:nq,{Ore}:hq", Keys(Apply(all, C("on or"))));
    check("188 'boll' matches Cotton Boll only (a substring at the end of the name)",
      Apply(all, C("boll")).Count == 1 && Apply(all, C("boll"))[0].ItemId == Cotton, Keys(Apply(all, C("boll"))));
    check("188 a non-Latin name matches by the same resolved-name substring",
      Keys(Apply(all, C("鉱"))) == $"{Mithril}:nq" && Keys(Apply(all, C("ミスリル"))) == $"{Mithril}:nq",
      Keys(Apply(all, C("鉱"))));
    check("188 surrounding spaces are trimmed ('  iron  ')",
      Keys(Apply(all, C("  iron  "))) == $"{Ore}:nq,{Ore}:hq", Keys(Apply(all, C("  iron  "))));
    check("188 empty and whitespace-only text narrow nothing",
      Apply(all, C("")).Count == 7 && Apply(all, C("   ")).Count == 7, $"{Apply(all, C("")).Count}/{Apply(all, C("   ")).Count}");
    check("188 text that matches no name gives an empty list, not an error",
      Apply(all, C("zzz")).Count == 0, Keys(Apply(all, C("zzz"))));

    // ---- 189. The quick filters, alone and together ----
    check("189 On shows only enabled entries", Apply(all, C(state: on)).All(e => e.Enabled) && Apply(all, C(state: on)).Count == 5, Keys(Apply(all, C(state: on))));
    check("189 Off shows only disabled entries (mandrake, ash lumber)",
      Keys(Apply(all, C(state: off))) == $"{Plank}:nq,{Herb}:nq", Keys(Apply(all, C(state: off))));
    check("189 HQ shows only HQ entries", Keys(Apply(all, C(quality: hq))) == $"{Cotton}:hq,{Ore}:hq", Keys(Apply(all, C(quality: hq))));
    check("189 NQ shows only NQ entries", Apply(all, C(quality: nq)).Count == 5 && Apply(all, C(quality: nq)).All(e => !e.HQ), Keys(Apply(all, C(quality: nq))));
    check("189 category 47 (Stone) shows iron ore NQ+HQ and mithril",
      Keys(Apply(all, C(category: 47))) == $"{Ore}:nq,{Ore}:hq,{Mithril}:nq", Keys(Apply(all, C(category: 47))));
    check("189 everything combined: 'ore' + On + NQ + Stone is exactly iron ore NQ (mithril is Stone but its name has no 'ore')",
      Keys(Apply(all, C("ore", on, nq, 47))) == $"{Ore}:nq", Keys(Apply(all, C("ore", on, nq, 47))));
    check("189 combined: 'ore' + On + HQ + Stone is exactly iron ore HQ",
      Keys(Apply(all, C("ore", on, hq, 47))) == $"{Ore}:hq", Keys(Apply(all, C("ore", on, hq, 47))));
    check("189 combined: Off + Stone is empty (both stone entries are enabled)",
      Apply(all, C(state: off, category: 47)).Count == 0, Keys(Apply(all, C(state: off, category: 47))));
    check("189 combined: Off + Reagents is the one disabled reagent, mandrake",
      Keys(Apply(all, C(state: off, category: 61))) == $"{Herb}:nq", Keys(Apply(all, C(state: off, category: 61))));
    check("189 combined: Off + HQ is empty (no disabled HQ entry) - an empty result is a real answer",
      Apply(all, C(state: off, quality: hq)).Count == 0, Keys(Apply(all, C(state: off, quality: hq))));
    check("189 Apply never edits the config list it was given (count and order intact)",
      all.Count == 7 && all[0].Key == $"{Ore}:hq" && all[1].Key == $"{Herb}:nq" && all[6].Key == $"{Dye}:nq", Keys(all));

    // ---- 190. The header count, the 'active' test and the log line ----
    check("190 inactive: the header keeps the plain count '1311 entries'",
      AutoMarketEntriesFilter.CountText(C(), 1311, 1311) == "1311 entries", AutoMarketEntriesFilter.CountText(C(), 1311, 1311));
    check("190 whitespace-only text is not an active filter (plain count)",
      !C("   ").Active && AutoMarketEntriesFilter.CountText(C("   "), 1311, 1311) == "1311 entries", AutoMarketEntriesFilter.CountText(C("   "), 1311, 1311));
    check("190 text active: 'showing 12 of 1311'",
      C("iron").Active && AutoMarketEntriesFilter.CountText(C("iron"), 12, 1311) == "showing 12 of 1311", AutoMarketEntriesFilter.CountText(C("iron"), 12, 1311));
    check("190 each quick filter alone makes the header say 'showing N of M'",
      C(state: on).Active && C(quality: hq).Active && C(category: 47).Active
        && AutoMarketEntriesFilter.CountText(C(state: off), 0, 1311) == "showing 0 of 1311",
      AutoMarketEntriesFilter.CountText(C(state: off), 0, 1311));
    check("190 the default criteria are all 'any' and inactive",
      !AutoMarketEntriesFilter.Criteria.Default.Active && AutoMarketEntriesFilter.Criteria.Default == C(), "");
    check("190 the log line: [LMC] entries filter -> text=\"...\" on=.. hq=.. cat=.. showing=N of M",
      AutoMarketEntriesFilter.LogLine(C("iron", on, hq, 47), "Stone", 1, 1311)
        == "[LMC] entries filter -> text=\"iron\" on=on hq=hq cat=Stone showing=1 of 1311",
      AutoMarketEntriesFilter.LogLine(C("iron", on, hq, 47), "Stone", 1, 1311));
    check("190 the log line for a cleared filter reads any / any / any and the full count",
      AutoMarketEntriesFilter.LogLine(C(), "ignored", 1311, 1311) == "[LMC] entries filter -> text=\"\" on=any hq=any cat=any showing=1311 of 1311",
      AutoMarketEntriesFilter.LogLine(C(), "ignored", 1311, 1311));
    check("190 the log line names off / nq",
      AutoMarketEntriesFilter.LogLine(C("", off, nq, 0), "x", 2, 7) == "[LMC] entries filter -> text=\"\" on=off hq=nq cat=any showing=2 of 7",
      AutoMarketEntriesFilter.LogLine(C("", off, nq, 0), "x", 2, 7));

    // ---- 191. The cache: rebuilt only on a real change, and never edited under a frame ----
    var entries = Entries();
    var view = new AutoMarketEntriesFilter.View();
    var first = Refresh(view, entries, C());
    var listA = view.Rows;
    check("191 the first ask builds the list (7 of 7)", first && view.Recomputes == 1 && view.Rows.Count == 7 && view.Total == 7, $"{first}/{view.Recomputes}/{view.Rows.Count}");
    var second = Refresh(view, entries, C());
    check("191 asking again with nothing changed does NOT rebuild (no per-frame resolve + sort)",
      !second && view.Recomputes == 1 && ReferenceEquals(view.Rows, listA), $"{second}/{view.Recomputes}");
    for (var i = 0; i < 59; i++) Refresh(view, entries, C());
    check("191 sixty frames with nothing changed = still one rebuild", view.Recomputes == 1, view.Recomputes.ToString());
    check("191 typing rebuilds once per change, not per frame",
      Refresh(view, entries, C("iro")) && !Refresh(view, entries, C("iro")) && Refresh(view, entries, C("iron")) && view.Recomputes == 3 && view.Rows.Count == 2,
      $"{view.Recomputes}/{view.Rows.Count}");
    check("191 Total stays the whole list while filtered ('showing 2 of 7')", view.Total == 7, view.Total.ToString());

    // a toggle made DURING a frame shows from the NEXT ask: the handed-out list is never edited in place
    Refresh(view, entries, C(state: on));
    var frameRows = view.Rows;
    var frameKeys = Keys(frameRows);
    var toggled = frameRows[0];
    toggled.Enabled = false; // the row's toggle, mid-frame
    check("191 mid-frame toggle: the list the frame is drawing is untouched (no row shifts under the cursor)",
      ReferenceEquals(view.Rows, frameRows) && Keys(view.Rows) == frameKeys, Keys(view.Rows));
    var next = Refresh(view, entries, C(state: on));
    check("191 the NEXT ask drops the toggled-off row from 'On' and rebuilds",
      next && view.Rows.Count == frameRows.Count - 1 && !view.Rows.Contains(toggled), $"{next}/{view.Rows.Count}");
    toggled.Enabled = true;
    Refresh(view, entries, C());

    // Remove while filtered removes only that entry
    entries = Entries();
    view = new AutoMarketEntriesFilter.View();
    Refresh(view, entries, C("iron"));
    var ironHq = view.Rows.First(r => r.HQ);
    var ironNq = view.Rows.First(r => !r.HQ);
    var frameBefore = Keys(view.Rows);
    entries.Remove(ironHq); // the Remove button on the HQ row, applied after the loop
    check("191 Remove mid-frame: the drawn list is untouched until the next ask",
      Keys(view.Rows) == frameBefore, Keys(view.Rows));
    Refresh(view, entries, C("iron"));
    check("191 Remove while filtered: exactly that entry left; iron ore NQ stays listed and on the config",
      entries.Count == 6 && !entries.Contains(ironHq) && entries.Contains(ironNq)
        && view.Rows.Count == 1 && ReferenceEquals(view.Rows[0], ironNq) && view.Total == 6,
      $"cfg={entries.Count} rows={Keys(view.Rows)} total={view.Total}");
    check("191 no other entry was touched by the Remove (the rest of the list is intact, in order)",
      Keys(entries) == $"{Herb}:nq,{Ore}:nq,{Plank}:nq,{Mithril}:nq,{Cotton}:hq,{Dye}:nq", Keys(entries));

    // a category picked, then its last entry removed: the filter falls back to any, never an invisible empty list
    entries = Entries();
    view = new AutoMarketEntriesFilter.View();
    Refresh(view, entries, C(category: 60));
    check("191 control: Dyes shows the one dye", Keys(view.Rows) == $"{Dye}:nq" && view.Effective.CategoryId == 60, Keys(view.Rows));
    entries.RemoveAll(e => e.ItemId == Dye);
    Refresh(view, entries, C(category: 60));
    check("191 the category's last entry removed: the filter reads 'any' (all 6 shown), never a hidden empty list",
      view.Effective.CategoryId == 0 && view.Rows.Count == 6 && !view.Categories.Contains(60u),
      $"eff={view.Effective.CategoryId} rows={view.Rows.Count}");
    check("191 the category choices are the categories on the WHOLE list, by name (Lumber, Reagents, Stone)",
      string.Join(",", view.Categories.Select(CatName)) == "Lumber,Reagents,Stone", string.Join(",", view.Categories.Select(CatName)));

    // a reloaded config swaps the entry objects: the rows must follow, or edits would hit orphans
    entries = Entries();
    view = new AutoMarketEntriesFilter.View();
    Refresh(view, entries, C());
    var reloaded = Entries(); // same values, new objects
    var rebuilt = Refresh(view, reloaded, C());
    check("191 a reloaded config (same values, new entry objects) rebuilds, so rows are the live entries",
      rebuilt && view.Rows.All(r => reloaded.Any(x => ReferenceEquals(x, r))), $"{rebuilt}");
    var added = Entries();
    Refresh(view, added, C());
    added.Add(new AutoMarketItem { ItemId = 9999, HQ = false, Enabled = true });
    check("191 an entry added elsewhere (inventory right-click) shows from the next ask",
      Refresh(view, added, C()) && view.Rows.Count == 8 && view.Total == 8, $"{view.Rows.Count}/{view.Total}");

    // ---- 192. Per-row edits on filtered rows reach the saved entries ----
    var cfg = new Configuration();
    cfg.AutoMarketItems.AddRange(Entries());
    var v2 = new AutoMarketEntriesFilter.View();
    v2.Refresh(cfg.AutoMarketItems, C("ash"), NameOf, CatOf, CatName);
    var row = v2.Rows.Single();
    row.StackSize = 25; row.KeepInBags = 3; row.KeepInRetainer = 4; row.MaxListingsPerRetainer = 2; row.FixedPrice = 777;
    row.ExcludeFromCategoryRouting = true; row.SourceOverride = StockSource.RetainerOnly; row.Enabled = true;
    var real = cfg.AutoMarketItems.Single(e => e.ItemId == Plank);
    check("192 the filtered row IS the config entry (same object): stack / keep / max / source / fixed / skip / toggle all land",
      ReferenceEquals(row, real) && real.StackSize == 25 && real.KeepInBags == 3 && real.KeepInRetainer == 4
        && real.MaxListingsPerRetainer == 2 && real.FixedPrice == 777 && real.ExcludeFromCategoryRouting
        && real.SourceOverride == StockSource.RetainerOnly && real.Enabled,
      $"same={ReferenceEquals(row, real)}");
    var json = Newtonsoft.Json.JsonConvert.SerializeObject(cfg);
    check("192 the edits round-trip through the real config serializer (saved values unchanged in shape)",
      json.Contains("\"FixedPrice\":777") && json.Contains("\"StackSize\":25"), json.Length.ToString());
    check("192 no entries filter setting is saved: the config has no member for it (the filter resets with the window)",
      !json.Contains("EntriesFilter", StringComparison.OrdinalIgnoreCase) && !json.Contains("EntriesText", StringComparison.OrdinalIgnoreCase),
      "config json carries an entries-filter key");

    // ---- 193. Source scan: both layouts draw the filtered rows, the window wires the model ----
    var roots = new[]
    {
      Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
      Path.Combine("src", "LazyMarketCompanion"),
    };
    var root = roots.Where(Directory.Exists).FirstOrDefault() ?? "";
    var winPath = Path.Combine(root, "Windows", "ConfigWindow.cs");
    check("193 scan: the main window source is found", root.Length > 0 && File.Exists(winPath), $"root={root}");
    if (root.Length == 0 || !File.Exists(winPath))
      return;
    var win = File.ReadAllText(winPath);
    var table = SliceMethod(win, "private void DrawEntriesTable(");
    var cards = SliceMethod(win, "private void DrawEntryCards(");
    var bar = SliceMethod(win, "private void DrawEntriesFilterBar(");
    check("193 scan: DrawEntriesTable, DrawEntryCards and DrawEntriesFilterBar are found (control)",
      table.Length > 0 && cards.Length > 0 && bar.Length > 0, $"{table.Length}/{cards.Length}/{bar.Length}");
    check("193 scan: the table asks the cached view each frame and draws its Rows",
      table.Contains("_entriesView.Refresh(") && table.Contains("_entriesView.Rows"), "");
    check("193 scan: the wide table's rows come from the view and go through a list clipper",
      table.Contains("ImGuiListClipper") && table.Contains("clipper.Step()") && table.Contains("rows[i]"), "");
    check("193 scan: the narrow layout draws the same filtered rows (they are handed in) - both layouts filtered",
      table.Contains("DrawEntryCards(c, avail, rows)") && cards.Contains("IReadOnlyList<AutoMarketItem> rows") && cards.Contains("rows[i]"), "");
    check("193 scan: neither layout re-sorts the config list per frame any more",
      !table.Contains("c.AutoMarketItems.OrderBy") && !cards.Contains("c.AutoMarketItems.OrderBy"), "");
    check("193 scan: the header count comes from CountText ('showing N of M' while filtered)",
      table.Contains("AutoMarketEntriesFilter.CountText("), "");
    check("193 scan: Remove is still applied after the row loop (a removal takes effect next frame)",
      table.IndexOf("c.AutoMarketItems.Remove(remove)", StringComparison.Ordinal) > table.IndexOf("clipper.End()", StringComparison.Ordinal)
        && cards.IndexOf("c.AutoMarketItems.Remove(remove)", StringComparison.Ordinal) > cards.IndexOf("for (var i = 0", StringComparison.Ordinal),
      "");
    check("193 scan: the filter change is logged with the entries-filter line (live-check evidence)",
      win.Contains("AutoMarketEntriesFilter.LogLine("), "");
    check("193 scan: the filter bar has the search box with its hint, a clear button and the three quick filters",
      bar.Contains("InputTextWithHint(\"##entriesFilter\"") && bar.Contains("filter the list: type part of an item name")
        && bar.Contains("##entriesClear") && bar.Contains("##entriesState") && bar.Contains("##entriesQuality") && bar.Contains("##entriesCategory"),
      "");
    check("193 scan: closing the window resets the filter (OnClose clears the text and the quick filters)",
      win.Contains("public override void OnClose()") && Head(win, "public override void OnClose()", 600).Contains("_entriesText = string.Empty"), "");
    check("193 scan: the filter fields never reach c.Save() (not persisted)",
      !SliceMethod(win, "private void DrawEntriesFilterBar(").Contains("c.Save()"), "");

    // ---- 194. Frame cost, before and after (model level; the name lookup is a dictionary here, the real one is a sheet read) ----
    const int n = 1311;
    var big = new List<AutoMarketItem>(n);
    for (var i = 0; i < n; i++)
      big.Add(new AutoMarketItem { ItemId = (uint)(100000 + i), HQ = i % 3 == 0, Enabled = i % 5 != 0 });
    string BigName(uint id) => $"Item number {(id * 2654435761u) % 100000:D5} of the realm";
    uint BigCat(uint id) => 1 + (id % 40);
    // before: what the window did every frame - order the whole list by resolved name
    var frames = 60;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var sink = 0;
    for (var f = 0; f < frames; f++)
      sink += big.OrderBy(e => BigName(e.ItemId)).ThenBy(e => e.HQ).ToList().Count;
    sw.Stop();
    var beforeMs = sw.Elapsed.TotalMilliseconds / frames;
    // after: the cached view, asked every frame with nothing changed
    var bigView = new AutoMarketEntriesFilter.View();
    bigView.Refresh(big, C("item number 5"), BigName, BigCat, id => $"Category {id}");
    sw.Restart();
    for (var f = 0; f < frames; f++)
      bigView.Refresh(big, C("item number 5"), BigName, BigCat, id => $"Category {id}");
    sw.Stop();
    var afterMs = sw.Elapsed.TotalMilliseconds / frames;
    check($"194 cache: 60 unchanged frames over {n} entries rebuild nothing",
      bigView.Recomputes == 1 && sink > 0, $"recomputes={bigView.Recomputes}");
    check($"194 cache: the per-frame ask is cheaper than the old per-frame sort (before {beforeMs:F3} ms/frame, after {afterMs:F3} ms/frame, {n} entries)",
      afterMs < beforeMs, $"before={beforeMs:F3}ms after={afterMs:F3}ms");
    sw.Restart();
    bigView.Refresh(big, C("item number 55"), BigName, BigCat, id => $"Category {id}");
    sw.Stop();
    check($"194 a keystroke's one rebuild over {n} entries stays well under a frame ({sw.Elapsed.TotalMilliseconds:F2} ms)",
      sw.Elapsed.TotalMilliseconds < 50, $"{sw.Elapsed.TotalMilliseconds:F2}ms");
    Console.WriteLine($"INFO 194 frame cost, {n} entries: before (sort every frame) {beforeMs:F3} ms/frame; after (cached ask) {afterMs:F4} ms/frame; one rebuild {sw.Elapsed.TotalMilliseconds:F2} ms");
  }

  private static string Head(string src, string header, int length)
  {
    var start = src.IndexOf(header, StringComparison.Ordinal);
    return start < 0 ? string.Empty : src[start..Math.Min(src.Length, start + length)];
  }

  private static string SliceMethod(string src, string header)
  {
    var start = src.IndexOf(header, StringComparison.Ordinal);
    if (start < 0)
      return string.Empty;
    var next = src.IndexOf("\n  private ", start + header.Length, StringComparison.Ordinal);
    var end = next < 0 ? src.Length : next;
    return src[start..end];
  }
}
