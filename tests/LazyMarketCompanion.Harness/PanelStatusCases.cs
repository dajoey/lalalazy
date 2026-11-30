using LazyMarketCompanion;
using LazyMarketCompanion.AutoMarket;

// Offline cases 184-187: the docked Auto-Market panel's title line carries the status filter as
// three pills with counts (0.2.8.28); picking one writes the SAME saved setting the main window's
// "Inventory panel" card writes (AutoMarketPanelStatus), and a stack can be hidden or shown in one
// click from where it is added.
//
// Written first, run against the 0.2.8.27 tree for the red run: the three new model members
// (StatusPills, StatusFromPill, EmptyStateText) are looked up by REFLECTION, so on the old tree a
// missing member FAILS its checks instead of failing the whole project to compile (the same
// red-run discipline as cases 170-176). 185 proves the pill click flows through the SAME saved
// key into the same row filter; 186 pins the add-under-filter semantics - the added row leaves the
// list on the NEXT recomputation, the remaining rows keep their order, so no second click can land
// shifted; 187 pins the empty-state text and the panel-side source-scan wiring.
internal static class PanelStatusCases
{
  private const uint Ore = 5111, Herb = 5113, Plank = 5114, Junk = 9001;

  /// <summary>
  /// Four grouped stacks: iron ore (not listed), mandrake (on the list only when <paramref name="herbOnList"/>),
  /// ash lumber (not listed) and one unmarketable item. Counts over marketables: on-list 0/1,
  /// not-listed 3/2.
  /// </summary>
  private static List<AutoMarketPanelModel.Row> Rows(bool herbOnList)
  {
    var stacks = new List<AutoMarketPanelModel.StackInput>
    {
      new(2000, 0, Ore, false, 40), new(2001, 0, Herb, false, 30), new(2001, 1, Plank, false, 15),
      new(2000, 5, Junk, false, 3),
    };
    var entries = new List<AutoMarketPanelModel.EntryInput>();
    if (herbOnList)
      entries.Add(new AutoMarketPanelModel.EntryInput(Herb, false, true, false, 0, 0));
    var names = new Dictionary<uint, string> { [Ore] = "Iron Ore", [Herb] = "Mandrake", [Plank] = "Ash Lumber", [Junk] = "Broken Tool" };
    var cats = new Dictionary<uint, uint> { [Ore] = 47, [Herb] = 55, [Plank] = 55, [Junk] = 0 };
    return AutoMarketPanelModel.Build(stacks, entries, id => names[id], id => cats[id], id => id != Junk);
  }

  private static string Ids(IEnumerable<AutoMarketPanelModel.Row> rows) => string.Join(",", rows.Select(r => $"{r.ItemId}{(r.Hq ? "h" : "n")}"));

  // ---- reflection handles: the three 0.2.8.28 model members (null on the pre-fix tree) ----
  private static readonly System.Reflection.MethodInfo? MPills =
    typeof(AutoMarketPanelModel).GetMethod("StatusPills", [typeof(AutoMarketPanelModel.Counts), typeof(AutoMarketPanelModel.StatusFilter)]);
  private static readonly System.Reflection.MethodInfo? MFromPill =
    typeof(AutoMarketPanelModel).GetMethod("StatusFromPill", [typeof(int), typeof(AutoMarketPanelModel.StatusFilter)]);
  private static readonly System.Reflection.MethodInfo? MEmpty =
    typeof(AutoMarketPanelModel).GetMethod("EmptyStateText", [typeof(AutoMarketPanelModel.StatusFilter), typeof(bool), typeof(bool)]);

  private static List<object> Pills(AutoMarketPanelModel.Counts counts, AutoMarketPanelModel.StatusFilter saved)
  {
    if (MPills?.Invoke(null, [counts, saved]) is not System.Collections.IEnumerable e)
      return [];
    return e.Cast<object>().ToList();
  }

  private static string Label(object pill) => pill.GetType().GetProperty("Label")?.GetValue(pill) as string ?? "?";

  private static bool Selected(object pill) => pill.GetType().GetProperty("Selected")?.GetValue(pill) is true;

  private static string PillText(AutoMarketPanelModel.StatusFilter saved)
  {
    var all = Rows(false);
    var counts = AutoMarketPanelModel.Count(all);
    return string.Join(" | ", Pills(counts, saved).Select(p => $"{Label(p)}={(Selected(p) ? "1" : "0")}"));
  }

  private static AutoMarketPanelModel.StatusFilter FromPill(int index, AutoMarketPanelModel.StatusFilter saved)
    => MFromPill == null ? saved : (AutoMarketPanelModel.StatusFilter)MFromPill.Invoke(null, [index, saved])!;

  private static string Empty(AutoMarketPanelModel.StatusFilter saved, bool narrowed, bool anyMarketable)
    => MEmpty?.Invoke(null, [saved, narrowed, anyMarketable]) as string ?? "<EmptyStateText missing>";

  public static void Run(StallCases.CheckFn check)
  {
    var all = Rows(false);
    var counts = AutoMarketPanelModel.Count(all);

    // ---- 184. The pill data: three pills, counts in the labels, selection follows the saved value ----
    check("184 the model exposes StatusPills(counts, savedStatus)", MPills != null, "StatusPills not found on AutoMarketPanelModel");
    check("184 the fixture counts 1 not-listed... control: on-list=0 not-listed=3 unmarketable=1",
      counts.OnList == 0 && counts.NotListed == 3 && counts.NotMarketable == 1,
      $"on={counts.OnList} not={counts.NotListed} unmarketable={counts.NotMarketable}");
    check("184 saved=All draws All / Not on list / On list, All selected",
      PillText(AutoMarketPanelModel.StatusFilter.All) == "All (3)=1 | Not on list (3)=0 | On list (0)=0",
      PillText(AutoMarketPanelModel.StatusFilter.All));
    check("184 saved=NotOnList selects only the 'Not on list' pill",
      PillText(AutoMarketPanelModel.StatusFilter.NotOnList) == "All (3)=0 | Not on list (3)=1 | On list (0)=0",
      PillText(AutoMarketPanelModel.StatusFilter.NotOnList));
    check("184 saved=OnList selects only the 'On list' pill (empty count shown, never hidden)",
      PillText(AutoMarketPanelModel.StatusFilter.OnList) == "All (3)=0 | Not on list (3)=0 | On list (0)=1",
      PillText(AutoMarketPanelModel.StatusFilter.OnList));
    check("184 saved=Excluded leaves every pill unselected (the fourth setting stays settings-only)",
      PillText(AutoMarketPanelModel.StatusFilter.Excluded) == "All (3)=0 | Not on list (3)=0 | On list (0)=0",
      PillText(AutoMarketPanelModel.StatusFilter.Excluded));
    check("184 a saved status outside the enum (hand-edited config) shows as All",
      PillText((AutoMarketPanelModel.StatusFilter)99).EndsWith("On list (0)=0") && PillText((AutoMarketPanelModel.StatusFilter)99).StartsWith("All (3)=1"),
      PillText((AutoMarketPanelModel.StatusFilter)99));
    var pillsAll = Pills(counts, AutoMarketPanelModel.StatusFilter.All);
    check("184 StatusPills returns exactly three pills in All / Not on list / On list order",
      pillsAll.Count == 3
        && Label(pillsAll.ElementAtOrDefault(0)).StartsWith("All ")
        && Label(pillsAll.ElementAtOrDefault(1)).StartsWith("Not on list ")
        && Label(pillsAll.ElementAtOrDefault(2)).StartsWith("On list "),
      string.Join(" | ", pillsAll.Select(Label)));
    check("184 the 'Not on list' pill's count equals the rows that filter really lists",
      pillsAll.Count == 3 && Label(pillsAll[1]) == $"Not on list ({AutoMarketPanelModel.PanelRows(all, AutoMarketPanelModel.StatusFilter.NotOnList, 0).Count})",
      Label(pillsAll.ElementAtOrDefault(1) ?? (object)"<missing>"));
    check("184 the 'On list' pill's count equals the rows that filter really lists",
      pillsAll.Count == 3 && Label(pillsAll[2]) == $"On list ({AutoMarketPanelModel.PanelRows(all, AutoMarketPanelModel.StatusFilter.OnList, 0).Count})",
      Label(pillsAll.ElementAtOrDefault(2) ?? (object)"<missing>"));
    check("184 the All pill's count is exactly what the panel lists with no filter",
      pillsAll.Count == 3 && Label(pillsAll[0]) == $"All ({AutoMarketPanelModel.PanelRows(all, AutoMarketPanelModel.StatusFilter.All, 0).Count})",
      Label(pillsAll.ElementAtOrDefault(0) ?? (object)"<missing>"));

    // ---- 185. The click mapping and the shared saved key ----
    check("185 the model exposes StatusFromPill(pillIndex, savedStatus)", MFromPill != null, "StatusFromPill not found on AutoMarketPanelModel");
    check("185 pill clicks map in label order: 0=All, 1=Not on list, 2=On list",
      FromPill(0, AutoMarketPanelModel.StatusFilter.OnList) == AutoMarketPanelModel.StatusFilter.All
        && FromPill(1, AutoMarketPanelModel.StatusFilter.All) == AutoMarketPanelModel.StatusFilter.NotOnList
        && FromPill(2, AutoMarketPanelModel.StatusFilter.All) == AutoMarketPanelModel.StatusFilter.OnList,
      $"{FromPill(0, AutoMarketPanelModel.StatusFilter.OnList)},{FromPill(1, AutoMarketPanelModel.StatusFilter.All)},{FromPill(2, AutoMarketPanelModel.StatusFilter.All)}");
    check("185 a click index outside the pills keeps the saved setting - no hidden fourth state",
      FromPill(3, AutoMarketPanelModel.StatusFilter.NotOnList) == AutoMarketPanelModel.StatusFilter.NotOnList
        && FromPill(-1, AutoMarketPanelModel.StatusFilter.NotOnList) == AutoMarketPanelModel.StatusFilter.NotOnList
        && FromPill(99, AutoMarketPanelModel.StatusFilter.OnList) == AutoMarketPanelModel.StatusFilter.OnList,
      $"{FromPill(3, AutoMarketPanelModel.StatusFilter.NotOnList)},{FromPill(-1, AutoMarketPanelModel.StatusFilter.NotOnList)},{FromPill(99, AutoMarketPanelModel.StatusFilter.OnList)}");

    // The click writes the SAME property the main window's card writes; the row filter reads it back.
    var cfg = new Configuration();
    cfg.AutoMarketPanelStatus = AutoMarketPanelModel.StatusFilter.All;
    cfg.AutoMarketPanelStatus = FromPill(1, cfg.AutoMarketPanelStatus); // the panel's "Not on list" click
    var cfgJson = Newtonsoft.Json.JsonConvert.SerializeObject(cfg);
    check("185 the pill click lands on AutoMarketPanelStatus - the same key the settings card writes",
      cfg.AutoMarketPanelStatus == AutoMarketPanelModel.StatusFilter.NotOnList
        && cfgJson.Contains($"\"AutoMarketPanelStatus\":{(int)cfg.AutoMarketPanelStatus}"),
      $"{cfg.AutoMarketPanelStatus} / {cfgJson.Split(',').First(s => s.Contains("AutoMarketPanelStatus"))}");
    check("185 after the click, PanelRows over the SAME saved key hides every on-list row",
      Ids(AutoMarketPanelModel.PanelRows(Rows(false), cfg.AutoMarketPanelStatus, 0)) == "5114n,5111n,5113n",
      Ids(AutoMarketPanelModel.PanelRows(Rows(false), cfg.AutoMarketPanelStatus, 0)));
    cfg.AutoMarketPanelStatus = FromPill(2, cfg.AutoMarketPanelStatus); // then the "On list" click
    check("185 the reverse click shows only the on-list rows through the same key",
      Ids(AutoMarketPanelModel.PanelRows(Rows(true), cfg.AutoMarketPanelStatus, 0)) == "5113n",
      Ids(AutoMarketPanelModel.PanelRows(Rows(true), cfg.AutoMarketPanelStatus, 0)));

    // ---- 186. Add-under-filter: the added row leaves on the NEXT recomputation, order kept ----
    // (Build sorts not-listed rows by name: Ash Lumber 5114 < Iron Ore 5111 < Mandrake 5113.)
    var before = AutoMarketPanelModel.PanelRows(Rows(false), AutoMarketPanelModel.StatusFilter.NotOnList, 0);
    var clickedRow = before[2]; // the panel's Add button on the LAST visible row (the shift hazard)
    check("186 control: the last visible row is mandrake and it is not on the list",
      clickedRow.ItemId == Herb && clickedRow.Kind == AutoMarketPanelModel.RowKind.NotListed && Ids(before) == "5114n,5111n,5113n", $"{clickedRow.ItemId}/{clickedRow.Kind} rows={Ids(before)}");
    // The Add click writes the entry the window's row button writes (GetOrAddAutoMarketItem);
    // the NEXT frame re-reads the bags and recomputes - which is Rows(true) over the same filter.
    var after = AutoMarketPanelModel.PanelRows(Rows(true), AutoMarketPanelModel.StatusFilter.NotOnList, 0);
    check("186 the added row is gone from the 'Not on list' list on the next recomputation",
      !after.Any(r => r.ItemId == clickedRow.ItemId && r.Hq == clickedRow.Hq), Ids(after));
    check("186 only that row left - every other visible row keeps its exact position (no shift to misclick)",
      after.Count == before.Count - 1
        && before.Where(r => !(r.ItemId == clickedRow.ItemId && r.Hq == clickedRow.Hq)).Select(r => r.ItemId)
          .SequenceEqual(after.Select(r => r.ItemId)),
      $"before={Ids(before)} after={Ids(after)}");
    check("186 under All the added row is still listed, now as OnList - the add changed nothing else",
      AutoMarketPanelModel.PanelRows(Rows(true), AutoMarketPanelModel.StatusFilter.All, 0)
        .First(r => r.ItemId == Herb).Kind == AutoMarketPanelModel.RowKind.OnList,
      Ids(AutoMarketPanelModel.PanelRows(Rows(true), AutoMarketPanelModel.StatusFilter.All, 0)));

    // ---- 187. The empty-state text and the panel-side wiring ----
    check("187 the model exposes EmptyStateText(savedStatus, categoryNarrowed, anyMarketable)", MEmpty != null, "EmptyStateText not found on AutoMarketPanelModel");
    check("187 bags with nothing marketable keep the plain 'nothing marketable' line",
      Empty(AutoMarketPanelModel.StatusFilter.All, false, false) == "Empty · nothing marketable is in the bags right now.",
      Empty(AutoMarketPanelModel.StatusFilter.All, false, false));
    check("187 'Not on list' with an empty result says everything is already on the list",
      Empty(AutoMarketPanelModel.StatusFilter.NotOnList, false, true) == "Empty · everything marketable in your bags is already on the list.",
      Empty(AutoMarketPanelModel.StatusFilter.NotOnList, false, true));
    check("187 'On list' with an empty result says nothing in the bags is on the list",
      Empty(AutoMarketPanelModel.StatusFilter.OnList, false, true) == "Empty · nothing in your bags is on the Auto-Market list right now.",
      Empty(AutoMarketPanelModel.StatusFilter.OnList, false, true));
    check("187 a narrowed category keeps the generic wording (the status text would claim too much)",
      Empty(AutoMarketPanelModel.StatusFilter.NotOnList, true, true).Contains("match the status or category filters"),
      Empty(AutoMarketPanelModel.StatusFilter.NotOnList, true, true));
    check("187 Excluded with an empty result keeps the generic wording too",
      Empty(AutoMarketPanelModel.StatusFilter.Excluded, false, true).Contains("match the status or category filters"),
      Empty(AutoMarketPanelModel.StatusFilter.Excluded, false, true));

    // Source-scan pins: the panel draws the pills, maps their clicks and writes the shared key.
    var roots = new[]
    {
      Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
      Path.Combine("src", "LazyMarketCompanion"),
    };
    var root = roots.Where(Directory.Exists).FirstOrDefault() ?? "";
    var winPath = Path.Combine(root, "Windows", "AutoMarketPanelWindow.cs");
    check("187 scan: the panel window source is found", root.Length > 0 && File.Exists(winPath), $"root={root}");
    if (root.Length == 0 || !File.Exists(winPath))
      return;
    var win = File.ReadAllText(winPath);
    var frame = SliceMethod(win, "private void DrawFrame");
    var table = SliceMethod(win, "private static void DrawTable");
    check("187 scan: DrawFrame is found (control)", frame.Length > 0, "");
    check("187 scan: DrawFrame builds the pills from StatusPills over the counts",
      frame.Contains("AutoMarketPanelModel.StatusPills(") && frame.Contains("MarketChrome.NavTab("), "");
    check("187 scan: DrawFrame maps the click with StatusFromPill and writes the shared saved key",
      frame.Contains("AutoMarketPanelModel.StatusFromPill(") && frame.Contains("c.AutoMarketPanelStatus = ") && frame.Contains(".Save()"), "");
    check("187 scan: the table's empty state comes from EmptyStateText with the category and bag state",
      table.Contains("AutoMarketPanelModel.EmptyStateText("), "");
    check("187 scan: the open log line names the active filter (live-check evidence)",
      frame.Contains("filter={status}"), "");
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
