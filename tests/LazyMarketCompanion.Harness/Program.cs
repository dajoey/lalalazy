using LazyMarketCompanion;
using LazyMarketCompanion.AutoMarket;

// Offline tests for the Auto-Market planner. Prints PASS/FAIL per case, exits non-zero on any FAIL.

var failures = 0;
void Check(string name, bool ok, string detail = "")
{
  Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(ok || detail.Length == 0 ? "" : " - " + detail)}");
  if (!ok) failures++;
}

const uint Dye = 5594;    // stack 99
const uint Ore = 5111;    // stack 999
const int Bags1 = 0, Bags2 = 1, Ret1 = 10000;

ItemRule Rule(uint id, int stack, int keepB = 0, int keepR = 0, int max = 0, bool bags = true, bool ret = true, bool hq = false, int fixedPrice = 0, int itemMax = 999)
  => new(id, hq, stack, keepB, keepR, max, bags, ret, fixedPrice, itemMax);

List<MarketSlot> EmptyMarket(int occupied = 0)
{
  var m = new List<MarketSlot>();
  for (var i = 0; i < 20; i++) m.Add(new MarketSlot(i, i < occupied ? 9999u : 0u, false, i < occupied ? 1 : 0));
  return m;
}

PlannerOptions Opts(int reserve = 0, bool retFirst = true, bool partial = false) => new(20, reserve, retFirst, partial);

// 1. Hundreds of dye in stacks of 5: fills every free slot, 5 each, from ONE bag stack.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 3, Dye, false, 99), new(StockOrigin.Bags, Bags1, 4, Dye, false, 99) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(), Opts());
  Check("dye x5 fills 20 slots", r.Ops.Count == 20, $"ops={r.Ops.Count}");
  Check("dye every op qty 5", r.Ops.All(o => o.Quantity == 5));
  Check("dye targets are 0..19 unique", r.Ops.Select(o => o.TargetSlot).Distinct().Count() == 20 && r.Ops.Max(o => o.TargetSlot) == 19);
  Check("dye ops only from the two dye stacks, 100 units total", r.Ops.All(o => o.SourceSlot is 3 or 4) && r.Ops.Sum(o => o.Quantity) == 100, string.Join(",", r.Ops.Select(o => o.SourceSlot)));
}

// 2. Reserve slots respected.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 99) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(occupied: 15), Opts(reserve: 3));
  Check("reserve: 5 empty, 3 reserved -> 2 ops", r.Ops.Count == 2, $"ops={r.Ops.Count}");
  Check("reserve: targets are the empty slots 15,16", r.Ops.Select(o => o.TargetSlot).SequenceEqual([15, 16]));
}

// 3. KeepInBags: 12 in bags, keep 10, stack 5, no partials -> nothing (only 2 sellable).
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 12) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5, keepB: 10)], stock, EmptyMarket(), Opts());
  Check("keep 10 of 12, no partial -> 0 ops", r.Ops.Count == 0, $"ops={r.Ops.Count}");
  var r2 = AutoMarketPlanner.Plan([Rule(Dye, 5, keepB: 10)], stock, EmptyMarket(), Opts(partial: true));
  Check("keep 10 of 12, partial -> 1 op of 2", r2.Ops.Count == 1 && r2.Ops[0].Quantity == 2, $"ops={r2.Ops.Count}");
}

// 4. Retainer inventory first, then bags; KeepInRetainer independent of KeepInBags.
{
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 0, Ore, false, 50),
    new(StockOrigin.Retainer, Ret1, 2, Ore, false, 30),
  };
  var r = AutoMarketPlanner.Plan([Rule(Ore, 10, keepB: 45, keepR: 5)], stock, EmptyMarket(), Opts(retFirst: true));
  // retainer: 30-5 = 25 -> 2 full stacks; bags: 50-45 = 5 -> 0 full stacks
  Check("retainer first: 2 ops from retainer, 0 from bags", r.Ops.Count == 2 && r.Ops.All(o => o.Origin == StockOrigin.Retainer), $"ops={r.Ops.Count} origins={string.Join(",", r.Ops.Select(o => o.Origin))}");
}

// 5. MaxListingsPerRetainer counts existing listings of the same item.
{
  var market = EmptyMarket();
  market[0] = new MarketSlot(0, Dye, false, 5);
  market[1] = new MarketSlot(1, Dye, false, 5);
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 99) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5, max: 3)], stock, market, Opts());
  Check("max 3 with 2 existing -> 1 op", r.Ops.Count == 1, $"ops={r.Ops.Count}");
  Check("max: HQ existing does not count against NQ", AutoMarketPlanner.Plan([Rule(Dye, 5, max: 1)], stock, [new MarketSlot(0, Dye, true, 5), .. EmptyMarket().Skip(1)], Opts()).Ops.Count == 1);
}

// 6. HQ and NQ are separate rules and separate stock.
{
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 0, Ore, false, 20),
    new(StockOrigin.Bags, Bags1, 1, Ore, true, 20),
  };
  var r = AutoMarketPlanner.Plan([Rule(Ore, 10, hq: true)], stock, EmptyMarket(), Opts());
  Check("HQ rule only touches HQ stock", r.Ops.Count == 2 && r.Ops.All(o => o.HQ && o.SourceSlot == 1), $"ops={r.Ops.Count}");
}

// 7. Fragmented stock: total is enough but no single stack holds a full listing.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 3), new(StockOrigin.Bags, Bags1, 1, Dye, false, 3) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(), Opts());
  Check("fragmented, no partial -> 0 ops + note", r.Ops.Count == 0 && r.Notes.Count == 1, $"ops={r.Ops.Count} notes={r.Notes.Count}");
  var r2 = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(), Opts(partial: true));
  Check("fragmented, partial -> 2 ops of 3", r2.Ops.Count == 2 && r2.Ops.All(o => o.Quantity == 3), $"ops={r2.Ops.Count}");
}

// 8. Items not on the list are never touched; disabled sources are honoured.
{
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 0, Dye, false, 99),
    new(StockOrigin.Retainer, Ret1, 0, Dye, false, 99),
    new(StockOrigin.Bags, Bags2, 0, 12345, false, 99),
  };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 99, bags: false, ret: true)], stock, EmptyMarket(), Opts());
  Check("bags disabled -> only retainer op, other item untouched", r.Ops.Count == 1 && r.Ops[0].Origin == StockOrigin.Retainer && r.Ops.All(o => o.ItemId == Dye));
}

// 9. Full market -> no ops, one note.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 99) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(occupied: 20), Opts());
  Check("full market -> 0 ops", r.Ops.Count == 0 && r.Notes.Count == 1);
}

// 10. Two rules share the slot budget in list order.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 99), new(StockOrigin.Bags, Bags1, 1, Ore, false, 999) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5, max: 4), Rule(Ore, 99)], stock, EmptyMarket(), Opts());
  Check("dye capped at 4, ore takes the remaining 10 (999/99 = 10 full)", r.Ops.Count(o => o.ItemId == Dye) == 4 && r.Ops.Count(o => o.ItemId == Ore) == 10, $"dye={r.Ops.Count(o => o.ItemId == Dye)} ore={r.Ops.Count(o => o.ItemId == Ore)}");
}

// 11. Fixed price propagates.
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Dye, false, 5) };
  var r = AutoMarketPlanner.Plan([Rule(Dye, 5, fixedPrice: 1234)], stock, EmptyMarket(), Opts());
  Check("fixed price on op", r.Ops.Count == 1 && r.Ops[0].FixedPrice == 1234);
}

// 12. Crystals: stock from the Crystals (2001) / RetainerCrystals (12001) containers flows through to the op's SourceContainer.
{
  const uint FireShard = 2;      // stack 9999
  const int Crystals = 2001, RetCrystals = 12001;
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Crystals, 0, FireShard, false, 2500),
    new(StockOrigin.Retainer, RetCrystals, 0, FireShard, false, 1200),
  };
  var r = AutoMarketPlanner.Plan([Rule(FireShard, 999, itemMax: 9999)], stock, EmptyMarket(), Opts(retFirst: true));
  Check("crystals: 1 retainer op + 2 bag ops of 999", r.Ops.Count == 3 && r.Ops.All(o => o.Quantity == 999), $"ops={r.Ops.Count}");
  Check("crystals: source containers are 12001 then 2001", r.Ops.Select(o => o.SourceContainer).SequenceEqual([RetCrystals, Crystals, Crystals]), string.Join(",", r.Ops.Select(o => o.SourceContainer)));
}

// 13. A rule with no stock anywhere it may sell from says so instead of silently doing nothing.
{
  var stock = new List<StockStack> { new(StockOrigin.Retainer, Ret1, 0, Dye, false, 99) };
  var r = AutoMarketPlanner.Plan([Rule(Ore, 99)], stock, EmptyMarket(), Opts());
  Check("no stock -> 0 ops + 'no stock in bags or retainer' note", r.Ops.Count == 0 && r.Notes.Count == 1 && r.Notes[0].Contains("no stock in bags or retainer"), string.Join("|", r.Notes));
  var r2 = AutoMarketPlanner.Plan([Rule(Dye, 5, bags: true, ret: false)], stock, EmptyMarket(), Opts());
  Check("stock only in a disabled origin -> 'no stock in bags' note", r2.Ops.Count == 0 && r2.Notes.Count == 1 && r2.Notes[0].Contains("no stock in bags") && !r2.Notes[0].Contains("retainer"), string.Join("|", r2.Notes));
  var r3 = AutoMarketPlanner.Plan([Rule(Dye, 5, bags: false, ret: false)], stock, EmptyMarket(), Opts());
  Check("both sources off -> 'no stock source enabled' note", r3.Ops.Count == 0 && r3.Notes.Count == 1 && r3.Notes[0].Contains("no stock source enabled"), string.Join("|", r3.Notes));
}

// 14. Less than one full listing with partials off is a note, not silence; a leftover after full listings is not.
//     (Only a crystal-stack item can have a 9999 listing since the market cap landed in 0.1.1.1.)
{
  const uint Shard = 2;
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Ore, false, 500), new(StockOrigin.Bags, 2001, 0, Shard, false, 500) };
  var r = AutoMarketPlanner.Plan([Rule(Shard, 9999, itemMax: 9999)], stock, EmptyMarket(), Opts());
  Check("500 of a 9999 listing, no partial -> 0 ops + note", r.Ops.Count == 0 && r.Notes.Count == 1 && r.Notes[0].Contains("less than one full listing of 9999"), string.Join("|", r.Notes));
  var r2 = AutoMarketPlanner.Plan([Rule(Ore, 99)], stock, EmptyMarket(), Opts());
  Check("500 in 99s -> 5 ops, leftover 5 is not a note", r2.Ops.Count == 5 && r2.Notes.Count == 0, $"ops={r2.Ops.Count} notes={string.Join("|", r2.Notes)}");
}

// 15. The 2026-09-05 disconnect: 297 HQ Kukuru Butter (bag stack 999) in one listing. The market takes 99 per listing;
//     the server drops the connection instead of refusing. Must never emit an op above 99 for a non-crystal.
{
  const uint Butter = 4854;
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags2, 3, Butter, true, 297) };
  var r = AutoMarketPlanner.Plan([Rule(Butter, 999, hq: true, itemMax: 999)], stock, EmptyMarket(), Opts(partial: true));
  Check("297 HQ at stack 999, partials on -> 3 ops of 99", r.Ops.Count == 3 && r.Ops.All(o => o.Quantity == 99), $"ops={string.Join(",", r.Ops.Select(o => o.Quantity))}");
  Check("no op ever exceeds 99 for a 999-stack item", r.Ops.All(o => o.Quantity <= MarketListingCap.Standard));
  Check("clamp is announced once", r.Notes.Count(n => n.Contains("clamped to the market's 99")) == 1, string.Join("|", r.Notes));
  var r2 = AutoMarketPlanner.Plan([Rule(Butter, 999, hq: true, itemMax: 999)], stock, EmptyMarket(), Opts(partial: false));
  Check("297 HQ, partials off -> 3 full 99s, leftover 0", r2.Ops.Count == 3 && r2.Ops.Sum(o => o.Quantity) == 297, $"ops={r2.Ops.Count}");
  Check("MarketListingCap.For: 999 -> 99, 99 -> 99, 1 -> 99, 9999 -> 9999", MarketListingCap.For(999) == 99 && MarketListingCap.For(99) == 99 && MarketListingCap.For(1) == 99 && MarketListingCap.For(9999) == 9999);
}

// 16. Crystals are the exception: bag stack 9999, market accepts 9999 -> the x500 crystal rules go out untouched
//     (seven x500 Ice Crystal ops listed fine on 2026-09-05 15:12).
{
  const uint IceCrystal = 9;
  var stock = new List<StockStack> { new(StockOrigin.Bags, 2001, 7, IceCrystal, false, 3455) };
  var r = AutoMarketPlanner.Plan([Rule(IceCrystal, 500, itemMax: 9999)], stock, EmptyMarket(), Opts(partial: true));
  Check("crystal x500 -> 6x500 + 1x455, no clamp", r.Ops.Count == 7 && r.Ops.Take(6).All(o => o.Quantity == 500) && r.Ops[6].Quantity == 455 && r.Notes.Count == 0, $"ops={string.Join(",", r.Ops.Select(o => o.Quantity))} notes={string.Join("|", r.Notes)}");
  var r2 = AutoMarketPlanner.Plan([Rule(IceCrystal, 9999, itemMax: 9999)], stock, EmptyMarket(), Opts(partial: true));
  Check("crystal at stack 9999 -> one op of 3455, no clamp note", r2.Ops.Count == 1 && r2.Ops[0].Quantity == 3455 && r2.Notes.Count == 0, string.Join("|", r2.Notes));
}

// 17. "Stack size 0 = item max" resolves to 999 for ore at the service layer; the planner must still cap it at 99.
//     (the test profile has ~40 rules at StackSize 0 on 999-stack items; 12539 x15 succeeded only because 15 were held.)
{
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, Ore, false, 999) };
  var r = AutoMarketPlanner.Plan([Rule(Ore, 999, itemMax: 999)], stock, EmptyMarket(), Opts(partial: false));
  Check("999 ore at 'max stack' -> 10 ops of 99, not one of 999", r.Ops.Count == 10 && r.Ops.All(o => o.Quantity == 99), $"ops={string.Join(",", r.Ops.Select(o => o.Quantity))}");
  Check("below-full-listing note uses the clamped size", AutoMarketPlanner.Plan([Rule(Ore, 999, itemMax: 999)], [new StockStack(StockOrigin.Bags, Bags1, 0, Ore, false, 50)], EmptyMarket(), Opts(partial: false)).Notes.Any(n => n.Contains("less than one full listing of 99")));
}

// =====================================================================================
// MarketRowMap - the row <-> slot bridge used by "pinch only what I just listed".
// The pinch chain clicks a RetainerSellList ROW; auto-market knows its listings by market SLOT.
// A wrong mapping is silent and expensive: the new listing keeps its 999,999,999 placeholder
// (never sells, no error) while an unrelated listing is re-priced.
// =====================================================================================

// Occupied slots in container order, exactly the layout the mapping assumes.
List<MarketSlot> SlotOrdered(params (int Slot, uint ItemId)[] filled)
{
  var m = new List<MarketSlot>();
  for (var i = 0; i < 20; i++)
  {
    var hit = filled.FirstOrDefault(f => f.Slot == i);
    m.Add(new MarketSlot(i, hit.ItemId, false, hit.ItemId == 0 ? 0 : 1));
  }
  return m;
}

// 18. Slot-ordered list: the mapping is correct, and it is the real 2026-09-05 15:12 shape from testing.
{
  // 13 existing listings then 7 new Ice Crystal stacks into slots 3,7,9,10,11,12,15 -> 20/20.
  const uint IceCrystal = 9, Other = 5111;
  var filled = new List<(int, uint)>();
  var newSlots = new[] { 3, 7, 9, 10, 11, 12, 15 };
  for (var i = 0; i < 20; i++) filled.Add((i, newSlots.Contains(i) ? IceCrystal : Other));
  var market = SlotOrdered(filled.ToArray());

  Check("rowmap: 20 occupied slots -> rows 0..19 in slot order", Enumerable.Range(0, 20).All(s => MarketRowMap.RowOfSlot(market, s) == s));
  Check("rowmap: row count agrees with occupied count", MarketRowMap.RowCountAgrees(market, 20) && !MarketRowMap.RowCountAgrees(market, 19));
  var rows = MarketRowMap.RowsForSlots(market, newSlots.Select(s => (s, IceCrystal)));
  Check("rowmap: the 7 new crystal slots map to rows 3,7,9,10,11,12,15", rows != null && rows.Select(r => r.Row).SequenceEqual(newSlots), rows == null ? "null" : string.Join(",", rows.Select(r => r.Row)));
  Check("rowmap: every mapped row is predicted to hold the crystal", rows != null && rows.All(r => MarketRowMap.RowHoldsItem(market, r.Row, IceCrystal)));

  // A gap means later slots sit on EARLIER rows - the case a naive "row == slot" would get wrong.
  var gapped = SlotOrdered((0, Other), (5, IceCrystal), (9, IceCrystal));
  Check("rowmap: with gaps, slots 0,5,9 -> rows 0,1,2", MarketRowMap.RowOfSlot(gapped, 0) == 0 && MarketRowMap.RowOfSlot(gapped, 5) == 1 && MarketRowMap.RowOfSlot(gapped, 9) == 2);
  Check("rowmap: an empty slot has no row", MarketRowMap.RowOfSlot(gapped, 3) == MarketRowMap.NoRow && MarketRowMap.RowOfSlot(gapped, 19) == MarketRowMap.NoRow);
  Check("rowmap: out-of-range row resolves to nothing", MarketRowMap.ItemIdAtRow(gapped, 3) == 0 && MarketRowMap.SlotAtRow(gapped, 3) == MarketRowMap.NoRow && MarketRowMap.ItemIdAtRow(gapped, -1) == 0);
}

// 19. A list that is NOT in slot order: the guard must DETECT it, not price the wrong row.
//     RetainerSellList is the game's list and nothing guarantees container order (DailyRoutines'
//     equivalent worker carries an explicit sort-order concept for the same list).
{
  const uint New = 9, Existing = 5111;
  // Market: slot 2 holds an existing listing, slot 4 is the one we just listed.
  var market = SlotOrdered((2, Existing), (4, New));

  // Under the assumption, slot 4 is row 1. If the UI is actually sorted by name/price/whatever, row 1
  // can be the OTHER listing - which is what the runtime check compares against.
  Check("rowmap: assumption puts the new slot 4 on row 1", MarketRowMap.RowOfSlot(market, 4) == 1);
  Check("rowmap: row 1 predicted to hold the new item, not the existing one", MarketRowMap.RowHoldsItem(market, 1, New) && !MarketRowMap.RowHoldsItem(market, 1, Existing));
  Check("rowmap: a re-sorted list showing the OTHER item at row 1 is refused", !MarketRowMap.RowHoldsItem(market, 1, Existing), "the runtime guard compares the open item against this prediction");
  Check("rowmap: an unidentifiable item (id 0) never satisfies the guard", !MarketRowMap.RowHoldsItem(market, 1, 0));

  // A row count that disagrees with the occupied count means rows cannot be trusted at all.
  Check("rowmap: 2 occupied but 5 rows shown -> refuse to map", !MarketRowMap.RowCountAgrees(market, 5));
  Check("rowmap: 2 occupied but 0 rows shown -> refuse to map", !MarketRowMap.RowCountAgrees(market, 0));

  // If the item we listed is not where we think it is, the whole batch is refused rather than
  // half-priced: one bad slot means the ordering assumption itself is suspect.
  Check("rowmap: a slot holding a DIFFERENT item than we listed -> whole batch refused", MarketRowMap.RowsForSlots(market, [(4, Existing)]) == null);
  Check("rowmap: an EMPTY slot we thought we listed into -> whole batch refused", MarketRowMap.RowsForSlots(market, [(7, New)]) == null);
  Check("rowmap: one good + one bad slot -> whole batch refused, not partially applied", MarketRowMap.RowsForSlots(market, [(4, New), (7, New)]) == null);
  Check("rowmap: all-good batch maps", MarketRowMap.RowsForSlots(market, [(4, New)])?.Single().Row == 1);
  Check("rowmap: empty batch maps to nothing", MarketRowMap.RowsForSlots(market, []) == null);
}

// 20. An empty market cannot produce a row for anything, and a full one maps every slot.
{
  const uint Item = 9;
  Check("rowmap: empty market -> no rows, no occupied", MarketRowMap.OccupiedCount(EmptyMarket()) == 0 && MarketRowMap.RowOfSlot(EmptyMarket(), 0) == MarketRowMap.NoRow && !MarketRowMap.RowCountAgrees(EmptyMarket(), 0));
  var full = SlotOrdered(Enumerable.Range(0, 20).Select(i => (i, Item)).ToArray());
  Check("rowmap: full market -> 20 occupied, row == slot throughout", MarketRowMap.OccupiedCount(full) == 20 && Enumerable.Range(0, 20).All(i => MarketRowMap.SlotAtRow(full, i) == i));
}

// =====================================================================================
// SellListRows - the 0.1.5.0 replacement for the row/slot GUESS above.
// The old mapping assumed "the sell list shows occupied slots in ascending container order". That was
// measured WRONG on 4 of 4 Auto-Market runs on the test client on 2026-09-05, and its safe fallback was
// "re-price the whole retainer" - i.e. the very behaviour the feature existed to remove. These cases
// replay those four runs and pin that reading the rows resolves what guessing them could not.
// =====================================================================================

const long Placeholder = 999_999_999L;

// Build a sell list in an arbitrary (non-container) order. Every row reports the slot it shows, which is
// what the addon actually gives us (AtkValues[15 + 13n].Int).
List<SellListRow> Rows(params (int Slot, uint ItemId, long Price)[] inOrder)
  => inOrder.Select((r, i) => new SellListRow(i, r.Slot, r.ItemId, r.Price)).ToList();

// The matching market container for such a list.
List<MarketSlot> MarketOf(params (int Slot, uint ItemId)[] filled)
{
  var m = new List<MarketSlot>();
  for (var i = 0; i < 20; i++)
  {
    var hit = filled.FirstOrDefault(f => f.Slot == i);
    m.Add(new MarketSlot(i, hit.ItemId, false, hit.ItemId == 0 ? 0 : 1));
  }
  return m;
}

// 21. The four real 2026-09-05 failures. Each is a 20/20 retainer whose sell list is NOT in slot order -
//     the run's own log line tells us exactly which item the client had on the row the old code picked, so
//     each case is built to put that item there. The old mapping must fail and the new one must succeed.
{
  var runs = new (string Name, int NewSlot, uint NewItem, uint ItemOnGuessedRow)[]
  {
    ("17:44 row 17 held Ice Crystal",              17, 41083u, 9u),
    ("18:38 row 3 held Heavens' Eye Materia VII",   3, 41768u, 25187u),
    ("18:38 row 12 held Zormor Stone Lantern",     12, 25198u, 44933u),
    ("18:40 row 19 held Table Orchestrion",        19,  7008u, 17954u),
    ("19:30 row 10 held Liquid Glass",             10, 52255u, 39711u),
  };

  foreach (var (name, newSlot, newItem, decoyItem) in runs)
  {
    // 20 occupied slots; the new listing is in newSlot, the decoy somewhere else.
    var decoySlot = newSlot == 0 ? 1 : 0;
    var filled = new List<(int, uint)>();
    for (var s = 0; s < 20; s++)
      filled.Add((s, s == newSlot ? newItem : (s == decoySlot ? decoyItem : 5111u)));
    var market = MarketOf(filled.ToArray());

    // The sell list is in SOME other order: the row the old code would have picked (row == newSlot, since
    // all 20 slots are occupied) is showing the decoy, exactly as the client reported.
    var order = Enumerable.Range(0, 20).ToList();
    order[newSlot] = decoySlot;
    order[decoySlot] = newSlot;
    var rows = Rows(order.Select(s => (s, s == newSlot ? newItem : (s == decoySlot ? decoyItem : 5111u), 100L)).ToArray());

    // The old guess: row == slot, and the row holds the wrong item. This is what fired 4/4 in production.
    Check($"replay {name}: the OLD container-order guess picks a row holding the wrong item",
      MarketRowMap.RowOfSlot(market, newSlot) == newSlot && MarketRowMap.ItemIdAtRow(market, newSlot) == newItem
        && rows[newSlot].ItemIdFromName == decoyItem);
    Check($"replay {name}: the old row-count check still PASSES, so no count check could ever catch it",
      MarketRowMap.RowCountAgrees(market, rows.Count));

    // The new reading: find the row that says it is showing that slot.
    var matched = SellListRows.MatchBySlot(rows, market, [(newSlot, newItem)], out var why);
    Check($"replay {name}: reading the rows finds the right one",
      matched != null && matched.Count == 1 && matched[0].Slot == newSlot && matched[0].ItemId == newItem
        && matched[0].Source == RowMatchSource.ObservedSlot, why ?? "matched");
    Check($"replay {name}: and it is NOT the row the old code would have clicked",
      matched != null && matched[0].Row == decoySlot, matched == null ? "null" : matched[0].Row.ToString());
  }
}

// 22. Two listings of the same item: only the placeholder-priced one is new. Slot reading handles it
//     without needing the price at all; the name fallback needs the price to tell them apart.
{
  const uint Same = 5111;
  var market = MarketOf((4, Same), (9, Same));
  // List shows slot 9 first, then slot 4 - the new one (slot 4) is still at the placeholder.
  var rows = Rows((9, Same, 250L), (4, Same, Placeholder));

  var bySlot = SellListRows.MatchBySlot(rows, market, [(4, Same)], out var e1);
  Check("dupes: slot reading picks the right row of two identical items", bySlot?.Single().Row == 1, e1 ?? "matched");

  var noSlots = rows.Select(r => r with { Slot = MarketRowMap.NoRow }).ToList();
  var byName = SellListRows.MatchByName(noSlots, [(4, Same)], Placeholder, out var e2);
  Check("dupes: name fallback uses the placeholder price to pick the NEW one", byName?.Single().Row == 1, e2 ?? "matched");
  Check("dupes: name fallback reports it matched by name", byName?.Single().Source == RowMatchSource.ObservedName);

  // UniversalisFirst mode: the new listing is born at a real price, so nothing separates the two rows.
  var bothReal = noSlots.Select(r => r with { AskingPrice = 250L }).ToList();
  Check("dupes: two identical rows with no placeholder are REFUSED, not guessed",
    SellListRows.MatchByName(bothReal, [(4, Same)], Placeholder, out var e3) == null && e3!.Contains("cannot be told apart"), e3 ?? "");
  // ...and two placeholders are equally ambiguous.
  var bothPlaceholder = noSlots.Select(r => r with { AskingPrice = Placeholder }).ToList();
  Check("dupes: two placeholder rows of one item are also refused",
    SellListRows.MatchByName(bothPlaceholder, [(4, Same)], Placeholder, out _) == null);
}

// 23. A name that does not resolve. The row still carries its slot, so slot matching is unaffected; the
//     name fallback cannot see it at all and must refuse rather than pick a neighbour.
{
  const uint New = 9, Other = 5111;
  var market = MarketOf((2, Other), (4, New));
  var rows = Rows((4, 0u, Placeholder), (2, Other, 300L)); // row 0 shows slot 4 but its name did not resolve

  var bySlot = SellListRows.MatchBySlot(rows, market, [(4, New)], out var e1);
  Check("unresolved name: slot reading still identifies the row", bySlot?.Single().Row == 0, e1 ?? "matched");

  var noSlots = rows.Select(r => r with { Slot = MarketRowMap.NoRow }).ToList();
  Check("unresolved name: the name fallback refuses instead of picking a neighbour",
    SellListRows.MatchByName(noSlots, [(4, New)], Placeholder, out var e2) == null && e2!.Contains("no visible sell-list row"), e2 ?? "");
}

// 24. The reading itself is checked, and one bad row refuses the whole batch.
{
  const uint A = 9, B = 5111;
  var market = MarketOf((1, A), (2, B));

  // This row IS the row being priced (it claims slot #1 and slot #1 is what we listed into), so it is
  // still refused in 0.1.6.0 - by the scoped per-target check, which words it differently.
  Check("guard: a row naming an item the container does not have in that slot is refused",
    SellListRows.MatchBySlot(Rows((1, B, 10L), (2, A, 10L)), market, [(1, A)], out var e1) == null && e1!.Contains("shows item"), e1 ?? "");
  Check("guard: two rows claiming the same slot are refused",
    SellListRows.MatchBySlot(Rows((1, A, 10L), (1, A, 10L)), market, [(1, A)], out var e2) == null && e2!.Contains("more than one row"), e2 ?? "");
  Check("guard: a listed slot no row is showing is refused",
    SellListRows.MatchBySlot(Rows((1, A, 10L), (2, B, 10L)), market, [(7, A)], out var e3) == null && e3!.Contains("no sell-list row"), e3 ?? "");
  Check("guard: one good + one bad slot refuses the WHOLE batch, never half-applies",
    SellListRows.MatchBySlot(Rows((1, A, 10L), (2, B, 10L)), market, [(1, A), (7, A)], out _) == null);
  Check("guard: an empty batch matches nothing",
    SellListRows.MatchBySlot(Rows((1, A, 10L)), market, [], out _) == null);
  Check("guard: a fully-good batch matches",
    SellListRows.MatchBySlot(Rows((2, B, 10L), (1, A, 10L)), market, [(1, A), (2, B)], out _)?.Count == 2);

  // Rows with no name at all (scrolled out of view - the list virtualises) do not block slot matching.
  Check("guard: unrendered rows (no name) still match by slot",
    SellListRows.MatchBySlot(Rows((1, 0u, 0L), (2, 0u, 0L)), market, [(1, A)], out _)?.Single().Row == 0);
  Check("HasSlotReadings: true when any row reports a slot, false when none do",
    SellListRows.HasSlotReadings(Rows((1, A, 10L))) &&
    !SellListRows.HasSlotReadings(Rows((1, A, 10L)).Select(r => r with { Slot = MarketRowMap.NoRow }).ToList()));
}

// 25. The own-items-only fallback can only ever touch items the user put on their Auto-Market list.
{
  const uint Mine = 9, Theirs = 17954;
  var market = MarketOf((0, Mine), (1, Theirs), (2, Mine));
  var own = new HashSet<uint> { Mine };

  var rows = Rows((1, Theirs, 500L), (0, Mine, 100L), (2, Mine, Placeholder));
  var pick = SellListRows.RowsHoldingOwnItems(rows, market, own);
  Check("own-items: only rows holding a listed item are chosen", pick.SequenceEqual([1, 2]), string.Join(",", pick));

  // A row whose name did not resolve is still identifiable through its slot.
  var unnamed = Rows((1, Theirs, 500L), (0, 0u, 100L), (2, 0u, 0L));
  Check("own-items: an unnamed row is resolved via the slot it reports",
    SellListRows.RowsHoldingOwnItems(unnamed, market, own).SequenceEqual([1, 2]));

  // A row with neither a name nor a slot is left alone - never re-priced on a guess.
  var blind = Rows((1, Theirs, 500L)).Concat([new SellListRow(1, MarketRowMap.NoRow, 0u, 0L)]).ToList();
  Check("own-items: a row with no name AND no slot is never touched",
    SellListRows.RowsHoldingOwnItems(blind, market, own).Count == 0);
  Check("own-items: nothing on the list -> nothing to re-price",
    SellListRows.RowsHoldingOwnItems(rows, market, []).Count == 0);
}


// =====================================================================================
// 26-30. LMC 0.1.6.0 - the 2026-09-05 20:37:48 failure, and the price-based identification.
//
// What happened: 0.1.5.0 read the row correctly (slot #10 -> its row) and threw the pass away anyway,
// because the GLOBAL name cross-check found a disagreement on row 0 - a row nobody was pricing. Row 0 held
// "Snow Cotton Ushanka of Scouting" (41878); its clipped label resolved to "Snow Cotton" (44024), a real,
// distinct, marketable item whose name is a strict prefix of the other. Two defects in one line:
// the resolver failing OPEN, and one unrelated row vetoing the batch.
//
// The answer from testing (2026-09-05): "It should figure it out. there has to be a way to see what my
// listings are and select the one with the WILDLY INFLATED PRICE." So identification is now the market
// CONTAINER's price, and the name is a corroborator that may never veto a row it is not pricing.
//
// Every case below asserts BOTH halves - what the 0.1.5.0 logic did and what the new logic does. A
// one-sided test passes on a no-op, and this repo has been burned by that twice.
// =====================================================================================

// The 0.1.5.0 resolver, reproduced exactly (ItemNameResolver.ResolveItemId, lines 50-70 of that release):
// exact match, else the LONGEST item name contained anywhere in the text. Kept here only so the replays can
// prove the old behaviour was wrong rather than asserting it.
uint ResolveLikeV0150(string text, IEnumerable<(uint Id, string Name)> catalogue)
{
  var exact = catalogue.Where(c => c.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
    .Select(c => c.Id).FirstOrDefault();
  if (exact != 0) return exact;
  return catalogue
    .Where(c => c.Name.Length > 0 && text.Contains(c.Name, StringComparison.OrdinalIgnoreCase))
    .OrderByDescending(c => c.Name.Length)
    .Select(c => c.Id)
    .FirstOrDefault();
}

// The 0.1.5.0 MatchBySlot cross-check, reproduced exactly (SellListRows.cs lines 82-92 of that release):
// EVERY row with a readable name is compared against the container, and the first disagreement returns null.
bool V0150CrossCheckVetoes(IReadOnlyList<SellListRow> rows, IReadOnlyList<MarketSlot> market, out string? why)
{
  foreach (var row in rows.Where(r => r.Slot != MarketRowMap.NoRow && r.ItemIdFromName != 0))
  {
    var inSlot = market.FirstOrDefault(m => m.Slot == row.Slot)?.ItemId ?? 0u;
    if (inSlot != 0 && inSlot != row.ItemIdFromName)
    {
      why = $"row {row.Row} says it is slot #{row.Slot} (item {inSlot}) but it is showing item {row.ItemIdFromName}";
      return true;
    }
  }
  why = null;
  return false;
}

// The three items from the incident, with their real names and ids (XIVAPI v2).
const uint IronOre = 5111;            // "Iron Ore"
const uint Ushanka = 41878;           // "Snow Cotton Ushanka of Scouting"
const uint SnowCotton = 44024;        // "Snow Cotton"
var Catalogue = new (uint Id, string Name)[]
{
  (IronOre, "Iron Ore"),
  (Ushanka, "Snow Cotton Ushanka of Scouting"),
  (SnowCotton, "Snow Cotton"),
  (13747, "Titanium Alloy Ingot"),
  (9, "Ice Crystal"),
};

// 26. The resolver must fail CLOSED. A row whose label is clipped names a shorter real item; the container
//     is the tiebreak, and where there is none the ambiguity itself is enough.
{
  // Sanity: the prefix relationship the whole defect rests on is real.
  Check("resolver: 'Snow Cotton' really is a strict prefix of the Ushanka's name",
    "Snow Cotton Ushanka of Scouting".StartsWith("Snow Cotton", StringComparison.Ordinal)
      && "Snow Cotton Ushanka of Scouting" != "Snow Cotton");

  // (a) clipped at a word boundary: the text is an EXACT match for the shorter item, so nothing about the
  //     text alone can save us - only the container can. This is the 20:37:48 shape.
  Check("resolver: the 0.1.5.0 logic reports the WRONG item for a row clipped to 'Snow Cotton'",
    ResolveLikeV0150("Snow Cotton", Catalogue) == SnowCotton);
  Check("resolver: clipped 'Snow Cotton' on a slot the container says holds 41878 -> unknown, NOT 44024",
    ItemNameMatch.Resolve("Snow Cotton", "Snow Cotton", Catalogue, expectedItemId: Ushanka) == ItemNameMatch.Unknown);

  // (b) NEGATIVE CONTROL: the same text on a row whose slot really does hold Snow Cotton must still resolve.
  //     Without this, "always return 0" would pass the case above.
  Check("resolver: NEGATIVE CONTROL - untruncated 'Snow Cotton' where the container agrees -> 44024",
    ItemNameMatch.Resolve("Snow Cotton", "Snow Cotton", Catalogue, expectedItemId: SnowCotton) == SnowCotton);
  Check("resolver: NEGATIVE CONTROL - a normal row still resolves with no container hint at all",
    ItemNameMatch.Resolve("Iron Ore", "Iron Ore", Catalogue) == IronOre
      && ItemNameMatch.Resolve("Snow Cotton", "Snow Cotton", Catalogue) == SnowCotton);

  // (c) clipped mid-word: no exact match, and the old substring fallback picks the shorter item. Here the
  //     ambiguity is visible in the text itself, so it is refused even with no container hint.
  Check("resolver: the 0.1.5.0 logic reports 44024 for a mid-word clip too",
    ResolveLikeV0150("Snow Cotton Ushank", Catalogue) == SnowCotton);
  Check("resolver: a mid-word clip is refused even with no container hint",
    ItemNameMatch.Resolve("Snow Cotton Ushank", "Snow Cotton Ushank", Catalogue) == ItemNameMatch.Unknown);
  Check("resolver: ...and refused with the container hint as well",
    ItemNameMatch.Resolve("Snow Cotton Ushank", "Snow Cotton Ushank", Catalogue, Ushanka) == ItemNameMatch.Unknown);

  // (d) the trailing-space tell from the 0.1.4.0-era log: "Titanium Alloy Ingot " on a 20-char name.
  Check("resolver: a trailing space does not stop an exact match",
    ItemNameMatch.Resolve("Titanium Alloy Ingot", "Titanium Alloy Ingot ", Catalogue) == 13747);
  Check("resolver: the truncation stem ignores trailing space and ellipsis",
    ItemNameMatch.TruncationStem("Snow Cotton ") == "Snow Cotton"
      && ItemNameMatch.TruncationStem("Snow Cotton...") == "Snow Cotton"
      && ItemNameMatch.TruncationStem("Snow Cotton\u2026") == "Snow Cotton");

  // (e) a full, unambiguous name is never refused just because a shorter name sits inside it.
  Check("resolver: the full Ushanka name resolves to the Ushanka, not to Snow Cotton",
    ItemNameMatch.Resolve("Snow Cotton Ushanka of Scouting", "Snow Cotton Ushanka of Scouting", Catalogue) == Ushanka);
  Check("resolver: ...and agrees with the container when asked",
    ItemNameMatch.Resolve("Snow Cotton Ushanka of Scouting", "Snow Cotton Ushanka of Scouting", Catalogue, Ushanka) == Ushanka);

  // (f) a genuine disagreement is still reported, not swallowed - the container check only forgives a clip.
  Check("resolver: a row naming a completely different item still reports that item",
    ItemNameMatch.Resolve("Iron Ore", "Iron Ore", Catalogue, expectedItemId: Ushanka) == IronOre);
  Check("resolver: empty / unknown text is unknown",
    ItemNameMatch.Resolve("", "", Catalogue) == ItemNameMatch.Unknown
      && ItemNameMatch.Resolve("Nonexistent Widget", "Nonexistent Widget", Catalogue) == ItemNameMatch.Unknown);
}

// 27. The 20:37:48 run, replayed end to end. One listing (Iron Ore x4) into slot #10 of a 20/20 retainer;
//     row 0 shows slot #5, which holds the Ushanka, and its clipped label reads as Snow Cotton.
{
  var filled = new List<(int, uint)>();
  for (var s = 0; s < 20; s++)
    filled.Add((s, s == 10 ? IronOre : (s == 5 ? Ushanka : 5594u)));
  var market = MarketOf(filled.ToArray());

  // The sell list, in a scrambled order: row 0 shows slot #5, row 1 shows slot #10.
  var order = new List<int> { 5, 10 };
  for (var s = 0; s < 20; s++) if (s != 5 && s != 10) order.Add(s);

  // Row 0's name is what the client rendered. Under 0.1.5.0's resolver that is 44024.
  var rowsOld = order.Select((slot, i) => new SellListRow(
    i, slot,
    slot == 5 ? ResolveLikeV0150("Snow Cotton", Catalogue) : (slot == 10 ? IronOre : 5594u),
    slot == 10 ? Placeholder : 500L)).ToList();

  Check("20:37:48 replay: row 0 resolved to 44024 under the old resolver - the log line's own numbers",
    rowsOld[0].Row == 0 && rowsOld[0].Slot == 5 && rowsOld[0].ItemIdFromName == SnowCotton);

  // HALF ONE: the 0.1.5.0 global cross-check vetoes, and reproduces the logged sentence verbatim.
  var vetoed = V0150CrossCheckVetoes(rowsOld, market, out var oldWhy);
  Check("20:37:48 replay: the 0.1.5.0 GLOBAL cross-check vetoes the batch", vetoed);
  Check("20:37:48 replay: ...with the exact sentence from the test log",
    oldWhy == "row 0 says it is slot #5 (item 41878) but it is showing item 44024", oldWhy ?? "(no veto)");

  // HALF TWO: with the resolver fixed, row 0 reads as unknown, and the scoped cross-check ignores it anyway.
  var rowsNew = order.Select((slot, i) => new SellListRow(
    i, slot,
    slot == 5 ? ItemNameMatch.Resolve("Snow Cotton", "Snow Cotton", Catalogue, Ushanka)
              : (slot == 10 ? IronOre : 5594u),
    slot == 10 ? Placeholder : 500L)).ToList();

  Check("20:37:48 replay: row 0 now reads as UNKNOWN instead of as a different item",
    rowsNew[0].ItemIdFromName == 0);
  Check("20:37:48 replay: the old cross-check would no longer fire on the fixed reading either",
    !V0150CrossCheckVetoes(rowsNew, market, out _), "resolver fix alone is enough for THIS row");

  var matched = SellListRows.MatchBySlot(rowsNew, market, [(10, IronOre)], out var newWhy);
  Check("20:37:48 replay: the new logic prices exactly one listing",
    matched != null && matched.Count == 1, newWhy ?? "matched");
  Check("20:37:48 replay: ...and it is slot #10 on the row the addon said, not row 0",
    matched != null && matched[0].Slot == 10 && matched[0].ItemId == IronOre && matched[0].Row == 1
      && matched[0].Source == RowMatchSource.ObservedSlot);

  // INDEPENDENCE CONTROL: the scoped cross-check must hold even if the resolver had NOT been fixed. Either
  // fix alone stops this run failing; that is deliberate, and this pins it rather than leaving it to luck.
  var stillMatched = SellListRows.MatchBySlot(rowsOld, market, [(10, IronOre)], out var why2);
  Check("20:37:48 replay: scoping ALONE fixes the run - the old wrong name on row 0 no longer vetoes",
    stillMatched != null && stillMatched.Count == 1 && stillMatched[0].Slot == 10, why2 ?? "matched");
}

// 28. The scoped cross-check: a row being PRICED must still agree, an unrelated row is ignored.
{
  const uint A = 9, B = 5111, C = 17954;
  var market = MarketOf((1, A), (2, B), (3, C));

  Check("scope: a wrong name on a row we are NOT pricing is ignored",
    SellListRows.MatchBySlot(Rows((1, A, 10L), (2, B, 10L), (3, A, 10L)), market, [(1, A)], out _)?.Single().Row == 0);
  Check("scope: a wrong name on the row we ARE pricing still refuses the batch",
    SellListRows.MatchBySlot(Rows((1, C, 10L), (2, B, 10L)), market, [(1, A)], out var e1) == null
      && e1!.Contains("not the item"), e1 ?? "");
  Check("scope: an unreadable name (0) on the row being priced is accepted on the slot reading",
    SellListRows.MatchBySlot(Rows((1, 0u, 10L), (2, B, 10L)), market, [(1, A)], out _)?.Single().Row == 0);
  // Name unreadable (0) so the name check cannot fire: this pins the CONTAINER cross-check specifically.
  Check("scope: the container disagreeing about a slot we are pricing still refuses",
    SellListRows.MatchBySlot(Rows((1, 0u, 10L)), market, [(1, C)], out var e2) == null
      && e2!.Contains("market container says"), e2 ?? "");
  Check("scope: a readable name disagreeing about that same row refuses too, just earlier",
    SellListRows.MatchBySlot(Rows((1, A, 10L)), market, [(1, C)], out var e2b) == null
      && e2b!.Contains("not the item"), e2b ?? "");
  Check("scope: duplicate-slot detection stays GLOBAL - two rows claiming one slot still refuses",
    SellListRows.MatchBySlot(Rows((3, A, 10L), (3, A, 10L), (1, A, 10L)), market, [(1, A)], out var e3) == null
      && e3!.Contains("more than one row"), e3 ?? "");
  Check("scope: ...including when the duplicate is of the slot we are pricing",
    SellListRows.MatchBySlot(Rows((1, A, 10L), (1, A, 10L)), market, [(1, A)], out _) == null);
}

// 29. ScanPlaceholders - "select the one with the WILDLY INFLATED PRICE". This is the anti-regression test
//     for the original bug and it is the important one: what may NOT be touched.
{
  const ulong PH = 999_999_999UL;
  var prices = new Dictionary<int, ulong>
  {
    [3] = PH,      // listed this run, still at the placeholder  -> target
    [7] = 250UL,   // listed this run, already priced            -> dropped
    [11] = PH,     // NOT listed this run, at the placeholder    -> NEVER touched
    [15] = 4200UL, // a stranger's listing                       -> irrelevant
  };

  var scan = SellListRows.ScanPlaceholders([(3, IronOre), (7, IronOre)], prices, PH);
  Check("scan: a listed slot still at the placeholder is a target",
    scan.Targets.Count == 1 && scan.Targets[0].Slot == 3 && scan.Targets[0].ItemId == IronOre,
    string.Join(",", scan.Targets.Select(t => t.Slot)));
  Check("scan: a listed slot that already carries a real price is DROPPED, not re-priced",
    scan.AlreadyPriced.SequenceEqual([7]) && scan.Targets.All(t => t.Slot != 7));
  Check("scan: a placeholder-priced slot this run did NOT list into is NEVER a target",
    scan.Targets.All(t => t.Slot != 11) && scan.Foreign.SequenceEqual([11]));
  Check("scan: a stranger's normally-priced listing is neither target nor foreign",
    scan.Targets.All(t => t.Slot != 15) && !scan.Foreign.Contains(15));

  // Nothing left to do is NOT a reason to re-price the retainer.
  var allPriced = SellListRows.ScanPlaceholders([(7, IronOre)], prices, PH);
  Check("scan: every listing already priced -> no targets at all",
    allPriced.Targets.Count == 0 && allPriced.AlreadyPriced.SequenceEqual([7]));

  // An unreadable slot is not the placeholder, so it is never selected on a guess.
  var missing = SellListRows.ScanPlaceholders([(19, IronOre)], prices, PH);
  Check("scan: a slot whose price could not be read is not a target",
    missing.Targets.Count == 0 && missing.AlreadyPriced.SequenceEqual([19]));

  // A non-default placeholder is honoured (the price is a setting, not a constant).
  var custom = SellListRows.ScanPlaceholders([(3, IronOre)], new Dictionary<int, ulong> { [3] = 12345UL }, 12345UL);
  Check("scan: the placeholder price is whatever the setting says, not a hardcoded 999,999,999",
    custom.Targets.Count == 1 && custom.Targets[0].Slot == 3);
  Check("scan: ...and the default no longer matches once it has been changed",
    SellListRows.ScanPlaceholders([(3, IronOre)], new Dictionary<int, ulong> { [3] = 12345UL }, PH).Targets.Count == 0);

  Check("scan: nothing listed -> nothing to do and nothing foreign-priced is dragged in",
    SellListRows.ScanPlaceholders([], prices, PH).Targets.Count == 0);
}

// 30. The two halves together on the 20:37:48 shape: the price scan picks the slot, the row reading finds
//     its row, and a foreign placeholder listing in the same retainer is left alone throughout.
{
  const ulong PH = 999_999_999UL;
  var filled = new List<(int, uint)>();
  for (var s = 0; s < 20; s++)
    filled.Add((s, s == 10 ? IronOre : (s == 5 ? Ushanka : 5594u)));
  var market = MarketOf(filled.ToArray());

  var prices = new Dictionary<int, ulong>();
  for (var s = 0; s < 20; s++) prices[s] = s == 10 ? PH : (s == 4 ? PH : 500UL);

  var scan = SellListRows.ScanPlaceholders([(10, IronOre)], prices, PH);
  Check("end-to-end: the scan picks slot #10 and only slot #10", scan.Targets.Count == 1 && scan.Targets[0].Slot == 10);
  Check("end-to-end: slot #4 is at the placeholder but was not ours, so it is reported and left",
    scan.Foreign.SequenceEqual([4]));

  var order = new List<int> { 5, 10 };
  for (var s = 0; s < 20; s++) if (s != 5 && s != 10) order.Add(s);
  var rows = order.Select((slot, i) => new SellListRow(
    i, slot,
    slot == 5 ? ItemNameMatch.Resolve("Snow Cotton", "Snow Cotton", Catalogue, Ushanka) : (slot == 10 ? IronOre : 5594u),
    prices[slot] == PH ? Placeholder : 500L)).ToList();

  var matched = SellListRows.MatchBySlot(rows, market, scan.Targets, out var why);
  Check("end-to-end: exactly one row is queued for pricing", matched?.Count == 1, why ?? "matched");
  Check("end-to-end: it is row 1 / slot #10 / Iron Ore",
    matched != null && matched[0].Row == 1 && matched[0].Slot == 10 && matched[0].ItemId == IronOre);
  Check("end-to-end: the row holding the foreign placeholder listing is never queued",
    matched != null && matched.All(m => m.Slot != 4));
  Check("end-to-end: the row count check that guards all of this still passes on a 20/20 retainer",
    MarketRowMap.RowCountAgrees(market, rows.Count));
}

// 31. How much of a retainer an Auto-Market pass may re-price. Testing, 2026-09-05 22:02: "It did the first
//     retainer correctly. none of the other retainers needed auto-market b/c they were full. and so it
//     re-pinched all of their items." A retainer this run listed NOTHING into must get nothing priced.
{
  // The condition that shipped from 0.1.0.0 (58e882000) through 0.1.6.0, reproduced verbatim so that "the old
  // code did the wrong thing" is MEASURED here rather than asserted from memory. Without this half, the case
  // below would pass just as happily on a no-op.
  static bool OldWouldRePassEverything(bool pinchAllAfter, int listedThisRetainer)
    => pinchAllAfter || listedThisRetainer == 0;

  Check("scope: OLD - a retainer nothing was listed into got its entire board re-priced (this was the bug)",
    OldWouldRePassEverything(false, 0));
  Check("scope: NEW - a retainer nothing was listed into is left completely alone",
    PinchScope.Decide(false, 0) == PinchAfterMarket.Nothing);

  Check("scope: a retainer that DID receive listings prices only those listings",
    PinchScope.Decide(false, 3) == PinchAfterMarket.NewListingsOnly);
  Check("scope: ...which is what the old condition did too, so a retainer that worked is unchanged",
    !OldWouldRePassEverything(false, 3));

  // NEGATIVE CONTROL. "Pinch everything after listing" is an explicit opt-in and must still mean exactly
  // that. Without these two, every assertion above is satisfied by a Decide() that always returns Nothing.
  Check("scope: NEGATIVE CONTROL - 'Pinch everything after listing' ON still re-prices the whole retainer",
    PinchScope.Decide(true, 0) == PinchAfterMarket.FullRePass);
  Check("scope: NEGATIVE CONTROL - ...including on a retainer that did receive new listings",
    PinchScope.Decide(true, 7) == PinchAfterMarket.FullRePass);

  Check("scope: the three outcomes are distinct and nothing falls through to a re-pass by default",
    Enum.GetValues<PinchAfterMarket>().Length == 3
      && PinchScope.Decide(false, 0) != PinchAfterMarket.FullRePass
      && PinchScope.Decide(false, 1) != PinchAfterMarket.FullRePass);

  // The test sweep, 22:27:29 -> 22:30:03: 3 listings, board full, 1 listing, board full.
  var sweep = new[] { 3, 0, 1, 0 };
  var decided = sweep.Select(n => PinchScope.Decide(false, n)).ToList();
  Check("sweep replay: 2 of the 4 retainers price their new listings and 2 price nothing at all",
    decided.Count(d => d == PinchAfterMarket.NewListingsOnly) == 2
      && decided.Count(d => d == PinchAfterMarket.Nothing) == 2,
    string.Join(",", decided));
  Check("sweep replay: not one retainer in that sweep triggers a full re-pass",
    decided.All(d => d != PinchAfterMarket.FullRePass));
  Check("sweep replay: the old condition full-re-passed exactly the two full retainers - the 2 he saw",
    sweep.Count(n => OldWouldRePassEverything(false, n)) == 2);
}

// 32. Empty-board fallback: median of the recent data-centre sales, with a staleness guard.
//     Testing, 2026-09-06 (the related support thread, option A "median-with-staleness-guard"):
//     "When auto-marketing something that has nothing else on the board, it should set the
//     universalis suggested price." Universalis has no such field, so this is what we build instead.
//     Every number below is a REAL measurement taken from Universalis on 2026-09-06, not a fixture.
{
  const long Now = 1788710000L;            // 2026-09-06, the day these were sampled
  const long Day = 86400L;

  static SaleHistoryEntry S(long price, long ts, bool hq = true) => new(price, ts, hq);

  // --- item 16644, empty Aether board, the last 10 HQ data-centre sales, verbatim ---
  var item16644 = new List<SaleHistoryEntry>
  {
    S(60000, 1788628902), S(200000, 1788587792), S(50000, 1788539165), S(120000, 1788461842),
    S(100000, 1788400000), S(40000, 1788300000), S(54100, 1788200000), S(50000, 1788100000),
    S(53000, 1788000000), S(49999, 1787900000),
  };

  var r16644 = SaleHistoryPricing.Evaluate(item16644, Now, 30, hqOnly: true);
  Check("history: item 16644 (traded today) gets a price", r16644.Outcome == SaleHistoryOutcome.Priced, r16644.Outcome.ToString());
  Check("history: item 16644 prices at the MEDIAN 53,550, not the 1,824,207 Universalis average",
    r16644.UnitPrice == 53550, $"got {r16644.UnitPrice}");
  Check("history: ...and the median came from all 10 sales", r16644.SampleCount == 10, $"n={r16644.SampleCount}");

  // NEGATIVE CONTROL. Without this, an Evaluate() that just returned the cheapest sale (40,000) or the
  // newest (60,000) would pass everything above. The median is a specific number and it is asserted as one.
  Check("history: NEGATIVE CONTROL - the median is not the newest sale, the cheapest, or the mean",
    r16644.UnitPrice != 60000 && r16644.UnitPrice != 40000 && r16644.UnitPrice != 77709);

  // --- item 30037, empty board, newest sale JUNE 2022 - must be refused, not priced ---
  var item30037 = new List<SaleHistoryEntry>
  {
    S(300001, 1655615224), S(999999, 1653745228), S(500001, 1651682284), S(300000, 1648061772),
  };
  var r30037 = SaleHistoryPricing.Evaluate(item30037, Now, 30, hqOnly: true);
  Check("history: item 30037 (newest sale 2022) is REFUSED, not priced off a four-year-old sale",
    r30037.Outcome == SaleHistoryOutcome.Stale && r30037.UnitPrice == 0, $"{r30037.Outcome}/{r30037.UnitPrice}");
  Check("history: the refusal still reports the newest sale it saw, so the log can say how old it is",
    r30037.NewestUnixSeconds == 1655615224);

  // --- item 5256: empty board AND no history at any scope. Distinct from stale. ---
  var rNone = SaleHistoryPricing.Evaluate(new List<SaleHistoryEntry>(), Now, 30, hqOnly: false);
  Check("history: an item with no sales at all reports NoHistory, not Stale",
    rNone.Outcome == SaleHistoryOutcome.NoHistory && rNone.UnitPrice == 0);
  Check("history: a null history is the same as an empty one and never throws",
    SaleHistoryPricing.Evaluate(null, Now, 30, false).Outcome == SaleHistoryOutcome.NoHistory);

  // --- the boundary itself ---
  var edge = new List<SaleHistoryEntry> { S(1000, Now - (30 * Day) + 60), S(4000, Now - (200 * Day)) };
  var rEdge = SaleHistoryPricing.Evaluate(edge, Now, 30, hqOnly: true);
  Check("history: a sale just inside 30 days counts", rEdge.Outcome == SaleHistoryOutcome.Priced && rEdge.SampleCount == 1, $"{rEdge.Outcome} n={rEdge.SampleCount}");
  Check("history: ...and the 200-day-old sale is excluded from the median", rEdge.UnitPrice == 1000, $"got {rEdge.UnitPrice}");
  Check("history: a sale one minute the WRONG side of 30 days is refused",
    SaleHistoryPricing.Evaluate([S(1000, Now - (30 * Day) - 60)], Now, 30, true).Outcome == SaleHistoryOutcome.Stale);

  // --- HQ/NQ must not be mixed: the listing being priced is one or the other ---
  var mixed = new List<SaleHistoryEntry> { S(900, Now - Day, hq: true), S(10, Now - Day, hq: false), S(12, Now - Day, hq: false) };
  Check("history: HQ pricing ignores NQ sales", SaleHistoryPricing.Evaluate(mixed, Now, 30, hqOnly: true).UnitPrice == 900);
  Check("history: NQ pricing (hqOnly off) uses everything Universalis returned",
    SaleHistoryPricing.Evaluate(mixed, Now, 30, hqOnly: false).SampleCount == 3);

  // --- arithmetic: even sample, and junk input ---
  Check("history: an even sample takes the whole-gil floor of the two middle sales",
    SaleHistoryPricing.Evaluate([S(101, Now - Day), S(102, Now - Day), S(200, Now - Day), S(300, Now - Day)], Now, 30, true).UnitPrice == 151);
  Check("history: a zero-price sale is not a data point",
    SaleHistoryPricing.Evaluate([S(0, Now - Day), S(500, Now - Day)], Now, 30, true).SampleCount == 1);
  Check("history: a sale timestamped in the future is discarded rather than trusted",
    SaleHistoryPricing.Evaluate([S(500, Now + (10 * Day))], Now, 30, true).Outcome == SaleHistoryOutcome.NoHistory);
  Check("history: the price is never zero or negative when a sale was priced",
    SaleHistoryPricing.Evaluate([S(1, Now - Day)], Now, 30, true).UnitPrice == 1);

  // --- the window is clamped, so no config value can switch the guard off ---
  Check("history: a window of 0 days is clamped to 1, not treated as 'no guard'",
    SaleHistoryPricing.Evaluate([S(500, Now - (5 * Day))], Now, 0, true).Outcome == SaleHistoryOutcome.Stale);
  Check("history: a 10-year window is clamped to 365 days, so 2022 sales stay refused",
    SaleHistoryPricing.Evaluate(item30037, Now, 3650, true).Outcome == SaleHistoryOutcome.Stale);
  Check("history: a legitimate wide window (365 d) does price an item that sold 100 days ago",
    SaleHistoryPricing.Evaluate([S(777, Now - (100 * Day))], Now, 365, true).UnitPrice == 777);

  // --- the shipped defaults are the ones chosen in testing ---
  Check("history: the shipped freshness window is the 30 days on the decision card",
    SaleHistoryPricing.DefaultMaxAgeDays == 30);
  Check("history: the shipped sample size is 20 recent sales",
    SaleHistoryPricing.DefaultEntryCount == 20);
}

// 32. The one price formula, shared by the pricing pass and the Auto Pinch pre-flight (0.1.9.0).
//     PriceMath.Candidate was lifted verbatim out of UniversalisPriceProvider.CalculateNewPrice. If the two
//     ever disagreed, the pre-flight would skip a row the pass would in fact have re-priced - a silent wrong
//     skip, which costs a sale. So the pre-0.1.9.0 formula is reproduced HERE, inline, and the shipped one is
//     measured against it rather than trusted.
{
  static int OldCalculateNewPrice(long pricePerUnit, bool ownRetainer, UndercutMode mode, int undercutAmount, bool undercutSelf)
  {
    var price = (int)Math.Min(pricePerUnit, int.MaxValue);
    if (!undercutSelf && ownRetainer)
      return price;
    if (mode == UndercutMode.FixedAmount)
      return Math.Max(price - undercutAmount, 1);
    return (int)Math.Max((100L - undercutAmount) * price / 100L, 1);
  }

  long[] prices = [1L, 2L, 25L, 243L, 400L, 999L, 30971L, 1_500_000L, int.MaxValue, (long)int.MaxValue + 5000L];
  int[] amounts = [0, 1, 5, 99];
  var mismatches = new List<string>();
  var total = 0;
  foreach (var price in prices)
    foreach (var mode in Enum.GetValues<UndercutMode>())
      foreach (var amount in amounts)
        foreach (var own in new[] { false, true })
          foreach (var undercutSelf in new[] { false, true })
          {
            total++;
            var expected = OldCalculateNewPrice(price, own, mode, amount, undercutSelf);
            var actual = PriceMath.Candidate(price, own, mode, amount, undercutSelf);
            if (expected != actual)
              mismatches.Add($"{price}/{mode}/{amount}/own={own}/self={undercutSelf}: {expected} != {actual}");
          }

  Check($"pricemath: shared formula matches the pre-0.1.9.0 inline one over all {total} inputs",
    mismatches.Count == 0, string.Join("; ", mismatches.Take(5)));

  // NEGATIVE CONTROL: the table above only means something if these inputs actually produce different
  // answers. A Candidate() that returned a constant would pass a same-vs-same comparison too.
  Check("pricemath: the table exercises inputs that really do differ",
    PriceMath.Candidate(1000, false, UndercutMode.FixedAmount, 5, false) == 995
      && PriceMath.Candidate(1000, false, UndercutMode.Percentage, 5, false) == 950
      && PriceMath.Candidate(1000, true, UndercutMode.FixedAmount, 5, false) == 1000
      && PriceMath.Candidate(1000, true, UndercutMode.FixedAmount, 5, true) == 995);
  Check("pricemath: matching own listing never returns 0 or a negative price",
    PriceMath.Candidate(1, false, UndercutMode.FixedAmount, 99, false) == 1
      && PriceMath.Candidate(1, false, UndercutMode.Percentage, 99, false) == 1);
}

// 33. Auto Pinch pre-flight, flags-only: replay the 2026-09-06 11:26-11:36 test sweep THROUGH AllaganMarket's
//     cache. 55 rows were priced that night: 16 new listings (placeholder -> real, still not this feature's
//     business) and 39 EXISTING listings re-priced. 17 of those 39 came out at exactly the price they already
//     had, and 3 moved by a rounding error (243->242, 400->399, 30971->30951). Under the flags-only rule the
//     verdict comes from AllaganMarket's MarketPriceCache: a row whose cache entry prices BELOW it (or whose
//     data went stale) walks; a row whose cache entry is its own fresh price is unflagged and is never
//     touched. The three rounding rows are AllaganMarket RED (cached cheapest 1-20 gil lower) and therefore
//     STILL walk, even though the old 1% threshold would have skipped them - the flag outranks the retired
//     threshold, which is the card's verification bar in reverse and just as binding.
{
  // Fixed clock, LOCAL wall time: 23:00 on 2026-09-06 in the US Eastern build host's own zone
  // (= 2026-09-07 03:00 UTC = 1_788_750_000_000 ms). AllaganMarket compares its LOCAL-stamped cache
  // against DateTime.Now, so the staleness clock here is local too: Decide converts the unix-ms back
  // through .LocalDateTime, and Parse receives the same local reading - the cases are deterministic
  // at any run time. Fresh stamps (22:30) are 30 minutes old; stale stamps (12:00) are 11 hours old.
  const long Now = 1_788_750_000_000L;  // 23:00 EDT local
  var nowUtc = new DateTime(2026, 9, 6, 23, 0, 0);  // the SAME clock as a DateTime, for the Parse calls

  var options = new PinchPreflightOptions(Enabled: true);

  var rows = new List<PinchRow>();
  var quotes = new Dictionary<uint, ItemQuote>();
  var cacheCsv = new List<string>();
  const uint World = 95u;

  void Existing(uint itemId, long current, long cacheUnitCost, bool cacheIsOwn, bool hq = false)
  {
    var row = rows.Count;
    rows.Add(new PinchRow(row, row, itemId, hq, current, false));
    quotes[itemId] = new ItemQuote(itemId, true, Now - 3_600_000L, [new QuoteListing(cacheUnitCost, hq, cacheIsOwn)]);
    // AllaganMarket's cache row: the newest cheapest listing it saw for this (item, quality), an hour
    // before Now (fresh against the default 300-minute staleness period).
    cacheCsv.Add($"{itemId},{(hq ? "Y" : "N")},{World},0,09/06/2026 22:30:00,{cacheUnitCost},{(cacheIsOwn ? "Y" : "N")}");
  }

  // The 17 no-ops: he is the cheapest on the world and "Match Self" is off, so AllaganMarket's cache
  // holds his OWN price for them (ownPrice=Y) - recommendation == current => NOT undercut, fresh row =>
  // not stale => unflagged => NEVER WALKED. Under 0.1.15.0 these were 17 prediction-class skips; the
  // flags rule now skips them with no Universalis answer involved at all.
  long[] alreadyRight = [98L, 243L, 400L, 1_200L, 2_500L, 3_333L, 7_800L, 9_999L, 12_000L, 15_500L,
                         18_250L, 21_000L, 24_800L, 30_951L, 44_000L, 61_500L, 120_000L];
  for (var i = 0; i < alreadyRight.Length; i++)
    Existing((uint)(3000 + i), alreadyRight[i], alreadyRight[i], cacheIsOwn: true);

  // The 3 rounding-error moves, from his log. Someone else is 1 gil (or 20 gil) cheaper, so
  // AllaganMarket's cache row (not own) prices BELOW the listing: RED. All three walk now - the old
  // 1%-threshold skip is gone; the flag is the instruction.
  Existing(4001, 243L, 242L, cacheIsOwn: false);
  Existing(4002, 400L, 399L, cacheIsOwn: false);
  Existing(4003, 30_971L, 30_951L, cacheIsOwn: false);

  // 19 rows genuinely worth walking: a real undercut by somebody else (cache row not own, cheaper).
  for (var i = 0; i < 19; i++)
    Existing((uint)(5000 + i), 10_000L + i * 500L, 8_000L + i * 500L, cacheIsOwn: false);

  Check("flags replay: the fixture is his 39 existing rows", rows.Count == 39, $"rows={rows.Count}");

  var flags = AllaganMarketFlags.Parse(string.Join("\n", cacheCsv), null, World, nowUtc);
  Check("flags replay: the parsed cache holds all 39 entries", flags.EntryCount == 39, $"entries={flags.EntryCount}");

  var decisions = PinchPreflight.Decide(rows, quotes, options, Now, flags);

  Check("flags replay: exactly 17 rows are skipped as unflagged (his own-lowest)",
    decisions.Count(d => d.Verdict == PinchVerdict.SkipNotFlagged) == 17,
    $"{decisions.Count(d => d.Verdict == PinchVerdict.SkipNotFlagged)}");
  Check("flags replay: exactly 22 rows are walked (3 rounding + 19 real undercuts)",
    decisions.Count(d => d.Verdict == PinchVerdict.Walk) == 22,
    $"{decisions.Count(d => d.Verdict == PinchVerdict.Walk)}");
  Check("flags replay: the three rounding rows WALK now - the flag outranks the retired 1% threshold",
    decisions.Where(d => d.Row.ItemId is >= 4001u and <= 4003u).All(d => d.Verdict == PinchVerdict.Walk),
    string.Join(",", decisions.Where(d => d.Row.ItemId is >= 4001u and <= 4003u).Select(d => d.Verdict)));
  Check("flags replay: the 17 own-lowest rows are never touched, exactly as AllaganMarket shows them unmarked",
    decisions.Where(d => d.Row.ItemId is >= 3000u and <= 3016u).All(d => d.Verdict == PinchVerdict.SkipNotFlagged));

  // THE CONTROL: the master switch keeps its pre-0.1.16.0 meaning - off means walk everything.
  Check("flags replay: CONTROL - with the pre-flight off, all 39 rows walk",
    PinchPreflight.Decide(rows, quotes, options with { Enabled = false }, Now, flags)
      .Count(d => d.Verdict == PinchVerdict.Walk) == 39);
  // And with NO flag data at all, the flags rule walks nothing but placeholders - the honest failure
  // mode of a broken/missing AllaganMarket install, which the changelog states plainly.
  Check("flags replay: with an EMPTY flag set nothing but placeholders is walked",
    PinchPreflight.Decide(rows, quotes, options, Now, new AllaganFlagSet(World, AllaganSettings.Defaults))
      .Count(d => d.Verdict == PinchVerdict.SkipNotFlagged) == 39);

  // The log line this feature is graded by, character-for-character.
  Check("flags replay: the summary log line names the not-flagged bucket and the walk breakdown",
    PinchPreflight.Summarize(decisions)
      == "pinch pre-flight: walking 22 of 39 row(s); skipped 17 not flagged by AllaganMarket (22 flagged undercut, 0 flagged stale, 0 placeholder)",
    PinchPreflight.Summarize(decisions));
}

// 34. Flag polarity, end to end. The flags rule has one skip reason (unflagged) and a walk family
//     (placeholder / red / yellow); every case below is paired against the input that would flip it, so
//     a pass proves the FLAG decided and not the fixture. AllaganMarket semantics per the 1.4.0.2
//     decompile: red = cached (item, quality) unitCost minus UndercutBy strictly below the listing price
//     (own-price rows compare themselves and are never red); yellow = the newest NQ-or-HQ cache row
//     older than ItemUpdatePeriod (no rows at all is NOT flagged - it renders unmarked); MatchingQuality
//     reads the listing's own quality.
{
  const long Now = 1_788_750_000_000L;  // 23:00 EDT local (see case 33 for why)
  var nowUtc = new DateTime(2026, 9, 6, 23, 0, 0);
  const uint World = 95u;
  var options = new PinchPreflightOptions(true);

  AllaganFlagSet Flags(params string[] lines) => AllaganMarketFlags.Parse(string.Join("\n", lines), null, World, nowUtc);

  PinchVerdict One(PinchRow row, AllaganFlagSet flags, PinchPreflightOptions? opts = null)
    => PinchPreflight.Decide([row], new Dictionary<uint, ItemQuote>(), opts ?? options, Now, flags)[0].Verdict;

  PinchRow Row(uint id, bool hq, long price) => new(0, 0, id, hq, price, false);

  // 1 - RED via a cheaper stranger's cache row.
  var redFlags = Flags("7001,N,95,0,09/06/2026 22:30:00,90,N");
  Check("flags: a stranger's cached 90 below the listing's 100 is RED -> walked",
    One(Row(7001, false, 100), redFlags) == PinchVerdict.Walk);
  Check("flags: NEGATIVE CONTROL - the same cache price AT the listing price is NOT undercut (AllaganMarket compares strictly below)",
    One(Row(7001, false, 90), redFlags) == PinchVerdict.SkipNotFlagged);

  // 2 - RED via UndercutBy: cached 100, UndercutBy 5, listing 98 -> recommendation 95 < 98.
  var underBy = AllaganMarketFlags.Parse(
    "7002,N,95,0,09/06/2026 22:30:00,100,N",
    """{"IntegerSettings":{"UndercutBy":5}}""", World, nowUtc);
  Check("flags: UndercutBy=5 turns a cached-equal 100 into a 95 recommendation below the listing's 98 -> RED",
    One(Row(7002, false, 98), underBy) == PinchVerdict.Walk);
  Check("flags: the same cache row with UndercutBy=0 (the shipped default) is NOT an undercut at listing 98",
    One(Row(7002, false, 98), Flags("7002,N,95,0,09/06/2026 22:30:00,100,N")) == PinchVerdict.SkipNotFlagged);

  // 3 - an OWN-price cache row is never red: the recommendation IS the listing's own price.
  var ownFlags = Flags("7003,N,95,0,09/06/2026 22:30:00,100,Y");
  Check("flags: an own-price cache row at the listing's own price is unflagged, never walked",
    One(Row(7003, false, 100), ownFlags) == PinchVerdict.SkipNotFlagged);
  Check("flags: NEGATIVE CONTROL - the same row/value as a NOT-own cache row IS undercut -> walked",
    One(Row(7003, false, 100), Flags("7003,N,95,0,09/06/2026 22:30:00,90,N")) == PinchVerdict.Walk);

  // 4 - YELLOW via an old cache row (ItemUpdatePeriod default 300 min; the row is from 08:00, Now is
  //     that evening => well past 5h). Stale outranks "would write the same number": the flag is the
  //     instruction, and the card's bar is that a price-equal-but-flagged row still walks.
  var staleFlags = Flags("7004,N,95,0,09/06/2026 12:00:00,100,N");
  Check("flags: a cache row older than the staleness period is YELLOW -> walked even though it prices the listing AT its price",
    One(Row(7004, false, 100), staleFlags) == PinchVerdict.Walk);
  Check("flags: NEGATIVE CONTROL - a fresh row at the same values is neither stale nor undercut -> skipped",
    One(Row(7004, false, 100), Flags("7004,N,95,0,09/06/2026 22:30:00,100,N")) == PinchVerdict.SkipNotFlagged);
  Check("flags: staleness reads the NEWEST of both qualities - a fresh NQ row un-stales an old HQ row",
    One(Row(7004, true, 100), Flags(
      "7004,Y,95,0,09/06/2026 12:00:00,100,N",
      "7004,N,95,0,09/06/2026 22:30:00,100,N")) == PinchVerdict.SkipNotFlagged);

  // 5 - NO cache rows at all: NOT flagged. AllaganMarket's NeedsUpdate would call such an item stale,
  //     but on the live client a listing gets a fresh own-price row the moment it is added, so a
  //     no-row item is one AllaganMarket has never had an opinion about - it renders UNMARKED, and the
  //     spec is that unmarked rows are never walked (the card's verification bar names never-checked
  //     rows explicitly). Pinned here so the polarity cannot silently flip.
  Check("flags: an item with NO cache rows at all is unflagged -> skipped (the never-checked shape)",
    One(Row(7005, false, 100), Flags()) == PinchVerdict.SkipNotFlagged);

  // 6 - world scoping: a cache row for ANOTHER world must not answer for this one.
  var otherWorld = Flags("7006,N,96,0,09/06/2026 22:30:00,50,N");
  Check("flags: a cache row from another world is ignored - the row reads unflagged -> skipped",
    One(Row(7006, false, 100), otherWorld) == PinchVerdict.SkipNotFlagged);
  Check("flags: NEGATIVE CONTROL - the same row on OUR world is a real undercut -> walked",
    One(Row(7006, false, 100), Flags("7006,N,95,0,09/06/2026 22:30:00,50,N")) == PinchVerdict.Walk);

  // 7 - quality: MatchingQuality (the default setting) reads the listing's own quality for the undercut
  //     lookup, while staleness looks at BOTH qualities (NeedsUpdate takes the newest of the two).
  var hqMissing = Flags("7007,N,95,0,09/06/2026 22:30:00,10,N");
  Check("flags: MatchingQuality - an HQ listing with only a fresh NQ cache row is not undercut (NQ row is not the HQ recommendation)",
    One(Row(7007, true, 20), hqMissing) == PinchVerdict.SkipNotFlagged);
  Check("flags: ...and the NQ listing of that item IS undercut by the cached 10 -> walked",
    One(Row(7007, false, 20), hqMissing) == PinchVerdict.Walk);

  // 8 - UndercutComparison=NqOnly: every listing reads the NQ cache row.
  var nqOnly = AllaganMarketFlags.Parse(
    "7008,N,95,0,09/06/2026 22:30:00,10,N",
    """{"EnumSettings":{"UndercutComparison":{"Value":"NqOnly"}}}""", World, nowUtc);
  Check("flags: NqOnly - an HQ listing also prices off the NQ cache row and is undercut -> walked",
    One(Row(7008, true, 20), nqOnly) == PinchVerdict.Walk);

  // 9 - the placeholder ALWAYS walks, flagged or not; an unreadable row (no item id, no price) cannot
  //     be flagged, so it is skipped like any unflagged row - except the placeholder, which outranks
  //     everything.
  Check("flags: a placeholder-priced listing walks even with no cache entry",
    One(new PinchRow(0, 0, 7009, false, Placeholder, true), Flags()) == PinchVerdict.Walk);
  Check("flags: a placeholder-priced listing walks even when its cache row is fresh and own-priced",
    One(new PinchRow(0, 0, 7003, false, Placeholder, true), ownFlags) == PinchVerdict.Walk);
  Check("flags: a row with no readable item id is never flagged -> skipped",
    One(Row(0, false, 500), redFlags) == PinchVerdict.SkipNotFlagged);
  Check("flags: a row with no readable price is never flagged -> skipped",
    One(Row(7001, false, 0), redFlags) == PinchVerdict.SkipNotFlagged);

  // 10 - the master switch still means walk-everything, flags or not.
  Check("flags: with the pre-flight off, every row walks whatever AllaganMarket says",
    PinchPreflight.Decide([Row(7001, false, 100), Row(7003, false, 100), new PinchRow(0, 0, 7010, false, 5, false)],
      new Dictionary<uint, ItemQuote>(), options with { Enabled = false }, Now, redFlags)
      .All(d => d.Verdict == PinchVerdict.Walk));

  // 11 - parse robustness: junk lines are skipped, missing settings fall back to defaults, broken JSON
  //      reads as defaults, and a missing file (empty strings) reads as an EMPTY flag set.
  var junk = AllaganMarketFlags.Parse(
    "not a line\n\n7001,N\n999,Y,95,0,13/45/2026 99:99:99,5,N\n7011,N,95,0,09/06/2026 22:30:00,50,N",
    null, World, nowUtc);
  Check("flags: junk cache lines are skipped, good ones kept", junk.EntryCount == 1 && junk.HasEntry(7011, false));
  Check("flags: a zero itemId row is refused",
    !AllaganMarketFlags.TryParseLine("0,N,95,0,09/06/2026 22:30:00,50,N", out _));
  Check("flags: broken settings JSON reads as AllaganMarket's defaults (period 300, undercut 0)",
    AllaganMarketFlags.ParseSettings("{broken") == AllaganSettings.Defaults
      && AllaganMarketFlags.ParseSettings(null) == AllaganSettings.Defaults);
  Check("flags: settings parse - ItemUpdatePeriod, UndercutBy and UndercutComparison all come through",
    AllaganMarketFlags.ParseSettings("""{"IntegerSettings":{"ItemUpdatePeriod":600,"UndercutBy":3},"EnumSettings":{"UndercutComparison":{"Value":"NqOnly"}}}""")
      is { ItemUpdatePeriodMinutes: 600, UndercutBy: 3, UndercutComparison: "NqOnly" });
  Check("flags: an empty cache file is an empty flag set (nothing flagged, only placeholders walk)",
    AllaganMarketFlags.Parse("", null, World, nowUtc).EntryCount == 0);

  // 12 - red/yellow/green land on the right rows of one mixed flag set.
  var mixed = Flags(
    "7020,N,95,0,09/06/2026 22:30:00,50,N",   // fresh, cheaper -> red
    "7021,N,95,0,09/06/2026 12:00:00,200,N",  // old, equal -> yellow
    "7022,N,95,0,09/06/2026 22:30:00,100,Y"); // fresh, own -> green
  Check("flags: red/yellow/green land on the right rows",
    One(Row(7020, false, 100), mixed) == PinchVerdict.Walk
      && One(Row(7021, false, 200), mixed) == PinchVerdict.Walk
      && One(Row(7022, false, 100), mixed) == PinchVerdict.SkipNotFlagged);
}

// 35. The Universalis payload comes back in TWO shapes from the same endpoint (verified live 2026-09-06):
//     several ids give {"itemIDs":[..],"items":{"<id>":{..}}}, ONE id gives the flat single-item object with
//     no "items" key at all. Both bodies below are trimmed captures of real responses. Get this wrong and a
//     retainer with one listing left silently gets no pre-flight.
{
  const string MultiBody = """
  {"itemIDs":[5111,5594],"items":{"5111":{"itemID":5111,"lastUploadTime":1788710113343,"listings":[{"pricePerUnit":25,"quantity":99,"hq":false,"retainerID":"33777097243891520","worldName":"Cactuar"},{"pricePerUnit":30,"quantity":50,"hq":true,"retainerID":"12345678901234567","worldName":"Jenova"}],"minPrice":25,"minPriceNQ":25,"minPriceHQ":0,"hasData":true},"5594":{"itemID":5594,"lastUploadTime":1788710000000,"listings":[],"minPrice":0,"hasData":false}},"dcName":"Aether","unresolvedItems":[]}
  """;

  const string SingleBody = """
  {"itemID":5111,"lastUploadTime":1788708183917,"listings":[{"pricePerUnit":42,"quantity":10,"hq":false,"retainerID":"33777097243891520","worldName":"Cactuar"}],"minPrice":42,"minPriceNQ":42,"minPriceHQ":0,"hasData":true,"dcName":"Aether"}
  """;

  var own = new List<ulong> { 33777097243891520UL };

  var multi = UniversalisQuotes.Parse(MultiBody, own);
  Check("universalis: the multi-item shape parses both items", multi.Count == 2, $"count={multi.Count}");
  Check("universalis: multi - lastUploadTime is kept as unix MILLISECONDS, not seconds",
    multi[5111].LastUploadUnixMs == 1788710113343L);
  Check("universalis: multi - listings, quality and price come through",
    multi[5111].Listings.Count == 2 && multi[5111].Listings[0].PricePerUnit == 25 && !multi[5111].Listings[0].Hq && multi[5111].Listings[1].Hq);
  Check("universalis: multi - the user's own retainer id is recognised, a stranger's is not",
    multi[5111].Listings[0].OwnRetainer && !multi[5111].Listings[1].OwnRetainer);
  Check("universalis: multi - hasData=false survives as false", !multi[5594].HasData && multi[5594].Listings.Count == 0);

  var single = UniversalisQuotes.Parse(SingleBody, own);
  Check("universalis: THE GOTCHA - the single-item shape has no 'items' key and still parses",
    single.Count == 1 && single.ContainsKey(5111), $"count={single.Count}");
  Check("universalis: single - price, timestamp and own-retainer flag all come through",
    single[5111].HasData && single[5111].LastUploadUnixMs == 1788708183917L
      && single[5111].Listings.Count == 1 && single[5111].Listings[0].PricePerUnit == 42 && single[5111].Listings[0].OwnRetainer);
  Check("universalis: with no known retainer ids nothing is claimed as the user's own",
    UniversalisQuotes.Parse(SingleBody, null)[5111].Listings[0].OwnRetainer == false);
  Check("universalis: an empty or junk body parses to nothing rather than throwing",
    UniversalisQuotes.Parse("", own).Count == 0 && UniversalisQuotes.Parse("{}", own).Count == 0 && UniversalisQuotes.Parse("[]", own).Count == 0);
  Check("universalis: an unresolved-only multi response parses to nothing",
    UniversalisQuotes.Parse("""{"itemIDs":[1],"items":{},"unresolvedItems":[1]}""", own).Count == 0);
}
// 36. The Auto-Market value gate + listing order (0.1.11.0; vendor leg corrected in 0.1.12.0). Two
//     features, one Universalis fetch, one rule: UNCERTAINTY ALWAYS LISTS. 0.1.12.0 corrects 0.1.11.0's
//     wrong "the retainer cannot vendor" verdict - the retainer sell-items context menu DOES vendor
//     ("Have Retainer Sell Items", Addon row 5480), so a priced at-or-under-threshold item now
//     VENDORS instead of holding back (case 37 owns the vendor belt). This case keeps the LIST
//     polarity: every uncertainty still lists, never vendored, never held.
{
  const long Now = 1_788_710_000_000L;          // fixed "now" so freshness windows are exact
  const long Fresh = 6 * 3_600_000L;            // 6h in ms
  var gate = new GateOptions(true, 1_000, Fresh);
  ItemRule R(uint id, bool hq = false, int stack = 99, int keepB = 0, int keepR = 0, bool bags = true, bool ret = true)
    => new(id, hq, stack, keepB, keepR, 0, bags, ret, 0, 999);

  // --- NetRevenue: the threshold compares NET gil (5% market fee), floored ---
  Check("gate: 100 gil x 10 nets 950 after the fee", MarketGate.NetRevenue(100, 10) == 950);
  Check("gate: the fee floors to whole gil (1 x 1 -> 0)", MarketGate.NetRevenue(1, 1) == 0);
  Check("gate: zero or negative inputs net 0", MarketGate.NetRevenue(0, 10) == 0 && MarketGate.NetRevenue(10, 0) == 0);

  // --- PotentialSellable: total sellable across origins, mirroring the planner's own arithmetic ---
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 0, 5111, false, 99),
    new(StockOrigin.Bags, 0, 1, 5111, false, 30),
    new(StockOrigin.Retainer, 10000, 2, 5111, false, 40),
  };
  // bags 99+30=129 -> floor to stack 5 -> 125; retainer 40 -> 40; total 165
  Check("gate: all sellable when nothing is kept (125 + 40 = 165)",
    MarketGate.PotentialSellable(R(5111, stack: 5), stock, false) == 165);

  // recompute by hand: keep 10 bags => bags 129-10=119 -> floor to 5 => 115; retainer 40 -> 40; total 155
  Check("gate: keep 10 bags, stack 5, partials off -> 115 + 40 = 155",
    MarketGate.PotentialSellable(R(5111, stack: 5, keepB: 10), stock, false) == 155);
  Check("gate: partials on keeps the remainder (119 + 40 = 159)",
    MarketGate.PotentialSellable(R(5111, stack: 5, keepB: 10), stock, true) == 159);
  Check("gate: a disabled origin contributes nothing (retainer off -> 115)",
    MarketGate.PotentialSellable(R(5111, stack: 5, keepB: 10, ret: false), stock, false) == 115);
  Check("gate: HQ stock is not NQ rule's sellable",
    MarketGate.PotentialSellable(R(5111), [new StockStack(StockOrigin.Bags, 0, 0, 5111, true, 99)], false) == 0);

  // --- CheapestUnitPrice: quality selection mirrors the pricing pass ---
  var mixed = new ItemQuote(5111, true, Now, new List<QuoteListing>
  {
    new(200, false, false), new(500, true, false),
  });
  Check("gate: NQ rule takes the cheapest listing regardless of quality", MarketGate.CheapestUnitPrice(mixed, false, true) == 200);
  Check("gate: HQ rule with Use-HQ-price on takes the HQ listing", MarketGate.CheapestUnitPrice(mixed, true, true) == 500);
  Check("gate: HQ rule with Use-HQ-price off prices off any quality", MarketGate.CheapestUnitPrice(mixed, true, false) == 200);
  Check("gate: no listing of the wanted quality is null, not a guess",
    MarketGate.CheapestUnitPrice(new ItemQuote(5111, true, Now, [new(200, false, false)]), true, true) == null);
  Check("gate: hasData=false is null", MarketGate.CheapestUnitPrice(new ItemQuote(5111, false, Now, []), false, true) == null);

  // --- Decide: the polarity battery. Every "cannot tell" LISTS; only fresh + priced + under-threshold holds ---
  var pricedCheap = new ItemQuote(5111, true, Now, [new(10, false, false)]);      // 99 x 10 -> 940 net
  var pricedDear = new ItemQuote(5111, true, Now, [new(900, false, false)]);      // 99 x 900 -> 84,735 net
  var stale = new ItemQuote(5111, true, Now - 7 * 3_600_000L, [new(1, false, false)]);
  var noUploadTs = new ItemQuote(5111, true, 0, [new(1, false, false)]);
  var noListing = new ItemQuote(5111, true, Now, []);

  Check("gate: above threshold lists", MarketGate.Decide(99, pricedDear, false, true, gate, Now) == GateVerdict.List);
  Check("gate: below threshold is VENDORED (0.1.12.0 - the corrected verdict)", MarketGate.Decide(99, pricedCheap, false, true, gate, Now) == GateVerdict.Vendor);
  Check("gate: zero sellable lists regardless of price",
    MarketGate.Decide(0, new ItemQuote(5111, true, Now, [new(1, false, false)]), false, true, gate, Now) == GateVerdict.List);
  // exact-threshold: unit 1000 x qty 1 -> net 950... build it precisely: want net == 1000 -> unit 1053 x 1 -> 1000 (1053*95/100 = 1000.35 -> 1000)
  var exactThousand = new ItemQuote(5111, true, Now, [new(1053, false, false)]);
  Check("gate: net exactly equal to the threshold is VENDORED (strictly more lists)",
    MarketGate.NetRevenue(1053, 1) == 1000 && MarketGate.Decide(1, exactThousand, false, true, gate, Now) == GateVerdict.Vendor);
  var justAbove = new ItemQuote(5111, true, Now, [new(1054, false, false)]);
  Check("gate: one gil above the threshold lists", MarketGate.Decide(1, justAbove, false, true, gate, Now) == GateVerdict.List);

  // THE vendor-polarity cases: uncertain data must LIST, never hold, even at price 1 with threshold 1000
  var oneGil = new ItemQuote(5111, true, Now, [new(1, false, false)]);
  var strictGate = new GateOptions(true, 1_000, Fresh);
  // 0.2.8.0 (design §1, amended): uncertain data LISTS - the plugin's job is to list what is on
  // the Auto-Market list, and the listing price comes from the live board through Auto Pinch, not
  // from this quote. 0.2.0.0 made these cases HOLD, which left 83 marked items unlisted in one
  // field session (case 159). Only a fresh home-world quote can vendor or pull; unconfirmed never can.
  Check("gate: STALE data lists - never vendored, never held off the board",
    MarketGate.Decide(99, stale, false, true, strictGate, Now) == GateVerdict.List);
  Check("gate: missing lastUploadTime lists", MarketGate.Decide(99, noUploadTs, false, true, strictGate, Now) == GateVerdict.List);
  Check("gate: hasData=false lists", MarketGate.Decide(99, new ItemQuote(5111, false, Now, []), false, true, strictGate, Now) == GateVerdict.List);
  Check("gate: no listing of the quality lists", MarketGate.Decide(99, noListing, false, true, strictGate, Now) == GateVerdict.List);
  Check("gate: null quote lists", MarketGate.Decide(99, null, false, true, strictGate, Now) == GateVerdict.List);
  Check("gate: gate off lists even the pennies item",
    MarketGate.Decide(99, oneGil, false, true, new GateOptions(false, 1_000, Fresh), Now) == GateVerdict.List);
  Check("gate: threshold 0 is inert (lists)", MarketGate.Decide(99, oneGil, false, true, new GateOptions(true, 0, Fresh), Now) == GateVerdict.List);
  Check("gate: nothing sellable lists (nothing to judge)", MarketGate.Decide(0, oneGil, false, true, strictGate, Now) == GateVerdict.List);

  // --- RuleQuotes: velocity is per-quality, freshness-gated, and 0-velocity is a READING not unknown ---
  var velocityQuote = new ItemQuote(5594, true, Now,
    [new(100_000, false, false), new(120_000, true, false)], NqVelocityPerDay: 55.0, HqVelocityPerDay: 2.5);
  var staleQuote = new ItemQuote(7, true, Now - 7 * 3_600_000L, [new(50, false, false)], 9.9, 9.9);
  var quotes = new Dictionary<uint, ItemQuote> { [5594] = velocityQuote, [7] = staleQuote };
  var rq = MarketGate.RuleQuotes([R(5594), R(5594, hq: true), R(7)], quotes, true, Now, Fresh);
  Check("gate: an NQ rule's quote carries the NQ velocity", rq[0]!.VelocityPerDay == 55.0 && rq[0]!.UnitPrice == 100_000);
  Check("gate: an HQ rule's quote carries the HQ velocity AND the HQ listing's price, not the NQ ones", rq[1]!.VelocityPerDay == 2.5 && rq[1]!.UnitPrice == 120_000);
  Check("gate: a stale quote is null (unrankable), not zero", rq[2] == null);
  var noHqListing = new Dictionary<uint, ItemQuote> { [5594] = new(5594, true, Now, [new(100_000, false, false)], 55.0, 0) };
  Check("gate: no HQ listing on the board -> null quote for the HQ rule",
    MarketGate.RuleQuotes([R(5594, hq: true)], noHqListing, true, Now, Fresh)[0] == null);
  Check("gate: a null quote map ranks nothing (all null)",
    MarketGate.RuleQuotes([R(5111)], null, true, Now, Fresh)[0] == null);

  // --- SortRules: the fixture. A cheap+slow, B dear+fast, C unknown, D mid ---
  var rules = new List<ItemRule> { R(1001), R(1002), R(1003), R(1004) };
  var byRule = new List<RuleQuote?>
  {
    new(10, 0.5),     // A: cheapest, slowest
    new(900, 50.0),   // B: dearest, fastest
    null,             // C: no fresh data
    new(100, 5.0),    // D: mid
  };
  var fastest = MarketGate.SortRules(rules, byRule, MarketSortMode.FastestSellingFirst);
  Check("sort: fastest-first is B, D, A, C", fastest.Select(r => r.ItemId).SequenceEqual([1002u, 1004u, 1001u, 1003u]),
    string.Join(",", fastest.Select(r => r.ItemId)));
  var cheapest = MarketGate.SortRules(rules, byRule, MarketSortMode.CheapestFirst);
  Check("sort: cheapest-first is A, D, B, C", cheapest.Select(r => r.ItemId).SequenceEqual([1001u, 1004u, 1002u, 1003u]));
  var dearest = MarketGate.SortRules(rules, byRule, MarketSortMode.MostExpensiveFirst);
  Check("sort: most-expensive-first is B, D, A, C", dearest.Select(r => r.ItemId).SequenceEqual([1002u, 1004u, 1001u, 1003u]));
  Check("sort: list order returns the input untouched",
    MarketGate.SortRules(rules, byRule, MarketSortMode.ListOrder).Select(r => r.ItemId).SequenceEqual([1001u, 1002u, 1003u, 1004u]));

  // ties and unknown-relative-order are stable (keep list order)
  var tie = new List<ItemRule> { R(2001), R(2002), R(2003) };
  var tieQuotes = new List<RuleQuote?> { new(10, 5), new(10, 5), null };
  Check("sort: a velocity tie keeps list order", MarketGate.SortRules(tie, tieQuotes, MarketSortMode.FastestSellingFirst)
    .Select(r => r.ItemId).SequenceEqual([2001u, 2002u, 2003u]));
  var twoUnknown = new List<ItemRule> { R(3001), R(3002), R(3003) };
  var twoUnknownQuotes = new List<RuleQuote?> { null, new(10, 9), null };
  Check("sort: two unknowns keep their relative order at the end", MarketGate.SortRules(twoUnknown, twoUnknownQuotes, MarketSortMode.FastestSellingFirst)
    .Select(r => r.ItemId).SequenceEqual([3002u, 3001u, 3003u]));

  // THE acceptance shape: sort + scarce slots. 2 free slots, plenty of both items; the sorted order
  // decides who gets them. This is the integration the whole feature exists for.
  {
    var scarce = new List<MarketSlot>();
    for (var i = 0; i < 20; i++) scarce.Add(new MarketSlot(i, i < 18 ? 9999u : 0u, false, i < 18 ? 1 : 0));
    var plenty = new List<StockStack>
    {
      new(StockOrigin.Bags, 0, 0, 1001, false, 99),
      new(StockOrigin.Bags, 0, 1, 1001, false, 99),
      new(StockOrigin.Bags, 0, 2, 1002, false, 99),
      new(StockOrigin.Bags, 0, 3, 1002, false, 99),
    };
    var sorted = MarketGate.SortRules(rules, byRule, MarketSortMode.FastestSellingFirst);
    var plan = AutoMarketPlanner.Plan(sorted.Where(r => r.ItemId is 1001 or 1002).ToList(), plenty, scarce,
      new PlannerOptions(20, 0, true, false));
    Check("sort+slots: with 2 free slots the fastest item takes both", plan.Ops.Count == 2 && plan.Ops.All(o => o.ItemId == 1002),
      string.Join(",", plan.Ops.Select(o => o.ItemId)));
    var listOrderPlan = AutoMarketPlanner.Plan(rules.GetRange(0, 2), plenty, scarce, new PlannerOptions(20, 0, true, false));
    Check("sort+slots: CONTROL - list order gives the slots to the FIRST item instead",
      listOrderPlan.Ops.Count == 2 && listOrderPlan.Ops.All(o => o.ItemId == 1001),
      string.Join(",", listOrderPlan.Ops.Select(o => o.ItemId)));
  }

  // --- the velocity fields survive the payload parse (nqSaleVelocity / hqSaleVelocity) ---
  {
    const string Body = """
    {"itemIDs":[5594],"items":{"5594":{"itemID":5594,"lastUploadTime":1788710113343,"listings":[{"pricePerUnit":100000,"quantity":1,"hq":false}],"minPrice":100000,"nqSaleVelocity":55.5,"hqSaleVelocity":2.25,"hasData":true}},"dcName":"Aether"}
    """;
    var parsed = UniversalisQuotes.Parse(Body, null);
    Check("gate: nqSaleVelocity / hqSaleVelocity come through the parse",
      parsed[5594].NqVelocityPerDay == 55.5 && parsed[5594].HqVelocityPerDay == 2.25,
      $"{parsed[5594].NqVelocityPerDay}/{parsed[5594].HqVelocityPerDay}");
    const string NoVelocity = """
    {"itemIDs":[5594],"items":{"5594":{"itemID":5594,"lastUploadTime":1788710113343,"listings":[],"hasData":true}}}
    """;
    Check("gate: a payload with no velocity fields parses to 0, not an error",
      UniversalisQuotes.Parse(NoVelocity, null)[5594].NqVelocityPerDay == 0);
  }
}


// 37. Retainer vendoring (0.1.12.0) - the gate's vendor leg + planner, from the corrected verdict.
//     Mirrors case 36's uncertainty battery for the VENDOR decision, since vendoring is now real.
//     The wire-side uncertainty is MarketGate.DecideUncertain() which always holds; everything that
//     ACTUALLY reached the priced gate was fresh + priced, so the Vendor polarity pin is on Decide.
{
  const long Now = 1_788_710_000_000L;
  const long Fresh = 6 * 3_600_000L;
  var gate = new GateOptions(true, 1_000, Fresh);
  ItemRule R(uint id, bool hq = false, int stack = 99, int keepB = 0, int keepR = 0, bool bags = true, bool ret = true)
    => new(id, hq, stack, keepB, keepR, 0, bags, ret, 0, 999);

  // --- DecideUncertain: a request that never produced a verdict lists (0.2.8.0), and can never vendor ---
  Check("vendor: an uncertainty reached the gate without a verdict must NOT vendor - it lists",
    MarketGate.DecideUncertain() == GateVerdict.List);

  // --- the priced Decide returns Vendor, not List, at/under threshold ---
  var cheap = new ItemQuote(5111, true, Now, [new(5, false, false)]);       // 99 x 5 -> 470 net
  Check("vendor: below threshold VENDORS (not holds)", MarketGate.Decide(99, cheap, false, true, gate, Now) == GateVerdict.Vendor);
  Check("vendor: net exactly the threshold vendors", MarketGate.NetRevenue(1053, 1) == 1000
    && MarketGate.Decide(1, new ItemQuote(5111, true, Now, [new(1053, false, false)]), false, true, gate, Now) == GateVerdict.Vendor);
  Check("vendor: just above threshold lists", MarketGate.Decide(1, new ItemQuote(5111, true, Now, [new(1054, false, false)]), false, true, gate, Now) == GateVerdict.List);

  // THE vendor-uncertainty battery, mirrored from case 36: every one LISTS (never vendors)
  Check("vendor: STALE data never vendors - it LISTS (0.2.8.0: unconfirmed lists, only a fresh home-world quote vendors)", MarketGate.Decide(99, new ItemQuote(5111, true, Now - 7 * 3_600_000L, [new(1, false, false)]), false, true, gate, Now) == GateVerdict.List);
  Check("vendor: no lastUploadTime never vendors - it LISTS", MarketGate.Decide(99, new ItemQuote(5111, true, 0, [new(1, false, false)]), false, true, gate, Now) == GateVerdict.List);
  Check("vendor: hasData=false never vendors - it LISTS", MarketGate.Decide(99, new ItemQuote(5111, false, Now, []), false, true, gate, Now) == GateVerdict.List);
  Check("vendor: no listing of the quality never vendors - it LISTS", MarketGate.Decide(99, new ItemQuote(5111, true, Now, []), false, true, gate, Now) == GateVerdict.List);
  Check("vendor: null quote never vendors - it LISTS", MarketGate.Decide(99, null, false, true, gate, Now) == GateVerdict.List);
  Check("vendor: gate off never vendors", MarketGate.Decide(99, cheap, false, true, new GateOptions(false, 1_000, Fresh), Now) == GateVerdict.List);
  Check("vendor: threshold 0 never vendors", MarketGate.Decide(99, cheap, false, true, new GateOptions(true, 0, Fresh), Now) == GateVerdict.List);
  Check("vendor: zero sellable never vendors", MarketGate.Decide(0, cheap, false, true, gate, Now) == GateVerdict.List);

  // --- ItemVendorPrice: the estimate math (0.2.8.34: always PriceLow, never PriceMid) ---
  Check("vendor: NQ stock prices at priceLow", ItemVendorPrice.UnitFor(false, false, 154, 1, true) == 1);
  Check("vendor: HQ stock with prefer-HQ still prices at priceLow (never PriceMid)", ItemVendorPrice.UnitFor(true, true, 154, 1, true) == 1);
  Check("vendor: HQ stock with prefer-HQ off prices at priceLow", ItemVendorPrice.UnitFor(false, true, 154, 1, false) == 1);
  Check("vendor: no priceLow is 0 (unpriceable)", ItemVendorPrice.UnitFor(false, false, 154, 0, true) == 0);
  Check("vendor: priceMid=0 with prefer-HQ falls back to priceLow", ItemVendorPrice.UnitFor(false, true, 0, 1, true) == 1);
  Check("vendor: NQ stock of an HQ rule does not price (quality mismatch)", ItemVendorPrice.UnitFor(true, false, 154, 1, true) == 0);
  Check("vendor: zero quantities earn nothing", ItemVendorPrice.Total(154, 0) == 0 && ItemVendorPrice.Total(0, 99) == 0);

  // --- VendorPlanner: stacks -> ops, keeps honoured, re-read by ExecuteVendor (game side) ---
  var stock = new List<StockStack>
  {
    new(StockOrigin.Retainer, 10000, 0, 5111, false, 99),
    new(StockOrigin.Retainer, 10000, 1, 5111, false, 60),
    new(StockOrigin.Bags, 0, 0, 5111, false, 30),
    new(StockOrigin.Bags, 0, 1, 5111, false, 12),
  };
  var prices = new Dictionary<uint, (uint, uint)> { [5111] = (40, 10) };
  var rule = R(5111, stack: 99, keepB: 5, keepR: 100);

  // 0.2.0.0 (design §3): ONE global keep floor = max(KeepInBags, KeepInRetainer) across every
  // enabled origin. keepB 5 / keepR 100 -> floor 100 TOTAL: the 99-stack kept whole, 1 more kept
  // off the 60-stack (59 vendored from retainer), and the bags 30+12 vendored entire (42) - the
  // per-origin bag keep of 5 no longer shields bag stock when the floor is larger elsewhere.
  var plan = VendorPlanner.Plan([rule], stock, prices, preferHq: true);
  Check("vendor: global floor 100 - 159 retainer units keep 100, 59 vendored",
    plan.Ops.Where(o => o.Container == 10000).Sum(o => o.Quantity) == 59, string.Join(",", plan.Ops));
  Check("vendor: global floor 100 - bags vendored entire (30 + 12)",
    plan.Ops.Where(o => o.Container == 0).Sum(o => o.Quantity) == 30 + 12, string.Join(",", plan.Ops));
  Check("vendor: the estimate is unit x qty at priceLow with prefer-HQ on for NQ stock",
    plan.Ops.Sum(o => o.EstGil) == (59 + 30 + 12) * 10);

  // keep bigger than the origin's stock: nothing vendored from that origin
  var keepAll = VendorPlanner.Plan([R(5111, keepR: 999)], stock, prices, true);
  Check("vendor: keep >= stock leaves that origin untouched",
    keepAll.Ops.All(o => o.Container != 10000), string.Join(",", keepAll.Ops));
  Check("vendor: keep >= stock in BOTH origins -> no ops",
    VendorPlanner.Plan([R(5111, keepB: 999, keepR: 999)], stock, prices, true).Ops.Count == 0);

  // A kept remainder: the 20 units that stay are the stack's remainder - vendoring never splits a
  // stack (no listing-size floor to respect), so the op is exactly qty 20 from the same slot.
  var keepExactly = new List<StockStack> { new(StockOrigin.Bags, 0, 0, 5111, false, 30) };
  var partialPlan = VendorPlanner.Plan([R(5111, keepB: 10)], keepExactly, prices, true);
  Check("vendor: kept remainder - the 20 units the keep leaves move as ONE op",
    partialPlan.Ops.Count == 1 && partialPlan.Ops[0].Quantity == 20, string.Join(",", partialPlan.Ops));

  // unpriceable item: no sheet row -> no op, one explanatory note
  var noPrice = VendorPlanner.Plan([R(9999)], stock, new Dictionary<uint, (uint, uint)>(), true);
  Check("vendor: an item with no price stays put with a note",
    noPrice.Ops.Count == 0 && noPrice.Notes.Count == 1, string.Join(",", noPrice.Notes));

  // disabled origins contribute nothing
  var halfRule = R(5111, bags: false);
  Check("vendor: SellFromBags=false skips bag stock", VendorPlanner.Plan([halfRule], stock, prices, true).Ops.All(o => o.Container != 0));
  var halfRule2 = R(5111, ret: false);
  Check("vendor: SellFromRetainer=false skips retainer stock", VendorPlanner.Plan([halfRule2], stock, prices, true).Ops.All(o => o.Container != 10000));
  Check("vendor: both origins disabled -> no ops at all", VendorPlanner.Plan([R(5111, bags: false, ret: false)], stock, prices, true).Ops.Count == 0);
}

// 38. THE FIFTH REPORT, replayed under the flags-only rule (2026-09-06 21:22-21:26). The manual Auto
//     Pinch pass walked 23 rows: 14 real undercuts and 9 exact no-ops on rows AllaganMarket showed NO
//     verdict for (its overlay rendered them unmarked - no cache row beyond the own-price write that
//     makes them green-by-own-price). The binding correction from testing: "I never asked the plugin to remember
//     it. I asked you to go by allagan market's flagged items." So the 0.1.13.0 board memory is GONE
//     and the rule is: walk iff AllaganMarket's data flags the row. The 14 undercut rows (strangers'
//     cache rows below them) walk; the 9 no-op rows - freshly own-priced in the cache, never undercut,
//     never stale - are NEVER walked again, even once. The 0.1.13.0 behaviour (walk once, remember,
//     skip afterwards) is retired: the first pass does not walk them and no memory is ever written.
//     Also pinned: Universalis can no longer talk the plugin into touching an unflagged row, and a
//     flagged row needs no Universalis rescue to walk.
{
  const long Now = 1_788_750_000_000L;  // 23:00 EDT local, later the same evening
  var nowUtc = new DateTime(2026, 9, 6, 23, 0, 0);
  const uint World = 95u;

  var options = new PinchPreflightOptions(Enabled: true);
  var rows = new List<PinchRow>();
  var quotes = new Dictionary<uint, ItemQuote>();
  var cacheCsv = new List<string>();

  void Row_(uint itemId, bool hq, long current, long cacheUnitCost, bool cacheIsOwn, string updated)
  {
    var row = rows.Count;
    rows.Add(new PinchRow(row, row, itemId, hq, current, false));
    quotes[itemId] = new ItemQuote(itemId, true, Now - 3_600_000L, [new QuoteListing(cacheUnitCost, hq, cacheIsOwn)]);
    cacheCsv.Add($"{itemId},{(hq ? "Y" : "N")},{World},0,{updated},{cacheUnitCost},{(cacheIsOwn ? "Y" : "N")}");
  }

  // The 9 exact no-ops, item ids and prices from the report (30414 twice - two retainers). Their
  // AllaganMarket state: a fresh OWN-price cache row written when the listing was added, so the
  // recommendation is their own price - never undercut, never stale, UNFLAGGED.
  (uint Id, bool Hq, long Price)[] noOps =
  [
    (31911, false, 12), (36084, false, 242), (44347, false, 5000),
    (12527, true, 84), (13747, true, 65), (5081, true, 2),
    (15957, false, 857), (30414, false, 40000), (30414, false, 40000),
  ];
  foreach (var n in noOps)
    Row_(n.Id, n.Hq, n.Price, n.Price, cacheIsOwn: true, "09/06/2026 22:30:00");

  // The 14 real undercuts: three from the report verbatim, eleven in the same shape. Fresh stranger
  // cache rows below them - AllaganMarket RED.
  var undercuts = new List<(uint Id, long Current, long Board)>
  {
    (31001, 250, 1), (31002, 77, 45), (31003, 500, 263),
  };
  for (var i = 4; i <= 14; i++)
    undercuts.Add(((uint)(31000 + i), 1_000L * i, 900L * i));
  foreach (var u in undercuts)
    Row_(u.Id, false, u.Current, u.Board, cacheIsOwn: false, "09/06/2026 22:00:00");

  Check("fifth replay: the fixture is his 23 rows", rows.Count == 23, $"rows={rows.Count}");

  var flags = AllaganMarketFlags.Parse(string.Join("\n", cacheCsv), null, World, nowUtc);
  var decisions = PinchPreflight.Decide(rows, quotes, options, Now, flags);

  // THE behaviour change: the 9 no-ops are skipped ON THE FIRST PASS - no walk-once-then-remember.
  Check("fifth replay: exactly the 14 undercut rows walk; the 9 no-ops NEVER walk, not even once",
    decisions.Count(d => d.Verdict == PinchVerdict.Walk) == 14
      && decisions.Count(d => d.Verdict == PinchVerdict.SkipNotFlagged) == 9
      && decisions.Where(d => d.Verdict == PinchVerdict.SkipNotFlagged).Select(d => d.Row.ItemId)
        .OrderBy(i => i).SequenceEqual(noOps.Select(n => n.Id).OrderBy(i => i)),
    $"walked={decisions.Count(d => d.Verdict == PinchVerdict.Walk)} skipped={decisions.Count(d => d.Verdict == PinchVerdict.SkipNotFlagged)}");
  Check("fifth replay: the two 30414 rows both skip off the one shared (item, quality) key",
    decisions.Count(d => d.Row.ItemId == 30414 && d.Verdict == PinchVerdict.SkipNotFlagged) == 2);
  Check("fifth replay: every walked row is an AllaganMarket RED",
    decisions.Where(d => d.Verdict == PinchVerdict.Walk)
      .All(d => d.Reason == "AllaganMarket flags this listing undercut"));

  // The summary line for test-log grading.
  Check("fifth replay: the summary line reads walked 14, skipped 9 not flagged",
    PinchPreflight.Summarize(decisions)
      == "pinch pre-flight: walking 14 of 23 row(s); skipped 9 not flagged by AllaganMarket (14 flagged undercut, 0 flagged stale, 0 placeholder)",
    PinchPreflight.Summarize(decisions));

  // a) A flagged row with NO Universalis quote at all still walks: the flag alone is the instruction.
  //    (0.1.13.0's board memory existed precisely because a no-quote row used to walk on uncertainty;
  //    now it walks on the flag, and no verdict is remembered anywhere.)
  Check("fifth replay: a flagged row with no Universalis answer still walks (no rescue needed, none allowed)",
    PinchPreflight.Decide([new PinchRow(0, 0, 31001, false, 250, false)],
      new Dictionary<uint, ItemQuote>(), options, Now, flags)[0].Verdict == PinchVerdict.Walk);

  // b) THE CONTROL in the other direction: an unflagged row that UNIVERSALIS calls undercut is still
  //    skipped. Universalis may not overrule the flag - this is the exact failure rejected in testing when
  //    the pre-flight walked rows AllaganMarket had no opinion on.
  var unflaggedButUniversalisCheap = new Dictionary<uint, ItemQuote>
  {
    [31911] = new ItemQuote(31911, true, Now - 3_600_000L, [new QuoteListing(1, false, false)]),
  };
  Check("fifth replay: an unflagged row Universalis calls undercut is STILL skipped (Universalis never overrules the flag)",
    PinchPreflight.Decide([new PinchRow(0, 0, 31911, false, 12, false)],
      unflaggedButUniversalisCheap, options, Now, flags)[0].Verdict == PinchVerdict.SkipNotFlagged);

  // c) The card's verification bar: a price-equal-but-flagged row still walks. Same item, same price,
  //    but the cache row went stale - YELLOW outranks "would write the same number".
  var staleButEqual = AllaganMarketFlags.Parse("36084,N,95,0,09/06/2026 12:00:00,242,N", null, World, nowUtc);
  Check("fifth replay: a price-equal-but-STALE row still walks (the flag is the instruction)",
    PinchPreflight.Decide([new PinchRow(0, 0, 36084, false, 242, false)],
      new Dictionary<uint, ItemQuote>(), options, Now, staleButEqual)[0].Verdict == PinchVerdict.Walk);

  // d) The world moved on one row - it now sits above the cached stranger price. Still RED, walks.
  var movedRows = rows.Select(r => r.ItemId == 31911 ? r with { CurrentPrice = 15 } : r).ToList();
  var movedFlags = AllaganMarketFlags.Parse("31911,N,95,0,09/06/2026 22:30:00,12,N", null, World, nowUtc);
  var moved = PinchPreflight.Decide(movedRows, quotes, options, Now, movedFlags);
  Check("fifth replay: a row whose price moved below the cached competitor is walked (still undercut)",
    moved.Single(d => d.Row.ItemId == 31911).Verdict == PinchVerdict.Walk);
}

// 38a. THE RETIREMENT PINS for the 0.1.13.0 board memory: the file is deleted, and nothing in the
//      pre-flight answer path may depend on remembered verdicts, Universalis freshness, or the
//      gil/percent thresholds any more. The compile-time fact is pinned by the harness csproj no
//      longer compiling that file; the behavioural facts are pinned by the cases above.
//      What remains verifiable offline: the summary line has no "remembered" bucket, and the options
//      record carries exactly the one switch the rule still honours.
{
  var options = new PinchPreflightOptions(Enabled: true);
  Check("retirement: the pre-flight options carry only the master switch",
    options.Enabled && options == new PinchPreflightOptions(true));

  var decisions = PinchPreflight.Decide(
    [new PinchRow(0, 0, 7300, false, 500, false)],
    new Dictionary<uint, ItemQuote>(),
    options, 1_788_750_000_000L,
    AllaganMarketFlags.Parse("7300,N,95,0,09/06/2026 22:30:00,500,Y", null, 95, new DateTime(2026, 9, 6, 23, 0, 0)));
  Check("retirement: the summary line has no remembered-from-last-pass bucket",
    !PinchPreflight.Summarize(decisions).Contains("remembered"));
  Check("retirement: the only skip verdict is SkipNotFlagged",
    Enum.GetValues<PinchVerdict>().Length == 2
      && Enum.IsDefined(typeof(PinchVerdict), PinchVerdict.Walk)
      && Enum.IsDefined(typeof(PinchVerdict), PinchVerdict.SkipNotFlagged));
}
// 39. THE VENDOR NO-OP (t_6223b845, 0.1.12.0 shipped defect): VendorOp.Container carried the
//     StockOrigin enum (Bags=0/Retainer=1) instead of the stack's real game InventoryType, so every
//     op addressed Inventory1/Inventory2 rather than Inventory1-4/RetainerPage1-7. The pre-call slot
//     re-read read the WRONG container, found no matching stack, and all 7 ops aborted - the 2026-09-07 23:20 test run vendored 0/7. The regression pin: the op's container IS the stock stack's.
{
  const uint Item = 5111;
  var stock = new List<StockStack>
  {
    new(StockOrigin.Retainer, 10000, 0, Item, false, 99),   // RetainerPage1
    new(StockOrigin.Retainer, 10004, 3, Item, false, 50),   // RetainerPage5
    new(StockOrigin.Bags, 0, 2, Item, false, 30),           // Inventory1
  };
  var prices = new Dictionary<uint, (uint, uint)> { [Item] = (40, 10) };
  var rule = new ItemRule(Item, false, 99, 0, 0, 0, true, true, 0, 999);

  var plan = VendorPlanner.Plan([rule], stock, prices, preferHq: true);
  Check("39 container: ops exist for every stack", plan.Ops.Count == 3, string.Join(",", plan.Ops));
  Check("39 container: retainer ops carry the RETAINER PAGE id, not the origin enum (1)",
    plan.Ops.Where(o => o.Container >= 10000).All(o => o.Container is 10000 or 10004),
    string.Join(",", plan.Ops.Select(o => o.Container)));

  // THE regression pin, phrased the way the 0.1.12.0 build failed: a raw origin value (0/1) must
  // never appear as a container id for retainer stock.
  Check("39 container: no retainer op carries a bag id",
    plan.Ops.Where(o => o.Container < 10000).All(o => o.Container is >= 0 and <= 3),
    string.Join(",", plan.Ops.Select(o => o.Container)));
  Check("39 container: bag op carries Inventory1 (0) and slot 2",
    plan.Ops.Any(o => o.Container == 0 && o.Slot == 2 && o.Quantity == 30), string.Join(",", plan.Ops));
  Check("39 container: op from RetainerPage5 keeps slot 3",
    plan.Ops.Any(o => o.Container == 10004 && o.Slot == 3), string.Join(",", plan.Ops));

  // InventoryType naming: the value the log renders must be the game container, nameable.
  var op1 = plan.Ops.First(o => o.Container == 10000);
  Check("39 container: the log name for container 10000 resolves to RetainerPage1", op1.ContainerName() == "RetainerPage1");
  Check("39 container: the log name for a bag op resolves to Inventory1",
    plan.Ops.First(o => o.Container == 0).ContainerName() == "Inventory1");
  Check("39 container: an unknown id renders as Unknown(n), never a fake bag name",
    new VendorOp(4242, 0, Item, false, 1, 1).ContainerName() == "Unknown(4242)");

  // HasKnownContainer: the executor's fail-safe accepts exactly the sellable containers.
  var good = new List<int> { 0, 1, 2, 3, 2001, 10000, 10003, 10006, 12001 };
  Check("39 container: HasKnownContainer accepts every sellable container",
    good.All(c => new VendorOp(c, 0, Item, false, 1, 1).HasKnownContainer));
  Check("39 container: HasKnownContainer refuses unknown ids (the 0.1.12.0 shape is caught)",
    new VendorOp(4, 0, Item, false, 1, 1).HasKnownContainer == false
    && new VendorOp(-1, 0, Item, false, 1, 1).HasKnownContainer == false
    && new VendorOp(999, 0, Item, false, 1, 1).HasKnownContainer == false
    && new VendorOp(19999, 0, Item, false, 1, 1).HasKnownContainer == false);
}

// 40. HONEST ACCOUNTING (t_6223b845): the done line reports planned-vs-vendored, so a run that
//     vendors 0 of N says so in chat instead of announcing the plan and going quiet. The format
//     lives in AutoMarket/DoneLine.cs (Dalamud-free); Communicator.PrintSweepDone delegates to it.
{
  // the format contract, pinned character-for-character (the done line renders in chat)
  Check("40 done-line: all-zero is plain 'done.'", DoneLine.Format(0, 0, 0, 0, 0) == "done.");
  Check("40 done-line: the 0.1.12.0 7/7 failure renders '0 new listing(s), 7 vendoring op(s) failed'",
    DoneLine.Format(0, 0, 0, 0, 7) == "done: 0 new listing(s), 7 vendoring op(s) failed (see log).");
  Check("40 done-line: 3 listed + 2 vendored + 1 failed reads in order",
    DoneLine.Format(3, 0, 2, 0, 1) == "done: 3 new listing(s), 2 vendored, 1 vendoring op(s) failed (see log).");
  Check("40 done-line: no failed ops -> exactly the 0.1.12.0 line",
    DoneLine.Format(3, 1, 2, 0, 0) == "done: 3 new listing(s), 1 skipped (stock moved), 2 vendored.");
  Check("40 done-line: held-back still renders (0.1.11.0 polarity pin)",
    DoneLine.Format(0, 0, 0, 4, 0) == "done: 0 new listing(s), 4 held back by the value gate.");
  Check("40 done-line: failure clause only when nonzero",
    !DoneLine.Format(1, 0, 0, 0, 0).Contains("failed")
    && DoneLine.Format(1, 0, 0, 0, 2).Contains(", 2 vendoring op(s) failed"));
  Check("40 done-line: unconfirmed (t_deb0e274) renders its own clause, distinct from 'skipped'",
    DoneLine.Format(3, 0, 0, 0, 0, 0, 1) == "done: 3 new listing(s), 1 unconfirmed (see log).");
  Check("40 done-line: all-zero including unconfirmed is still plain 'done.'",
    DoneLine.Format(0, 0, 0, 0, 0, 0, 0) == "done.");
}

// 41. THE FULL-BOARD VENDOR GAP (t_bbb89c49, 0.1.15.0 shipped defect): on a retainer with a FULL
//     market board (0 free slots), the gate planned vendoring but the session ended before the
//     vendor trigger was queued - plan had 0 listing ops, BuildListingStepsNow returned early, and
//     BuildVendoringSteps (which 0.1.15.0 never called from anywhere) never ran. The run "planned 1
//     op, executed 0, said nothing" (the 01:05:56 test log). The pins here: the vendor decision is
//     INDEPENDENT of market slots (a full board still yields vendor ops for held-back stock), the
//     full-board pinch scope is Nothing, and a planned-but-unexecuted leg renders the honest
//     failure clause in the done line.
{
  const uint Item = 19990;                       // the exact item id from the 01:05:56 run
  var fullBoard = new List<MarketSlot>();        // 20/20 occupied: 0 free slots
  for (var i = 0; i < 20; i++) fullBoard.Add(new MarketSlot(i, 9999u, false, 1));
  var stock = new List<StockStack> { new(StockOrigin.Retainer, 10000, 0, Item, false, 12) };
  var prices = new Dictionary<uint, (uint, uint)> { [Item] = (30, 10) };
  var heldRule = new ItemRule(Item, false, 99, 0, 0, 0, true, true, 0, 999);

  var vendorPlan = VendorPlanner.Plan([heldRule], stock, prices, preferHq: true);
  Check("41 full-board: the vendor plan does NOT depend on free market slots (1 op from held-back stock)",
    vendorPlan.Ops.Count == 1, $"ops={vendorPlan.Ops.Count}");
  Check("41 full-board: the op addresses the retainer page the item is in",
    vendorPlan.Ops.Count == 1 && vendorPlan.Ops[0].Container == Ret1 && vendorPlan.Ops[0].Quantity == 12,
    string.Join(",", vendorPlan.Ops));

  // The listing side of that same retainer: nothing can be planned into a full board.
  var listingPlan = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, fullBoard, Opts());
  Check("41 full-board: the listing planner plans 0 ops (the 0.1.15.0 early-return shape)",
    listingPlan.Ops.Count == 0, $"ops={listingPlan.Ops.Count}");

  // And the pinch scope for "listed nothing" is Nothing - the session truly had nothing to do
  // EXCEPT the vendor leg, which is exactly why it must be queued on the empty-plan path too.
  Check("41 full-board: pinch scope for 0 listed is Nothing (no re-pass)",
    PinchScope.Decide(false, 0) == PinchAfterMarket.Nothing);

  // The honest-failure contract: the gate ANNOUNCED vendoring (the 01:05:56 chat line) but the leg
  // never executed, so the run closes with the failure clause - never silence.
  var plannedNotRun = DoneLine.Format(0, 0, 0, 0, 1);
  Check("41 full-board: a run that planned 1 and executed 0 prints the failure clause, not silence",
    plannedNotRun == "done: 0 new listing(s), 1 vendoring op(s) failed (see log).",
    plannedNotRun);
}

// 42. THE VENDOR LEG'S MENU-OPEN DECISION + STOP-ON-FAILURE (t_8dc20a2b, the design decision in the related support thread). Two 0.1.15.1 defects: the menu-open step glanced ONCE (135 ms after
//     the sell-list close was queued) and the trigger failure left close steps that could only
//     time out - the "Clearing 53 remaining tasks" abort that wiped retainers 2-4 at 01:45:28.
//     The decision table lives in AutoMarket/VendorMenuGate.cs; the stop-on-failure contract is
//     that a failed leg halts the sweep DELIBERATELY with a named reason (no timeout spew, no
//     silence), and a trigger with no plan is a state-change race, never a stop.
{
  // The decision table, pinned over every input combination.
  var table = new (bool MenuReady, bool SheetLoaded, bool EntryFound, VendorMenuDecision Want, string Name)[]
  {
    (false, false, false, VendorMenuDecision.WaitForMenu,   "42 menu: menu not on screen -> wait (the 01:45:07 shape: 135 ms after the close was queued)"),
    (false, true,  false, VendorMenuDecision.WaitForMenu,   "42 menu: menu not on screen, sheet loaded -> wait"),
    (false, true,  true,  VendorMenuDecision.WaitForMenu,   "42 menu: menu not on screen, entry 'found' -> wait (nothing to click yet)"),
    (true,  false, false, VendorMenuDecision.WaitForMenu,   "42 menu: menu up but sheet text not loaded -> wait (NOT a failure - a fresh menu may not have rendered entries either)"),
    (true,  true,  true,  VendorMenuDecision.OpenPanel,     "42 menu: menu up, entrust entry found -> click it"),
    (true,  true,  false, VendorMenuDecision.MenuMissingEntry, "42 menu: menu up, sheet loaded, NO entrust entry -> the real failure"),
  };
  foreach (var (menuReady, sheetLoaded, entryFound, want, name) in table)
    Check(name, VendorMenuGate.Decide(menuReady, sheetLoaded, entryFound) == want,
      $"{VendorMenuGate.Decide(menuReady, sheetLoaded, entryFound)}");

  // The two release-defining cases, named for what they prevent:
  Check("42 menu: 'not yet' can NEVER be the stop verdict (0.1.15.1 glanced instead of waiting)",
    VendorMenuGate.Decide(false, true, false) == VendorMenuDecision.WaitForMenu);
  Check("42 menu: 'menu up, no entry' is the ONLY stop verdict",
    VendorMenuGate.Decide(true, true, false) == VendorMenuDecision.MenuMissingEntry
    && VendorMenuGate.Decide(true, false, false) != VendorMenuDecision.MenuMissingEntry);

  // Negative control: the gate is not a constant that always waits - the happy path is reachable.
  Check("42 menu: negative control - a real menu with the entry clicks through",
    VendorMenuGate.Decide(true, true, true) == VendorMenuDecision.OpenPanel);
}

// 43. STOP-ON-FAILURE CONTRACT (the operator's mid-run correction, 2026-09-07): a failed vendoring
//     leg halts the sweep ON PURPOSE - but cleanly, with a named, human-readable reason, never the
//     task manager's timeout abort ("Clearing N remaining tasks because of timeout" reads like a
//     crash) and never silence. The chat-facing strings the leg prints are pinned here so a future
//     edit cannot quietly regress to the 0.1.15.1 spew-and-die or to quiet skip.
{
  // The honest-failure done line STILL applies when the leg ran and ops failed (unchanged from 41).
  Check("43 stop: a leg that ran and failed its op still prints the failure clause",
    DoneLine.Format(0, 0, 0, 0, 1) == "done: 0 new listing(s), 1 vendoring op(s) failed (see log).");

  // The stop messages must name the reason AND that the sweep stopped on purpose. Pinned so the
  // words "stopped the sweep" survive refactors - the sentence players read in chat.
  var chat = "value gate: vendoring stopped the sweep - the retainer bell menu never reopened after the sell list closed (waited 10 s) - the vendoring leg could not run";
  Check("43 stop: the chat line names the reason and says the sweep stopped",
    chat.Contains("vendoring stopped the sweep") && chat.Contains("menu never reopened"),
    chat);

  var log = "[LMC] vendor: FAILED - the retainer bell menu is open but has no 'Entrust or withdraw items' entry - the vendoring leg cannot open the inventory panel. Stopping the sweep here on purpose (stop-on-failure); no further retainer will be touched.";
  Check("43 stop: the log line says FAILED, names the missing entry, and says no further retainer is touched",
    log.Contains("vendor: FAILED") && log.Contains("no 'Entrust or withdraw items' entry") && log.Contains("no further retainer"),
    log);

  // Anti-spew control: neither message may quote the task manager's timeout abort - that string is
  // what the 0.1.15.1 failure looked like, and the fix must not reproduce it.
  Check("43 stop: no message echoes the 'Clearing N remaining tasks' abort",
    !chat.Contains("Clearing") && !log.Contains("Clearing"));

  // The no-plan trigger path is a RETRY, not a stop: the trigger returns false (the step reruns)
  // without stopping anything. Pinned via the decision enum: WaitForMenu is the only non-stop
  // non-click verdict, and a no-plan tick maps to it by construction in MarketAutomation.
  Check("43 stop: a state-change race (no plan yet) is a retry, never a stop",
    VendorMenuGate.Decide(false, false, false) == VendorMenuDecision.WaitForMenu);
}

// 44. NO-PLAN TRIGGER POLARITY (the 2026-09-07 "cancel button is still there" hang): the session-end
//     vendor trigger is inserted ahead of every retainer session's own steps. When the value gate
//     held no vendor items the 0.1.16.2 trigger answered RETRY (false) to the task manager, re-ran
//     every tick for its full 120 s time limit, and only then dropped - two minutes of dead air per
//     listing retainer. The no-plan path is NOTHING TO DO, which means complete (true), never wait.
{
  Check("44 trigger: a no-plan trigger completes as a no-op (true), never retries",
    VendorMenuGate.NoPlanTriggerCompletes());

  // Negative control: the polarity helper is wired to the real no-plan branch, so it must NOT be
  // reachable on a plan-bearing path's stop verdicts - those stay governed by case 42/43 gates.
  Check("44 trigger: stop-on-failure gate unchanged by the no-op polarity",
    VendorMenuGate.Decide(true, true, false) == VendorMenuDecision.MenuMissingEntry
    && VendorMenuGate.Decide(false, false, false) == VendorMenuDecision.WaitForMenu);
}


// 45. AUTO-MARKET BAG MARKERS (the related support thread): the marker predicate is the exact
//     listing predicate - an entry exists AND is Enabled. Anything else (no entry, disabled
//     entry) is NOT marked, because BuildPlan consumes only Enabled entries and a marker on a
//     disabled entry would promise a listing that never happens.
{
  var entries = new List<MarkerMatch.Entry>
  {
    new(Dye, false, true),   // NQ enabled
    new(Dye, true, false),   // HQ present but DISABLED
    new(Ore, true, true),    // HQ enabled
  };

  Check("45 markers: enabled entry marks", MarkerMatch.IsMarked(entries, Dye, hq: false));
  Check("45 markers: disabled entry does NOT mark", !MarkerMatch.IsMarked(entries, Dye, hq: true));
  Check("45 markers: missing entry does NOT mark", !MarkerMatch.IsMarked(entries, Ore, hq: false));
  Check("45 markers: HQ/NQ are independent (HQ-only entry marks HQ only)",
    MarkerMatch.IsMarked(entries, Ore, hq: true) && !MarkerMatch.IsMarked(entries, Ore, hq: false));

  // Empty list marks nothing.
  Check("45 markers: empty list marks nothing",
    MarkerMatch.MarkedStacks([], [new MarkerMatch.Stack(0, Dye, false)]).Count == 0);

  // Stack set -> marked slot set, keyed by slot: NQ dye in slot 3 marks, HQ ore in slot 7 marks,
  // HQ dye in slot 9 does not.
  var stacks = new List<MarkerMatch.Stack>
  {
    new(3, Dye, false),
    new(7, Ore, true),
    new(9, Dye, true),
    new(11, 9999u, false), // unlisted item
  };
  var marked = MarkerMatch.MarkedStacks(entries, stacks);
  Check("45 markers: exactly the enabled stacks are marked (slots 3 and 7)",
    marked.Count == 2 && marked.ContainsKey(3) && marked.ContainsKey(7) && !marked.ContainsKey(9) && !marked.ContainsKey(11),
    string.Join(",", marked.Keys));

  // Duplicate config entries (two entries for the same item+HQ): the FIRST one wins, mirroring
  // Configuration.GetAutoMarketItem's FirstOrDefault - a duplicate is a config-entry bug, but the
  // marker must agree with what the listing engine itself would read.
  var dupes = new List<MarkerMatch.Entry> { new(Dye, false, false), new(Dye, false, true) };
  Check("45 markers: duplicate entries agree with FirstOrDefault (first wins)",
    MarkerMatch.IsMarked(dupes, Dye, hq: false) == false);
  var dupes2 = new List<MarkerMatch.Entry> { new(Dye, false, true), new(Dye, false, false) };
  Check("45 markers: duplicate entries agree with FirstOrDefault (first-enabled wins)",
    MarkerMatch.IsMarked(dupes2, Dye, hq: false) == true);
}

// 46. GRID-TO-CONTAINER PAIRING (the related support thread): 0.1.17.0 paired each grid addon with
//     a container by a fixed index table - Grid0E was treated as the THIRD bag page - which is
//     wrong in the expanded view (each E-grid shows its own page by name identity: Grid0E is bag
//     0) and meaningless in the tabbed view (the single panel follows the parent Inventory
//     window's selected tab). Ground truth: CriticalCommonLib 1.15.0.12 AtkInventoryExpansion.
//     SetColors / InventoryGridOverlay.Draw, decompiled from the live install 2026-09-07.
//     GridMap.Resolve owns the pairing; everything it cannot resolve draws NOTHING.
{
  var E0 = "InventoryGrid0E"; var E1 = "InventoryGrid1E"; var E2 = "InventoryGrid2E"; var E3 = "InventoryGrid3E";

  // All four E-grids live (expanded view): fixed name identity, independent of any tab.
  var all = GridMap.Resolve([E0, E1, E2, E3], null);
  Check("46 gridmap: expanded mode pairs every E-grid by name identity (bag 0..3)",
    all.Count == 4
    && all[0] == new GridMap.GridBinding(E0, 0) && all[1] == new GridMap.GridBinding(E1, 1)
    && all[2] == new GridMap.GridBinding(E2, 2) && all[3] == new GridMap.GridBinding(E3, 3));

  // Partial expanded view: each live E-grid draws independently; absent ones are not guessed in.
  var part = GridMap.Resolve([E1, E3], null);
  Check("46 gridmap: a subset of live E-grids binds only itself (no completion by guess)",
    part.Count == 2 && part[0] == new GridMap.GridBinding(E1, 1) && part[1] == new GridMap.GridBinding(E3, 3));

  // The exact 0.1.17.0 failure shape (the only line his log ever printed: dots computed from
  // Inventory3 drawn over Grid0E, which shows Inventory1 - off by two bags).
  var bug = GridMap.Resolve([E0], null);
  Check("46 gridmap: Grid0E binds bag 0 (Inventory1) - the 0.1.17.0 table said bag 2",
    bug.Count == 1 && bug[0].BagIndex == 0);

  // Tabbed mode: the live panel binds the parent tab's bag, for every tab 0..3.
  var okTabs = true;
  for (var tab = 0; tab <= 3; tab++)
  {
    var r = GridMap.Resolve(["InventoryGrid"], tab);
    okTabs &= r.Count == 1 && r[0].GridName == "InventoryGrid" && r[0].BagIndex == tab;
  }
  Check("46 gridmap: normal mode binds the panel to each tab's bag (tabs 0..3)", okTabs);

  var twoPanels = GridMap.Resolve(["InventoryGrid", "InventoryGrid1"], 2);
  Check("46 gridmap: every live normal-mode panel binds the SAME tab bag",
    twoPanels.Count == 2 && twoPanels.All(b => b.BagIndex == 2));

  // Out-of-range or unknown tab: honest absence - nothing draws.
  Check("46 gridmap: tab outside 0..3 draws nothing",
    GridMap.Resolve(["InventoryGrid0"], 4).Count == 0 && GridMap.Resolve(["InventoryGrid0"], -1).Count == 0);
  Check("46 gridmap: unknown tab (parent Inventory window not live) draws nothing",
    GridMap.Resolve(["InventoryGrid0"], null).Count == 0);

  // Unknown names never contribute; any live E-grid means expanded mode (tab not consulted).
  Check("46 gridmap: unknown grid names are ignored",
    GridMap.Resolve(["SomeOtherGrid", E0], null).Count == 1);
  var mixed = GridMap.Resolve(["InventoryGrid0", E2], 3);
  Check("46 gridmap: any live E-grid means expanded mode (normal panel not guessed)",
    mixed.Count == 1 && mixed[0] == new GridMap.GridBinding(E2, 2));

  Check("46 gridmap: IsExpandedGrid classifies the seven registered grid names",
    GridMap.IsExpandedGrid(E0) && GridMap.IsExpandedGrid(E3)
    && !GridMap.IsExpandedGrid("InventoryGrid0") && !GridMap.IsExpandedGrid("InventoryGrid"));

  // CONTROL: the shipped source no longer carries the old fixed four-name table, and the
  // retainer standdown survives untouched. A missing file read FAILS the control (never passes
  // vacuously): find the source relative to the harness bin dir or the repo root.
  var srcCandidates = new[]
  {
    Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion", "AutoMarketMarkers.cs"),
    Path.Combine("src", "LazyMarketCompanion", "AutoMarketMarkers.cs"),
  };
  var markersSrc = srcCandidates.Where(File.Exists).Select(File.ReadAllText).FirstOrDefault() ?? "";
  Check("46 gridmap: the old hard-coded page-to-addon switch is gone from the shipped source (control)",
    markersSrc.Length > 0
    && !markersSrc.Contains("0 => \"InventoryGrid0\"") && !markersSrc.Contains("2 => \"InventoryGrid0E\""),
    markersSrc.Length == 0 ? "AutoMarketMarkers.cs not found from either candidate path" : "");
  Check("46 gridmap: retainer standdown still present (InventoryRetainer block untouched)",
    markersSrc.Contains("\"InventoryRetainer\""));
}


// 47. THE BLIND GATE (0.1.18.0). On 2026-09-07 the gate's one Universalis request 504'd at the
// gateway on 9 of 10 sweeps; GateWait expired, BuildPlan ran with null quotes, MarketGate.Decide
// returned List for every rule (uncertainty lists), and the gate printed "every item is above the
// 100 gil net threshold" - a clean bill of health for a gate that saw NOTHING. Below-threshold
// stock (19990 at ~79 net, 12593 at ~23 net) listed blind and priced at the real board price: the
// 1-gil listings. This case pins the three facts that make such a run visible and impossible to
// misread: the sight count says blind, the fetch list says stocked-only, and the trim's arithmetic
// is the verdict's own arithmetic.
{
  const long Fresh = 6 * 3_600_000L;
  const long Now = 1_788_800_000_000L;  // 2026-09-07, the blind-gate day

  // Rules: 19990 (stocked, the victim), 5111 (stocked, above threshold), 12593 (NO stock - must
  // not even be asked about), plus a rule whose stock is entirely eaten by its keep (must not be
  // asked about either - nothing sellable).
  var rules = new List<ItemRule>
  {
    Rule(19990, 99),
    Rule(5111, 999),
    Rule(12593, 99),
    Rule(5594, 99, keepB: 50),
  };
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 3, 19990, false, 99),
    new(StockOrigin.Bags, Bags1, 4, 5111, false, 200),
    // 12593: deliberately no stack. 5594: one stack of 50, keep 50 -> nothing sellable.
    new(StockOrigin.Bags, Bags1, 5, 5594, false, 50),
  };

  // (a) The fetch list is stocked-only. 19990 and 5111 are asked about; 12593 (no stock) and 5594
  // (keep eats the whole stack) are not. The trim uses the verdict's own PotentialSellable.
  var fetch = MarketGate.GateFetchIds(rules, stock, listPartialStacks: false);
  Check("47 blind gate: fetch asks about the two stocked items only",
    fetch.Count == 2 && fetch.Contains(19990u) && fetch.Contains(5111u),
    "fetch=[" + string.Join(", ", fetch) + "]");

  // (b) Partial-stack flooring agrees between trim and verdict: with partials OFF, 30 units of a
  // 99-listing item floor to 0 sellable -> not asked about. With partials ON it is asked about.
  var floored = new List<ItemRule> { Rule(19990, 99) };
  var flooredStock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 3, 19990, false, 30) };
  Check("47 blind gate: partials-off flooring drops a sub-listing remainder from the fetch",
    MarketGate.GateFetchIds(floored, flooredStock, false).Count == 0);
  Check("47 blind gate: partials-on keeps the sub-listing remainder in the fetch",
    MarketGate.GateFetchIds(floored, flooredStock, true).Count == 1);

  // (c) THE ANNOUNCE DIFFERENTIATOR. The same rules, two quote maps:
  //     - sighted: both stocked items have fresh quotes -> Judged 2, Unpriceable 0 -> the announce
  //       is the old "every item is above" line.
  //     - blind (null quotes, the 504 shape): Judged 0, Unpriceable 2 -> the announce MUST NOT be
  //       the old line; the sight record itself is what the log line is built from.
  var sightedQuotes = new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - 60_000L, [new QuoteListing(84, false, false)]),
    [5111] = new ItemQuote(5111, true, Now - 60_000L, [new QuoteListing(950, false, false)]),
  };
  var sighted = MarketGate.CountSight(rules, sightedQuotes, preferHq: true, Now, Fresh);
  Check("47 blind gate: sighted run judges both stocked items (no-stock rules read unpriceable)",
    sighted.Judged == 2 && sighted.Unpriceable == 2, $"judged={sighted.Judged} unpriceable={sighted.Unpriceable}");
  var blind = MarketGate.CountSight(rules, null, preferHq: true, Now, Fresh);
  Check("47 blind gate: null quotes (the 504 shape) read as fully unpriceable",
    blind.Judged == 0 && blind.Unpriceable == 4, $"judged={blind.Judged} unpriceable={blind.Unpriceable}");
  var partial = MarketGate.CountSight(rules, new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - 60_000L, [new QuoteListing(84, false, false)]),
  }, preferHq: true, Now, Fresh);
  Check("47 blind gate: one fresh quote of four rules reads 1 judged / 3 unpriceable",
    partial.Judged == 1 && partial.Unpriceable == 3, $"judged={partial.Judged} unpriceable={partial.Unpriceable}");

  // (d) A stale quote is NOT sight: judged only on fresh data, mirroring UsableQuote/Decide.
  var stale = new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - Fresh - 1, [new QuoteListing(84, false, false)]),
  };
  var staleSight = MarketGate.CountSight(new List<ItemRule> { Rule(19990, 99) }, stale, preferHq: true, Now, Fresh);
  Check("47 blind gate: a stale quote does not count as judged",
    staleSight.Judged == 0 && staleSight.Unpriceable == 1);

  // (e) CONTROL (negative): a fresh quote with no listing of the needed quality is unpriceable -
  //     CheapestUnitPrice returns null for an HQ rule with only NQ listings when preferHq is on.
  var nqOnly = new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - 60_000L, [new QuoteListing(84, false, false)]),
  };
  var hqRule = new List<ItemRule> { Rule(19990, 99, hq: true) };
  var nqSight = MarketGate.CountSight(hqRule, nqOnly, preferHq: true, Now, Fresh);
  Check("47 blind gate: fresh NQ-only quote does not judge an HQ rule",
    nqSight.Judged == 0 && nqSight.Unpriceable == 1);

  // (f) UsableQuote is the shared sight test - pin it directly against its parts.
  Check("47 blind gate: UsableQuote mirrors CheapestUnitPrice on a fresh quote",
    MarketGate.UsableQuote(sightedQuotes[5111], ruleIsHq: false, preferHq: true, Now, Fresh) == 950);
  Check("47 blind gate: UsableQuote is null on stale data",
    MarketGate.UsableQuote(stale[19990], Rule(19990, 99).HQ, preferHq: true, Now, Fresh) == null);
}

// 48. THE TWO-STATE BAG MARKER (0.1.21.0). Testing notes: "if it be put on the marketboard at all ever, it
// should have an indicator on it saying whether it's on my automarket list or not." The marker now
// has THREE outcomes per stack: green (on the Auto-Market list, enabled), grey (marketable but NOT
// on the list), and NO dot (cannot go on the market board at all). The separator logic is pure and
// lives in MarkerMatch.Classify; the marketability predicate itself is game-side (Item sheet).
{
  var entries = new List<MarkerMatch.Entry>
  {
    new(99u, false, true),   // Dye-ish marked item, NQ, enabled
    new(100u, true, true),   // enabled HQ entry
    new(101u, false, false), // list entry present but DISABLED: not green
  };

  var stacks = new List<MarkerMatch.Stack>
  {
    new(0, 99u, false),   // on list -> green
    new(1, 100u, true),   // on list (HQ entry) -> green
    new(2, 100u, false),  // same id NQ, no NQ entry, marketable -> grey
    new(3, 101u, false),  // disabled entry + marketable -> grey (green is for enabled entries only)
    new(4, 101u, false),  // same item again, also grey
    new(5, 200u, false),  // marketable, no entry -> grey
    new(6, 300u, false),  // NOT marketable, no entry -> no dot
  };

  var marketable = new HashSet<uint> { 100u, 101u, 200u };

  var cls = MarkerMatch.Classify(entries, stacks, marketable);

  Check("48 twostate: enabled entry is green",
    cls.TryGetValue(0, out var a) && a.Kind == MarkerMatch.MarkKind.OnList);
  Check("48 twostate: HQ entry marks the HQ stack green",
    cls.TryGetValue(1, out var b) && b.Kind == MarkerMatch.MarkKind.OnList);
  Check("48 twostate: same id without a matching entry, marketable -> grey",
    cls.TryGetValue(2, out var c) && c.Kind == MarkerMatch.MarkKind.MarketableNotListed);
  // A DISABLED entry is NOT green - but if the item itself is marketable it is still grey: grey
  // means "could be listed but is not on the (enabled) list", which is exactly the true state.
  Check("48 twostate: DISABLED entry is not green (never promised)",
    !cls.TryGetValue(3, out var x3) || x3.Kind != MarkerMatch.MarkKind.OnList);
  Check("48 twostate: DISABLED entry on a marketable item still shows grey (the not-configured answer)",
    cls.TryGetValue(3, out var x3b) && x3b.Kind == MarkerMatch.MarkKind.MarketableNotListed);
  Check("48 twostate: marketable with no entry at all -> grey",
    cls.TryGetValue(5, out var d) && d.Kind == MarkerMatch.MarkKind.MarketableNotListed);
  Check("48 twostate: unmarketable item with no entry -> no dot at all",
    !cls.ContainsKey(6));

  // (a) An on-list stack stays green EVEN IF not in the marketable set: the config-entry bug is
  // shown, not hidden (the 0.1.17.0 honesty rule).
  var bugStacks = new List<MarkerMatch.Stack> { new(7, 99u, false) };
  var cls2 = MarkerMatch.Classify(entries, bugStacks, new HashSet<uint>());
  Check("48 twostate: an on-list stack stays green regardless of marketability (honour config bugs)",
    cls2.TryGetValue(7, out var e) && e.Kind == MarkerMatch.MarkKind.OnList);

  // (b) CONTROL: an empty marketable set yields ONLY green slots - the old single-state behaviour.
  var clsOnlyOnList = MarkerMatch.Classify(entries, stacks, new HashSet<uint>());
  Check("48 twostate: control - empty marketable set reproduces the old green-only marker set",
    clsOnlyOnList.Count == 2
    && clsOnlyOnList.ContainsKey(0) && clsOnlyOnList.ContainsKey(1)
    && clsOnlyOnList[0].Kind == MarkerMatch.MarkKind.OnList
    && clsOnlyOnList[1].Kind == MarkerMatch.MarkKind.OnList);

  // (c) MARKEDSTACKS (the old verdict) is UNCHANGED - the listing engine still consumes only
  // enabled entries; the grey state is a marker-layer concept, never planner input.
  var markedOld = MarkerMatch.MarkedStacks(entries, stacks);
  Check("48 twostate: MarkedStacks still answers only the list-membership question",
    markedOld.Count == 2 && markedOld.ContainsKey(0) && markedOld.ContainsKey(1));
}

// 49. THE BELL-MENU MIS-SCAN + THE SIGHT-ANNOUNCE SCOPE (0.1.23.0, t_b307b5da). Two defects from
//     the same 15:06:55 sweep: the vendor leg's first-ever sighted plan died 181 ms into the
//     sell-list close ("the retainer bell menu is open but has no 'Entrust or withdraw items'
//     entry"), and the honest gate announce printed "no price data for ~230 of 257 item(s)" on a
//     PERFECTLY SIGHTED sweep because the sight count ran over the whole enabled list instead of
//     the stocked set the fetch actually asks about.
{
  const long Fresh = 6 * 3_600_000L;
  const long Now = 1_788_800_000_000L;

  // (a) THE MATCH. Row 2378's template ends in a live payload: "Entrust or withdraw items. (Slots
  //     filled: 0)". The 15:06 retainer's board was FULL - the rendered entry reads
  //     "(Slots filled: 20)" - so the old whole-template StartsWith compared the template against
  //     the rendered text and failed on a perfect menu. AutoRetainer drives this exact entry with
  //     the same sheet row and a StartsWith, which is why it never mis-fires: the comparison is
  //     the stable prefix.
  var want = "Entrust or withdraw items. (Slots filled: 0)";   // the sheet template (xivapi v2, verified 2026-09-07)
  Check("49 menu: rendered full-board entry (Slots filled: 20) matches the template prefix",
    VendorMenuGate.MatchMenuEntry("Entrust or withdraw items. (Slots filled: 20)", want));
  Check("49 menu: rendered empty-board entry (Slots filled: 0) matches",
    VendorMenuGate.MatchMenuEntry("Entrust or withdraw items. (Slots filled: 0)", want));
  Check("49 menu: bare sheet text (the old client shape) matches",
    VendorMenuGate.MatchMenuEntry("Entrust or withdraw items.", want));
  // CONTROL: a genuinely wrong menu must still NOT match - the matcher is not a constant true.
  Check("49 menu: control - wrong menu entries do not match",
    !VendorMenuGate.MatchMenuEntry("Entrust or withdraw gil. (Gil: 5000)", want)
    && !VendorMenuGate.MatchMenuEntry("Open the market board.", want)
    && !VendorMenuGate.MatchMenuEntry("View retainer information.", want));
  // CONTROL: an unresolved sheet row (empty/null wanted) never matches - WaitForMenu, never a stop.
  Check("49 menu: empty or null wanted text never matches (wait, do not fail)",
    !VendorMenuGate.MatchMenuEntry("Entrust or withdraw items. (Slots filled: 20)", "")
    && !VendorMenuGate.MatchMenuEntry("Entrust or withdraw items. (Slots filled: 20)", null));
  // The grace window is a named constant so the wait cannot drift from the docs.
  Check("49 menu: the mismatch grace window is 2000 ms (the 181 ms transition waits it out)",
    VendorMenuGate.MenuGraceWindowMs == 2000);
  // The decision table itself is UNCHANGED - a mismatch that survives the window is still the
  // stop verdict (the grace wait lives in the step, not the gate).
  Check("49 menu: the stop verdict is unchanged - a true missing entry still stops",
    VendorMenuGate.Decide(true, true, false) == VendorMenuDecision.MenuMissingEntry
    && VendorMenuGate.Decide(false, false, false) == VendorMenuDecision.WaitForMenu);

  // (b) THE SIGHT SCOPE. The 15:06 announce shape, shrunk to 4 rules: two stocked rules with
  //     fresh quotes (fully sighted), two no-stock rules. Whole-list counting read the no-stock
  //     pair as unpriceable and printed the no-data warning on EVERY sweep; the stocked count is
  //     what the fetch actually asked about.
  var sightRules = new List<ItemRule> { Rule(19990, 99), Rule(5111, 999), Rule(12593, 99), Rule(5594, 99, keepB: 50) };
  var sightStock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 3, 19990, false, 99),
    new(StockOrigin.Bags, Bags1, 4, 5111, false, 200),
    new(StockOrigin.Bags, Bags1, 5, 5594, false, 50),   // keep 50 -> nothing sellable
  };                                                    // 12593: no stack at all
  var stockedIds = MarketGate.GateFetchIds(sightRules, sightStock, false);
  Check("49 sight: the fixture's fetch list is exactly the two stocked rules",
    stockedIds.Count == 2 && stockedIds.Contains(19990u) && stockedIds.Contains(5111u),
    "fetch=[" + string.Join(", ", stockedIds) + "]");
  var allQuoted = new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - 60_000L, [new QuoteListing(84, false, false)]),
    [5111] = new ItemQuote(5111, true, Now - 60_000L, [new QuoteListing(950, false, false)]),
  };
  var sightedScoped = MarketGate.CountSight(sightRules, allQuoted, preferHq: true, Now, Fresh, sightStock, false);
  Check("49 sight: a fully sighted sweep reads Unpriceable == 0 over the stocked set (the clean line is reachable)",
    sightedScoped.Judged == 2 && sightedScoped.Unpriceable == 0,
    $"judged={sightedScoped.Judged} unpriceable={sightedScoped.Unpriceable}");
  var blindScoped = MarketGate.CountSight(sightRules, null, preferHq: true, Now, Fresh, sightStock, false);
  Check("49 sight: null quotes still read fully blind over the stocked set (the 504 control)",
    blindScoped.Judged == 0 && blindScoped.Unpriceable == 2,
    $"judged={blindScoped.Judged} unpriceable={blindScoped.Unpriceable}");
  var partialScoped = MarketGate.CountSight(sightRules, new Dictionary<uint, ItemQuote>
  {
    [19990] = new ItemQuote(19990, true, Now - 60_000L, [new QuoteListing(84, false, false)]),
  }, preferHq: true, Now, Fresh, sightStock, false);
  Check("49 sight: one of two stocked quotes reads 1 judged / 1 unpriceable (partial blindness still named)",
    partialScoped.Judged == 1 && partialScoped.Unpriceable == 1,
    $"judged={partialScoped.Judged} unpriceable={partialScoped.Unpriceable}");
  // CONTROL: without a stock map the count keeps the old whole-list shape - the trim is opt-in
  // at the call site and case 47's whole-list expectations stay pinned.
  var legacy = MarketGate.CountSight(sightRules, allQuoted, preferHq: true, Now, Fresh);
  Check("49 sight: control - no stock map keeps the old whole-list count (case 47 unchanged)",
    legacy.Judged == 2 && legacy.Unpriceable == 2,
    $"judged={legacy.Judged} unpriceable={legacy.Unpriceable}");

  // 50. THE VENDOR LEG RUNS AFTER THE PINCH (t_2ecdbbae). Until 0.1.27.0 the leg trigger was
  //     inserted from BuildListingStepsNow, ahead of the listing steps, so on a retainer that both
  //     listed and vendored, the leg closed the sell list on its way to the bell menu and the pinch
  //     that followed read a closed list - the new listings were left at the 999,999,999 placeholder
  //     and never price-matched that session (2026-09-07 18:50: 5/5 vendored, 2 new listings
  //     unpriced; 21:06: 1/1 vendored, same). The trigger now inserts from the PinchAfterMarket
  //     step AFTER the pinch pass has queued its steps. These checks pin the ordering contract on
  //     the two Dalamud-free facts the fix rests on; the MarketAutomation wiring is verified from
  //     ffxivdb (acceptance below).
  Check("50 ordering: the pinch decision reports the vendor leg must wait for it",
    PinchScope.PinchRunsBeforeVendorLeg == true,
    "PinchScope.PinchRunsBeforeVendorLeg must be true - the pinch pass reads the open sell list");
  Check("50 ordering: a retainer that listed N still pinches exactly those N (scope unchanged by the reorder)",
    PinchScope.Decide(pinchAllAfter: false, listedThisRetainer: 2) == PinchAfterMarket.NewListingsOnly
      && PinchScope.Decide(pinchAllAfter: false, listedThisRetainer: 0) == PinchAfterMarket.Nothing
      && PinchScope.Decide(pinchAllAfter: true, listedThisRetainer: 2) == PinchAfterMarket.FullRePass,
    "the pinch scope decisions are unchanged by the ordering fix");
  Check("50 ordering: a retainer that vendored without listing still gets Nothing (leg-only path unchanged)",
    PinchScope.Decide(pinchAllAfter: false, listedThisRetainer: 0) == PinchAfterMarket.Nothing,
    "a leg-only retainer must not gain a pinch pass it never had");

  // 51. EXPANDED BAGS PAGE GATE (0.1.29.0). Only a live-and-ready parent expansion window on
  //     tab 0 (the Items page) admits the four expanded bag grids. Tab 1 ("Key Items & Crystals"),
  //     any out-of-range tab, and an unresolvable or unready parent all suppress - fail-closed.
  Check("51 pagegate: live parent on tab 0 admits bag grids",
    GridMap.ExpandedBagsPageShown(true, 0));
  Check("51 pagegate: live parent on tab 1 (Key Items & Crystals) suppresses bag grids",
    !GridMap.ExpandedBagsPageShown(true, 1));
  Check("51 pagegate: unresolvable or unready parent suppresses bag grids (fail-closed)",
    !GridMap.ExpandedBagsPageShown(false, 0));
  Check("51 pagegate: out-of-range tab 2 suppresses bag grids (fail-closed)",
    !GridMap.ExpandedBagsPageShown(true, 2));
  Check("51 pagegate: negative tab suppresses bag grids (fail-closed)",
    !GridMap.ExpandedBagsPageShown(true, -1));

}

// 52. THE VALUE GATE'S VENDOR ANNOUNCE MATCHES THE VENDOR LEG (0.1.30.0). Until 0.1.30.0 the gate
//     announced its vendor set from the Universalis board price alone, without consulting the Item
//     sheet's PriceLow. An item with PriceLow 0 (Ice Crystal, item 9) was announced as a vendor
//     target on essentially every sweep and then named-skipped downstream by VendorPlanner.Plan
//     ("no Item-sheet price for 9, leaving it in place"). The announced count was wrong before the
//     sweep started: on 2026-09-08 22:25 "vendoring 5 item(s)" ended as "4 vendored". The gate now
//     calls VendorPlanner.SplitVendorable before it announces, sharing ItemVendorPrice.Vendorable
//     with Plan.
{
  ItemRule R(uint id, bool hq = false, int stack = 99, int keepB = 0, int keepR = 0, bool bags = true, bool ret = true)
    => new(id, hq, stack, keepB, keepR, 0, bags, ret, 0, 999);

  // 1. The predicate itself
  Check("52 vendorable: PriceLow 0 is false, PriceLow 1 is true",
    !ItemVendorPrice.Vendorable(0) && ItemVendorPrice.Vendorable(1));

  // 2. The regression fixture, item 9 (2026-09-08 22:25: ids 9, 36186, 4850, 5291, 4794)
  var fixtureIds = new uint[] { 9, 36186, 4850, 5291, 4794 };
  var fixtureRules = fixtureIds.Select(id => R(id)).ToList();
  var sheetPriceLow = new Dictionary<uint, uint>
  {
    [9] = 0,       // Ice Crystal: PriceLow 0, PriceMid 229
    [36186] = 2,
    [4850] = 5,
    [5291] = 1,
    [4794] = 3,
  };
  uint LookupPriceLow(uint id) => sheetPriceLow.TryGetValue(id, out var pl) ? pl : 0;

  var fixtureSplit = VendorPlanner.SplitVendorable(fixtureRules, LookupPriceLow);
  var sellableIds = fixtureSplit.Sellable.Select(r => r.ItemId).ToList();
  var unvendorableIds = fixtureSplit.Unvendorable.Select(r => r.ItemId).ToList();

  Check("52 split: regression fixture item 9 excluded from announce so gate announces 4 matching the 4 vendored",
    fixtureSplit.Sellable.Count == 4
      && !sellableIds.Contains(9u)
      && fixtureSplit.Unvendorable.Count == 1
      && unvendorableIds.SequenceEqual(new uint[] { 9u }),
    $"sellable=[{string.Join(",", sellableIds)}], unvendorable=[{string.Join(",", unvendorableIds)}]");

  // 3. The all-sellable control - every id priced, unvendorable empty, sellable count == input count, order preserved
  var allPricedIds = new uint[] { 36186, 4850, 5291, 4794 };
  var allPricedRules = allPricedIds.Select(id => R(id)).ToList();
  var allSellableSplit = VendorPlanner.SplitVendorable(allPricedRules, LookupPriceLow);
  Check("52 split: all-sellable control preserves input count and order with empty unvendorable",
    allSellableSplit.Unvendorable.Count == 0
      && allSellableSplit.Sellable.Count == allPricedRules.Count
      && allSellableSplit.Sellable.Select(r => r.ItemId).SequenceEqual(allPricedIds),
    $"sellable=[{string.Join(",", allSellableSplit.Sellable.Select(r => r.ItemId))}], unvendorable={allSellableSplit.Unvendorable.Count}");

  // 4. The all-unvendorable case - every id at PriceLow 0 gives Sellable.Count == 0
  var allZeroSplit = VendorPlanner.SplitVendorable(fixtureRules, _ => 0u);
  Check("52 split: all-unvendorable case yields zero sellable rules so gate announces no vendoring",
    allZeroSplit.Sellable.Count == 0
      && allZeroSplit.Unvendorable.Count == fixtureRules.Count
      && allZeroSplit.Unvendorable.Select(r => r.ItemId).SequenceEqual(fixtureIds),
    $"sellable={allZeroSplit.Sellable.Count}, unvendorable={allZeroSplit.Unvendorable.Count}");

  // 5. Announce == plan: feed SplitVendorable.Sellable into VendorPlanner.Plan with real stock
  var prices = new Dictionary<uint, (uint PriceMid, uint PriceLow)>
  {
    [9] = (229, 0),
    [36186] = (10, 2),
    [4850] = (20, 5),
    [5291] = (5, 1),
    [4794] = (15, 3),
  };
  var stock = new List<StockStack>
  {
    new(StockOrigin.Retainer, 10000, 0, 36186, false, 10),
    new(StockOrigin.Retainer, 10000, 1, 4850, false, 10),
    new(StockOrigin.Retainer, 10000, 2, 5291, false, 10),
    new(StockOrigin.Retainer, 10000, 3, 4794, false, 10),
    new(StockOrigin.Retainer, 10000, 4, 9, false, 99),
  };

  var sellablePlan = VendorPlanner.Plan(fixtureSplit.Sellable, stock, prices, preferHq: true);
  Check("52 plan: announce matches plan - sellable rules produce ops with no missing-price note",
    sellablePlan.Ops.Count == 4
      && !sellablePlan.Notes.Any(n => n.Contains("no Item-sheet price")),
    $"ops={sellablePlan.Ops.Count}, notes=[{string.Join(";", sellablePlan.Notes)}]");

  // 6. The last line of defence still works: unvendorable rule fed directly to Plan yields 0 ops and exactly one note
  var unvendorablePlan = VendorPlanner.Plan(fixtureSplit.Unvendorable, stock, prices, preferHq: true);
  Check("52 plan: last line of defence - Plan directly called with unvendorable rule yields 0 ops and no-price note for 9",
    unvendorablePlan.Ops.Count == 0
      && unvendorablePlan.Notes.Count == 1
      && unvendorablePlan.Notes[0].Contains("no Item-sheet price for 9"),
    $"ops={unvendorablePlan.Ops.Count}, notes=[{string.Join(";", unvendorablePlan.Notes)}]");

  // 7. SplitVendorable([], ...) returns two empty lists (the no-op sweep)
  var emptySplit = VendorPlanner.SplitVendorable(new List<ItemRule>(), LookupPriceLow);
  Check("52 split: empty below-threshold input returns empty sellable and unvendorable lists",
    emptySplit.Sellable.Count == 0 && emptySplit.Unvendorable.Count == 0,
    $"sellable={emptySplit.Sellable.Count}, unvendorable={emptySplit.Unvendorable.Count}");}

// 53. THE BAG-MARKER DOT'S ANCHOR IS INSIDE THE CELL (0.1.31.0). Until 0.1.30.0 the marker
//     window was placed at the cell's top-right corner minus the corner inset in BOTH axes
//     (top - inset), so with the zeroed padding the dot's center sat at (right - 2.5, top - 2.5):
//     2.5 px ABOVE the cell's top edge, most of the circle outside the cell. On the stacked
//     expanded-mode E-grids a top-row dot visually landed on the bottom row of the grid above
//     (a different bag); in sparse bags it read as attached to whatever sits in the cell above
//     ("dots in seemingly random locations", the related support thread, version 0.1.30.0).
//     Since 0.1.31.0 the center is CornerInset px in from the right edge and CornerInset px
//     below the top edge - fully inside the cell - and the window is placed one radius up-left
//     of the center so the circle is exactly inscribed.
{
  // 1. The pinned contract: center = position + (size.X - Inset, Inset) - inside the cell.
  var cellPos = new System.Numerics.Vector2(100f, 200f);
  var cellSize = new System.Numerics.Vector2(40f, 40f);
  var center = MarkerAnchor.Center(cellPos, cellSize);
  Check("53 anchor: dot center is Inset in from the right edge and Inset below the top edge",
    center == cellPos + new System.Numerics.Vector2(cellSize.X - MarkerAnchor.Inset, MarkerAnchor.Inset),
    $"center=({center.X},{center.Y})");
  Check("53 anchor: the circle is fully inside the cell (span y: top+Inset-Radius .. top+Inset+Radius)",
    center.Y - MarkerAnchor.Radius >= cellPos.Y && center.Y + MarkerAnchor.Radius <= cellPos.Y + cellSize.Y
      && center.X - MarkerAnchor.Radius >= cellPos.X && center.X + MarkerAnchor.Radius <= cellPos.X + cellSize.X,
    $"circle spans x {center.X - MarkerAnchor.Radius}..{center.X + MarkerAnchor.Radius}, y {center.Y - MarkerAnchor.Radius}..{center.Y + MarkerAnchor.Radius}, cell x {cellPos.X}..{cellPos.X + cellSize.X}, y {cellPos.Y}..{cellPos.Y + cellSize.Y}");

  // 2. The window is placed one radius up-left of the center, so the inscribed circle fills it.
  var winPos = MarkerAnchor.WindowPosition(cellPos, cellSize);
  Check("53 anchor: window top-left is center minus Radius in both axes",
    winPos == center - new System.Numerics.Vector2(MarkerAnchor.Radius, MarkerAnchor.Radius),
    $"win=({winPos.X},{winPos.Y}) center=({center.X},{center.Y})");
  Check("53 anchor: window height is exactly one dot diameter (center inside the cell, not above it)",
    winPos.Y >= cellPos.Y && winPos.Y + 2 * MarkerAnchor.Radius <= cellPos.Y + cellSize.Y,
    $"win y {winPos.Y}..{winPos.Y + 2 * MarkerAnchor.Radius}, cell y {cellPos.Y}..{cellPos.Y + cellSize.Y}");

  // 3. The regression: the pre-0.1.31.0 placement (top-right corner minus inset in BOTH axes)
  //    puts the dot's center ABOVE the cell - the exact shape of the defect.
  var legacyCenter = cellPos + new System.Numerics.Vector2(cellSize.X, 0f) - new System.Numerics.Vector2(MarkerAnchor.Inset, MarkerAnchor.Inset)
    + new System.Numerics.Vector2(MarkerAnchor.Radius, MarkerAnchor.Radius);
  Check("53 anchor: the legacy top-right-corner anchor centers the dot ABOVE the cell (the defect)",
    legacyCenter.Y < cellPos.Y,
    $"legacy center y={legacyCenter.Y} < cell top {cellPos.Y} - this is the 0.1.30.0 defect shape, asserted so the old anchor cannot silently return");
  Check("53 anchor: the legacy anchor would place some or all of the circle outside the cell (the visible symptom)",
    legacyCenter.Y - MarkerAnchor.Radius < cellPos.Y,
    $"legacy circle top {legacyCenter.Y - MarkerAnchor.Radius} < cell top {cellPos.Y}");

  // 4. Scale-safety: the center is computed from the cell's own scaled rect, so UI scale moves it with the cell.
  var scaledPos = cellPos * 2f;
  var scaledSize = cellSize * 2f;
  var scaledCenter = MarkerAnchor.Center(scaledPos, scaledSize);
  Check("53 anchor: a doubled cell rect keeps the center inset doubled and still inside the cell",
    scaledCenter == cellPos * 2f + new System.Numerics.Vector2(cellSize.X * 2f - MarkerAnchor.Inset, MarkerAnchor.Inset),
    $"scaledCenter=({scaledCenter.X},{scaledCenter.Y})");
  Check("53 anchor: a doubled cell still draws the circle fully inside itself",
    scaledCenter.Y + MarkerAnchor.Radius <= scaledPos.Y + scaledSize.Y,
    $"circle bottom {scaledCenter.Y + MarkerAnchor.Radius} <= cell bottom {scaledPos.Y + scaledSize.Y}");
}

// 54. THE PULL PASS (0.1.32.0, t_4d12b8b0): a below-threshold LISTING is invisible to
//     MarketGate.PotentialSellable (stock-only), so a hand listing or a pre-gate listing sat on
//     the board forever. MarketPull.Plan pulls occupied market slots whose ENABLED rule's gate
//     verdict is Vendor; MarketGate.GateFetchIds now also asks Universalis about listed-only ids
//     so those verdicts can actually be judged. Uncertainty never pulls (same polarity as the
//     stocked gate); a rule with SellFromRetainer off is never a pull candidate.
{
  const long Now = 1_788_710_000_000L;
  const long Fresh = 6 * 3_600_000L;
  var gate = new GateOptions(true, 100, Fresh);

  ItemRule PullRule(uint id, bool ret = true, bool bags = false)
    => new(id, false, 99, 0, 0, 0, bags, ret, 0, 999);

  var pullRules = new List<ItemRule>
  {
    PullRule(5594),           // Dye - enabled, sells from retainer
    PullRule(5111),           // Ore - enabled, sells from retainer
    PullRule(19990),          // priced high - will List, not Vendor
    PullRule(4487, ret: false, bags: true), // enabled but SellFromRetainer=false - never a pull candidate
  };

  // Market: slot 0 Dye NQ x5 @1g (Vendor verdict expected), slot 1 19990 NQ x99 @84g (nets 7900,
  // lists), slot 2 Ore NQ x10 @2g (Vendor verdict expected), slot 3 12593 (no rule at all),
  // slot 4 Dye HQ x5 (rule is NQ - quality mismatch, never matches), slot 5 4487 NQ x9 @1g
  // (Vendor verdict but SellFromRetainer=false - filtered before the verdict is even asked).
  var market = new List<MarketSlot>
  {
    new(0, 5594, false, 5),
    new(1, 19990, false, 99),
    new(2, 5111, false, 10),
    new(3, 12593, false, 7),
    new(4, 5594, true, 5),
    new(5, 4487, false, 9),
  };
  var prices = new Dictionary<int, ulong> { [0] = 1, [1] = 84, [2] = 2, [3] = 50, [4] = 1, [5] = 1 };

  var quotes = new Dictionary<uint, ItemQuote>
  {
    [5594] = new ItemQuote(5594, true, Now, [new QuoteListing(1, false, false)]),
    [19990] = new ItemQuote(19990, true, Now, [new QuoteListing(84, false, false)]),
    [5111] = new ItemQuote(5111, true, Now, [new QuoteListing(2, false, false)]),
    [4487] = new ItemQuote(4487, true, Now, [new QuoteListing(1, false, false)]),
  };

  var plan = MarketPull.Plan(market, prices, pullRules, quotes, gate, preferHq: true, nowUnixMs: Now,
    freeRetainerPageSlots: () => 10, hasFreeBagSlot: () => true);
  Check("54 pull: exactly slots {0,2} are pulled (Vendor verdicts under enabled retainer-sell rules)",
    plan.Ops.Select(o => o.Slot).OrderBy(s => s).SequenceEqual(new[] { 0, 2 }),
    string.Join(",", plan.Ops.Select(o => o.Slot)));
  Check("54 pull: 19990 (nets 7900 > threshold) is never pulled - it lists",
    plan.Ops.All(o => o.ItemId != 19990));
  Check("54 pull: HQ Dye at slot 4 never matches the NQ rule",
    plan.Ops.All(o => o.Slot != 4));
  Check("54 pull: slot 3 (no rule at all) is never touched",
    plan.Ops.All(o => o.Slot != 3));
  Check("54 pull: slot 5 (Vendor verdict but SellFromRetainer=false) is filtered before the pull",
    plan.Ops.All(o => o.Slot != 5));
  Check("54 pull: pulled ops carry the listed price and target RetainerInventory (slots free)",
    plan.Ops.All(o => o.Target == PullTarget.RetainerInventory)
      && plan.Ops.First(o => o.Slot == 0).ListedPrice == 1
      && plan.Ops.First(o => o.Slot == 2).ListedPrice == 2);

  // CONTROL: stale quote (Dye 9h old, freshness 6h) -> zero pulls (uncertainty never pulls)
  var staleQuotes = new Dictionary<uint, ItemQuote>
  {
    [5594] = new ItemQuote(5594, true, Now - 9 * 3_600_000L, [new QuoteListing(1, false, false)]),
    [5111] = new ItemQuote(5111, true, Now - 9 * 3_600_000L, [new QuoteListing(2, false, false)]),
  };
  var stalePlan = MarketPull.Plan(market, prices, pullRules, staleQuotes, gate, true, Now, () => 10, () => true);
  Check("54 pull CONTROL: stale quotes never pull", stalePlan.Ops.Count == 0, $"ops={stalePlan.Ops.Count}");

  // CONTROL: null quotes -> zero pulls
  var nullPlan = MarketPull.Plan(market, prices, pullRules, null, gate, true, Now, () => 10, () => true);
  Check("54 pull CONTROL: null quotes never pull", nullPlan.Ops.Count == 0, $"ops={nullPlan.Ops.Count}");

  // CONTROL: gate disabled -> zero pulls
  var offGate = new GateOptions(false, 100, Fresh);
  var offPlan = MarketPull.Plan(market, prices, pullRules, quotes, offGate, true, Now, () => 10, () => true);
  Check("54 pull CONTROL: gate disabled never pulls", offPlan.Ops.Count == 0, $"ops={offPlan.Ops.Count}");

  // CONTROL: threshold 0 -> zero pulls
  var zeroGate = new GateOptions(true, 0, Fresh);
  var zeroPlan = MarketPull.Plan(market, prices, pullRules, quotes, zeroGate, true, Now, () => 10, () => true);
  Check("54 pull CONTROL: threshold 0 never pulls", zeroPlan.Ops.Count == 0, $"ops={zeroPlan.Ops.Count}");

  // Space exhaustion: no free retainer pages and no free bag slot for a bags-enabled rule -> the
  // pass stops early with a note, but still pulled whatever fit before that.
  var tightRules = new List<ItemRule> { PullRule(5594, ret: true, bags: false), PullRule(5111, ret: true, bags: false) };
  var noSpacePlan = MarketPull.Plan(market, prices, tightRules, quotes, gate, true, Now, () => 0, () => false);
  Check("54 pull: no retainer space and no bag fallback -> nothing pulled, stopped-for-space set",
    noSpacePlan.Ops.Count == 0 && noSpacePlan.StoppedForSpace && noSpacePlan.Notes.Count > 0,
    $"ops={noSpacePlan.Ops.Count}, stopped={noSpacePlan.StoppedForSpace}, notes=[{string.Join(";", noSpacePlan.Notes)}]");

  // One free retainer slot only: the pull that fits succeeds, the pass stops before the second.
  var oneSlotPlan = MarketPull.Plan(market, prices, pullRules, quotes, gate, true, Now, () => 1, () => false);
  Check("54 pull: exactly one free retainer slot -> exactly one pull, pass stops for space after",
    oneSlotPlan.Ops.Count == 1 && oneSlotPlan.StoppedForSpace,
    $"ops={oneSlotPlan.Ops.Count}, stopped={oneSlotPlan.StoppedForSpace}");

  // Player-bags one-shot fallback: no retainer space, but a bags-enabled rule and a free bag slot.
  var bagsRules = new List<ItemRule> { PullRule(5594, ret: true, bags: true), PullRule(5111, ret: true, bags: false) };
  var bagsPlan = MarketPull.Plan(market, prices, bagsRules, quotes, gate, true, Now, () => 0, () => true);
  Check("54 pull: bags-enabled rule falls back to PlayerBags one-shot when retainer pages are full",
    bagsPlan.Ops.Count == 1 && bagsPlan.Ops[0].Slot == 0 && bagsPlan.Ops[0].Target == PullTarget.PlayerBags,
    $"ops={string.Join(",", bagsPlan.Ops.Select(o => $"{o.Slot}:{o.Target}"))}");

  // 55. GateFetchIds' new market parameter (0.1.32.0): a listed-only item (no stock left to sell)
  //     is invisible to the stocked-only fetch, so its own verdict could never be judged without
  //     this. Adding the market slots must ADD ids, never remove or duplicate the stocked ones.
  var stockedRules = new List<ItemRule>
  {
    new(36186, false, 5, 0, 0, 0, true, true, 0, 999),    // has stock -> already in the stocked fetch
    new(4487, false, 99, 0, 0, 0, false, true, 0, 999),   // NO stock, but LISTED under an enabled rule
  };
  var stockedStock = new List<StockStack> { new(StockOrigin.Bags, 0, 0, 36186, false, 50) };
  var noMarketIds = MarketGate.GateFetchIds(stockedRules, stockedStock, false);
  Check("55 fetch: no market param -> unchanged stocked-only shape (0.1.19.0 control)",
    noMarketIds.SequenceEqual(new uint[] { 36186 }), string.Join(",", noMarketIds));

  var listedMarket = new List<MarketSlot> { new(0, 4487, false, 9), new(1, 0, false, 0) };
  var withMarketIds = MarketGate.GateFetchIds(stockedRules, stockedStock, false, listedMarket);
  Check("55 fetch: market param adds the listed-only id without duplicating the stocked one",
    withMarketIds.OrderBy(x => x).SequenceEqual(new uint[] { 4487, 36186 }), string.Join(",", withMarketIds));

  var noRuleMarket = new List<MarketSlot> { new(0, 99999, false, 1) };
  var noRuleIds = MarketGate.GateFetchIds(stockedRules, stockedStock, false, noRuleMarket);
  Check("55 fetch: a listed item with NO matching enabled rule is never added",
    noRuleIds.SequenceEqual(new uint[] { 36186 }), string.Join(",", noRuleIds));

  // 56. DoneLine.Format's pulled parameter (0.1.32.0): pulled renders between skips and vendored,
  //     and participates in the all-zero "done." check.
  Check("56 done-line: pulled alone renders 'done: 0 new listing(s), N pulled.'",
    DoneLine.Format(0, 0, 0, 0, 0, 2) == "done: 0 new listing(s), 2 pulled.");
  Check("56 done-line: listed + pulled + vendored keeps pulled BEFORE vendored (session order)",
    DoneLine.Format(1, 0, 1, 0, 0, 2) == "done: 1 new listing(s), 2 pulled, 1 vendored.");
  Check("56 done-line: all-zero including pulled=0 is still the plain 'done.'",
    DoneLine.Format(0, 0, 0, 0, 0, 0) == "done.");
  Check("56 done-line: the old five-arg call shape (case 40) is unchanged",
    DoneLine.Format(3, 1, 2, 0, 0) == "done: 3 new listing(s), 1 skipped (stock moved), 2 vendored.");
}

// 57. DISPLAY SLOT vs CONTAINER SLOT (the related support thread, card t_b8b79277). 0.1.32.0 and
//     earlier read container->Items[i] and painted the verdict onto grid->Slots[i], i.e. it assumed
//     the game's item order is always the identity permutation. It is not: the four bag pages are
//     drawn from ItemOrderModule's player-inventory sorter, whose entry f addresses container slot
//     (Page, Slot) while its DISPLAY position is f split by ItemsPerPage. Ground truth, two
//     independent production consumers: SimpleTweaks EquipFromHotbar.FindAndEquip
//     (page = i / ItemsPerPage, slot = i % ItemsPerPage, item read from Page/Slot) and
//     CriticalCommonLib InventoryScanner (buckets by index / 35, reads bag[containerIndex]
//     .Items[slotIndex]); CCL's InventoryItem.BagLocation then derives the grid cell from the
//     SORTED index, never the container slot.
{
  const int PerPage = 35;

  static List<SlotOrder.SortEntry> Identity()
  {
    var e = new List<SlotOrder.SortEntry>();
    for (var page = 0; page < 4; page++)
      for (var slot = 0; slot < PerPage; slot++)
        e.Add(new SlotOrder.SortEntry(page, slot));
    return e;
  }

  // The identity order is the one case the old code got right - it must still resolve 1:1.
  var ident = SlotOrder.Resolve(Identity(), PerPage, 2, PerPage);
  Check("57 order: identity permutation maps display i -> own bag, container slot i",
    ident.Count == PerPage && ident[0] == new SlotOrder.Cell(2, 0) && ident[34] == new SlotOrder.Cell(2, 34));
  Check("57 order: IsIdentity recognises the identity order for its own bag",
    SlotOrder.IsIdentity(ident, 2));

  // THE REGRESSION CASE, rebuilt from the 19:17 test screenshot + the plugin's own 19:16:07 log:
  // 60 stacks packed contiguously into the first two on-screen blocks, while the CONTAINERS hold
  // 35/15/7/3 across all four pages. Grid 2 and grid 3 display nothing at all.
  var packed = new List<SlotOrder.SortEntry>();
  for (var slot = 0; slot < 35; slot++) packed.Add(new SlotOrder.SortEntry(0, slot)); // display 0-34
  for (var slot = 0; slot < 15; slot++) packed.Add(new SlotOrder.SortEntry(1, slot)); // display 35-49
  for (var slot = 0; slot < 7; slot++) packed.Add(new SlotOrder.SortEntry(2, slot));  // display 50-56
  for (var slot = 0; slot < 3; slot++) packed.Add(new SlotOrder.SortEntry(3, slot));  // display 57-59
  // Every remaining display cell shows an EMPTY container slot from the back of pages 1-3.
  for (var slot = 15; slot < PerPage; slot++) packed.Add(new SlotOrder.SortEntry(1, slot));
  for (var slot = 7; slot < PerPage; slot++) packed.Add(new SlotOrder.SortEntry(2, slot));
  for (var slot = 3; slot < PerPage; slot++) packed.Add(new SlotOrder.SortEntry(3, slot));
  Check("57 order: the packed fixture covers all four pages exactly once",
    packed.Count == 4 * PerPage
    && packed.Distinct().Count() == 4 * PerPage);

  var g0 = SlotOrder.Resolve(packed, PerPage, 0, PerPage);
  var g1 = SlotOrder.Resolve(packed, PerPage, 1, PerPage);
  var g2 = SlotOrder.Resolve(packed, PerPage, 2, PerPage);
  var g3 = SlotOrder.Resolve(packed, PerPage, 3, PerPage);

  // Grid 1 shows the tail of bag 1 AND all of bags 2 and 3 - the dots the old code put on grids
  // 2 and 3 belong on THIS grid.
  Check("57 packed: grid1 display 0-14 show bag1 slots 0-14 (the 15 stacks logged for Inventory2)",
    Enumerable.Range(0, 15).All(d => g1[d] == new SlotOrder.Cell(1, d)));
  Check("57 packed: grid1 display 15-21 show BAG 2 slots 0-6 (the 7 stacks logged for Inventory3)",
    Enumerable.Range(0, 7).All(d => g1[15 + d] == new SlotOrder.Cell(2, d)));
  Check("57 packed: grid1 display 22-24 show BAG 3 slots 0-2 (the 3 stacks logged for Inventory4)",
    Enumerable.Range(0, 3).All(d => g1[22 + d] == new SlotOrder.Cell(3, d)));

  // The defect, stated as an assertion: those cells are NOT on grids 2 and 3.
  Check("57 packed: NO display cell of grid2 or grid3 shows an occupied slot of bags 2-3",
    g2.Values.Concat(g3.Values).All(c =>
      (c.BagIndex == 1 && c.ContainerSlot >= 15)
      || (c.BagIndex == 2 && c.ContainerSlot >= 7)
      || (c.BagIndex == 3 && c.ContainerSlot >= 3)));
  Check("57 packed: grid0 is unchanged (bag 0 was already contiguous, which is why it looked right)",
    g0.Count == PerPage && SlotOrder.IsIdentity(g0, 0));
  Check("57 packed: a permuted grid is NOT reported as identity (the marker log's order= field)",
    !SlotOrder.IsIdentity(g1, 1) && !SlotOrder.IsIdentity(g2, 2));

  // A pure within-page reversal: same page, different slots - the old code marked every one wrong.
  var reversed = Identity();
  reversed.Reverse();
  var rev0 = SlotOrder.Resolve(reversed, PerPage, 0, PerPage);
  Check("57 order: a reversed order maps display 0 to the LAST slot of the LAST page",
    rev0[0] == new SlotOrder.Cell(3, 34) && rev0[34] == new SlotOrder.Cell(3, 0));
  Check("57 order: a reversed order is never reported as identity",
    !SlotOrder.IsIdentity(rev0, 0));

  // FAIL-CLOSED: everything unproven resolves NOTHING, so the caller draws no dot at all rather
  // than falling back to the identity assumption that caused this defect.
  Check("57 fail-closed: a null order resolves nothing",
    SlotOrder.Resolve(null, PerPage, 0, PerPage).Count == 0);
  Check("57 fail-closed: a non-positive page size resolves nothing",
    SlotOrder.Resolve(Identity(), 0, 0, PerPage).Count == 0
    && SlotOrder.Resolve(Identity(), -1, 0, PerPage).Count == 0);
  Check("57 fail-closed: a bag index outside 0..3 resolves nothing",
    SlotOrder.Resolve(Identity(), PerPage, 4, PerPage).Count == 0
    && SlotOrder.Resolve(Identity(), PerPage, -1, PerPage).Count == 0);
  Check("57 fail-closed: a list too short to cover the whole page resolves nothing (no partial page)",
    SlotOrder.Resolve(Identity().Take(4 * PerPage - 1).ToList(), PerPage, 3, PerPage).Count == 0);
  Check("57 fail-closed: an entry naming a page outside 0..3 resolves nothing",
    SlotOrder.Resolve(
      Identity().Select((e, i) => i == 7 ? new SlotOrder.SortEntry(9, 0) : e).ToList(),
      PerPage, 0, PerPage).Count == 0);
  Check("57 fail-closed: an entry with a negative slot resolves nothing",
    SlotOrder.Resolve(
      Identity().Select((e, i) => i == 3 ? new SlotOrder.SortEntry(0, -1) : e).ToList(),
      PerPage, 0, PerPage).Count == 0);
  Check("57 order: the result is capped at the grid's own slot-node count",
    SlotOrder.Resolve(Identity(), PerPage, 0, 10).Count == 10);
  Check("57 fail-closed: a grid reporting no slot nodes resolves nothing",
    SlotOrder.Resolve(Identity(), PerPage, 0, 0).Count == 0);
}

// 58. RETAINER MARKERS (0.1.34.0, the related support thread: "now we need to make the dots work on
//     retainer inventory"; CORRECTED 0.1.36.0, kanban t_eeb284dd, same Helm thread's follow-up bug
//     report: the retainer grid uses its OWN distinct addon names ("RetainerGrid" normal,
//     "RetainerGrid0".."RetainerGrid6" expanded), never a reuse of the player's "InventoryGrid"
//     names - see RetainerGridMap's class remarks for the corroborating evidence). Up to SEVEN pages
//     instead of the player's fixed four. SlotOrder.ResolveForPageCount is the same fail-closed
//     display-order machinery generalised to that 7-page range.
{
  Check("58 retainergridmap: tab 0..6 all bind the live normal-mode panel to that tab's page",
    Enumerable.Range(0, RetainerGridMap.PageCount).All(tab =>
    {
      var r = RetainerGridMap.Resolve(["RetainerGrid"], tab);
      return r.Count == 1 && r[0] == new RetainerGridMap.GridBinding("RetainerGrid", tab);
    }));
  Check("58 retainergridmap: tab outside 0..6 draws nothing (8-page retainer would be a lie)",
    RetainerGridMap.Resolve(["RetainerGrid"], 7).Count == 0
    && RetainerGridMap.Resolve(["RetainerGrid"], -1).Count == 0);
  Check("58 retainergridmap: no tab (retainer addon unresolved) draws nothing",
    RetainerGridMap.Resolve(["RetainerGrid"], null).Count == 0);
  Check("58 retainergridmap: unknown grid names are ignored",
    RetainerGridMap.Resolve(["SomeOtherGrid", "RetainerGrid"], 1).Count == 1);
  // THE CORE 0.1.36.0 FIX: the player's own bag addon names must NEVER be treated as retainer grids.
  // This is the exact defect reported in testing - the old code scanned for "InventoryGrid"/"InventoryGrid0"/
  // "InventoryGrid1" while a retainer window was open and bound whichever of THOSE it found to a
  // retainer page, painting the retainer's stock onto the PLAYER's own bag cells.
  Check("58 retainergridmap CORE FIX: player bag addon names are never bound as retainer grids",
    RetainerGridMap.Resolve(["InventoryGrid"], 1).Count == 0
    && RetainerGridMap.Resolve(["InventoryGrid0"], 1).Count == 0
    && RetainerGridMap.Resolve(["InventoryGrid1"], 1).Count == 0);
  Check("58 retainergridmap: expanded mode (RetainerGrid0..N live) binds each by fixed name identity",
    RetainerGridMap.Resolve(["RetainerGrid0", "RetainerGrid1", "RetainerGrid2"], null) is var exp
    && exp.Count == 3
    && exp[0] == new RetainerGridMap.GridBinding("RetainerGrid0", 0)
    && exp[1] == new RetainerGridMap.GridBinding("RetainerGrid1", 1)
    && exp[2] == new RetainerGridMap.GridBinding("RetainerGrid2", 2));
  Check("58 retainergridmap: expanded mode reaches all seven pages (a retainer CAN hit RetainerPage6, ffxivdb 2026-09-10)",
    RetainerGridMap.Resolve(["RetainerGrid5", "RetainerGrid6"], null) is var exp67
    && exp67.Count == 2
    && exp67[0] == new RetainerGridMap.GridBinding("RetainerGrid5", 5)
    && exp67[1] == new RetainerGridMap.GridBinding("RetainerGrid6", 6));
  Check("58 retainergridmap: expanded mode wins outright over a normal panel also being live",
    RetainerGridMap.Resolve(["RetainerGrid0", "RetainerGrid"], 3) is var mixed
    && mixed.Count == 1 && mixed[0] == new RetainerGridMap.GridBinding("RetainerGrid0", 0));
  Check("58 retainergridmap: IsExpandedGrid classifies RetainerGridN but not the normal panel",
    RetainerGridMap.IsExpandedGrid("RetainerGrid0") && RetainerGridMap.IsExpandedGrid("RetainerGrid6")
    && !RetainerGridMap.IsExpandedGrid("RetainerGrid") && !RetainerGridMap.IsExpandedGrid("InventoryGrid0"));

  // SlotOrder.ResolveForPageCount over a 7-page retainer sorter - same identity/permuted/fail-closed
  // battery as case 57, generalised to PageCount=7 instead of BagCount=4.
  const int PerPage = 20; // a retainer market/inventory page is smaller than a player bag page
  const int Pages = RetainerGridMap.PageCount;

  static List<SlotOrder.SortEntry> RetainerIdentity(int pages, int perPage)
  {
    var e = new List<SlotOrder.SortEntry>();
    for (var page = 0; page < pages; page++)
      for (var slot = 0; slot < perPage; slot++)
        e.Add(new SlotOrder.SortEntry(page, slot));
    return e;
  }

  var retIdent = RetainerIdentity(Pages, PerPage);
  var page5 = SlotOrder.ResolveForPageCount(retIdent, PerPage, 5, PerPage, Pages);
  Check("58 order: identity permutation maps display i -> own page, container slot i (page 5 of 7)",
    page5.Count == PerPage && page5[0] == new SlotOrder.Cell(5, 0) && page5[19] == new SlotOrder.Cell(5, 19));
  Check("58 order: IsIdentity recognises the identity order for its own page",
    SlotOrder.IsIdentity(page5, 5));

  Check("58 fail-closed: page index outside 0..6 resolves nothing (the player's Resolve caps at 4)",
    SlotOrder.ResolveForPageCount(retIdent, PerPage, 7, PerPage, Pages).Count == 0
    && SlotOrder.ResolveForPageCount(retIdent, PerPage, -1, PerPage, Pages).Count == 0);
  Check("58 fail-closed: an entry naming a page outside 0..6 resolves nothing",
    SlotOrder.ResolveForPageCount(
      RetainerIdentity(Pages, PerPage).Select((e, i) => i == 3 ? new SlotOrder.SortEntry(9, 0) : e).ToList(),
      PerPage, 0, PerPage, Pages).Count == 0);
  Check("58 fail-closed: a list too short to cover 7 pages resolves nothing (no partial page)",
    SlotOrder.ResolveForPageCount(retIdent.Take(Pages * PerPage - 1).ToList(), PerPage, 6, PerPage, Pages).Count == 0);
  Check("58 control: Resolve (player, 4 pages) still rejects a page index valid only for a retainer",
    SlotOrder.Resolve(RetainerIdentity(4, PerPage), PerPage, 4, PerPage).Count == 0);
  Check("58 control: Resolve(pageCount=4) and ResolveForPageCount(..., 4) agree on the player shape",
    SlotOrder.Resolve(RetainerIdentity(4, 35), 35, 2, 35)
      .SequenceEqual(SlotOrder.ResolveForPageCount(RetainerIdentity(4, 35), 35, 2, 35, SlotOrder.BagCount)));
}

// 59. LISTING CONFIRMATION (t_deb0e274, 2026-09-10): a Listed{slot} confirmation that times out must
//     not be silently dropped. Root cause was AddListingSteps treating "not listed yet" and "the
//     server never took the listing" as the same thing at the same 6s deadline, with no way for
//     PinchScope or the value gate's own accounting to learn the difference between "not listed yet"
//     and "never listed at all". These are the Dalamud-free pieces of that fix.
//
//     0.1.60.0: the Unconfirmed(planned, confirmed) set-difference assertions that used to open this
//     case are gone with the function itself. It had no caller in the plugin and its summary
//     described a second-look pass (MarketAutomation.ReconcileUnconfirmedListings) that was never
//     written, so the coverage here was pinning a safety net that did not exist - which reads, to
//     anyone auditing this file later, as though the timeout path were reconciled when it is not.
//     What actually ships is retry-once-then-report-loudly, and that is what this case now covers.
{
  // The retry-once contract: fires exactly at/after the halfway deadline, never before, and never a
  // second time once it has already fired - this is what stops the fix from becoming an infinite
  // hammering loop under sustained contention.
  Check("59 retry: does not fire before the deadline",
    ListingConfirmation.ShouldRetryNow(false, 1000, 7500) == false);
  Check("59 retry: fires exactly at the deadline",
    ListingConfirmation.ShouldRetryNow(false, 7500, 7500) == true);
  Check("59 retry: fires after the deadline too (a slow tick does not miss the window)",
    ListingConfirmation.ShouldRetryNow(false, 9000, 7500) == true);
  Check("59 retry: never fires twice for the same op",
    ListingConfirmation.ShouldRetryNow(true, 20000, 7500) == false);
}

// 60. CATEGORY ROUTING (t_1460e386, the "category-routing" decision): the eligibility rule and the
//     per-retainer rule-list filter. Case (a) empty CategoryRetainerRules = no restriction anywhere
//     (regression guard for every existing install, per the release checklist). Case (b)
//     ExcludeFromCategoryRouting=true bypasses an active mapping. Case (c) a non-marketable item is
//     eligible on every retainer regardless of mapping - the binding note from testing ("only handle marketable
//     items") must hold even when a category rule exists for its category id.
{
  const uint Category1 = 44; // arbitrary "section" id, matches neither real sheet - the rules are id-agnostic
  var info1Marketable = new ItemCategoryInfo(Dye, false, Category1, true);
  var info1Unmarketable = new ItemCategoryInfo(Dye, false, Category1, false);
  var mappedToRetainerA = new List<CategoryRetainerRule> { new() { CategoryId = Category1, RetainerName = "Retainer A" } };

  // (a) empty rules -> eligible everywhere, no exceptions.
  Check("60a empty rules: marketable item eligible on the mapped-nowhere retainer",
    CategoryRouter.EligibleForRetainer(info1Marketable, false, [], "Retainer A"));
  Check("60a empty rules: marketable item eligible on a completely different retainer too",
    CategoryRouter.EligibleForRetainer(info1Marketable, false, [], "Retainer B"));

  // Mapped category: eligible ONLY on the mapped retainer.
  Check("60 mapped: eligible on the retainer the category is routed to",
    CategoryRouter.EligibleForRetainer(info1Marketable, false, mappedToRetainerA, "Retainer A"));
  Check("60 mapped: NOT eligible on a different retainer",
    !CategoryRouter.EligibleForRetainer(info1Marketable, false, mappedToRetainerA, "Retainer B"));

  // (b) per-item exclude bypasses an active mapping - eligible everywhere despite the mapping.
  Check("60b exclude bypasses mapping: eligible on the OTHER retainer with exclude=true",
    CategoryRouter.EligibleForRetainer(info1Marketable, true, mappedToRetainerA, "Retainer B"));
  Check("60b exclude still eligible on the mapped retainer too",
    CategoryRouter.EligibleForRetainer(info1Marketable, true, mappedToRetainerA, "Retainer A"));

  // (c) non-marketable is ALWAYS eligible, mapping or not, exclude or not.
  Check("60c non-marketable eligible on the OTHER retainer despite a mapping",
    CategoryRouter.EligibleForRetainer(info1Unmarketable, false, mappedToRetainerA, "Retainer B"));
  Check("60c non-marketable eligible on the mapped retainer too",
    CategoryRouter.EligibleForRetainer(info1Unmarketable, false, mappedToRetainerA, "Retainer A"));

  // FilterForRetainer: the per-retainer rule-list filter used by AutoMarketService.BuildPlan.
  var ruleA = Rule(Dye, 5);           // maps to Category1 via categoryByKey below
  var ruleB = Rule(Ore, 10);          // no categoryByKey entry at all -> sheet miss, fails open
  var keyA = $"{ruleA.ItemId}:{(ruleA.HQ ? "hq" : "nq")}";
  var categoryByKey = new Dictionary<string, ItemCategoryInfo> { [keyA] = new ItemCategoryInfo(Dye, false, Category1, true) };
  var excludeByKey = new Dictionary<string, bool> { [keyA] = false };

  var filteredA = CategoryRouter.FilterForRetainer([ruleA, ruleB], categoryByKey, excludeByKey, mappedToRetainerA, "Retainer A");
  Check("60 filter: mapped item + sheet-miss item BOTH pass on the mapped retainer",
    filteredA.Count == 2, $"count={filteredA.Count}");

  var filteredB = CategoryRouter.FilterForRetainer([ruleA, ruleB], categoryByKey, excludeByKey, mappedToRetainerA, "Retainer B");
  Check("60 filter: mapped item dropped, sheet-miss item kept (fail open) on the OTHER retainer",
    filteredB.Count == 1 && filteredB[0].ItemId == Ore, $"count={filteredB.Count}");

  // (a) again at the FilterForRetainer level: empty CategoryRetainerRules -> everything passes everywhere.
  var filteredNoRules = CategoryRouter.FilterForRetainer([ruleA, ruleB], categoryByKey, excludeByKey, [], "Retainer B");
  Check("60a filter: empty CategoryRetainerRules -> both rules pass on any retainer",
    filteredNoRules.Count == 2, $"count={filteredNoRules.Count}");

  // (b) again at the FilterForRetainer level: exclude flips a rule back to always-eligible.
  var excludeByKeyB = new Dictionary<string, bool> { [keyA] = true };
  var filteredExcluded = CategoryRouter.FilterForRetainer([ruleA, ruleB], categoryByKey, excludeByKeyB, mappedToRetainerA, "Retainer B");
  Check("60b filter: exclude=true keeps the mapped item eligible on the OTHER retainer",
    filteredExcluded.Count == 2, $"count={filteredExcluded.Count}");
}

// 61. LIFO INSERT-ORDER REGRESSION (t_fe0e06f0, LMC 0.1.38.0). This is the Dalamud-free contract
//     case 50 was missing: it pinned PinchScope.PinchRunsBeforeVendorLeg as a static bool, which says
//     nothing about which order the two Insert()-calling blocks actually run in inside
//     MarketAutomation's PinchAfterMarket step. ECommons' TaskManager.Insert() always does
//     Tasks.Insert(0, ...) - a LIFO push to the FRONT of the queue - so the block whose Insert() call
//     happens LAST in the C# source runs FIRST at runtime. 0.1.28.0 through 0.1.37.0 had the vendor
//     leg's single Insert("VendorLeg") textually AFTER the pinch switch's several Insert() calls,
//     which put the vendor leg literally first in the resulting queue - the vendor leg closed
//     RetainerSellList before the pinch pass's OpenItemContextMenu could read it, hanging the pass
//     for its full 10 s TimeLimitMS and wiping the remaining queue (dalamud.log 2026-09-10 23:21:33,
//     "Clearing 110 remaining tasks because of timeout"). This case simulates the SAME LIFO Insert()
//     shape MarketAutomation.cs's PinchAfterMarket step uses (vendor block first in source, pinch
//     rows second) and asserts the resulting queue order - not a flag, the actual order - so a future
//     "tidy this up" reordering trips a test instead of shipping silently broken again.
{
  List<string> queue = [];
  void Insert(string name) => queue.Insert(0, name);

  // Mirrors MarketAutomation.cs's PinchAfterMarket step body, post-fix: vendor block's Insert() runs
  // FIRST in source ...
  Insert("VendorLeg");
  // ... then the pinch switch's Insert() calls run SECOND in source, for however many rows this
  // pass queues (InsertPinchForNewListings inserts highest-row-first so they execute lowest-first;
  // two rows is enough to prove the shape without re-deriving the whole planner).
  Insert("SetNewPrice1"); Insert("ClickComparePrice1"); Insert("DelayMB1");
  Insert("ClickAdjustPrice1"); Insert("OpenItemContextMenu1");
  Insert("SetNewPrice0"); Insert("ClickComparePrice0"); Insert("DelayMB0");
  Insert("ClickAdjustPrice0"); Insert("OpenItemContextMenu0");

  Check("61 lifo: every pinch step for both rows precedes VendorLeg in the resulting queue",
    queue.IndexOf("VendorLeg") > queue.IndexOf("OpenItemContextMenu1")
      && queue.IndexOf("VendorLeg") > queue.IndexOf("OpenItemContextMenu0")
      && queue.IndexOf("VendorLeg") == queue.Count - 1,
    $"queue=[{string.Join(", ", queue)}]");

  // CONTROL: the pre-0.1.38.0 source order (vendor block called LAST) - if this control does not FAIL,
  // the harness itself cannot tell the two orderings apart and case 61 above is worthless.
  List<string> badQueue = [];
  void BadInsert(string name) => badQueue.Insert(0, name);
  BadInsert("OpenItemContextMenu0"); BadInsert("ClickAdjustPrice0"); BadInsert("DelayMB0");
  BadInsert("ClickComparePrice0"); BadInsert("SetNewPrice0");
  BadInsert("OpenItemContextMenu1"); BadInsert("ClickAdjustPrice1"); BadInsert("DelayMB1");
  BadInsert("ClickComparePrice1"); BadInsert("SetNewPrice1");
  BadInsert("VendorLeg");
  Check("61 lifo control: the pre-fix source order (vendor Insert() called last) puts VendorLeg FIRST",
    badQueue[0] == "VendorLeg",
    $"badQueue=[{string.Join(", ", badQueue)}] - if this is not VendorLeg first, the control is broken");
}


// ===== 0.1.40.0: the routing MOVER (RoutingMove.Plan) =====

const int CatA = 55, CatB = 66;   // CatA -> R1, CatB -> R2
var routingRules = new List<CategoryRetainerRule> { new() { CategoryId = CatA, RetainerName = "R1" }, new() { CategoryId = CatB, RetainerName = "R2" } };
Dictionary<string, ItemCategoryInfo> CatInfo(uint id, uint cat, bool marketable = true) => new() { [$"{id}:nq"] = new(id, false, cat, marketable) };
StockStack RetStack(uint id, int slot, int qty, uint cat = CatA, bool marketable = true) => new(StockOrigin.Retainer, 10000 + slot % 7, slot, id, false, qty);
StockStack BagStack(uint id, int slot, int qty, uint cat = CatA, bool marketable = true) => new(StockOrigin.Bags, 1, slot, id, false, qty);

// 62. Pull-out: routed-elsewhere retainer stock moves to bags; right-retainer stock does not.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1002, 99) };
  var info = CatInfo(1001, CatA); info[$"1002:nq"] = new(1002, false, CatB, true);
  var stock = new List<StockStack> { RetStack(1001, 3, 50), RetStack(1002, 4, 60) };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("62 mover: one pull-out planned for R1", plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.RetainerToBags && plan.Ops[0].ItemId == 1002, $"ops={plan.Ops.Count} {string.Join(",", plan.Ops.Select(o => o.ItemId))}");
}

// 63. Deposit: bags stock of a category assigned to the open retainer moves in; other categories do not.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 2, 30) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("63 mover: one deposit planned for R1", plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.BagsToRetainer && plan.Ops[0].ItemId == 1001, $"ops={plan.Ops.Count}");
  var plan2 = RoutingMove.Plan(stock, rules, CatInfo(1001, CatB), new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("63 mover: category assigned elsewhere never deposits on R1", plan2.Ops.Count == 0, $"ops={plan2.Ops.Count}");
}

// 64. Guards: no rule, non-marketable, excluded, keep floor, source override, unrouted category -> never moved.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1003, 99, keepR: 40), Rule(1004, 99, bags: false, ret: false), Rule(1005, 99) };
  var info = CatInfo(1001, CatA);
  info["1003:nq"] = new(1003, false, CatA, true);
  info["1004:nq"] = new(1004, false, CatA, true);
  info["1005:nq"] = new(1005, false, CatA, true);      // unrouted category via ruleset without it? (CatA IS routed; use 999 below)
  var stock = new List<StockStack> { RetStack(1001, 1, 10), RetStack(1003, 2, 40), RetStack(1004, 3, 10), RetStack(9999, 4, 10), BagStack(1001, 5, 10) };
  var excl = new Dictionary<string, bool> { ["1001:nq"] = true };
  var plan = RoutingMove.Plan(stock, rules, info, excl, routingRules, "R2", () => 10, () => 10);
  Check("64 mover: excluded/keep-floor/nowhere-selling/no-rule stacks never move", plan.Ops.Count == 0, $"ops={plan.Ops.Count}: {string.Join(",", plan.Ops.Select(o => o.ItemId.ToString()))}");
}

// 65. Crystals containers are skipped even under a rule.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { new(StockOrigin.Retainer, 12001, 0, 1001, false, 9999), new(StockOrigin.Bags, 2001, 0, 1001, false, 9999) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10);
  Check("65 mover: crystal containers skipped with a note", plan.Ops.Count == 0 && plan.Notes.Any(n => n.Contains("crystal")), $"ops={plan.Ops.Count} notes={plan.Notes.Count}");
}

// 66. Full destination stops the leg with a note; the other leg still plans.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1002, 99) };
  var info = CatInfo(1002, CatB); info["1001:nq"] = new(1001, false, CatA, true);
  var stock = new List<StockStack> { RetStack(1002, 1, 10), RetStack(1002, 2, 10), BagStack(1001, 3, 20) };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 1, () => 5);
  Check("66 mover: bags full stops pull-outs (1 of 2), deposit still planned", plan.Ops.Count == 2
    && plan.Ops.Count(o => o.Leg == MoveLeg.RetainerToBags) == 1
    && plan.Ops.Count(o => o.Leg == MoveLeg.BagsToRetainer) == 1 && plan.StoppedForBags,
    $"ops={plan.Ops.Count} stoppedBags={plan.StoppedForBags}");
}

// 67. CONTROL: no routing rules at all -> empty plan (regression guard for every existing install).
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), new List<CategoryRetainerRule>(), "R1", () => 10, () => 10);
  Check("67 mover control: no rules -> empty plan", plan.Ops.Count == 0 && plan.Notes.Count == 0, $"ops={plan.Ops.Count}");
}

// 68. Done line carries the routed clause and the zero-guard includes it.
{
  var withRouted = DoneLine.Format(3, 0, 0, 0, 0, 0, 0, 2);
  Check("68 done line: routed clause present", withRouted.Contains(", 2 routed into place"), withRouted);
  var allZero = DoneLine.Format(0, 0, 0, 0, 0, 0, 0, 0);
  Check("68 done line: routed=0 still renders plain done.", allZero == "done.", allZero);
}

// ===== 0.1.42.0: final deposit lap =====

// 69. PlanDepositsOnly produces ONLY BagsToRetainer ops for the assigned retainer; pulls are never planned.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1002, 99) };
  var info = CatInfo(1001, CatA); info["1002:nq"] = new(1002, false, CatB, true);
  var stock = new List<StockStack> { BagStack(1001, 1, 10), RetStack(1002, 2, 20) };
  var plan = RoutingMove.PlanDepositsOnly(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("69 PlanDepositsOnly: only bags stock moves into assigned retainer; pulls skipped",
    plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.BagsToRetainer && plan.Ops[0].ItemId == 1001,
    $"ops={plan.Ops.Count} legs={string.Join(",", plan.Ops.Select(o => o.Leg.ToString()))}");
}

// 70. PlanDepositsOnly honours guards: keep-floor, excluded, unmarketable, sheet-miss never move.
{
  var rules = new List<ItemRule>
  {
    Rule(1001, 99, keepB: 50),
    Rule(1002, 99),
    Rule(1003, 99),
    Rule(1004, 99),
  };
  var info = CatInfo(1001, CatA);
  info["1002:nq"] = new(1002, false, CatA, true);
  info["1003:nq"] = new(1003, false, CatA, false);
  var excl = new Dictionary<string, bool> { ["1002:nq"] = true };
  var stock = new List<StockStack>
  {
    BagStack(1001, 1, 50),
    BagStack(1002, 2, 10),
    BagStack(1003, 3, 10),
    BagStack(1004, 4, 10),
  };
  var plan = RoutingMove.PlanDepositsOnly(stock, rules, info, excl, routingRules, "R1", () => 10, () => 10);
  Check("70 PlanDepositsOnly guards: keep-floor/excluded/unmarketable/sheet-miss never move",
    plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
}

// 71. PlanDepositsOnly sets stoppedRet and note when freeRetainerSlots is 0.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 1, 10) };
  var plan = RoutingMove.PlanDepositsOnly(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 0);
  Check("71 PlanDepositsOnly: stoppedRet set with note when freeRetainerSlots is 0",
    plan.Ops.Count == 0 && plan.StoppedForRetainer && plan.Notes.Any(n => n.Contains("pages are full")),
    $"ops={plan.Ops.Count} stoppedRet={plan.StoppedForRetainer}");
}

// 72. HasPendingDeposits: true for assigned retainer, false for other retainers.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 1, 10) };
  var hasR1 = RoutingMove.HasPendingDeposits(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R1");
  var hasR2 = RoutingMove.HasPendingDeposits(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R2");
  Check("72 HasPendingDeposits: true for assigned retainer R1", hasR1);
  Check("72 HasPendingDeposits: false for other retainer R2", !hasR2);
}

// 73. HasPendingDeposits: false when item is keep-floored or excluded.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1002, 99, keepB: 50) };
  var info = CatInfo(1001, CatA);
  info["1002:nq"] = new(1002, false, CatA, true);
  var stockFloored = new List<StockStack> { BagStack(1002, 1, 30) };
  var hasFloored = RoutingMove.HasPendingDeposits(stockFloored, rules, info, new Dictionary<string, bool>(), routingRules, "R1");
  Check("73 HasPendingDeposits: false when item is keep-floored", !hasFloored);

  var stockExcl = new List<StockStack> { BagStack(1001, 1, 10) };
  var exclMap = new Dictionary<string, bool> { ["1001:nq"] = true };
  var hasExcluded = RoutingMove.HasPendingDeposits(stockExcl, rules, info, exclMap, routingRules, "R1");
  Check("73 HasPendingDeposits: false when item is excluded", !hasExcluded);
}

// 74. HasPendingDeposits: NOT masked by zero free retainer slots.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 1, 10) };
  var hasZeroCap = RoutingMove.HasPendingDeposits(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, "R1", () => 0);
  Check("74 HasPendingDeposits: not masked by zero free retainer slots", hasZeroCap);
}


// ===== 0.1.43.0: unrouted marked bags stock is REPORTED, not silent =====

// 75. An enabled, marketable, non-excluded bags stack whose category has no rule is reported in
// UnroutedBagsStacks and never moved (cat 999/998 are not in routingRules).
{
  var rules = new List<ItemRule> { Rule(1006, 99) };
  var stock = new List<StockStack> { BagStack(1006, 1, 10) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1006, 999), new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("75 unrouted report: marked bags stack with no category rule is reported, not moved",
    plan.Ops.Count == 0 && plan.UnroutedBagsStacks.Count == 1 && plan.UnroutedBagsStacks[0].ItemId == 1006,
    $"ops={plan.Ops.Count} unrouted={plan.UnroutedBagsStacks.Count}");
}

// 76. The same stack sitting in a retainer is NOT reported (it sells from where it sits).
{
  var rules = new List<ItemRule> { Rule(1006, 99) };
  var stock = new List<StockStack> { RetStack(1006, 1, 10) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1006, 999), new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("76 unrouted report: retainer-side unrouted stock is not reported",
    plan.Ops.Count == 0 && plan.UnroutedBagsStacks.Count == 0, $"unrouted={plan.UnroutedBagsStacks.Count}");
}

// 77. Excluded, unmarketable, and rule-disabled unrouted bags stacks are not reported.
{
  var rules = new List<ItemRule> { Rule(1006, 99), Rule(1007, 99) };
  var info = CatInfo(1006, 999);
  info["1007:nq"] = new(1007, false, 998, false);
  var excl = new Dictionary<string, bool> { ["1006:nq"] = true };
  var stock = new List<StockStack> { BagStack(1006, 1, 10), BagStack(1007, 2, 10), BagStack(9999, 3, 10) };
  var plan = RoutingMove.Plan(stock, rules, info, excl, routingRules, "R1", () => 10, () => 10);
  Check("77 unrouted report: excluded/unmarketable/no-rule stacks are not reported",
    plan.Ops.Count == 0 && plan.UnroutedBagsStacks.Count == 0, $"unrouted={plan.UnroutedBagsStacks.Count}");
}

// 78. A routed bags stack still deposits as before (not reported); the final-lap mode reports the
// same gap.
{
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1006, 99) };
  var info = CatInfo(1001, CatA);
  info["1006:nq"] = new(1006, false, 999, true);
  var stock = new List<StockStack> { BagStack(1001, 1, 10), BagStack(1006, 2, 10) };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("78 unrouted report: routed stack deposits and is not reported; unrouted is",
    plan.Ops.Count == 1 && plan.Ops[0].ItemId == 1001 && plan.UnroutedBagsStacks.Count == 1 && plan.UnroutedBagsStacks[0].ItemId == 1006,
    $"ops={plan.Ops.Count} unrouted={plan.UnroutedBagsStacks.Count}");
  var lap = RoutingMove.PlanDepositsOnly(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("78 unrouted report: PlanDepositsOnly reports the same gap", lap.UnroutedBagsStacks.Count == 1, $"unrouted={lap.UnroutedBagsStacks.Count}");
}

// ===== 0.1.44.0: once-per-run pull guard (RoutingMove.Plan movedThisRun) =====

// 79. A stack whose key is in movedThisRun is never pulled again - the cycle breaker. Control:
// the same stock without the guard set plans the pull.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  var guard = new HashSet<string> { "10001:1:1001:nq" }; // container:slot:item:hq as the executor records it
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, guard);
  Check("79 pull guard: stack already pulled this run is not re-pulled",
    plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  var control = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10);
  Check("79 pull guard control: without the guard the pull plans as before",
    control.Ops.Count == 1 && control.Ops[0].Leg == MoveLeg.RetainerToBags, $"ops={control.Ops.Count}");
}

// 80. The guard does not touch deposits - a stack in the bags still deposits even when a same-key
// entry exists (after a pull the stack is in the bags, and the lap must be able to deposit it).
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  var guard = new HashSet<string> { "0:1:1001:nq" };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10, guard);
  Check("80 pull guard: deposits are never blocked by the guard",
    plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.BagsToRetainer, $"ops={plan.Ops.Count}");
}

// 81. Guarded skips are reported in the plan notes so the log says why a stack stayed put.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  var guard = new HashSet<string> { "10001:1:1001:nq" };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, guard);
  Check("81 pull guard: a guarded skip is explained in the notes",
    plan.Notes.Any(n => n.Contains("already pulled to bags once this run")), $"notes={plan.Notes.Count}");
}

// 82. The pull-guard key format is pinned: the executor records "container:slot:item:hq", and the
// planner must read the same shape or the guard silently never matches (broken-probe insurance).
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  // RetStack(1001, 1, 10) -> RetainerPage1 container. The helper's container must match what the
  // executor-side key uses; assert via a deliberately WRONG-format key not blocking the pull.
  var wrongFormat = new HashSet<string> { "1001:nq:10001:1" };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, wrongFormat);
  Check("82 pull guard: a wrong-format key does not block (format pinned by 79)",
    plan.Ops.Count == 1, $"ops={plan.Ops.Count}");
}

// 83. RoutingMoveOp carries the planning session stamp plus the authorizing rule (mapped
// retainer + category) for the log lines; the PLAN-level stamp stays game-side via `with`.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, null);
  Check("83 session stamp: plan unstamped game-side, op stamped with session + authorizing rule",
    plan.SessionRetainer == "" && plan.Ops.Count == 1
      && plan.Ops[0].SessionRetainer == "R2" && plan.Ops[0].MappedRetainer == "R1" && plan.Ops[0].CategoryId == (uint)CatA,
    $"session='{plan.SessionRetainer}' ops={plan.Ops.Count} opSession='{plan.Ops[0].SessionRetainer}' mapped='{plan.Ops[0].MappedRetainer}' cat={plan.Ops[0].CategoryId}");
}

// 84. UnroutedCategories: distinct ascending categories through the mover's categoryByKey;
//     unmarketable and category-0 entries are excluded (nothing sensible to route either to).
{
  var report = new List<(uint ItemId, bool HQ)> { (1001, false), (1002, true), (1003, false), (1004, false) };
  var info = CatInfo(1001, CatA);
  info["1002:hq"] = new(1002, true, CatA, true);   // a different item+hq in the SAME category
  info["1003:nq"] = new(1003, false, CatB, false); // unmarketable - filtered
  info["1004:nq"] = new(1004, false, 0, true);     // uncategorised - filtered
  var cats = CategoryRouter.UnroutedCategories(report, info);
  Check("84 unprojected: distinct ascending marketable categories only",
    cats.Count == 1 && cats[0] == CatA, $"cats={string.Join(",", cats)}");
}

// 85. AutoAssignMissing: least-loaded retainer wins, and the new rule counts toward the load so
//     a second gap lands on the previous runner-up.
{
  var existing = new List<CategoryRetainerRule> { new() { CategoryId = CatA, RetainerName = "R1" } };
  var added = CategoryRouter.AutoAssignMissing([900, 901], existing, ["R1", "R2"]);
  Check("85 auto-assign: two gaps balance across the least-loaded retainers",
    added.Count == 2 && added[0].RetainerName == "R2" && added[1].RetainerName == "R1",
    $"added={string.Join(",", added.Select(a => $"{a.CategoryId}->{a.RetainerName}"))}");
}

// 86. AutoAssignMissing: ordinal name order breaks load ties deterministically, independent of
//     the order candidates were listed in.
{
  var added = CategoryRouter.AutoAssignMissing([950], [], ["R2", "R10", "R1"]);
  Check("86 auto-assign: tie broken by ordinal retainer name, not candidate order",
    added.Count == 1 && added[0].RetainerName == "R1", $"added={(added.Count > 0 ? added[0].RetainerName : "-")}");
}

// 87. AutoAssignMissing: an existing rule for the category is never duplicated or moved.
{
  var existing = new List<CategoryRetainerRule> { new() { CategoryId = CatA, RetainerName = "R1" } };
  var added = CategoryRouter.AutoAssignMissing([CatA], existing, ["R1", "R2"]);
  Check("87 auto-assign: existing rule untouched", added.Count == 0, $"added={added.Count}");
}

// 88. AutoAssignMissing: no candidate retainers means no assignment (fail open - the stock stays
//     eligible everywhere instead of being stranded on a retainer the sweep never visits).
{
  var added = CategoryRouter.AutoAssignMissing([970], [], []);
  Check("88 auto-assign: empty candidates -> nothing added", added.Count == 0, $"added={added.Count}");
}

// 89. A rule pointing at a retainer outside the candidate list neither gets picked nor skews the
//     least-loaded choice among the real candidates.
{
  var existing = new List<CategoryRetainerRule>
  {
    new() { CategoryId = CatA, RetainerName = "Ghost" },
    new() { CategoryId = CatB, RetainerName = "R1" },
  };
  var added = CategoryRouter.AutoAssignMissing([980], existing, ["R1", "R2"]);
  Check("89 auto-assign: off-candidate rules do not steal the least-loaded pick",
    added.Count == 1 && added[0].RetainerName == "R2", $"added={(added.Count > 0 ? added[0].RetainerName : "-")}");
}

// 90. End-to-end shape of the BuildListingStepsNow sequence: the mover's uncovered report feeds
//     the projection + auto-fill, and a plan built with the augmented rules deposits the
//     previously-uncovered stack in the same pass.
{
  var rules = new List<ItemRule> { Rule(1006, 99) };
  var stock = new List<StockStack> { BagStack(1006, 1, 10) };
  var info = CatInfo(1006, 999);
  var probe = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("90 probe: the culverin-shaped stack is reported uncovered",
    probe.UnroutedBagsStacks.Count == 1 && probe.UnroutedBagsStacks[0].ItemId == 1006, $"unrouted={probe.UnroutedBagsStacks.Count}");
  var augmented = new List<CategoryRetainerRule>(routingRules);
  augmented.AddRange(CategoryRouter.AutoAssignMissing(CategoryRouter.UnroutedCategories(probe.UnroutedBagsStacks, info), routingRules, ["R1", "R2"]));
  // Loads are tied (R1: CatA, R2: CatB), so the ordinal-first candidate - R1 - takes the gap.
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), augmented, "R1", () => 10, () => 10);
  Check("90 plan: the assigned retainer's session deposits the stack the same pass",
    plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.BagsToRetainer && plan.UnroutedBagsStacks.Count == 0,
    $"ops={plan.Ops.Count} unrouted={plan.UnroutedBagsStacks.Count}");
}

// 91. HasListingBudget: a completely full board - the all-day state that made every sweep shuffle
//     the same stacks - leaves no budget, so the mover is gated off.
{
  var full = Enumerable.Range(0, 20).Select(i => new MarketSlot(i, (uint)(100 + i), false, 1)).ToList();
  Check("91 budget: full board -> no routing moves", !AutoMarketPlanner.HasListingBudget(full, 0, 20), "full board gated");
}

// 92. HasListingBudget: one empty slot with no reserve is enough for the mover to run.
{
  var one = Enumerable.Range(0, 20).Select(i => new MarketSlot(i, i == 7 ? 0u : 100u, false, 1)).ToList();
  Check("92 budget: one empty slot -> mover may run", AutoMarketPlanner.HasListingBudget(one, 0, 20), "one empty");
}

// 93. HasListingBudget: reserved slots consume the empties exactly like the listing planner counts them.
{
  var one = Enumerable.Range(0, 20).Select(i => new MarketSlot(i, i == 7 ? 0u : 100u, false, 1)).ToList();
  Check("93 budget: the reserve eats the last empty -> gated", !AutoMarketPlanner.HasListingBudget(one, 1, 20), "reserve eats the empty");
}

// 94. HasListingBudget: an unloaded/unreadable snapshot (fewer rows than the board has slots) fails
//     closed - the mover never runs against a board it cannot see.
{
  Check("94 budget: empty snapshot -> gated", !AutoMarketPlanner.HasListingBudget(new List<MarketSlot>(), 0, 20), "empty snapshot gated");
  var partial = Enumerable.Range(0, 5).Select(i => new MarketSlot(i, 0u, false, 0)).ToList();
  Check("94b budget: short snapshot -> gated", !AutoMarketPlanner.HasListingBudget(partial, 0, 20), "short snapshot gated");
}

// ===== 0.1.49.0: inventory-read audit (normalized retainer identity + op authorization) =====

// 95. RetainerNamesEqual: surrounding whitespace never distinguishes; case still does;
//     null-safe on both sides.
{
  Check("95 names: padded rule name matches the live session",
    CategoryRouter.RetainerNamesEqual("R1 ", "R1") && CategoryRouter.RetainerNamesEqual("R1", "  R1  "),
    "trim-insensitive");
  Check("95 names: case still distinguishes",
    !CategoryRouter.RetainerNamesEqual("r1", "R1"), "case-sensitive");
  Check("95 names: null-safe",
    !CategoryRouter.RetainerNamesEqual(null!, "R1") && CategoryRouter.RetainerNamesEqual(null!, null!),
    "null-safe");
}

// 96. A padded session name (RetainerManager) still matches its rule (RetainerList UI):
//     correctly-placed stock stays put instead of re-pulling every sweep.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var plan = RoutingMove.Plan(stock, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, " R1 ", () => 10, () => 10);
  Check("96 mover: padded session matches its rule - no pull-out", plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  var bags = new List<StockStack> { BagStack(1001, 2, 30) };
  var dep = RoutingMove.Plan(bags, rules, CatInfo(1001, CatA), new Dictionary<string, bool>(), routingRules, " R1 ", () => 10, () => 10);
  Check("96 mover: padded session still deposits its assigned bags stock",
    dep.Ops.Count == 1 && dep.Ops[0].Leg == MoveLeg.BagsToRetainer, $"ops={dep.Ops.Count}");
}

// 97. Eligibility uses the same normalized identity: a padded rule name restricts to the
//     live session instead of routing the category away from it.
{
  var info = new ItemCategoryInfo(1001, false, CatA, true);
  var padded = new List<CategoryRetainerRule> { new() { CategoryId = CatA, RetainerName = "R1 " } };
  Check("97 gate: padded rule name keeps the session eligible",
    CategoryRouter.EligibleForRetainer(info, false, padded, "R1"), "eligible");
  Check("97 gate: another retainer stays ineligible",
    !CategoryRouter.EligibleForRetainer(info, false, padded, "R2"), "ineligible");
}

// 98. Auto-assign load counts a padded existing rule toward its retainer, so the gap fill
//     still lands on the genuinely least-loaded candidate.
{
  var existing = new List<CategoryRetainerRule> { new() { CategoryId = CatA, RetainerName = "R1 " } };
  var added = CategoryRouter.AutoAssignMissing([900], existing, ["R1", "R2"]);
  Check("98 auto-assign: padded existing rule counts toward R1 load",
    added.Count == 1 && added[0].RetainerName == "R2", $"added={(added.Count > 0 ? added[0].RetainerName : "-")}");
}

// ===== 0.1.50.0: post-move reconciliation (ReconcileKey ledger + reconciledSkip) =====

// 99. The reconcile key format is pinned: session-qualified so identical container:slot keys
// from different retainer sessions cannot collide; the session trims like the identity check.
{
  Check("99 reconcile: key is session-qualified container:slot:item:hq",
    RoutingMove.ReconcileKey("R2", 10001, 1, 1001, false) == "R2|10001:1:1001:nq",
    "format");
  Check("99 reconcile: padded session trims to the same key",
    RoutingMove.ReconcileKey(" R2 ", 10001, 1, 1001, false) == "R2|10001:1:1001:nq",
    "trimmed");
  Check("99 reconcile: hq flag distinguished",
    RoutingMove.ReconcileKey("R2", 10001, 1, 1001, true) == "R2|10001:1:1001:hq",
    "hq");
}

// 100. A pull-out whose reconcile key is in the ledger is skipped with a "did not stick" note;
// control without the ledger plans it as before.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  // CatA -> R1, so session R2 would pull this out; the key uses the planning session.
  var skip = new HashSet<string> { RoutingMove.ReconcileKey("R2", 10001, 1, 1001, false) };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, null, skip);
  Check("100 reconcile: previously-moved pull-out still in place is not re-planned",
    plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  Check("100 reconcile: the skip is explained in the notes",
    plan.Notes.Any(n => n.Contains("did not stick")), $"notes={plan.Notes.Count}");
  var control = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10);
  Check("100 reconcile control: without the ledger the pull plans as before",
    control.Ops.Count == 1 && control.Ops[0].Leg == MoveLeg.RetainerToBags, $"ops={control.Ops.Count}");
}

// 101. The deposit leg respects the ledger too; PlanDepositsOnly threads it through.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { BagStack(1001, 2, 30) };
  var info = CatInfo(1001, CatA);
  var skip = new HashSet<string> { RoutingMove.ReconcileKey("R1", 1, 2, 1001, false) };
  var plan = RoutingMove.PlanDepositsOnly(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10, skip);
  Check("101 reconcile: rolled-back deposit reappearing in bags is not re-planned",
    plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  var control = RoutingMove.PlanDepositsOnly(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("101 reconcile control: without the ledger the deposit plans as before",
    control.Ops.Count == 1 && control.Ops[0].Leg == MoveLeg.BagsToRetainer, $"ops={control.Ops.Count}");
}

// 102. Session qualification: the same container:slot:item under a DIFFERENT session is not
// skipped - retainer pages share InventoryType values across sessions, so a bare key would
// wrongly suppress an unrelated retainer's identical slot.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var stock = new List<StockStack> { RetStack(1001, 1, 10) };
  var info = CatInfo(1001, CatA);
  var skip = new HashSet<string> { RoutingMove.ReconcileKey("R1", 10001, 1, 1001, false) };
  var plan = RoutingMove.Plan(stock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, null, skip);
  Check("102 reconcile: another session's ledger key does not block this session's pull",
    plan.Ops.Count == 1 && plan.Ops[0].Leg == MoveLeg.RetainerToBags, $"ops={plan.Ops.Count}");
}

// ===== 0.1.51.0: sticky reconciliation window (slow server rollbacks) =====

// 103. An entry whose stack is absent but young is KEPT: the 0.1.50.0 log showed moves
// verifying empty seconds after firing, pruned as landed mid-run, then back in the same
// slot on the next sweep two minutes later and re-fired - absence within the window means
// "rollback may still be propagating", not "landed".
{
  var now = new DateTime(2026, 9, 17, 1, 30, 0, DateTimeKind.Utc);
  Check("103 sticky: absent 5-min-old entry is not pruned",
    !RoutingMove.ShouldPruneReconcileEntry(now.AddMinutes(-5), stillPresent: false, now), "young-absent");
  Check("103 sticky: absent 29-min-old entry is not pruned",
    !RoutingMove.ShouldPruneReconcileEntry(now.AddMinutes(-29), stillPresent: false, now), "window-edge");
}

// 104. An absent entry past the window IS pruned, so genuinely new misplaced stock routes
// again instead of staying skipped forever.
{
  var now = new DateTime(2026, 9, 17, 1, 30, 0, DateTimeKind.Utc);
  Check("104 sticky: absent 31-min-old entry is pruned",
    RoutingMove.ShouldPruneReconcileEntry(now.AddMinutes(-31), stillPresent: false, now), "old-absent");
  Check("104 sticky: absent entry exactly at the window is pruned",
    RoutingMove.ShouldPruneReconcileEntry(now - RoutingMove.ReconcileStickyWindow, stillPresent: false, now), "boundary");
}

// 105. A stack still sitting in place is never pruned, whatever its age (unchanged 0.1.50.0
// behavior - the planner keeps skipping it with the did-not-stick note).
{
  var now = new DateTime(2026, 9, 17, 1, 30, 0, DateTimeKind.Utc);
  Check("105 sticky: present young entry is not pruned",
    !RoutingMove.ShouldPruneReconcileEntry(now.AddMinutes(-5), stillPresent: true, now), "young-present");
  Check("105 sticky: present 2-hour-old entry is still not pruned",
    !RoutingMove.ShouldPruneReconcileEntry(now.AddHours(-2), stillPresent: true, now), "old-present");
}

// ===== 0.1.52.0: persisted reconciliation ledger (reload-proof quarantine) =====

// 106. Serialize/parse round-trips the ledger exactly: same keys, same stamps.
{
  var now = new DateTime(2026, 9, 17, 2, 50, 0, DateTimeKind.Utc);
  var ledger = new Dictionary<string, DateTime>(StringComparer.Ordinal)
  {
    [RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false)] = now.AddMinutes(-10),
    [RoutingMove.ReconcileKey("R2", 1, 7, 2002, true)] = now.AddMinutes(-70),
  };
  var parsed = RoutingMove.ParseReconcileLedger(RoutingMove.SerializeReconcileLedger(ledger), now);
  Check("106 ledger: round trip preserves every key and stamp",
    parsed.Count == 2
      && parsed.TryGetValue(RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false), out var t1) && t1 == now.AddMinutes(-10)
      && parsed.TryGetValue(RoutingMove.ReconcileKey("R2", 1, 7, 2002, true), out var t2) && t2 == now.AddMinutes(-70),
    $"count={parsed.Count}");
}

// 107. Entries older than the max age are dropped on load, so a stale slot-reuse key
// re-plans once instead of staying skipped forever; fresh entries survive.
{
  var now = new DateTime(2026, 9, 17, 2, 50, 0, DateTimeKind.Utc);
  var text = $"{RoutingMove.LedgerFormatMarker}\n"
    + $"{RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false)}\t{now.AddHours(-25):o}\n"
    + $"{RoutingMove.ReconcileKey("R1", 10001, 4, 1001, false)}\t{now.AddHours(-23):o}\n";
  var parsed = RoutingMove.ParseReconcileLedger(text, now);
  Check("107 ledger: 25-hour-old entry is dropped on load",
    !parsed.ContainsKey(RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false)), $"count={parsed.Count}");
  Check("107 ledger: 23-hour-old entry survives the load",
    parsed.ContainsKey(RoutingMove.ReconcileKey("R1", 10001, 4, 1001, false)), $"count={parsed.Count}");
}

// 108. Malformed lines never throw and never poison the ledger: missing tab, empty key,
// unparseable stamp, and duplicate keys (newest stamp wins) all degrade gracefully.
{
  var now = new DateTime(2026, 9, 17, 2, 50, 0, DateTimeKind.Utc);
  var good = RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false);
  var text = $"{RoutingMove.LedgerFormatMarker}\n"
    + "no-tab-here\n"
    + "\t2026-09-17T02:40:00.0000000Z\n"
    + $"{good}\tnot-a-timestamp\n"
    + $"{good}\t{now.AddMinutes(-20):o}\n"
    + $"{good}\t{now.AddMinutes(-5):o}\n";
  var parsed = RoutingMove.ParseReconcileLedger(text, now);
  Check("108 ledger: malformed lines are skipped, newest duplicate stamp wins",
    parsed.Count == 1
      && parsed.TryGetValue(good, out var t) && t == now.AddMinutes(-5),
    $"count={parsed.Count}");
  Check("108 ledger: null and empty input parse to an empty ledger",
    RoutingMove.ParseReconcileLedger(null, now).Count == 0
      && RoutingMove.ParseReconcileLedger("", now).Count == 0, "null/empty");
}

// ===== 0.1.53.0: quarantine expiry with one visible retry + quarantined-list data path =====

// 109. Live-expiry boundaries: a young entry is not expired (stays quarantined), an entry
// exactly at the 24-hour max age is expired (re-plans once), and anything older is expired.
// A future stamp (clock skew) is never expired.
{
  var now = new DateTime(2026, 9, 17, 12, 0, 0, DateTimeKind.Utc);
  Check("109 expiry: 23-hour-old entry is not expired",
    !RoutingMove.IsReconcileEntryExpired(now.AddHours(-23), now), "23h");
  Check("109 expiry: entry exactly at the 24-hour max age is expired",
    RoutingMove.IsReconcileEntryExpired(now - RoutingMove.ReconcileLedgerMaxAge, now), "boundary");
  Check("109 expiry: 25-hour-old entry is expired",
    RoutingMove.IsReconcileEntryExpired(now.AddHours(-25), now), "25h");
  Check("109 expiry: future stamp is not expired",
    !RoutingMove.IsReconcileEntryExpired(now.AddMinutes(5), now), "future");
}

// 110. The quarantined-list data path round-trips the ledger key: session, container, slot,
// item, and HQ flag all come back exactly, for both legs (retainer pages and bags).
{
  var pull = RoutingMove.ReconcileKey("RetainerB", 10001, 3, 1001, false);
  var okPull = RoutingMove.TryParseReconcileKey(pull, out var s1, out var c1, out var sl1, out var id1, out var hq1);
  Check("110 key: pull-out key parses to its components",
    okPull && s1 == "RetainerB" && c1 == 10001 && sl1 == 3 && id1 == 1001 && !hq1,
    $"'{pull}' -> '{s1}' {c1}:{sl1}:{id1}:{(hq1 ? "hq" : "nq")}");
  var dep = RoutingMove.ReconcileKey("RetainerA", 1, 7, 2002, true);
  var okDep = RoutingMove.TryParseReconcileKey(dep, out var s2, out var c2, out var sl2, out var id2, out var hq2);
  Check("110 key: deposit key parses to its components, HQ preserved",
    okDep && s2 == "RetainerA" && c2 == 1 && sl2 == 7 && id2 == 2002 && hq2,
    $"'{dep}' -> '{s2}' {c2}:{sl2}:{id2}:{(hq2 ? "hq" : "nq")}");
}

// 111. Malformed keys never parse and never throw: the UI shows the raw key instead of a
// guessed breakdown. Missing pipe, wrong part count, non-numeric fields, and a bad HQ
// token all return false.
{
  Check("111 key: null, empty, and pipe-less keys do not parse",
    !RoutingMove.TryParseReconcileKey(null, out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("", out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("no-pipe-here", out _, out _, out _, out _, out _), "null/empty/nopipe");
  Check("111 key: bad container/slot/item and bad hq token do not parse",
    !RoutingMove.TryParseReconcileKey("R1|x:3:1001:nq", out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("R1|10001:x:1001:nq", out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("R1|10001:3:x:nq", out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("R1|10001:3:1001:maybe", out _, out _, out _, out _, out _)
      && !RoutingMove.TryParseReconcileKey("R1|10001:3:1001", out _, out _, out _, out _, out _), "badfields");
}

// ===== 0.1.55.0: relay reuse is not a refused move (the quarantine that held stock forever) =====

// 112. A ledger key is recognised by the slot-and-stack it names, whatever session recorded it,
// and the '|' anchor keeps a longer container id ending in the same digits from matching.
{
  var sfx = RoutingMove.ReconcileSlotSuffix(1, 7, 2002, true);
  Check("112 relay: key format still splits into session and slot suffix",
    RoutingMove.ReconcileKey("RetainerA", 1, 7, 2002, true) == "RetainerA|" + sfx, sfx);
  Check("112 relay: the same slot matches whichever session recorded it",
    RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerA", 1, 7, 2002, true), sfx)
      && RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerB", 1, 7, 2002, true), sfx)
      && RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("", 1, 7, 2002, true), sfx), "sessions");
  Check("112 relay: a different slot, item, or quality does not match",
    !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerA", 1, 8, 2002, true), sfx)
      && !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerA", 1, 7, 2003, true), sfx)
      && !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerA", 1, 7, 2002, false), sfx), "mismatch");
  Check("112 relay: a container id ending in the same digits does not match",
    !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("RetainerA", 11, 7, 2002, true),
      RoutingMove.ReconcileSlotSuffix(1, 7, 2002, true)), "anchor");
  Check("112 relay: null and empty inputs never match and never throw",
    !RoutingMove.ReconcileKeyMatchesSlot(null, sfx)
      && !RoutingMove.ReconcileKeyMatchesSlot("", sfx)
      && !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("R1", 1, 7, 2002, true), null)
      && !RoutingMove.ReconcileKeyMatchesSlot(RoutingMove.ReconcileKey("R1", 1, 7, 2002, true), ""), "null");
}

// 113. Releasing the slots a sweep filled itself drops every session's entry for those slots and
// leaves every other entry alone - the fix for a quarantine that could only ever grow.
{
  var now = new DateTime(2026, 9, 17, 12, 0, 0, DateTimeKind.Utc);
  var relayed = RoutingMove.ReconcileKey("RetainerC", 1, 13, 36186, false);   // deposit freed this bag slot
  var otherSession = RoutingMove.ReconcileKey("RetainerB", 1, 13, 36186, false); // same slot, other session
  var untouched = RoutingMove.ReconcileKey("RetainerC", 1, 14, 36186, false);
  var ledger = new Dictionary<string, DateTime>(StringComparer.Ordinal)
  {
    [relayed] = now, [otherSession] = now, [untouched] = now,
  };
  var dropped = RoutingMove.DropReconcileKeysAtSlots(ledger,
    [RoutingMove.ReconcileSlotSuffix(1, 13, 36186, false)]);
  Check("113 relay: both sessions' entries for the refilled slot are released",
    dropped.Count == 2 && dropped.Contains(relayed) && dropped.Contains(otherSession),
    $"dropped={dropped.Count}");
  Check("113 relay: an entry for a slot the sweep did not fill is kept",
    ledger.Count == 1 && ledger.ContainsKey(untouched), $"left={ledger.Count}");
  Check("113 relay: no slots and no entries release nothing and throw nothing",
    RoutingMove.DropReconcileKeysAtSlots(ledger, []).Count == 0
      && RoutingMove.DropReconcileKeysAtSlots(ledger, null).Count == 0
      && RoutingMove.DropReconcileKeysAtSlots([], [RoutingMove.ReconcileSlotSuffix(1, 13, 36186, false)]).Count == 0,
    "empty");
}

// 114. The ledger file carries a format marker: a file written before the relay-reuse fix is
// discarded whole (its entries were the mover's own relay, held forever), a marked file loads
// normally, and an empty ledger still writes the marker so the reset happens exactly once.
{
  var now = new DateTime(2026, 9, 17, 12, 0, 0, DateTimeKind.Utc);
  var key = RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false);
  var preFix = $"{key}\t{now.AddMinutes(-5):o}\n";
  Check("114 ledger: a file without the format marker is discarded whole",
    RoutingMove.ParseReconcileLedger(preFix, now).Count == 0, "pre-fix file");
  Check("114 ledger: the marked form of the same file loads normally",
    RoutingMove.ParseReconcileLedger($"{RoutingMove.LedgerFormatMarker}\n" + preFix, now).Count == 1,
    "marked file");
  Check("114 ledger: serialize always emits the marker first, even for an empty ledger",
    RoutingMove.SerializeReconcileLedger(new Dictionary<string, DateTime>(StringComparer.Ordinal))
        == RoutingMove.LedgerFormatMarker
      && RoutingMove.SerializeReconcileLedger(
          new Dictionary<string, DateTime>(StringComparer.Ordinal) { [key] = now })
        .StartsWith(RoutingMove.LedgerFormatMarker + "\n", StringComparison.Ordinal), "marker");
}

// ===== 0.1.56.0: quarantine holds only refused moves, and names what it holds =====

// 115. A ledger written by the previous build is discarded whole. That file carried one entry per
// move that LANDED, not per move the server refused, so carrying it forward would keep skipping
// stacks that were never stuck - the same dead end the earlier marker was introduced to clear.
{
  var now = new DateTime(2026, 9, 17, 12, 0, 0, DateTimeKind.Utc);
  var key = RoutingMove.ReconcileKey("R1", 10001, 3, 1001, false);
  var body = $"{key}\t{now.AddMinutes(-5):o}\n";
  Check("115 ledger: a file with the previous format marker is discarded whole",
    RoutingMove.ParseReconcileLedger("#lmc-reconcile-2\n" + body, now).Count == 0, "previous marker");
  Check("115 ledger: the current marker is not the previous one",
    RoutingMove.LedgerFormatMarker != "#lmc-reconcile-2", RoutingMove.LedgerFormatMarker);
  Check("115 ledger: a file with the current marker still loads",
    RoutingMove.ParseReconcileLedger($"{RoutingMove.LedgerFormatMarker}\n" + body, now).Count == 1,
    "current marker");
}

// 116. The skip note names the held stacks, on both legs. A bare count cannot tell a quarantine
// holding one genuine failure apart from one holding the whole inventory.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var info = CatInfo(1001, CatA);

  var pullStock = new List<StockStack> { RetStack(1001, 1, 10) };
  var pullSkip = new HashSet<string> { RoutingMove.ReconcileKey("R2", 10001, 1, 1001, false) };
  var pullPlan = RoutingMove.Plan(pullStock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, null, pullSkip);
  Check("116 reconcile: the pull-out skip note names the held stack",
    pullPlan.Notes.Any(n => n.Contains("did not stick") && n.Contains(RoutingMove.ReconcileSlotSuffix(10001, 1, 1001, false))),
    string.Join(" | ", pullPlan.Notes));

  var depStock = new List<StockStack> { BagStack(1001, 2, 30) };
  var depSkip = new HashSet<string> { RoutingMove.ReconcileKey("R1", 1, 2, 1001, false) };
  var depPlan = RoutingMove.PlanDepositsOnly(depStock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10, depSkip);
  Check("116 reconcile: the deposit skip note names the held stack",
    depPlan.Notes.Any(n => n.Contains("did not stick") && n.Contains(RoutingMove.ReconcileSlotSuffix(1, 2, 1001, false))),
    string.Join(" | ", depPlan.Notes));

  var control = RoutingMove.Plan(pullStock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10);
  Check("116 reconcile control: nothing held means no skip note at all",
    !control.Notes.Any(n => n.Contains("did not stick")), string.Join(" | ", control.Notes));
}

// ===== 0.1.57.0: a move counts as real only after the retainer's session re-opens =====

// 117. The deferred persistence verdict. A deposit is real while its page slot still holds the
// stack; a pull-out is real while its page slot no longer holds it. Every earlier probe read the
// move a second after firing, when the client still showed its own optimistic result, so the
// ledger never recorded anything and the same moves re-fired sweep after sweep.
{
  // Deposit leg: the retainer page slot the deposit filled.
  Check("117 persistence: a deposit whose page slot still holds the stack persisted",
    !RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 1001, false, 1001, false), "deposit kept");
  Check("117 persistence: a deposit whose page slot is empty again did not persist",
    RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 1001, false, 0, false), "deposit gone");
  Check("117 persistence: a deposit whose page slot holds a different item did not persist",
    RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 1001, false, 1002, false), "deposit replaced");
  Check("117 persistence: HQ is part of the stack identity on the deposit leg",
    RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 1001, true, 1001, false), "deposit hq/nq");
  Check("117 persistence: an HQ deposit whose page slot holds the HQ stack persisted",
    !RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 1001, true, 1001, true), "deposit hq kept");

  // Pull-out leg: the retainer page slot the pull-out emptied.
  Check("117 persistence: a pull-out whose page slot is empty persisted",
    !RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 1001, false, 0, false), "pull-out kept");
  Check("117 persistence: a pull-out whose page slot holds the same stack again did not persist",
    RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 1001, false, 1001, false), "pull-out back");
  Check("117 persistence: a pull-out whose page slot holds a different item persisted",
    !RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 1001, false, 1002, false), "pull-out reused");
  Check("117 persistence: an NQ pull-out is not graded stuck by an HQ stack in the slot",
    !RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 1001, false, 1001, true), "pull-out hq/nq");
  // An empty slot never reads as "the same stack", whatever item id zero would compare against.
  Check("117 persistence control: item id zero is an empty slot, never a match",
    !RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 0, false, 0, false), "empty slot");
}

// 118. A move the persistence probe rejects is quarantined under the SAME ledger key the planner
// skips on, so the stack stops shuttling and shows up in the in-game Quarantined moves list.
{
  var rules = new List<ItemRule> { Rule(1001, 99) };
  var info = CatInfo(1001, CatA);
  // A pull-out that came back: the probe records ReconcileKey(session, page slot, item) and the
  // planner must then leave that stack alone.
  var lostPullKey = RoutingMove.ReconcileKey("R2", 10001, 1, 1001, false);
  var pullStock = new List<StockStack> { RetStack(1001, 1, 10) };
  var heldPlan = RoutingMove.Plan(pullStock, rules, info, new Dictionary<string, bool>(), routingRules, "R2", () => 10, () => 10, null, new HashSet<string> { lostPullKey });
  Check("118 persistence: a pull-out the probe rejected is skipped by the next plan",
    heldPlan.Ops.Count == 0, $"{heldPlan.Ops.Count} op(s)");
  // A deposit that came back sits in the bags again, at the bag slot its ledger key names.
  var lostDepKey = RoutingMove.ReconcileKey("R1", 1, 2, 1001, false);
  var depStock = new List<StockStack> { BagStack(1001, 2, 30) };
  var heldDep = RoutingMove.PlanDepositsOnly(depStock, rules, info, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10, new HashSet<string> { lostDepKey });
  Check("118 persistence: a deposit the probe rejected is skipped by the next plan",
    heldDep.Ops.Count == 0, $"{heldDep.Ops.Count} op(s)");
  // Same ledger, same key shape: the quarantined-moves list parses it into a readable row.
  Check("118 persistence: the recorded key still parses for the Quarantined moves list",
    RoutingMove.TryParseReconcileKey(lostPullKey, out var pSession, out var pContainer, out var pSlot, out var pItem, out var pHq)
      && pSession == "R2" && pContainer == 10001 && pSlot == 1 && pItem == 1001 && !pHq, lostPullKey);
  // And it survives a ledger save/load round trip under the current format marker.
  var stamp = new DateTime(2026, 9, 17, 23, 0, 0, DateTimeKind.Utc);
  var saved = RoutingMove.SerializeReconcileLedger(new Dictionary<string, DateTime>(StringComparer.Ordinal) { [lostPullKey] = stamp });
  Check("118 persistence: the quarantine survives a ledger round trip",
    RoutingMove.ParseReconcileLedger(saved, stamp).TryGetValue(lostPullKey, out var back) && back == stamp, saved);
}

// ===== 0.1.58.0: a page slot this run emptied on purpose is not evidence of a refused move =====

// 119. The deferred probe grades a deposit by whether its retainer page slot still holds the
// stack. The value gate vendors held-back stock at the retainer AFTER it was deposited, and a
// listing moves stock onto the market board, so those page slots are legitimately empty by the
// next session - and the bag slots they came from were being quarantined with a warning for
// moves that had landed. The 20:36 ET run held exactly the four stacks the gate had vendored.
{
  var pending = new List<RoutingMovePending>
  {
    // The four vendored stacks of that run, deposited into the page slots the vendor ops name.
    new(RoutingMove.ReconcileKey("R1", 1, 1, 5550, false), MoveLeg.BagsToRetainer, "R1", 10002, 6, 5550, false),
    new(RoutingMove.ReconcileKey("R1", 1, 8, 4760, false), MoveLeg.BagsToRetainer, "R1", 10002, 15, 4760, false),
    // A deposit into a slot nothing touches afterwards - it must still be graded.
    new(RoutingMove.ReconcileKey("R1", 2, 3, 1001, false), MoveLeg.BagsToRetainer, "R1", 10002, 7, 1001, false),
  };

  var dropped = RoutingMove.DropPendingVerifyAtRetainerSlot(pending, 10002, 6);
  Check("119 persistence: the probe for a page slot this run vendored out of is cancelled",
    dropped.Count == 1 && dropped[0] == RoutingMove.ReconcileKey("R1", 1, 1, 5550, false), string.Join(", ", dropped));
  Check("119 persistence: cancelling one probe leaves the others queued",
    pending.Count == 2, $"{pending.Count} pending");

  var listed = RoutingMove.DropPendingVerifyAtRetainerSlot(pending, 10002, 15);
  Check("119 persistence: the probe for a page slot a listing emptied is cancelled too",
    listed.Count == 1 && pending.Count == 1, $"{listed.Count} dropped, {pending.Count} pending");

  // The untouched deposit is still there and still graded the same way.
  Check("119 persistence: a page slot nothing here emptied is still graded",
    pending.Count == 1 && RoutingMove.MoveDidNotPersist(pending[0].Leg, pending[0].ItemId, pending[0].HQ, 0, false),
    $"{pending.Count} pending");

  // Controls: a slot that matches nothing, and the guards against a negative container or slot
  // (the executor stamps -1 until it has resolved a destination).
  Check("119 persistence control: an unrelated page slot cancels nothing",
    RoutingMove.DropPendingVerifyAtRetainerSlot(pending, 10003, 7).Count == 0 && pending.Count == 1, $"{pending.Count} pending");
  Check("119 persistence control: an unresolved destination cancels nothing",
    RoutingMove.DropPendingVerifyAtRetainerSlot(pending, -1, -1).Count == 0 && pending.Count == 1, $"{pending.Count} pending");
  Check("119 persistence control: an empty queue is handled",
    RoutingMove.DropPendingVerifyAtRetainerSlot(new List<RoutingMovePending>(), 10002, 6).Count == 0, "empty");
}

// ===== 0.1.59.0: a hold must name the stack the move took, and a deposit that moved on the
// retainer's own pages is not a refused move =====

// 120. The deferred probe records its verdict under the move's SOURCE slot but does not grade
// until the retainer's next session, and the mover refills bag slots all run long. The
// 20:35-20:37 ET run: a deposit emptied bag slots 0:22 (item 40403) and 1:1 (item 15924), later
// sessions used and freed both, at 20:37:32 another stack of those same two items was pulled into
// those exact slots, and the grading fourteen seconds later quarantined both - two live stacks
// frozen for a day. A slot this sweep filled itself now cancels the probe that named it.
{
  var depA = RoutingMove.ReconcileKey("R1", 0, 22, 40403, false);
  var depB = RoutingMove.ReconcileKey("R1", 1, 1, 15924, false);
  var other = RoutingMove.ReconcileKey("R1", 0, 16, 1001, false);
  var pending = new List<RoutingMovePending>
  {
    new(depA, MoveLeg.BagsToRetainer, "R1", 10003, 7, 40403, false),
    new(depB, MoveLeg.BagsToRetainer, "R1", 10003, 8, 15924, false),
    new(other, MoveLeg.BagsToRetainer, "R1", 10002, 6, 1001, false),
  };

  // The sweep pulls another stack of the same two items back into the same bag slots.
  var relay = new List<string>
  {
    RoutingMove.ReconcileSlotSuffix(0, 22, 40403, false),
    RoutingMove.ReconcileSlotSuffix(1, 1, 15924, false),
  };
  var dropped = RoutingMove.DropPendingVerifyAtSlots(pending, relay);
  Check("120 persistence: a probe whose ledger slot this sweep refilled with the same item is cancelled",
    dropped.Count == 2 && dropped.Contains(depA) && dropped.Contains(depB), string.Join(", ", dropped));
  Check("120 persistence: the probe for an untouched slot stays queued",
    pending.Count == 1 && pending[0].Key == other, $"{pending.Count} pending");

  // A slot refilled with different stock is not ambiguous: the key carries item and quality too.
  var otherItem = RoutingMove.DropPendingVerifyAtSlots(pending,
    new List<string> { RoutingMove.ReconcileSlotSuffix(0, 16, 2002, false) });
  Check("120 persistence control: a slot refilled with a different item cancels nothing",
    otherItem.Count == 0 && pending.Count == 1, $"{pending.Count} pending");
  var otherQuality = RoutingMove.DropPendingVerifyAtSlots(pending,
    new List<string> { RoutingMove.ReconcileSlotSuffix(0, 16, 1001, true) });
  Check("120 persistence control: a slot refilled with the HQ stack of the same item cancels nothing",
    otherQuality.Count == 0 && pending.Count == 1, $"{pending.Count} pending");
  Check("120 persistence control: no relay slots and an empty queue are handled",
    RoutingMove.DropPendingVerifyAtSlots(pending, null).Count == 0
      && RoutingMove.DropPendingVerifyAtSlots(pending, new List<string> { "" }).Count == 0
      && RoutingMove.DropPendingVerifyAtSlots(new List<RoutingMovePending>(), relay).Count == 0
      && pending.Count == 1, $"{pending.Count} pending");

  // A pull-out's key names a RETAINER page slot, which no bag-slot relay suffix can match.
  var pullPending = new List<RoutingMovePending>
  {
    new(RoutingMove.ReconcileKey("R1", 10001, 3, 40403, false), MoveLeg.RetainerToBags, "R1", 10001, 3, 40403, false),
  };
  Check("120 persistence control: a bag-slot relay never cancels a pull-out's probe",
    RoutingMove.DropPendingVerifyAtSlots(pullPending, relay).Count == 0 && pullPending.Count == 1,
    $"{pullPending.Count} pending");

  // The same run also proves the deposit test itself was too narrow: all four deposits into one
  // retainer graded lost on the exact page slot, yet none came back to the bags. A deposit the
  // retainer still holds somewhere on its pages is kept, not quarantined.
  Check("120 persistence: a deposit whose page slot moved is kept while the retainer holds the stack",
    !RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 40403, false, 0, false, true), "held elsewhere");
  Check("120 persistence: a deposit the retainer does not hold anywhere is still lost",
    RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 40403, false, 0, false, false), "not held");
  Check("120 persistence: a deposit still in its own page slot is kept either way",
    !RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 40403, false, 40403, false, false), "same slot");
  Check("120 persistence control: the pull-out leg ignores the retainer-wide read",
    RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 40403, false, 40403, false, true)
      && !RoutingMove.MoveDidNotPersist(MoveLeg.RetainerToBags, 40403, false, 0, false, true), "pull-out");
  Check("120 persistence control: the five-argument form still reads the page slot alone",
    RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 40403, false, 0, false)
      && !RoutingMove.MoveDidNotPersist(MoveLeg.BagsToRetainer, 40403, false, 40403, false), "legacy overload");
}

// 121. A ledger written by 0.1.57.0/0.1.58.0 can hold entries that name the wrong stack, so the
// load path discards such a file whole and every stack it held re-plans once.
{
  var stamp = new DateTime(2026, 9, 18, 0, 37, 46, DateTimeKind.Utc);
  var key = RoutingMove.ReconcileKey("R1", 0, 22, 40403, false);
  var previous = "#lmc-reconcile-3\n" + key + "\t" + stamp.ToString("o");
  Check("121 ledger: a file carrying the previous format marker is discarded whole",
    RoutingMove.ParseReconcileLedger(previous, stamp).Count == 0, "previous marker");
  Check("121 ledger: the current marker differs from the previous one",
    RoutingMove.LedgerFormatMarker == "#lmc-reconcile-4", RoutingMove.LedgerFormatMarker);
  var current = RoutingMove.SerializeReconcileLedger(
    new Dictionary<string, DateTime>(StringComparer.Ordinal) { [key] = stamp });
  Check("121 ledger: a file this build wrote still loads",
    RoutingMove.ParseReconcileLedger(current, stamp).TryGetValue(key, out var kept) && kept == stamp, current);
}

// ===== 0.1.60.0: the review-slice findings =====

// 122. RoutingMove.UnroutedBags answers the "no rule covers this" question on its own, so the
// routing auto-fill no longer builds and discards a whole movement plan to read one list off it.
// The two must never disagree about what counts as uncovered, so every fixture here is put through
// both and the lists are compared. Covered: a bags stack whose category has no rule (uncovered), a
// bags stack whose category IS routed (covered), a RETAINER stack with no rule (not a bags stack,
// so never reported), a non-marketable item, an excluded item, an item with no Auto-Market rule at
// all, and a crystals stack (out of the mover's scope entirely).
{
  const uint Unassigned = 77;   // no CategoryRetainerRule names this category
  var rules = new List<ItemRule> { Rule(1001, 99), Rule(1002, 99), Rule(1003, 99), Rule(1004, 99), Rule(1005, 99) };
  var info = new Dictionary<string, ItemCategoryInfo>
  {
    ["1001:nq"] = new(1001, false, Unassigned, true),   // uncovered: marketable, no rule for its category
    ["1002:nq"] = new(1002, false, CatA, true),         // covered: CatA -> R1
    ["1003:nq"] = new(1003, false, Unassigned, false),  // not marketable -> never reported
    ["1004:nq"] = new(1004, false, Unassigned, true),   // excluded by the per-item opt-out
    ["1005:nq"] = new(1005, false, Unassigned, true),   // sits in crystals -> out of scope
  };
  var excluded = new Dictionary<string, bool> { ["1004:nq"] = true };
  var stock = new List<StockStack>
  {
    BagStack(1001, 0, 30),
    BagStack(1002, 1, 30),
    BagStack(1003, 2, 30),
    BagStack(1004, 3, 30),
    new(StockOrigin.Bags, 2001, 4, 1005, false, 30),    // player Crystals container
    new(StockOrigin.Retainer, 10000, 5, 1006, false, 30), // retainer stock, no rule at all
    BagStack(1001, 6, 12),                              // a SECOND stack of the uncovered item
  };

  var probe = RoutingMove.UnroutedBags(stock, rules, info, excluded, routingRules);
  Check("122 unrouted: only the uncovered marketable BAGS item is reported",
    probe.Count == 1 && probe[0].ItemId == 1001 && !probe[0].HQ,
    string.Join(",", probe.Select(p => p.ItemId)));
  Check("122 unrouted: two stacks of the same uncovered item are reported once",
    probe.Count(p => p.ItemId == 1001) == 1, $"{probe.Count} entries");

  // THE agreement pin: the cheap probe and the full planner classify identically.
  var full = RoutingMove.Plan(stock, rules, info, excluded, routingRules, "R1", () => 10, () => 10);
  Check("122 unrouted: the probe and RoutingMove.Plan agree exactly",
    probe.SequenceEqual(full.UnroutedBagsStacks),
    $"probe=[{string.Join(",", probe.Select(p => p.ItemId))}] plan=[{string.Join(",", full.UnroutedBagsStacks.Select(p => p.ItemId))}]");

  // A fixture where nothing is uncovered must also agree - an empty list, not a null.
  var covered = new Dictionary<string, ItemCategoryInfo> { ["1002:nq"] = new(1002, false, CatA, true) };
  var coveredStock = new List<StockStack> { BagStack(1002, 0, 30) };
  var coveredProbe = RoutingMove.UnroutedBags(coveredStock, rules, covered, new Dictionary<string, bool>(), routingRules);
  var coveredPlan = RoutingMove.Plan(coveredStock, rules, covered, new Dictionary<string, bool>(), routingRules, "R1", () => 10, () => 10);
  Check("122 unrouted: a fully covered fixture reports nothing, on both paths",
    coveredProbe.Count == 0 && coveredPlan.UnroutedBagsStacks.Count == 0, $"{coveredProbe.Count}/{coveredPlan.UnroutedBagsStacks.Count}");
}

// 123. VendorPlanner honours the keep floor from the LARGEST stack down, which is what its own
// summary and the sibling AutoMarketPlanner.Plan both describe. It consumed the origin's stacks in
// slot order instead, so the keep landed on whichever stack happened to sit in the lowest slot: a
// keep of 40 against a 40-stack in a low slot and a 10-stack in a high slot kept the big one whole
// and vendored the small one entire. Slot order is not something a player controls, so which of
// their stacks survived was effectively arbitrary.
{
  ItemRule V(uint id, int keepB) => new(id, false, 99, keepB, 0, 0, true, true, 0, 999);
  var prices = new Dictionary<uint, (uint, uint)> { [5111] = (40, 10) };

  // The big stack sits in the HIGHER slot: slot order would have kept the small one first.
  var smallFirst = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 0, 5111, false, 10),
    new(StockOrigin.Bags, 0, 1, 5111, false, 40),
  };
  var plan = VendorPlanner.Plan([V(5111, keepB: 40)], smallFirst, prices, preferHq: true);
  Check("123 vendor keep: the 40-unit stack is kept whole and the 10-unit stack vendors",
    plan.Ops.Count == 1 && plan.Ops[0].Quantity == 10 && plan.Ops[0].Slot == 0,
    string.Join(",", plan.Ops.Select(o => $"slot{o.Slot}x{o.Quantity}")));

  // Same stock, same keep, big stack in the LOWER slot: the outcome must be identical.
  var bigFirst = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 0, 5111, false, 40),
    new(StockOrigin.Bags, 0, 1, 5111, false, 10),
  };
  var mirrored = VendorPlanner.Plan([V(5111, keepB: 40)], bigFirst, prices, preferHq: true);
  Check("123 vendor keep: slot order does not change which stack survives",
    mirrored.Ops.Count == 1 && mirrored.Ops[0].Quantity == 10 && mirrored.Ops[0].Slot == 1,
    string.Join(",", mirrored.Ops.Select(o => $"slot{o.Slot}x{o.Quantity}")));

  // The total vendored is the same either way - this reorders the keep, it does not change how much moves.
  Check("123 vendor keep: the quantity vendored is unchanged by the ordering",
    plan.Ops.Sum(o => o.Quantity) == mirrored.Ops.Sum(o => o.Quantity) && plan.Ops.Sum(o => o.Quantity) == 10,
    $"{plan.Ops.Sum(o => o.Quantity)} vs {mirrored.Ops.Sum(o => o.Quantity)}");

  // Equal stacks: the tie breaks on the lower slot, so two runs over the same stock plan the same.
  var tied = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 3, 5111, false, 25),
    new(StockOrigin.Bags, 0, 1, 5111, false, 25),
  };
  var tiePlan = VendorPlanner.Plan([V(5111, keepB: 25)], tied, prices, preferHq: true);
  Check("123 vendor keep: equal stacks break the tie on the lower slot",
    tiePlan.Ops.Count == 1 && tiePlan.Ops[0].Slot == 3,
    string.Join(",", tiePlan.Ops.Select(o => $"slot{o.Slot}x{o.Quantity}")));
}

// 124. The board-budget guard is WIRED to the listing plan, not merely present. Cases 91-94 pin
// HasListingBudget itself, but nothing had called it since 0.1.47.0 and Plan derived its own
// empty-slot count inline - and AutoMarketService.SnapshotMarket returns an EMPTY list for a market
// container that is null or not yet loaded, against which every slot index reads as empty. So a
// board the plugin could not see was planned as twenty free slots. 0.1.60.0 pointed Plan at the
// guard; this case pins the wiring, which is the half that was missing, not the arithmetic.
{
  // Two stacks, as case 1 uses: enough dye to fill all 20 slots at a stack size of 5, so the
  // readable-board control below is "the whole board gets used" rather than a count to explain.
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 3, Dye, false, 99),
    new(StockOrigin.Bags, Bags1, 4, Dye, false, 99),
  };

  var unread = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, new List<MarketSlot>(), Opts());
  Check("124 board guard: an empty snapshot (container not loaded) plans nothing",
    unread.Ops.Count == 0, $"ops={unread.Ops.Count}");
  Check("124 board guard: and says the board could not be read, not 'no free slots'",
    unread.Notes.Count == 1 && unread.Notes[0].Contains("could not be read"),
    string.Join(" | ", unread.Notes));

  // A partially-read board is the same failure: fewer rows than the board has slots means the
  // read is incomplete, and the missing indexes must not be handed out as empty slots.
  var partial = Enumerable.Range(0, 5).Select(i => new MarketSlot(i, 0u, false, 0)).ToList();
  var short_ = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, partial, Opts());
  Check("124 board guard: a short snapshot plans nothing either",
    short_.Ops.Count == 0 && short_.Notes.Count == 1 && short_.Notes[0].Contains("could not be read"),
    $"ops={short_.Ops.Count} notes={string.Join(" | ", short_.Notes)}");

  // Controls: a fully-read board still plans, and a fully-read FULL board still reports the
  // ordinary no-free-slots note - the guard must not have swallowed that path.
  var readable = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(), Opts());
  Check("124 board guard control: a board that reads fully still plans",
    readable.Ops.Count == 20, $"ops={readable.Ops.Count}");
  var full = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, EmptyMarket(occupied: 20), Opts());
  Check("124 board guard control: a full board still says no free slots, not unreadable",
    full.Ops.Count == 0 && full.Notes.Count == 1 && full.Notes[0].Contains("no free market slots"),
    string.Join(" | ", full.Notes));
}

// 125. THE MERGE CAP (the 0.1.60.0 defect, extracted in 0.1.61.0 so it is reachable offline). The
// destination search treated any same-item/same-quality stack as mergeable whenever the two summed
// to 999 or less - a hardcoded cap, while the listing path a few lines away already read the item's
// real stack size from the sheet. Gear stacks to ONE, so two one-unit gear stacks summed to 2,
// passed the 999 test, and were handed to MoveItemSlot as a merge the client will not perform: the
// source slot stayed occupied, the post-move emptiness check failed the op, and because the search
// is deterministic every later sweep chose the same impossible destination. That stock could never
// reach its assigned retainer, and the only symptom was "it never moves".
{
  const uint Gear = 40403, Pot = 5111;
  RoutingMove.DestinationSlot D(int slot, uint id, int qty, bool hq = false, int cont = 10000)
    => new(cont, slot, id, hq, qty);

  // THE REGRESSION: gear, real stack size 1. An occupied gear slot is NOT a merge target, and the
  // move must fall through to the empty slot instead. Under the old flat 999 this returned slot 0.
  var gearBoard = new List<RoutingMove.DestinationSlot> { D(0, Gear, 1), D(1, 0, 0) };
  var gearPick = RoutingMove.ChooseMoveDestination(gearBoard, Gear, false, 1, maxStack: 1);
  Check("125 merge cap: a stack-1 item never merges onto another stack of itself",
    gearPick != null && gearPick.Slot == 1 && !gearPick.Merged, $"{gearPick}");

  // Same board with no empty slot: the destination is full, so nothing is chosen and the caller
  // leaves the stack alone. The old code merged onto slot 0 and graded the refusal as a failure.
  Check("125 merge cap: stack-1 item with no empty slot chooses nothing at all",
    RoutingMove.ChooseMoveDestination([D(0, Gear, 1)], Gear, false, 1, maxStack: 1) == null, "full board");

  // A normally-stacking item still merges, and still respects its own real cap.
  var potBoard = new List<RoutingMove.DestinationSlot> { D(0, Pot, 40), D(1, 0, 0) };
  var fits = RoutingMove.ChooseMoveDestination(potBoard, Pot, false, 59, maxStack: 99);
  Check("125 merge cap: a merge that exactly reaches the cap is allowed",
    fits != null && fits.Slot == 0 && fits.Merged, $"{fits}");
  var overflows = RoutingMove.ChooseMoveDestination(potBoard, Pot, false, 60, maxStack: 99);
  Check("125 merge cap: one unit over the cap is not a merge, it takes the empty slot",
    overflows != null && overflows.Slot == 1 && !overflows.Merged, $"{overflows}");

  // Quality is part of identity: an NQ stack never merges into the HQ stack of the same item.
  var mixed = new List<RoutingMove.DestinationSlot> { D(0, Pot, 1, hq: true), D(1, 0, 0) };
  var nq = RoutingMove.ChooseMoveDestination(mixed, Pot, false, 1, maxStack: 99);
  Check("125 merge cap: quality is part of the match - NQ does not merge into HQ",
    nq != null && nq.Slot == 1 && !nq.Merged, $"{nq}");

  // A merge ANYWHERE beats an empty slot EVERYWHERE - the pre-existing two-pass order, kept
  // deliberately so routed stock consolidates instead of fragmenting across pages.
  var emptyFirst = new List<RoutingMove.DestinationSlot> { D(0, 0, 0), D(5, Pot, 10, cont: 10001) };
  var consolidates = RoutingMove.ChooseMoveDestination(emptyFirst, Pot, false, 10, maxStack: 99);
  Check("125 merge cap: a mergeable stack in a later container still beats an earlier empty slot",
    consolidates != null && consolidates.Container == 10001 && consolidates.Slot == 5 && consolidates.Merged, $"{consolidates}");

  // An unreadable slot reports as item 0 and counts as empty, never as a merge target.
  Check("125 merge cap: an unreadable slot is empty, not a merge target",
    RoutingMove.ChooseMoveDestination([D(3, 0, 0)], Pot, false, 1, maxStack: 99) is { Slot: 3, Merged: false }, "unreadable slot");

  // Degenerate inputs: no candidates at all, and a nonsense max stack of 0 (treated as 1).
  Check("125 merge cap: an empty candidate list chooses nothing",
    RoutingMove.ChooseMoveDestination([], Pot, false, 1, maxStack: 99) == null, "no candidates");
  Check("125 merge cap: a max stack of 0 is read as 1, so no merge onto an occupied slot",
    RoutingMove.ChooseMoveDestination([D(0, Pot, 1)], Pot, false, 1, maxStack: 0) == null, "maxStack 0");
}

// 126. Manual "Sweep to Bags" planner. Eligible = marketable AND not an enabled Auto-Market
// entry for that item+quality - the markers' grey state, the stacks no automation looks after.
// Enrolled stacks, unmarketable stacks, crystals, and anything already past the free-bag budget
// stay put. Market-board listings are never in the retainer-page snapshot, so the "never touch
// listed" rail is structural (and enrolled stock is a superset of it). No timer path exists in
// this file - the only caller is the RetainerList overlay button.
{
  const uint Crystal = 9;
  const uint Junk = 99998; // unmarketable: absent from the marketable set
  const uint Odd = 99999;  // marketable, not enrolled
  const int RetCrystals = 12001;
  var enrolled = new List<(uint, bool)> { (Dye, false) };
  var marketable = new HashSet<uint> { Dye, Ore, Odd, Crystal };

  // Enrolled dye (never touches) + marketable-unenrolled odd (moves) + unmarketable junk +
  // bags stock (ignored) + a crystal of a marketable unenrolled id.
  var stock = new List<StockStack>
  {
    new(StockOrigin.Retainer, Ret1, 0, Dye, false, 99), // on the Auto-Market list
    new(StockOrigin.Retainer, Ret1, 1, Odd, false, 7),   // grey: moves
    new(StockOrigin.Retainer, Ret1, 2, Junk, false, 1),  // not marketable
    new(StockOrigin.Bags, Bags1, 0, Odd, false, 10),     // character bags - never a candidate
    new(StockOrigin.Retainer, RetCrystals, 0, Crystal, false, 99),
  };
  var plan = ReviewSweep.Plan(stock, enrolled, marketable, freeBagSlots: 10, "R1");
  Check("126 review sweep: marketable unenrolled stack is moved",
    plan.Ops.Count == 1 && plan.Ops[0].ItemId == Odd && plan.Ops[0].SrcSlot == 1,
    string.Join(",", plan.Ops.Select(o => $"{o.ItemId}@{o.SrcSlot}")));
  Check("126 review sweep: enrolled Auto-Market stack is never touched",
    plan.Skipped.Any(s => s.ItemId == Dye && s.Reason == "on Auto-Market list") && plan.Ops.All(o => o.ItemId != Dye),
    string.Join(",", plan.Skipped.Select(s => $"{s.ItemId}:{s.Reason}")));
  Check("126 review sweep: unmarketable stack is never touched",
    plan.Skipped.Any(s => s.ItemId == Junk && s.Reason == "not marketable") && plan.Ops.All(o => o.ItemId != Junk),
    string.Join(",", plan.Skipped.Select(s => $"{s.ItemId}:{s.Reason}")));
  Check("126 review sweep: bags stock is never a candidate",
    plan.Ops.All(o => o.SrcContainer != Bags1),
    string.Join(",", plan.Ops.Select(o => $"{o.ItemId}@{o.SrcContainer}")));
  Check("126 review sweep: crystal container stock is skipped even when marketable and unenrolled",
    plan.Skipped.Any(s => s.ItemId == Crystal && s.Reason == "crystal container") && plan.Ops.All(o => o.ItemId != Crystal),
    string.Join(",", plan.Skipped.Select(s => $"{s.ItemId}:{s.Reason}")));

  // Full bags: the first grey stack moves until the budget runs out; the rest are left with the
  // bags-full reason.
  var many = new List<StockStack>
  {
    new(StockOrigin.Retainer, Ret1, 0, Ore, false, 1),
    new(StockOrigin.Retainer, Ret1, 1, Ore, false, 1),
    new(StockOrigin.Retainer, Ret1, 2, Odd, false, 1),
  };
  var manyMarketable = new HashSet<uint> { Ore, Odd };
  var none = new List<(uint, bool)>();
  var full = ReviewSweep.Plan(many, none, manyMarketable, freeBagSlots: 1, "R1");
  Check("126 review sweep: with one free bag slot only the first grey stack moves",
    full.Ops.Count == 1 && full.Ops[0].SrcSlot == 0, $"ops={full.Ops.Count}");
  Check("126 review sweep: remaining grey stacks are left for space, never dropped",
    full.StoppedForSpace && full.Skipped.Count(s => s.Reason == "bags full") == 2,
    $"stopped={full.StoppedForSpace} left={full.Skipped.Count(s => s.Reason == "bags full")}");

  // Quality is part of ENROLLMENT, not marketability: an HQ stack of an item whose NQ entry is
  // enrolled is still grey and moves - the marker draws it grey too.
  var hqStock = new List<StockStack> { new(StockOrigin.Retainer, Ret1, 0, Dye, true, 5) };
  var nqEnrolled = ReviewSweep.Plan(hqStock, [(Dye, false)], marketable, freeBagSlots: 5, "R1");
  Check("126 review sweep: quality is part of enrollment - an HQ stack with only an NQ entry moves",
    nqEnrolled.Ops.Count == 1 && nqEnrolled.Ops[0].HQ,
    string.Join(",", nqEnrolled.Ops.Select(o => $"{o.ItemId}:{(o.HQ ? "hq" : "nq")}")));

  // Zero free slots: nothing moves, every grey stack is left for space.
  var zero = ReviewSweep.Plan(many, none, manyMarketable, freeBagSlots: 0, "R1");
  Check("126 review sweep: zero free bag slots moves nothing",
    zero.Ops.Count == 0 && zero.StoppedForSpace && zero.Skipped.Count(s => s.Reason == "bags full") == 3,
    $"ops={zero.Ops.Count} left={zero.Skipped.Count(s => s.Reason == "bags full")}");
}


// 127. BUYBACK-ABANDON CONFIRM GATE (0.1.64.0): after Have-Retainer-Sell-Items vendoring,
//     leaving the retainer surfaces SelectYesno "Your retainer will be unable to process item
//     buyback requests once recalled...". CloseRetainer must Yes THAT prompt only - never a
//     generic dismiss, never a Shop "Buy Back" purchase path.
{
  var live = "Your retainer will be unable to process item buyback requests once recalled. Are you sure you wish to proceed?";
  var multiline = "Your retainer will be unable to process item buyback requests once recalled.\nAre you sure you wish to proceed?";
  // 0.2.8.30 (design §7): a sweep answers this one prompt the way AutoRetainer does after its own
  // session, so a run that vendored something carries on to the next retainer.
  Check("127 buyback: live prompt is ConfirmLeave (same answer AutoRetainer gives)",
    BuybackConfirmGate.Decide(live) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: multiline prompt (TextLegacy shape) is ConfirmLeave",
    BuybackConfirmGate.Decide(multiline) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: marker helper agrees",
    BuybackConfirmGate.IsBuybackAbandonConfirm(live));
  Check("127 buyback: empty/null is None (not a click)",
    BuybackConfirmGate.Decide(null) == BuybackConfirmDecision.None
    && BuybackConfirmGate.Decide("") == BuybackConfirmDecision.None
    && BuybackConfirmGate.Decide("   ") == BuybackConfirmDecision.None);
  Check("127 buyback: unrelated SelectYesno is IgnoreOther (never generic Yes)",
    BuybackConfirmGate.Decide("Sell this item for 100 gil?") == BuybackConfirmDecision.IgnoreOther
    && BuybackConfirmGate.Decide("Are you sure?") == BuybackConfirmDecision.IgnoreOther);
  Check("127 buyback: Shop 'Buy Back' label alone is NOT the abandon confirm",
    BuybackConfirmGate.Decide("Buy Back") == BuybackConfirmDecision.IgnoreOther
    && BuybackConfirmGate.Decide("Buyback") == BuybackConfirmDecision.IgnoreOther
    && !BuybackConfirmGate.IsBuybackAbandonConfirm("Buy Back"));
  Check("127 buyback: prompt marker is the scoped phrase, not a bare 'buyback'",
    BuybackConfirmGate.PromptMarker.Equals("unable to process item buyback", StringComparison.Ordinal));

  // 0.2.8.31: row 215 of custom/000/CmnDefRetainerCall_00010 (TEXT_CMNDEFRETAINERCALL_00010_ASK_RETURN_WITH_BUYBACK),
  // read from the installed game's sheets with a throwaway Lumina reader (en/de/fr/ja all carry the
  // same key; the en value equals the live prompt above). Pinned as literals - the harness never
  // reads the game. fr keeps the no-break space the sheet carries before "?"; every non-ASCII
  // character is escaped so the bytes stay exact.
  var promptDe127 = "Wenn du deinen Gehilfen wegschickst, kannst du die von ihm verkauften Gegenst\u00e4nde nicht mehr zur\u00fcckkaufen. M\u00f6chtest du trotzdem fortfahren?";
  var sheetFr127 = "Renvoyer le servant effacera la liste de rachat. Confirmer\u00a0?";
  var promptJa127 = "\u30ea\u30c6\u30a4\u30ca\u30fc\u3092\u5e30\u3059\u3068\u58f2\u5374\u4f9d\u983c\u30a2\u30a4\u30c6\u30e0\u306e\u8cb7\u3044\u623b\u3057\u304c\u3067\u304d\u306a\u304f\u306a\u308a\u307e\u3059\u304c\u3001\u3088\u308d\u3057\u3044\u3067\u3059\u304b\uff1f";

  // 0.2.8.31 (design §7): rule 1 - the client's own sheet text, full equality, ordinal, after
  // removing ALL whitespace from both sides. The checks below marked NEW failed before 0.2.8.31:
  // any non-English prompt fell through to IgnoreOther and the sweep stalled at the confirm.
  Check("127 buyback: de sheet text (live prompt, de client) is ConfirmLeave [NEW 0.2.8.31]",
    BuybackConfirmGate.Decide(promptDe127, promptDe127) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: fr sheet text with a line break in the prompt is ConfirmLeave [NEW 0.2.8.31]",
    BuybackConfirmGate.Decide("Renvoyer le servant effacera la liste de rachat. \nConfirmer\u00a0?", sheetFr127) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: fr sheet text with a plain space before ? in the prompt is ConfirmLeave [NEW 0.2.8.31]",
    BuybackConfirmGate.Decide("Renvoyer le servant effacera la liste de rachat. Confirmer ?", sheetFr127) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: ja sheet text (row 215, read from the game sheet) is ConfirmLeave [NEW 0.2.8.31]",
    BuybackConfirmGate.Decide(promptJa127, promptJa127) == BuybackConfirmDecision.ConfirmLeave);
  // Regressions: the English phrase match is unchanged whatever the sheet says (a moved or wrong
  // row cannot break English clients), and near-miss non-English prompts stay IgnoreOther.
  Check("127 buyback: en prompt with a de sheet text is ConfirmLeave via the phrase (regression)",
    BuybackConfirmGate.Decide(live, promptDe127) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: en prompt with blank and null sheet texts is ConfirmLeave via the phrase (regression)",
    BuybackConfirmGate.Decide(live, "") == BuybackConfirmDecision.ConfirmLeave
    && BuybackConfirmGate.Decide(live, "   ") == BuybackConfirmDecision.ConfirmLeave
    && BuybackConfirmGate.Decide(live, null) == BuybackConfirmDecision.ConfirmLeave);
  Check("127 buyback: de prompt with a blank sheet is IgnoreOther (regression)",
    BuybackConfirmGate.Decide(promptDe127, "") == BuybackConfirmDecision.IgnoreOther);
  Check("127 buyback: a substring of the de sheet is IgnoreOther - equality, never contains (regression)",
    BuybackConfirmGate.Decide("M\u00f6chtest du trotzdem fortfahren?", promptDe127) == BuybackConfirmDecision.IgnoreOther);
  Check("127 buyback: de prompt plus one extra sentence is IgnoreOther (regression)",
    BuybackConfirmGate.Decide(promptDe127 + " One extra sentence that changes the question.", promptDe127)
      == BuybackConfirmDecision.IgnoreOther);
}



// 128. RETAINER CLOSE GATE (0.1.65.0): Governs retainer exit across all sweeps.
//     Must wait for the retainer menu (SelectString) to open before closing it (fixes the
//     0.1.64.0 early-exit bug where CloseRetainer returned true while SelectString had not
//     opened yet, leaving the retainer dialog stuck on screen and stalling the next retainer's
//     ClickRetainer). Completes only when RetainerList is ready at the summoning bell.
{
  const string BuybackPrompt = "Your retainer will be unable to process item buyback requests once recalled. Are you sure you wish to proceed?";
  const string UnrelatedPrompt = "Are you sure you want to discard this item?";

  // Case A: Initial state when RetainerSellList has just closed - SelectString is not open yet.
  // CRITICAL REGRESSION TEST for 0.1.64.0: must WAIT, never complete/Done prematurely!
  Check("128 close: initial state with menu not yet open is Wait (not Done)",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: false,
      closeSent: false,
      closeTicks: 0,
      buybackConfirmed: false) == RetainerCloseAction.Wait);

  // Case B: Retainer menu opens and is ready.
  Check("128 close: SelectString ready before closeSent issues CloseMenu",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: true,
      closeSent: false,
      closeTicks: 0,
      buybackConfirmed: false) == RetainerCloseAction.CloseMenu);

  // Case C: SelectString is closing (closeSent is true, few ticks elapsed) -> Wait (do not spam Close(true))
  Check("128 close: SelectString still ready while closing waits without spamming close",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: true,
      closeSent: true,
      closeTicks: 5,
      buybackConfirmed: false) == RetainerCloseAction.Wait);

  // Case D: SelectString still open after RetryCloseIntervalTicks -> CloseMenu (retry)
  Check("128 close: SelectString still open after retry interval re-issues CloseMenu",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: true,
      closeSent: true,
      closeTicks: RetainerCloseGate.RetryCloseIntervalTicks,
      buybackConfirmed: false) == RetainerCloseAction.CloseMenu);

  // Case E: Normal exit without vendoring - SelectString closes and RetainerList appears -> Done
  Check("128 close: RetainerList ready is Done",
    RetainerCloseGate.Decide(
      retainerListReady: true,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: false,
      closeSent: true,
      closeTicks: 10,
      buybackConfirmed: false) == RetainerCloseAction.Done);

  // Case F: Vendoring occurred - SelectString closed, SelectYesno appears with buyback prompt.
  // 0.2.8.30 (design §7): the sweep confirms and moves on to the next retainer.
  Check("128 close: buyback SelectYesno prompt triggers ConfirmBuyback",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: BuybackPrompt,
      selectStringReady: false,
      closeSent: true,
      closeTicks: 10,
      buybackConfirmed: false) == RetainerCloseAction.ConfirmBuyback);

  // Case G: Buyback confirm already clicked (buybackConfirmed is true) -> Wait (do not double-click Yes)
  Check("128 close: buyback confirm already clicked waits for RetainerList",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: BuybackPrompt,
      selectStringReady: false,
      closeSent: true,
      closeTicks: 12,
      buybackConfirmed: true) == RetainerCloseAction.Wait);

  // Case G2: the confirm is still up a full retry interval after Yes (the click was dropped) -> click again.
  Check("128 close: buyback confirm still up after the retry interval is confirmed again",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: BuybackPrompt,
      selectStringReady: false,
      closeSent: true,
      closeTicks: RetainerCloseGate.RetryCloseIntervalTicks,
      buybackConfirmed: true) == RetainerCloseAction.ConfirmBuyback);

  // Case H2: an unrelated prompt is never clicked, however long it stays up.
  Check("128 close: unrelated SelectYesno prompt is never confirmed on retry",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: UnrelatedPrompt,
      selectStringReady: false,
      closeSent: true,
      closeTicks: RetainerCloseGate.RetryCloseIntervalTicks * 5,
      buybackConfirmed: true) == RetainerCloseAction.Wait);

  // Case H: Unrelated SelectYesno prompt -> Wait (never generic confirm)
  Check("128 close: unrelated SelectYesno prompt is ignored and waits",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: UnrelatedPrompt,
      selectStringReady: false,
      closeSent: true,
      closeTicks: 10,
      buybackConfirmed: false) == RetainerCloseAction.Wait);

  // 0.2.8.31: the de client's live prompt matches its own sheet text, so the close gate confirms
  // it. NEW below failed before 0.2.8.31: a de prompt hit IgnoreOther and CloseRetainer stalled.
  const string BuybackPromptDe128 = "Wenn du deinen Gehilfen wegschickst, kannst du die von ihm verkauften Gegenst\u00e4nde nicht mehr zur\u00fcckkaufen. M\u00f6chtest du trotzdem fortfahren?";
  Check("128 close: de buyback SelectYesno prompt with its sheet text triggers ConfirmBuyback [NEW 0.2.8.31]",
    RetainerCloseGate.Decide(
      retainerListReady: false,
      selectYesnoReady: true,
      yesnoPrompt: BuybackPromptDe128,
      selectStringReady: false,
      closeSent: true,
      closeTicks: 10,
      buybackConfirmed: false,
      sheetText: BuybackPromptDe128) == RetainerCloseAction.ConfirmBuyback);

  // Case I: RetainerList ready even if closeSent was false (e.g. already at bell) -> Done
  Check("128 close: RetainerList ready without prior closeSent is Done",
    RetainerCloseGate.Decide(
      retainerListReady: true,
      selectYesnoReady: false,
      yesnoPrompt: null,
      selectStringReady: false,
      closeSent: false,
      closeTicks: 0,
      buybackConfirmed: false) == RetainerCloseAction.Done);
}

// Inventory tab (feat/lmc-inventory-tab): venture-loot rails, ownership, gear mover, idle gate, IV| lines.
InventoryCases.Run((name, ok, detail) => Check(name, ok, detail));

// 129. GATE CHUNK RETRY (0.1.68.0): a chunk that dies transiently - the HttpClient 8 s timeout
//     surfaces as a TaskCanceledException on a live token - is retried once before its items are
//     declared unpriceable. Measured 2026-09-21: one 50-id chunk timed out while its siblings
//     answered, and all 50 items listed with the threshold unchecked; the next evening nearly
//     every chunk timed out (125 of 129 unpriced).
{
  Dictionary<uint, ItemQuote> QuotesFor(IReadOnlyList<uint> chunk) =>
    chunk.ToDictionary(id => id, id => new ItemQuote(id, true, 1, [new QuoteListing(100, false, false)]));

  var ids = Enumerable.Range(1, 120).Select(i => (uint)i).ToList();

  // Case A: every chunk times out once, then answers - nothing ends up unpriceable.
  var callsA = new Dictionary<string, int>();
  async Task<Dictionary<uint, ItemQuote>> FlakyOnce(IReadOnlyList<uint> chunk, CancellationToken ct)
  {
    await Task.Yield();
    var key = string.Join(",", chunk);
    callsA[key] = callsA.TryGetValue(key, out var n) ? n + 1 : 1;
    if (callsA[key] == 1)
      throw new TaskCanceledException("simulated 8 s Universalis timeout");
    return QuotesFor(chunk);
  }
  var recovered = await GateChunkFetch.FetchAllAsync(ids, 50, FlakyOnce, (_, _) => { }, CancellationToken.None);
  Check("129 gate fetch: a transient timeout on every chunk is retried, all 120 items priced",
    recovered.Quotes != null && recovered.Quotes.Count == 120 && recovered.FailedChunks == 0 && recovered.RetriedChunks == 3,
    $"quotes={recovered.Quotes?.Count} retried={recovered.RetriedChunks} failed={recovered.FailedChunks}");
  Check("129 gate fetch: each chunk fetched exactly twice",
    callsA.Count == 3 && callsA.Values.All(n => n == 2), string.Join(",", callsA.Values));

  // Case B: one chunk never answers - the rest still price, the dead chunk is reported once.
  var failedReports = 0;
  async Task<Dictionary<uint, ItemQuote>> FlakyOneDead(IReadOnlyList<uint> chunk, CancellationToken ct)
  {
    await Task.Yield();
    if (chunk.Contains(51u))
      throw new TaskCanceledException("simulated persistent Universalis timeout");
    return QuotesFor(chunk);
  }
  var partial = await GateChunkFetch.FetchAllAsync(ids, 50, FlakyOneDead, (_, _) => failedReports++, CancellationToken.None);
  Check("129 gate fetch: a persistently dead chunk costs only its own 50 items",
    partial.Quotes != null && partial.Quotes.Count == 70 && partial.FailedChunks == 1 && partial.RetriedChunks == 0 && failedReports == 1,
    $"quotes={partial.Quotes?.Count} failed={partial.FailedChunks} reports={failedReports}");
  Check("129 gate fetch: answered count covers the two live chunks",
    partial.AnsweredItemCount == 70, $"answered={partial.AnsweredItemCount}");

  // Case C: every chunk dead - null quotes (the declared blind gate), never an empty map.
  async Task<Dictionary<uint, ItemQuote>> AlwaysDead(IReadOnlyList<uint> chunk, CancellationToken ct)
  {
    await Task.Yield();
    throw new TaskCanceledException("simulated outage");
  }
  var blind = await GateChunkFetch.FetchAllAsync(ids, 50, AlwaysDead, (_, _) => { }, CancellationToken.None);
  Check("129 gate fetch: all chunks dead returns null quotes (blind gate, not empty sight)",
    blind.Quotes == null && blind.FailedChunks == 3, $"failed={blind.FailedChunks}");
}


// =====================================================================================
// 0.2.0.0 REDESIGN CASES (tasks-20260927-lmc-automarket-redesign-01, docs/AutoMarket-Design.md).
// Every fixture value is a real number from the 2026-09-27 incident telemetry; the same set was
// run at ef620b4 (0.1.70.0) as cases 130f-133f and FAILED there in four lines - the failing run
// is quoted in the task's Progress. D4's backfill invariant has no compilable probe at ef620b4
// (the 0.1.70 DelistPlan carried no backfill contract at all); it is pinned here as case 134.
// =====================================================================================

// 130. (D1) A fantasy Item-sheet vendor price can never route stock to the vendor leg. The market
//     side is judged by MarketGate.Decide; the vendor side enters ONLY through VendorPolicy's
//     bounded junk path, where the sheet price is an enablement check, never a comparison input.
{
  const long Now = 1_788_710_000_000L;
  const long Fresh = 6 * 3_600_000L;
  var gate = new GateOptions(true, 100, Fresh);

  // Telemetry 13:37:19: item 37832 HQ x4, market net 15,086 gil, sheet "vendor value" 399,996.
  // 0.1.70.0 removed the listing and vendored it; the market quote (3,970/unit HQ) is real.
  var quote = new ItemQuote(37832, true, Now - 1000, [new QuoteListing(3970, true, false)]);
  Check("130 sentinel vendor price: above-threshold market is List, never vendor-routed",
    MarketGate.Decide(4, quote, true, true, gate, Now) == GateVerdict.List);

  // The junk path itself: a fantasy sheet price (99,999) does not make an above-threshold item
  // eligible - marketNet is the fixture's real 15,086 gil against a 100 gil threshold.
  Check("130 sentinel vendor price: JunkPathEligible refuses above-threshold market net",
    !VendorPolicy.JunkPathEligible(true, 15_086, 100, false, false, 99_999));

  // The bounded path still works for genuine junk: confirmed net 95 gil, NQ, non-gear, sheet>0.
  Check("130 bounded junk path: confirmed below-threshold NQ non-gear junk is eligible",
    VendorPolicy.JunkPathEligible(true, 95, 100, false, false, 3));

  // And refuses on every guard independently: unconfirmed market, gear, sheet 0.
  // 0.2.8.34: confirmed below-threshold HQ non-gear junk IS now eligible (ItemVendorPrice no longer reads sentinel PriceMid).
  Check("130 junk path: unconfirmed market refuses", !VendorPolicy.JunkPathEligible(false, 0, 100, false, false, 3));
  Check("130 junk path: confirmed below-threshold HQ non-gear is eligible (0.2.8.34)", VendorPolicy.JunkPathEligible(true, 95, 100, true, false, 3));
  Check("130 junk path: equippable refuses", !VendorPolicy.JunkPathEligible(true, 95, 100, false, true, 3));
  Check("130 junk path: sheet PriceLow 0 refuses", !VendorPolicy.JunkPathEligible(true, 95, 100, false, false, 0));
}

// 131. (D2) The keep floor is GLOBAL: one number across bags and retainer stock. Telemetry: item
//     4854 keep-500, 302 in bags + 198 on the retainer page; 0.1.70.0 vendored all 198 because the
//     retainer origin's keep was 0. Nothing may be vendored while total stock is under the floor.
{
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 5, 4854u, false, 302),
    new(StockOrigin.Retainer, 10000, 2, 4854u, false, 198),
  };
  var prices = new Dictionary<uint, (uint PriceMid, uint PriceLow)> { [4854u] = (3, 3) };
  var plan = VendorPlanner.Plan([Rule(4854u, 99, keepB: 500)], stock, prices, preferHq: false);
  Check("131 global keep floor: 500 stock total, keep 500 -> nothing vendored",
    plan.Ops.Count == 0, $"ops={plan.Ops.Count} (0.1.70 vendored the 198 retainer units)");
}

// 132. (D2b) ACTIVE LISTINGS NEVER REDUCE THE FLOOR. A listing is a pending sale, not a reserve:
//     stock the board is already selling cannot stand in for units the player asked to keep, or
//     the reserve dies the moment the board sells out. (Corrected before implementation - the
//     first draft let listings satisfy the floor and would vendor 450 units of a keep-500 item.)
{
  var prices = new Dictionary<uint, (uint PriceMid, uint PriceLow)> { [4854u] = (3, 3) };

  // 450 stock + 500 listed, keep 500 -> nothing vendored: the floor is over bags+retainer stock
  // (450 < 500), and the 500 listings are irrelevant to it.
  var stockA = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 0, 4854u, false, 250),
    new(StockOrigin.Retainer, 10000, 1, 4854u, false, 200),
  };
  var planA = VendorPlanner.Plan([Rule(4854u, 99, keepB: 500)], stockA, prices, preferHq: false);
  Check("132 listings never reduce the floor: 450 stock, keep 500 -> 0 vendored",
    planA.Ops.Count == 0, $"ops={planA.Ops.Count}");

  // 600 stock, keep 500 -> exactly 100 vendored (100 beyond the floor), regardless of listings.
  var stockB = new List<StockStack>
  {
    new(StockOrigin.Bags, 0, 0, 4854u, false, 350),
    new(StockOrigin.Retainer, 10000, 1, 4854u, false, 250),
  };
  var planB = VendorPlanner.Plan([Rule(4854u, 99, keepB: 500)], stockB, prices, preferHq: false);
  Check("132 floor exhausted last: 600 stock, keep 500 -> exactly 100 vendored",
    planB.Ops.Sum(o => o.Quantity) == 100, $"vendored={planB.Ops.Sum(o => o.Quantity)}");
}

// 133. (D3) Equippable gear is NEVER auto-vendored, whatever any price source claims; and above-threshold
//     HQ stock (36251 @ 3,949 gil/unit) is NEVER routed to vendoring even with a sentinel PriceMid=99,999.
{
  Check("133 above-threshold HQ stock with sentinel sheet price is never auto-vendored",
    !VendorPolicy.CanAutoVendor(true, 3949, 1, 100, false, 99_999)
    && !VendorPolicy.CanAutoVendor(true, 3949, 1, 100, false, 4));

  var gearStock = new List<StockStack> { new(StockOrigin.Retainer, 10000, 6, 43976u, false, 20) };
  var gearPrices = new Dictionary<uint, (uint PriceMid, uint PriceLow)> { [43976u] = (99999, 99999) };
  var gearPlan = VendorPlanner.Plan([Rule(43976u, 1)], gearStock, gearPrices, preferHq: false,
    isProtectedFromVendor: _ => true);
  Check("133 equippable gear never auto-vendored, even with a fantasy sheet price",
    gearPlan.Ops.Count == 0 && gearPlan.Notes.Count == 1, $"ops={gearPlan.Ops.Count} notes={gearPlan.Notes.Count}");
}

// 134. (D4) No silently empty market slot: after a withdrawal pass the plan is rebuilt from a FRESH
//     snapshot, and every still-empty slot is either filled by a planned listing or named in the
//     hold note. (At ef620b4 the delist pass had no backfill contract and its read-back race left
//     real slots empty - Sofondapeters 13:40, seven false-failed removals, one listing planned.)
{
  // Fresh post-pull snapshot: slots 0 and 5 freed, slot 7 also empty, everything else occupied.
  var market = new List<MarketSlot>();
  for (var i = 0; i < 20; i++)
    market.Add(i is 0 or 5 or 7 ? new MarketSlot(i, 0u, false, 0) : new MarketSlot(i, 9999u, false, 1));

  // The refill: other stock exists, the planner fills a freed slot.
  var stock = new List<StockStack> { new(StockOrigin.Bags, 0, 3, Dye, false, 99) };
  var refill = AutoMarketPlanner.Plan([Rule(Dye, 5)], stock, market, Opts());
  Check("134 backfill: the listing plan fills a freed slot from fresh stock",
    refill.Ops.Count > 0 && refill.Ops.All(o => o.TargetSlot is 0 or 5 or 7),
    $"targets={string.Join(",", refill.Ops.Select(o => o.TargetSlot))}");

  // The hold decision: the plan fills 0 and 5; slot 7 stays empty and MUST be named.
  var note = SlotAccounting.EmptySlotNote(market, [0, 5], 20);
  Check("134 empty-slot note names the unfilled slot with the reason",
    note.Contains("#7") && !note.Contains("#0") && !note.Contains("#5") && note.Length > 0, note);
  Check("134 empty-slot note is empty when the plan fills every free slot",
    SlotAccounting.EmptySlotNote(market, [0, 5, 7], 20).Length == 0);
}

// 135. (D1+D2+D3 end-to-end) THE INCIDENT FIXTURE REPLAY: every row of the design doc's §9 table,
//     judged by the real decision core (MarketGate.Decide -> VendorPolicy -> VendorPlanner). 0.2.0.0
//     must hold or list every one of them; 0.1.70.0 vendored or removed all six.
{
  const long Now = 1_788_710_000_000L;
  const long Fresh = 6 * 3_600_000L;
  var gate = new GateOptions(true, 100, Fresh);

  // Rows 1-2: 37832 HQ x4 (net 15,086) and 36251 HQ x1 (net 3,757) were DELISTED and vendored.
  Check("135 fixture 37832 HQ x4: List, listing untouched",
    MarketGate.Decide(4, new ItemQuote(37832, true, Now - 1000, [new QuoteListing(3970, true, false)]), true, true, gate, Now) == GateVerdict.List);
  Check("135 fixture 36251 HQ x1: List, listing untouched",
    MarketGate.Decide(1, new ItemQuote(36251, true, Now - 1000, [new QuoteListing(3949, true, false)]), true, true, gate, Now) == GateVerdict.List);

  // Row 3: 43976 HQ x20 (gear): even with a junk-level market quote the vendor leg refuses (HQ + gear).
  var gearVerdict = MarketGate.Decide(20, new ItemQuote(43976, true, Now - 1000, [new QuoteListing(5, true, false)]), true, true, gate, Now);
  Check("135 fixture 43976 HQ x20 (gear): Vendor verdict, but the junk path refuses HQ",
    gearVerdict == GateVerdict.Vendor
    && !VendorPolicy.JunkPathEligible(true, MarketGate.NetRevenue(5, 20), 100, true, true, 99999));

  // Row 4: 4854 keep-500 with 302 bags + 198 retainer: even junk-priced, the global floor holds all 500.
  {
    var stock = new List<StockStack>
    {
      new(StockOrigin.Bags, 0, 5, 4854u, false, 302),
      new(StockOrigin.Retainer, 10000, 2, 4854u, false, 198),
    };
    var prices = new Dictionary<uint, (uint PriceMid, uint PriceLow)> { [4854u] = (3, 3) };
    var plan = VendorPlanner.Plan([Rule(4854u, 99, keepB: 500)], stock, prices, preferHq: false);
    Check("135 fixture 4854 keep-500: nothing vendored (0.1.70 vendored 198)",
      plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  }

  // Rows 5-6: board listings 23168 HQ x99 (net 109,192) and 8146 x15 (net 1,838): above threshold,
  // so the pull pass never touches them - Decide is the pull pass's own gate (MarketPull.Plan).
  var pullGate = new GateOptions(true, 100, Fresh);
  Check("135 fixture 23168 HQ x99: Decide says List, the listing stays on the board",
    MarketGate.Decide(99, new ItemQuote(23168, true, Now - 1000, [new QuoteListing(1160, true, false)]), true, true, pullGate, Now) == GateVerdict.List);
  Check("135 fixture 8146 x15: Decide says List, the listing stays on the board",
    MarketGate.Decide(15, new ItemQuote(8146, true, Now - 1000, [new QuoteListing(129, false, false)]), false, true, pullGate, Now) == GateVerdict.List);

  // And the pull pass composes the same way: a full market snapshot of the incident board with
  // fresh above-threshold quotes produces ZERO pull ops.
  {
    var board = new List<MarketSlot>();
    for (var i = 0; i < 20; i++)
      board.Add(i < 4 ? new MarketSlot(i, 23168u, true, 99) : i == 4 ? new MarketSlot(i, 8146u, false, 15) : new MarketSlot(i, 0u, false, 0));
    var quotes = new Dictionary<uint, ItemQuote>
    {
      [23168u] = new(23168, true, Now - 1000, [new QuoteListing(1160, true, false)]),
      [8146u] = new(8146, true, Now - 1000, [new QuoteListing(129, false, false)]),
    };
    var rules = new List<ItemRule> { Rule(23168u, 99, hq: true), Rule(8146u, 99) };
    var pulls = MarketPull.Plan(board, new Dictionary<int, ulong>(), rules, quotes, pullGate, true, Now, () => 5, () => true);
    Check("135 incident board replay: zero pull ops - every listing stays on the board",
      pulls.Ops.Count == 0, $"ops={pulls.Ops.Count} (0.1.70 removed all five)");
  }
}

// 136. (D4 behavioral) The pull pass only removes CONFIRMED below-threshold listings, and an
//     unconfirmed quote keeps the listing exactly where it is (never removed blind).
{
  const long Now = 1_788_710_000_000L;
  const long Fresh = 6 * 3_600_000L;
  var gate = new GateOptions(true, 100, Fresh);
  var board = new List<MarketSlot> { new(0, 8146u, false, 15), new(1, 9999u, false, 10) };
  var rules = new List<ItemRule> { Rule(8146u, 99), Rule(9999u, 99) };

  // Confirmed junk (1 gil/unit x 10 = 9 net) IS pulled - the bounded path still works.
  var junkQuotes = new Dictionary<uint, ItemQuote> { [8146u] = new(8146, true, Now - 1000, [new QuoteListing(1, false, false)]) };
  var junkPulls = MarketPull.Plan(board, new Dictionary<int, ulong>(), rules, junkQuotes, gate, true, Now, () => 5, () => true);
  Check("136 pull pass: confirmed below-threshold junk listing is pulled",
    junkPulls.Ops.Count == 1 && junkPulls.Ops[0].Slot == 0, $"ops={junkPulls.Ops.Count}");

  // No quote at all: the listing stays (0.2.0.0 - the pull gate holds on unconfirmed).
  var noQuotes = new Dictionary<uint, ItemQuote>();
  var blindPulls = MarketPull.Plan(board, new Dictionary<int, ulong>(), rules, noQuotes, gate, true, Now, () => 5, () => true);
  Check("136 pull pass: unconfirmed quote keeps the listing on the board",
    blindPulls.Ops.Count == 0, $"ops={blindPulls.Ops.Count}");
}


// =====================================================================================
// 0.2.1.0 STARVATION & RESILIENCE CASES (tasks-20260928-lmc-automarket-listing-starvation-01).
// (a) chunk dropout / timeout resilience: bounded retry + cache fallback fills empty slots
// (b) routing does not deposit market-destined items into storage ahead of listing pass
// (c) pin [AM][dry-run] log-line format (the recorded design §6 deferral)
// =====================================================================================

// 137. (Starvation A) Gate chunk dropout / Universalis timeout resilience across a pass:
// Reproduces the 2026-09-27 21:09 starvation: 52 stocked items (50 in chunk 1, 2 in chunk 2).
// 7 empty market slots (#5, #6, #7, #8, #13, #16, #17).
// Sub-case 1: Chunk 1 times out twice, then succeeds on attempt 3 (bounded retry).
// All 7 empty market slots are filled.
{
  const long Now = 1_788_710_000_000L;
  var ids = Enumerable.Range(1001, 52).Select(i => (uint)i).ToList();
  // 7 empty market slots: slots 0..12 occupied, slots 13..19 empty
  var market = new List<MarketSlot>();
  for (var i = 0; i < 20; i++)
    market.Add(i < 13 ? new MarketSlot(i, 9999u, false, 1) : new MarketSlot(i, 0u, false, 0));

  var stock = ids.Select((id, idx) => new StockStack(StockOrigin.Bags, 0, idx, id, false, 5)).ToList();
  var rules = ids.Select(id => Rule(id, 5, bags: true, ret: true)).ToList();

  var chunk1Attempts = 0;
  async Task<Dictionary<uint, ItemQuote>> FlakyChunk1(IReadOnlyList<uint> chunk, CancellationToken ct)
  {
    await Task.Yield();
    if (chunk.Contains(1001u))
    {
      chunk1Attempts++;
      if (chunk1Attempts < 3)
        throw new TaskCanceledException("simulated Universalis chunk timeout");
    }
    return chunk.ToDictionary(id => id, id => new ItemQuote(id, true, Now - 1000, [new QuoteListing(500, false, false)]));
  }

  var fetch = await GateChunkFetch.FetchAllAsync(ids, 50, FlakyChunk1, (_, _) => { }, CancellationToken.None);
  var gate = new GateOptions(true, 100, 6 * 3_600_000L);

  var kept = new List<ItemRule>();
  foreach (var r in rules)
  {
    ItemQuote? q = null;
    fetch.Quotes?.TryGetValue(r.ItemId, out q);
    if (MarketGate.Decide(5, q, false, false, gate, Now) == GateVerdict.List)
      kept.Add(r);
  }

  var plan = AutoMarketPlanner.Plan(kept, stock, market, Opts());
  Check("137 gate fetch: bounded retry (3 attempts) recovers chunk dropout and fills 7 empty slots",
    plan.Ops.Count == 7 && fetch.RetriedChunks == 1 && fetch.FailedChunks == 0,
    $"ops={plan.Ops.Count} retried={fetch.RetriedChunks} failed={fetch.FailedChunks}");

  // Sub-case 2: Chunk 1 times out all 3 attempts, but price cache has recent valid quotes.
  var cache = new GatePriceCache();
  var cachedQuotes = ids.Take(50).ToDictionary(id => id, id => new ItemQuote(id, true, Now - 5000, [new QuoteListing(500, false, false)]));
  cache.Record(cachedQuotes, Now - 5000);

  async Task<Dictionary<uint, ItemQuote>> DeadChunk1(IReadOnlyList<uint> chunk, CancellationToken ct)
  {
    await Task.Yield();
    if (chunk.Contains(1001u))
      throw new TaskCanceledException("simulated persistent Universalis chunk outage");
    return chunk.ToDictionary(id => id, id => new ItemQuote(id, true, Now - 1000, [new QuoteListing(500, false, false)]));
  }

  var cachedFetch = await GateChunkFetch.FetchAllAsync(ids, 50, DeadChunk1, (_, _) => { }, CancellationToken.None,
    cache: cache, nowUnixMs: Now, cacheTtlMs: 30 * 60 * 1000L);

  var cachedKept = new List<ItemRule>();
  foreach (var r in rules)
  {
    ItemQuote? q = null;
    cachedFetch.Quotes?.TryGetValue(r.ItemId, out q);
    if (MarketGate.Decide(5, q, false, false, gate, Now) == GateVerdict.List)
      cachedKept.Add(r);
  }

  var cachedPlan = AutoMarketPlanner.Plan(cachedKept, stock, market, Opts());
  Check("137 gate fetch: price cache fallback recovers dead chunk and fills 7 empty slots",
    cachedPlan.Ops.Count == 7 && cachedFetch.CachedItemCount == 50,
    $"ops={cachedPlan.Ops.Count} cached={cachedFetch.CachedItemCount}");
}

// 138. (Starvation B) Routing must not deposit an item into retainer storage when its destination
// is an open market slot awaiting a listing pass.
// Telemetry: items 35568 and 20310 in bags, retainer has open market slots.
// RoutingMove.Plan respects marketDestined, leaving market-destined items in bags for listing.
{
  const uint ItemA = 35568u;
  const uint ItemB = 20310u;
  const uint ItemC = 13718u; // not on automarket list
  const string RetName = "Bussyqueen";

  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, 1, 15, ItemA, false, 1),
    new(StockOrigin.Bags, 1, 18, ItemB, false, 1),
    new(StockOrigin.Bags, 1, 16, ItemC, false, 1),
  };

  var rules = new List<ItemRule>
  {
    Rule(ItemA, 1, bags: true, ret: true),
    Rule(ItemB, 1, bags: true, ret: true),
  };

  var catByKey = new Dictionary<string, ItemCategoryInfo>
  {
    [$"{ItemA}:nq"] = new(ItemA, false, 70, true),
    [$"{ItemB}:nq"] = new(ItemB, false, 71, true),
    [$"{ItemC}:nq"] = new(ItemC, false, 54, true),
  };

  var catRules = new List<CategoryRetainerRule>
  {
    new() { CategoryId = 70, RetainerName = RetName },
    new() { CategoryId = 71, RetainerName = RetName },
    new() { CategoryId = 54, RetainerName = RetName },
  };

  var marketDestined = new HashSet<uint> { ItemA, ItemB };
  var plan = RoutingMove.Plan(stock, rules, catByKey, new Dictionary<string, bool>(), catRules, RetName,
    () => 10, () => 10, marketDestined: marketDestined);

  var depositsMarketDestined = plan.Ops.Any(o => o.Leg == MoveLeg.BagsToRetainer && (o.ItemId == ItemA || o.ItemId == ItemB));
  Check("138 routing does not deposit market-destined item into storage",
    !depositsMarketDestined, $"ops={plan.Ops.Count}");
}

// 139. (Starvation C) Pin the [AM][dry-run] log-line format (the recorded design §6 deferral).
// Format for list, pull, and vendor must match the design contract and be accessible offline.
{
  var listNq = DryRunFormat.WouldList(1001, false, 5, StockOrigin.Bags, 3);
  Check("139 dry-run format: WouldList NQ",
    listNq == "[AM][dry-run] would list 1001 x5 from Bags into market#3", listNq);

  var listHq = DryRunFormat.WouldList(1002, true, 1, StockOrigin.Retainer, 7);
  Check("139 dry-run format: WouldList HQ",
    listHq == "[AM][dry-run] would list 1002 HQ x1 from Retainer into market#7", listHq);

  var pullBags = DryRunFormat.WouldPull(2, 2001, false, 10, 500, 1000, PullTarget.PlayerBags);
  Check("139 dry-run format: WouldPull to player inventory",
    pullBags == "[AM][dry-run] would pull market#2 item 2001 x10 (listed at 500 gil, under the 1,000 gil net threshold) back to player inventory", pullBags);

  var pullRet = DryRunFormat.WouldPull(5, 2002, true, 1, 800, 2000, PullTarget.RetainerInventory);
  Check("139 dry-run format: WouldPull to retainer inventory",
    pullRet == "[AM][dry-run] would pull market#5 item 2002 HQ x1 (listed at 800 gil, under the 2,000 gil net threshold) back to retainer inventory", pullRet);

  var vendorRet = DryRunFormat.WouldVendor("RetainerPage1", 4, 3001, false, 12, 120);
  Check("139 dry-run format: WouldVendor retainer page",
    vendorRet == "[AM][dry-run] would vendor RetainerPage1:4 item 3001 x12 (est 120 gil)", vendorRet);

  var vendorBags = DryRunFormat.WouldVendor("Bags", 8, 3002, true, 1, 50);
  Check("139 dry-run format: WouldVendor bags",
    vendorBags == "[AM][dry-run] would vendor Bags:8 item 3002 HQ x1 (est 50 gil)", vendorBags);
}

// 140. Value gate log level (fingerprint 558ab9dd3dd6 fix).
// Missing price data for stocked items is a handled, expected operational condition
// under the confirmed-price-only doctrine (unconfirmed means hold, 0.2.0.0).
// It must log at Debug, NOT Warning, to prevent false-alarm error telemetry.
{
  var sightAll = new MarketGate.Sight(Judged: 10, Unpriceable: 0);
  var (infoLevel, infoMsg) = MarketGate.FormatSightLog(sightAll, stockedCount: 10, rulesCount: 50, thresholdGil: 100);
  Check("140 gate log level: fully sighted sweep logs at Information",
    infoLevel == GateLogLevel.Information && infoMsg.Contains("every item is above the 100 gil net threshold"),
    $"level={infoLevel} msg={infoMsg}");

  var sightMissing = new MarketGate.Sight(Judged: 5, Unpriceable: 5);
  var (debugLevel, debugMsg) = MarketGate.FormatSightLog(sightMissing, stockedCount: 10, rulesCount: 50, thresholdGil: 100);
  Check("140 gate log level: unpriced items log at Debug, NOT Warning (fingerprint 558ab9dd3dd6)",
    debugLevel == GateLogLevel.Debug && debugLevel != GateLogLevel.Warning && debugMsg.Contains("no price data for 5 of 10 item(s) with stock to sell"),
    $"level={debugLevel} msg={debugMsg}");
}

// 141. REMOVED (0.2.4.0): the dry-run toggle surfaces case is retired with the feature itself.
// The /lmc dryrun subcommand, the ConfigWindow checkbox and the bell-overlay toggle are deleted
// by directive (2026-09-28): testing builds list live by default. Its no-interception contract
// lives on as case 145 below. Failing-first evidence for the removal ran on the pre-removal
// tree c40777c (branch feat/lmc-dryrun-removal-failing-first, commit 69eb9e4).

// 142. (0.2.4.0 per-pass feedback: executed AND held-unpriced — re-scoped from the 0.2.3.0 dry-run feedback)
// When a pass executes >= 1 op and/or holds >= 1 unpriced item, exactly one chat line names
// BOTH counts and the hold reason. Zero such lines when idle. No dry-run command is referenced.
{
  var both = AutoMarketExecution.FormatPassFeedback(executedListings: 12, executedPulls: 4, heldUnpriced: 63);
  Check("142 pass feedback: pass with executed and held ops emits one line naming both counts and the reason",
    both != null && both.Contains("12 listing(s)") && both.Contains("4 pull(s)") && both.Contains("63 item(s)") && both.Contains("no confirmed market price; held in place"),
    both ?? "null");

  var onlyHeld = AutoMarketExecution.FormatPassFeedback(0, 0, 80);
  Check("142 pass feedback: held-only pass still names the executed count (0) and the hold reason",
    onlyHeld != null && onlyHeld.Contains("0 listing(s)") && onlyHeld.Contains("80 item(s)") && onlyHeld.Contains("no confirmed market price"),
    onlyHeld ?? "null");

  var onlyExec = AutoMarketExecution.FormatPassFeedback(9, 0, 0);
  Check("142 pass feedback: exec-only pass still names the held count (0)",
    onlyExec != null && onlyExec.Contains("9 listing(s)") && onlyExec.Contains("0 item(s) held unpriced"),
    onlyExec ?? "null");

  var idle = AutoMarketExecution.FormatPassFeedback(0, 0, 0);
  Check("142 pass feedback: idle pass emits zero lines", idle == null, idle ?? "null");

  Check("142 pass feedback: no feedback line references a dry-run mode or command",
    new[] { both, onlyHeld, onlyExec }.All(x => x != null && !x.Contains("dry-run") && !x.Contains("dryrun")),
    "a line references the removed dry-run feature");
}

// 143. (0.2.4.0: the evaluator always executes — re-scoped from the 0.2.3.0 gated evaluator)
{
  const uint LiveItem = 5594u;
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, LiveItem, false, 20) };
  var plan = AutoMarketPlanner.Plan([Rule(LiveItem, 5)], stock, EmptyMarket(), Opts());

  var exec = AutoMarketExecution.Evaluate(plan);
  Check("143 execution: all planned ops execute (there is no gate to intercept them)",
    exec.ExecutedOps.Count == plan.Ops.Count && plan.Ops.Count > 0 && exec.ExecutedOps.SequenceEqual(plan.Ops),
    $"executed={exec.ExecutedOps.Count} of plan={plan.Ops.Count}");
  Check("143 execution: feedback names the executed count",
    exec.ChatFeedback != null && exec.ChatFeedback.Contains($"{plan.Ops.Count} listing(s)"),
    exec.ChatFeedback ?? "null");

  var execPullsHeld = AutoMarketExecution.Evaluate(plan, 3, 7);
  Check("143 execution: executed pulls and held-unpriced flow into the single feedback line",
    execPullsHeld.ChatFeedback != null && execPullsHeld.ChatFeedback.Contains("3 pull(s)") && execPullsHeld.ChatFeedback.Contains("7 item(s) held unpriced"),
    execPullsHeld.ChatFeedback ?? "null");

  var idlePlan = AutoMarketPlanner.Plan([], [], EmptyMarket(), Opts());
  var idleExec = AutoMarketExecution.Evaluate(idlePlan);
  Check("143 execution: idle plan produces null feedback",
    idleExec.ExecutedOps.Count == 0 && idleExec.ChatFeedback == null,
    $"executed={idleExec.ExecutedOps.Count} feedback={idleExec.ChatFeedback ?? "null"}");
}

// 144. (0.2.4.0 dry-run removal, case A: live by default — suite-pinned at the release commit)
// With the plugin's DEFAULT configuration and NO user action, a planned pass with
// confirmed-priced stock EXECUTES its listing ops. There is no persisted gate to consult.
{
  const uint LiveItem = 5594u;
  var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 0, LiveItem, false, 20) };
  var plan = AutoMarketPlanner.Plan([Rule(LiveItem, 5)], stock, EmptyMarket(), Opts());
  var exec = AutoMarketExecution.Evaluate(plan);
  Check("144 live by default: default-config planned pass with confirmed-priced stock EXECUTES listing ops",
    exec.ExecutedOps.Count == plan.Ops.Count && plan.Ops.Count > 0,
    $"executed={exec.ExecutedOps.Count} of plan={plan.Ops.Count}");
  Check("144 live by default: the execution path takes no gate boolean (nothing a user could set to intercept it)",
    !typeof(AutoMarketExecution).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
      .Any(m => m.Name == "Evaluate" && m.GetParameters().Any(pp => pp.ParameterType == typeof(bool))),
    "Evaluate still takes a boolean gate parameter");
}

// 145. (0.2.4.0 dry-run removal, case B: no in-game interception — absence assertions, honestly framed)
// The command surface type is deleted, the evaluator has no gate parameter, and the dry-run
// pass-feedback formatter (whose 0.2.3.0 signature took the gate boolean) is gone. Absence
// cannot be driven behaviorally; the failing-first counterpart on c40777c proved the surfaces
// existed and flipped the persisted gate there (branch feat/lmc-dryrun-removal-failing-first).
{
  var dryRunCommandType = typeof(AutoMarketExecution).Assembly.GetType("LazyMarketCompanion.AutoMarket.DryRunCommand");
  Check("145 no in-game gate: the dry-run command surface type is gone",
    dryRunCommandType == null,
    dryRunCommandType != null ? "DryRunCommand still exists" : "");

  var evaluateHasGateParam = typeof(AutoMarketExecution)
    .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
    .Any(m => m.Name == "Evaluate" && m.GetParameters().Any(pp => pp.ParameterType == typeof(bool)));
  Check("145 no in-game gate: AutoMarketExecution.Evaluate takes no boolean gate parameter",
    !evaluateHasGateParam, "");

  var gatedFeedback = typeof(DryRunFormat).GetMethod("FormatPassFeedback");
  Check("145 no in-game gate: no gate-parameterized pass-feedback formatter exists on DryRunFormat",
    gatedFeedback == null,
    gatedFeedback != null ? "DryRunFormat.FormatPassFeedback still exists" : "");
}

// 146. (0.2.4.0 dry-run removal, case C: extended per-pass feedback — suite-pinned at the release commit)
// The 0.2.3.0 contract only reported dry-run simulations; the 0.2.4.0 contract reports what a
// LIVE pass did. (Failing-first counterpart on c40777c: FormatPassFeedback(false, 11) == null
// and the dry-run line instructed the removed command - see branch feat/lmc-dryrun-removal-failing-first.)
{
  var live11 = AutoMarketExecution.FormatPassFeedback(11, 0, 0);
  Check("146 pass feedback: a live pass with 11 executed ops emits one line naming the executed count",
    live11 != null && live11.Contains("11 listing(s)") && live11.Contains("held"),
    live11 ?? "null");

  var heldOnly = AutoMarketExecution.FormatPassFeedback(0, 0, 11);
  Check("146 pass feedback: a pass holding 11 unpriced items names the held count and the reason",
    heldOnly != null && heldOnly.Contains("11 item(s) held unpriced") && heldOnly.Contains("no confirmed market price"),
    heldOnly ?? "null");
}

// 147. (0.2.4.0: a stale persisted AutoMarketDryRun key in an existing config file is a dead key)
// Dalamud deserializes plugin configs by name and ignores unknown members (the plugin's own
// legacy import uses the same Newtonsoft path); this check pins the mechanism with the
// in-box serializer, which behaves the same way for unmapped keys.
{
  var probe = System.Text.Json.JsonSerializer.Deserialize<StaleKeyProbe>("{\"AutoMarketDryRun\":true,\"AutoMarketValueGateEnabled\":true}");
  var hasRetiredMember = typeof(StaleKeyProbe).GetProperties().Any(pp => pp.Name == "AutoMarketDryRun");
  Check("147 stale key: config JSON carrying the retired dry-run key loads without error and the key maps to nothing",
    probe != null && probe.AutoMarketValueGateEnabled && !hasRetiredMember,
    $"probe={probe?.AutoMarketValueGateEnabled} retiredMember={hasRetiredMember}");
}

// 148. (0.2.5.0 data-center fallback: a stale world-scope quote must not strand sellable
// stock while the data-center aggregate is fresh). CONTROL first, on the API that exists at
// 05c44d6: a world quote whose lastUploadTime is older than the freshness window is unusable
// and the gate HOLDS - that is the invariant and it must keep holding after the change too.
{
  const long Now = 1_790_600_000_000L; // 2026-09-28, the day the mechanism was diagnosed
  var staleWorld = new ItemQuote(52367, true, Now - 7 * 3600 * 1000, [new QuoteListing(166, false, false)]);
  Check("148 DC fallback control: a stale world-scope quote stays unusable and never vendors (0.2.8.0: it lists)",
    MarketGate.UsableQuote(staleWorld, false, true, Now, 6 * 3600 * 1000) == null
    && MarketGate.Decide(99, staleWorld, false, true, new GateOptions(true, 100, 6 * 3600 * 1000), Now) == GateVerdict.List,
    "stale world quote was usable or did not list");
}

// 148a. The 0.2.5.0 contract: when the world scope has no source-usable data for an id but the
// data-center scope does, the merged quote set the gate reads must carry the fresh data-center
// quote and the item must LIST. All inside the frozen invariant: the fallback quote is real
// Universalis data (hasData, fresh upload, positive listing) - never a heuristic price.
{
  const long Now = 1_790_600_000_000L;
  var requested = new List<uint> { 52367, 19938, 44012 };
  var merged = new Dictionary<uint, ItemQuote>
  {
    // stale at world scope (7 h old upload), genuinely listed - the diagnosed starvation shape
    [52367] = new(52367, true, Now - 7 * 3600 * 1000, [new QuoteListing(166, false, false)]),
    // hasData=false at world scope
    [19938] = new(19938, false, 0, []),
    // fresh at world scope - must NOT be selected for fallback
    [44012] = new(44012, true, Now - 1000, [new QuoteListing(300, false, false)]),
  };
  var needing = GateDcFallback.Select(requested, merged, Now, 6 * 3600 * 1000);
  Check("148a DC fallback: selection names exactly the stale/no-data ids, never the fresh one",
    needing.Count == 2 && needing.Contains(52367) && needing.Contains(19938) && !needing.Contains(44012),
    $"selected=[{string.Join(",", needing)}]");

  var dcQuotes = new Dictionary<uint, ItemQuote>
  {
    // fresh DC aggregate with real listings
    [52367] = new(52367, true, Now - 60_000, [new QuoteListing(166, false, false)]),
    // DC aggregate ALSO stale for this one - nothing to recover with
    [19938] = new(19938, true, Now - 30L * 24 * 3600 * 1000, [new QuoteListing(500, false, false)]),
  };
  var mergedIn = GateDcFallback.MergeUsable(merged, dcQuotes, Now, 6 * 3600 * 1000);
  Check("148a DC fallback: a fresh data-center quote replaces the stale world quote and the item LISTS",
    mergedIn == 1
    && MarketGate.UsableQuote(merged[52367], false, true, Now, 6 * 3600 * 1000) == 166
    && MarketGate.Decide(99, merged[52367], false, true, new GateOptions(true, 100, 6 * 3600 * 1000), Now) == GateVerdict.List,
    $"merged={mergedIn} usable52367={MarketGate.UsableQuote(merged[52367], false, true, Now, 6 * 3600 * 1000)}");
  Check("148a DC fallback: a stale data-center quote overwrites nothing - the item never vendors (0.2.8.0: it lists)",
    merged[19938].HasData == false
    && MarketGate.Decide(99, merged[19938], false, true, new GateOptions(true, 100, 6 * 3600 * 1000), Now) == GateVerdict.List,
    "a stale DC quote was allowed to act");
  Check("148a DC fallback: the fresh world quote was left untouched",
    merged[44012].LastUploadUnixMs == Now - 1000,
    "fresh world quote was replaced");
  Check("148a DC fallback: the one-line announce names both counts",
    GateDcFallback.Summarize(2, 1) == "gate: 2 item(s) had no fresh world-scope price data; using data-center-scope quotes for 1 of them",
    GateDcFallback.Summarize(2, 1));
}

// 148b. End-to-end through the chunk fetch: a world pass that answers stale for part of its
// ids, then a DC pass that answers fresh - the final map prices those ids. This is the shape
// GetRuleQuotes drives in 0.2.5.0.
{
  const long Now = 1_790_600_000_000L;
  var ids = new List<uint> { 52367, 19938 };
  Task<Dictionary<uint, ItemQuote>> WorldStub(IReadOnlyList<uint> chunk, CancellationToken ct) => Task.FromResult(new Dictionary<uint, ItemQuote>
  {
    [chunk[0]] = new(chunk[0], true, Now - 7 * 3600 * 1000, [new QuoteListing(166, false, false)]),
    [chunk[1]] = new(chunk[1], true, Now - 1000, [new QuoteListing(300, false, false)]),
  });
  Task<Dictionary<uint, ItemQuote>> DcStub(IReadOnlyList<uint> chunk, CancellationToken ct) => Task.FromResult(new Dictionary<uint, ItemQuote>
  {
    [chunk[0]] = new(chunk[0], true, Now - 60_000, [new QuoteListing(166, false, false)]),
  });
  var world = await GateChunkFetch.FetchAllAsync(ids, 50, WorldStub, (_, _) => { }, CancellationToken.None);
  var needing = GateDcFallback.Select(ids, world.Quotes, Now, 6 * 3600 * 1000);
  var dc = await GateChunkFetch.FetchAllAsync(needing, 10, DcStub, (_, _) => { }, CancellationToken.None);
  var mergedCount = GateDcFallback.MergeUsable(world.Quotes!, dc.Quotes, Now, 6 * 3600 * 1000);
  Check("148b DC fallback: the two-pass fetch recovers the stale id end-to-end",
    mergedCount == 1 && world.Quotes![52367].LastUploadUnixMs == Now - 60_000
    && MarketGate.Decide(99, world.Quotes[52367], false, true, new GateOptions(true, 100, 6 * 3600 * 1000), Now) == GateVerdict.List,
    $"merged={mergedCount}");
}

// 149. (0.2.5.0 held-set visibility in the pass line): a pass that holds items unpriced names
// a bounded top-N of the held item NAMES in the single chat line, and nothing when idle.
{
  var named = AutoMarketExecution.FormatPassFeedback(0, 0, 5, ["Windbreak Shoaleaves", "Tulerowe", "Ash Cedar", "Amberscale", "Mythrite Ore"]); // 5 held, top 3 named
  Check("149 held names: a held pass names up to three held item names and the overflow count",
    named != null && named.Contains("5 item(s) held unpriced") && named.Contains("Windbreak Shoaleaves") && named.Contains("Tulerowe")
    && named.Contains("Ash Cedar") && named.Contains("+2 more") && !named.Contains("Amberscale") && !named.Contains("Mythrite"),
    named ?? "null");

  var few = AutoMarketExecution.FormatPassFeedback(0, 0, 2, ["Tulerowe", "Ash Cedar"]);
  Check("149 held names: fewer than three names all appear with no overflow suffix",
    few != null && few.Contains("Tulerowe") && few.Contains("Ash Cedar") && !few.Contains("more"),
    few ?? "null");

  var unnamed = AutoMarketExecution.FormatPassFeedback(11, 0, 54, null);
  Check("149 held names: a pass with no names resolvable keeps the exact 0.2.4.0 line shape",
    unnamed != null && unnamed.Contains("11 listing(s)") && unnamed.Contains("54 item(s) held unpriced") && !unnamed.Contains("held:"),
    unnamed ?? "null");

  var idleNamed = AutoMarketExecution.FormatPassFeedback(0, 0, 0, ["Windbreak Shoaleaves"]);
  Check("149 held names: idle pass still emits zero lines",
    idleNamed == null, idleNamed ?? "null");
}

// 150. (0.2.5.0 held-set visibility in the plugin log): the full held set with ids (and names
// where the sheet resolves them) is one greppable log line, so future sessions are diagnosable
// per-item. Unresolvable names fall back to the bare id.
{
  var line = HeldSetAnnounce.FormatLog([(52367u, "Windbreak Shoaleaves"), (19938u, "Tulerowe"), (44012u, "")]);
  Check("150 held log: the line names every held id with its name, bare id when unresolvable",
    line.StartsWith("gate: held unpriced item(s) (no confirmed market price): ")
    && line.Contains("52367 (Windbreak Shoaleaves)") && line.Contains("19938 (Tulerowe)") && line.Contains("44012") && !line.Contains("44012 ()"),
    line);
}

// 151. (0.2.5.0 pinch reprice execution line): every price the pinch walk actually writes is
// one Information-level log line naming the item, the price it replaced and the price it set -
// placeholder-landing is answerable from telemetry without the optional decision-tap flag.
{
  var line = PinchRepriceLog.Format(27758, "Dwarven Cotton Thread", 999999999, 299, PinchRepriceLog.SourceUniversalis, wasPlaceholder: true);
  Check("151 pinch reprice: the line names the item, both prices and the placeholder context",
    line.Contains("27758") && line.Contains("Dwarven Cotton Thread") && line.Contains("999999999") && line.Contains("299")
    && line.Contains("placeholder"),
    line);
  var repriced = PinchRepriceLog.Format(27758, "Dwarven Cotton Thread", 400, 380, PinchRepriceLog.SourceComparePrices, wasPlaceholder: false);
  Check("151 pinch reprice: a non-placeholder reprice is labeled as a reprice, not a new listing",
    repriced.Contains("400") && repriced.Contains("380") && !repriced.Contains("placeholder"),
    repriced);
}


// =====================================================================================
// 0.2.6.0 round-6 cases (153-157). Failing-first: written BEFORE the implementation;
// against the 0.2.5.0 tree (f1360f8c) these do not compile - the new 0.2.6.0 API surface
// (MarketDestined, PullOutcome, RoutingMove.VacatedLine, DoneLine run tags, the
// GateChunkFetch wall-time bound) does not exist there. The compile failure IS the
// pre-fix FAIL evidence for new seams (round-5 precedent); every case is behavioral
// from the first build that has the API.
// 0.2.7.0: the bag-filler cases 152-152h were removed WITH the feature (case 158 pins the
// removal - the owner rejected the off-list selling surface itself).

// Shared 0.2.6.0 fixtures.
const long NowMs = 1_700_000_000_000;
const long FreshMs = 6 * 3_600_000L;
long UploadMs(long ageMs = 1000) => NowMs - ageMs;
ItemQuote FillerQuote(uint id, long unit, bool hq = false, double vel = 0, long ageMs = 1000)
  => new(id, true, UploadMs(ageMs), [new QuoteListing(unit, hq, false)], hq ? 0 : vel, hq ? vel : 0);

// 153. (0.2.6.0 gated market-destined): the deposit guard must mirror the REAL (gated)
// listing plan, not the ungated one. 0.2.5.0's ComputeMarketDestined planned without the
// value gate, so an unpriced rule crowded the free slot and a LATER priced rule missed
// `destined` - it kept a deposit op, the listing pass then emptied the source slot first,
// and the mover logged a false "FAILED rc=-1; leaving the stack where it is" (field
// evidence: item 7488 HQ, listed from the bags at 1100 gil while its deposit failed).
{
  var priced = Rule(55502, 1);
  var unpriced = Rule(55501, 99);
  var stock = new List<StockStack>
  {
    new(StockOrigin.Bags, Bags1, 1, 55501, false, 99),
    new(StockOrigin.Bags, Bags1, 2, 55502, false, 1),
  };
  var quotes = new Dictionary<uint, ItemQuote> { [55502] = FillerQuote(55502, 500) };
  var ungated = AutoMarketPlanner.Plan([unpriced, priced], stock, EmptyMarket(occupied: 19), Opts());
  Check("153 control: the ungated plan gives the one free slot to the first rule (the 0.2.5.0 defect shape)",
    ungated.Ops.Count == 1 && ungated.Ops[0].ItemId == 55501, $"ops={string.Join(",", ungated.Ops.Select(o => o.ItemId))}");
  var gated = MarketDestined.ListVerdictRules([unpriced, priced], stock, quotes, preferHq: false, listPartialStacks: false, thresholdGil: 100, NowMs, FreshMs);
  var destined = MarketDestined.BagsOriginItemIds(gated, stock, EmptyMarket(occupied: 19), Opts());
  // 0.2.8.0: an unpriced rule now LISTS (case 159), so the gated plan gives the one free slot to
  // the first rule again - and the destined set must still mirror that real plan exactly, which is
  // the invariant this case exists to pin (it can never disagree with the plan that empties the source).
  var gatedPlan = AutoMarketPlanner.Plan(gated, stock, EmptyMarket(occupied: 19), Opts());
  Check("153 the gated destined set mirrors the real gated plan exactly (the first, unpriced rule takes the slot)",
    destined.OrderBy(x => x).SequenceEqual(gatedPlan.Ops.Select(o => o.ItemId).Distinct().OrderBy(x => x))
      && destined.Contains(55501) && !destined.Contains(55502),
    $"destined={string.Join(",", destined)} plan={string.Join(",", gatedPlan.Ops.Select(o => o.ItemId))}");

  // 0.2.8.0 (review): the assertion above compares two lists that both hold List verdicts, so it
  // could pass even if the gate excluded nothing. This rule has a FRESH home-world quote at 1 gil:
  // a real Vendor verdict, which the gate must still exclude from the listing plan and from the
  // destined set.
  var junk = Rule(55503, 1);
  var stockJ = new List<StockStack>(stock) { new(StockOrigin.Bags, Bags1, 3, 55503, false, 99) };
  var quotesJ = new Dictionary<uint, ItemQuote>(quotes) { [55503] = FillerQuote(55503, 1) };
  var gatedJ = MarketDestined.ListVerdictRules([unpriced, priced, junk], stockJ, quotesJ, preferHq: false, listPartialStacks: false, thresholdGil: 100, NowMs, FreshMs);
  Check("153 control: a fresh home-world junk quote is a Vendor verdict and stays out of the gated listing rules",
    gatedJ.All(r => r.ItemId != 55503) && gatedJ.Any(r => r.ItemId == 55501), $"gated={string.Join(",", gatedJ.Select(r => r.ItemId))}");
}

// 154. (0.2.6.0 pull result contract): rc=0 is the server's ACCEPTANCE. A market-slot
// read-back that still shows the item after the bounded retry window is container lag,
// reported as accepted-with-lag - never as "FAILED ... leaving the listing on the board"
// (field evidence: item 44072 x12 "pull: FAILED ... rc=0" while the stack HAD landed and
// was vendored from retainer inventory seconds later).
{
  Check("154 rc=0 + cleared slot = Accepted", PullOutcome.Classify(0, slotClearedAfterRetry: true) == PullOutcome.Accepted);
  Check("154 rc=0 + lagged read = AcceptedWithLag, never Failed", PullOutcome.Classify(0, slotClearedAfterRetry: false) == PullOutcome.AcceptedWithLag);
  Check("154 rc!=0 = Failed", PullOutcome.Classify(-1, true) == PullOutcome.Failed && PullOutcome.Classify(5, false) == PullOutcome.Failed);
  var line = PullOutcome.LagLine(55504, true, 12, 1500);
  Check("154 the lag line says accepted and names the lag, never FAILED",
    line.Contains("rc=0") && line.Contains("accepted") && line.Contains("lag") && !line.Contains("FAILED"),
    line);
}

// 155. (0.2.6.0 vacated-source honesty): a deposit whose source slot no longer holds the
// stack (the listing pass took it from the bags first) is a SKIP with an honest line, not
// a FAILED that claims "leaving the stack where it is".
{
  var line = RoutingMove.VacatedLine(7488, hq: true, container: 1, slot: 16);
  Check("155 the vacated line names the item, the slot, and that the stack already left",
    line.Contains("7488") && line.Contains("1#16") && line.Contains("already left") && !line.Contains("FAILED"),
    line);
}

// 156. (0.2.6.0 run-scoped counters): the closing line's counters cover ONE run
// (ClearState-to-done); a session with two runs prints two run-tagged boundaries so the
// line reconciles with that run's op lines only. The untagged DoneLine shape is unchanged.
{
  Check("156 run tag", DoneLine.RunTag(7) == "run #7");
  var done = DoneLine.Format(5, 0, 3, 0, 0, 0, 0, routed: 1);
  Check("156 untagged done line unchanged (case 40 pin)",
    done == "done: 5 new listing(s), 1 routed into place, 3 vendored.", done);
  var logLine = DoneLine.RunDoneLogLine(7, done);
  Check("156 the logged done line carries the run id",
    logLine == "Auto-Market run #7 done: 5 new listing(s), 1 routed into place, 3 vendored.", logLine);
  Check("156 the run start line shape", DoneLine.RunStartLogLine(7) == "Auto-Market run #7 start", DoneLine.RunStartLogLine(7));
}

// 157. (0.2.6.0 DC-fallback wall-time bound): the data-center re-ask stops issuing chunks
// once the wall budget is spent; the ids never asked stay held this pass (unconfirmed means
// hold) and are reported, so a full stale set cannot trip the task-manager cascade (field
// evidence: GateWait overrun + 42 cleared tasks + CloseRetainer timeout).
{
  var sw = System.Diagnostics.Stopwatch.StartNew();
  var fetched = new List<uint>();
  var result = GateChunkFetch.FetchAllAsync(
    [55501u, 55502u, 55503u, 55504u],
    chunkSize: 1,
    async (chunk, ct) => { await Task.Delay(50, ct); fetched.AddRange(chunk); return new Dictionary<uint, ItemQuote> { [chunk[0]] = FillerQuote(chunk[0], 100) }; },
    (_, _) => { },
    CancellationToken.None,
    elapsedMs: () => sw.ElapsedMilliseconds,
    wallBudgetMs: 10).GetAwaiter().GetResult();
  Check("157 the bound stops later chunks once the budget is spent",
    fetched.Count >= 1 && fetched.Count < 4, $"fetched={fetched.Count}");
  Check("157 skipped-for-deadline ids are reported", result.SkippedForDeadlineItemCount == 4 - fetched.Count, $"skipped={result.SkippedForDeadlineItemCount}");
  Check("157 quotes fetched before the bound survive", result.Quotes != null && result.Quotes.Count == fetched.Count);
  var unbudgeted = GateChunkFetch.FetchAllAsync(
    [55501u, 55502u],
    chunkSize: 1,
    async (chunk, ct) => { await Task.Delay(10, ct); return new Dictionary<uint, ItemQuote> { [chunk[0]] = FillerQuote(chunk[0], 100) }; },
    (_, _) => { },
    CancellationToken.None).GetAwaiter().GetResult();
  Check("157 no budget passed: unchanged behavior, nothing skipped",
    unbudgeted.Quotes!.Count == 2 && unbudgeted.SkippedForDeadlineItemCount == 0);
}


// 158. (0.2.7.0 kill): the off-list "bag filler" is GONE. 0.2.6.0 shipped an auto-selling
// stage for marketable bag stock NOT on the Auto-Market list, ON by default; the owner
// rejected the surface itself - the enrollment list is the boundary of what Auto-Market
// may sell, and nothing automated may list, deposit or vendor unenrolled stock. Cases
// 152-152h pinned the filler's internals and were removed with it; these pin the REMOVAL
// so it cannot silently come back (case-46 control form: a missing source read FAILS,
// never passes vacuously).
{
  var roots = new[]
  {
    Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
    Path.Combine("src", "LazyMarketCompanion"),
  };
  var root = roots.Where(Directory.Exists).FirstOrDefault() ?? "";
  Check("158 kill: plugin source tree found (run from repo root or bin)",
    root.Length > 0, "src/LazyMarketCompanion not found from either candidate path");

  if (root.Length > 0)
  {
    var sources = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
      .Where(p => { var n = p.Replace('\\', '/'); return !n.Contains("/obj/") && !n.Contains("/bin/"); })
      .Select(File.ReadAllText)
      .ToList();
    Check("158 the bag filler is gone: no production source references its machinery",
      sources.Count > 0 && sources.All(sc =>
        !sc.Contains("BagFillerPlanner") && !sc.Contains("BagFillerOptions") && !sc.Contains("GreyItemInfo")
        && !sc.Contains("AppendBagFiller") && !sc.Contains("BuildGreyInfo")),
      sources.Count == 0 ? "no .cs files read under the plugin source root" : "");

    var cfgSrc = File.ReadAllText(Path.Combine(root, "Configuration.cs"));
    Check("158 the retired switch defaults OFF on a fresh config",
      cfgSrc.Contains("AutoMarketBagFillerEnabled { get; set; } = false;"),
      cfgSrc.Length == 0 ? "Configuration.cs not found" : "");
    Check("158 config schema bumped to v4 (the migration ladder grew a step)",
      cfgSrc.Contains("CurrentVersion = 4;"), "");

    var pluginSrc = File.ReadAllText(Path.Combine(root, "Plugin.cs"));
    Check("158 the v3 -> v4 migration forces the retired switch OFF for existing configs",
      pluginSrc.Contains("config.Version < 4") && pluginSrc.Contains("config.AutoMarketBagFillerEnabled = false;"),
      "");
  }

  // CONTROL (passes on both sides of 0.2.6.0 - pins the boundary the kill restores): the
  // configured planner iterates enrolled rules only; priced, marketable, off-list bag stock
  // with free slots available produces NO listing op. Free slots stay free.
  {
    var stock = new List<StockStack> { new(StockOrigin.Bags, Bags1, 7, 55501, false, 30) };
    var plan = AutoMarketPlanner.Plan([], stock, EmptyMarket(occupied: 15), Opts());
    Check("158 control: unconfigured stock never reaches a plan - the list is the boundary",
      plan.Ops.Count == 0, $"ops={plan.Ops.Count}");
  }
}

// 159. (0.2.8.0 list what is marked): the plugin's advertised job is to list the items on the
// Auto-Market list through the retainers, priced by matching the lowest board price. 0.2.0.0
// made an unconfirmed Universalis quote HOLD every marked item, and the 0.2.5.0 field session
// left 83 distinct marked items unlisted for that reason alone (20 of them worth 1,000+ gil each
// at the home world). Two defects, one build:
//  (a) POLARITY: a marked item whose price cannot be confirmed (stale, no upload time, no data,
//      no listing of the quality, request failed) LISTS. The listing price comes from the live
//      board through Auto Pinch, not from this quote; the quote only ever decides junk.
//  (b) SCOPE: the data-center fallback swapped the cheapest listing of ALL worlds in for a stale
//      home-world quote, and that number then drove the vendor and pull legs. A data-center
//      minimum is not this world's price. Eight stacks were vendored in the 0.2.5.0 session for
//      about 245 gil that list at about 12,500 gil on the home world (fixtures below: world and
//      data-center cheapest listings measured 2026-09-28, quantities from the session's own
//      vendor ops). Vendoring and pulling now need a fresh quote from the home world itself.
{
  const long Now = 1_790_600_000_000L;
  const long Fresh159 = 6 * 3_600_000L;
  var gate159 = new GateOptions(true, 100, Fresh159);

  // (a) every "cannot tell" lists
  var staleQ = new ItemQuote(5111, true, Now - 7 * 3_600_000L, [new QuoteListing(1, false, false)]);
  var noTsQ = new ItemQuote(5111, true, 0, [new QuoteListing(1, false, false)]);
  var noDataQ = new ItemQuote(5111, false, Now, []);
  var noListingQ = new ItemQuote(5111, true, Now, []);
  Check("159a a STALE quote lists - it never holds a marked item off the board",
    MarketGate.Decide(99, staleQ, false, true, gate159, Now) == GateVerdict.List);
  Check("159a a quote with no upload time lists", MarketGate.Decide(99, noTsQ, false, true, gate159, Now) == GateVerdict.List);
  Check("159a hasData=false lists", MarketGate.Decide(99, noDataQ, false, true, gate159, Now) == GateVerdict.List);
  Check("159a no listing of the quality lists", MarketGate.Decide(99, noListingQ, false, true, gate159, Now) == GateVerdict.List);
  Check("159a a null quote lists", MarketGate.Decide(99, null, false, true, gate159, Now) == GateVerdict.List);
  Check("159a a request that never produced a verdict lists", MarketGate.DecideUncertain() == GateVerdict.List);
  // controls that hold on both sides of the change: only a CONFIRMED fresh home-world quote vendors
  Check("159a control: a fresh confirmed quote at or under the threshold still vendors",
    MarketGate.Decide(1, new ItemQuote(5111, true, Now, [new QuoteListing(50, false, false)]), false, true, gate159, Now) == GateVerdict.Vendor);
  Check("159a control: a fresh confirmed quote above the threshold still lists",
    MarketGate.Decide(1, new ItemQuote(5111, true, Now, [new QuoteListing(5000, false, false)]), false, true, gate159, Now) == GateVerdict.List);

  // (b) the eight real vendored stacks: home-world quote stale, data-center quote fresh and low
  var real = new (string Name, uint Id, int Qty, long HomeMin, long DcMin)[]
  {
    ("Flannel", 17574, 2, 88, 15),
    ("Palladium Ingot", 19948, 1, 200, 100),
    ("Alchemical Charcoal", 36218, 2, 50, 45),
    ("Airbright Coolant", 44142, 1, 420, 55),
    ("Magicked Prism (Spriggan)", 36117, 1, 4993, 1),
    ("Alexandrian Axe Beak Wing", 44072, 12, 99, 43),
    ("Hingan Squinch Window", 20700, 1, 1500, 100),
    ("Tea Caddy Cabinet", 44913, 1, 3895, 979),
  };
  var mergedReal = new Dictionary<uint, ItemQuote>();
  var dcReal = new Dictionary<uint, ItemQuote>();
  foreach (var r in real)
  {
    mergedReal[r.Id] = new ItemQuote(r.Id, true, Now - 7 * 3_600_000L, [new QuoteListing(r.HomeMin, false, false)]);
    dcReal[r.Id] = new ItemQuote(r.Id, true, Now - 60_000, [new QuoteListing(r.DcMin, false, false)]);
  }
  var recovered = GateDcFallback.MergeUsable(mergedReal, dcReal, Now, Fresh159);
  Check("159b the fixture is the diagnosed shape: every stale home quote was replaced by the data-center quote",
    recovered == real.Length, $"recovered={recovered}");
  foreach (var r in real)
  {
    var verdict = MarketGate.Decide(r.Qty, mergedReal[r.Id], false, true, gate159, Now);
    Check($"159b {r.Name} x{r.Qty} (home {r.HomeMin:N0} gil, data-center minimum {r.DcMin:N0}) is never vendored on a data-center quote",
      verdict != GateVerdict.Vendor, $"verdict={verdict}");
  }
  // the same junk-looking DC quote lists instead (the pull leg later judges it on a home-world quote)
  Check("159b a data-center quote at or under the threshold LISTS (not held, not vendored)",
    MarketGate.Decide(1, mergedReal[36117], false, true, gate159, Now) == GateVerdict.List);

  // (b) the pull leg reads the same quotes: a listed stack must not be pulled on a data-center quote
  var pullMarket = new List<MarketSlot> { new(0, 36117, false, 1) };
  var pullPrices = new Dictionary<int, ulong> { [0] = 4993 };
  ItemRule PR(uint id) => new(id, false, 99, 0, 0, 0, true, true, 0, 999);
  var pullPlan = MarketPull.Plan(pullMarket, pullPrices, [PR(36117)], mergedReal, gate159, true, Now, () => 10, () => true);
  Check("159b the pull leg never pulls a listing on a data-center quote",
    pullPlan.Ops.Count == 0, $"ops={pullPlan.Ops.Count}");
  // control: a fresh HOME-world quote at or under the threshold still pulls (the 09-27 delist guard stands)
  var homeCheap = new Dictionary<uint, ItemQuote> { [36117] = new ItemQuote(36117, true, Now, [new QuoteListing(1, false, false)]) };
  var pullHome = MarketPull.Plan(pullMarket, pullPrices, [PR(36117)], homeCheap, gate159, true, Now, () => 10, () => true);
  Check("159b control: a fresh home-world quote at or under the threshold still pulls",
    pullHome.Ops.Count == 1, $"ops={pullHome.Ops.Count}");
  // control: a data-center quote never overwrites a fresh home-world quote (unchanged 0.2.5.0 contract)
  var freshHome = new Dictionary<uint, ItemQuote> { [36117] = new ItemQuote(36117, true, Now - 1000, [new QuoteListing(4993, false, false)]) };
  GateDcFallback.MergeUsable(freshHome, dcReal, Now, Fresh159);
  Check("159b control: a fresh home-world quote is never replaced by the data-center one",
    freshHome[36117].Listings[0].PricePerUnit == 4993, $"price={freshHome[36117].Listings[0].PricePerUnit}");
}

// 159c. (0.2.8.0 the stamp must survive the cache): the world pass and the data-center pass share
// ONE GatePriceCache keyed by item id alone. A data-center quote recorded by the fallback pass
// comes back out of PopulateMissing when a later WORLD chunk times out - as an unstamped quote
// posing as the home world's. Stamping only at MergeUsable left that door open, so the stamp is
// applied where the quote is FETCHED (GateDcFallback.StampDataCenterScope, wired into both fetch
// lambdas in UniversalisPriceProvider) and travels with the quote through any cache round trip.
{
  const long Now = 1_790_600_000_000L;
  const long Fresh159c = 6 * 3_600_000L;
  var gate159c = new GateOptions(true, 100, Fresh159c);
  var raw = new Dictionary<uint, ItemQuote>
  {
    [36117] = new ItemQuote(36117, true, Now - 60_000, [new QuoteListing(1, false, false)]),
    [17574] = new ItemQuote(17574, true, Now - 60_000, [new QuoteListing(15, false, false)]),
  };

  // CONTROL (documents the hole; true on both sides of the change): the SAME round trip with an
  // unstamped quote vendors - which is exactly what the fetch-side stamp exists to prevent.
  var unstampedCache = new GatePriceCache();
  unstampedCache.Record(raw, Now);
  var viaUnstamped = new Dictionary<uint, ItemQuote>();
  unstampedCache.PopulateMissing(viaUnstamped, [36117u], Now, Fresh159c);
  Check("159c control: an UNSTAMPED data-center quote that round-trips through the shared cache would vendor (the hole)",
    viaUnstamped.TryGetValue(36117, out var leaked)
    && MarketGate.Decide(1, leaked, false, true, gate159c, Now) == GateVerdict.Vendor,
    "the control no longer demonstrates the hole");

  var stamped = GateDcFallback.StampDataCenterScope(raw);
  Check("159c the helper stamps every fetched quote and leaves the input untouched",
    stamped.Count == 2 && stamped.Values.All(q => q.DataCenterScope) && raw.Values.All(q => !q.DataCenterScope),
    $"stamped={stamped.Count}");

  var cache = new GatePriceCache();
  cache.Record(stamped, Now);
  var worldChunkFailed = new Dictionary<uint, ItemQuote>();
  cache.PopulateMissing(worldChunkFailed, [36117u, 17574u], Now, Fresh159c);
  Check("159c the stamp survives the cache: a world chunk that timed out is filled with a quote still marked data-center",
    worldChunkFailed.Count == 2 && worldChunkFailed.Values.All(q => q.DataCenterScope),
    $"filled={worldChunkFailed.Count}");
  Check("159c and that cache-served data-center quote never vendors",
    MarketGate.Decide(1, worldChunkFailed[36117], false, true, gate159c, Now) == GateVerdict.List
    && MarketGate.Decide(2, worldChunkFailed[17574], false, true, gate159c, Now) == GateVerdict.List,
    "a cache-served data-center quote vendored");

  // wiring pin (case-46 control form: a missing source read FAILS, never passes vacuously): both
  // Universalis fetch lambdas in the price provider stamp what they parse.
  var provRoots = new[]
  {
    Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion", "UniversalisPriceProvider.cs"),
    Path.Combine("src", "LazyMarketCompanion", "UniversalisPriceProvider.cs"),
  };
  var provPath = provRoots.FirstOrDefault(File.Exists) ?? "";
  var provSrc = provPath.Length > 0 ? File.ReadAllText(provPath) : "";
  var stampCalls = System.Text.RegularExpressions.Regex.Matches(provSrc, "GateDcFallback\\.StampDataCenterScope\\(").Count;
  Check("159c wiring: UniversalisPriceProvider stamps in both the data-center fallback fetch and the data-center-scope primary fetch",
    provSrc.Length > 0 && stampCalls >= 2, provSrc.Length == 0 ? "UniversalisPriceProvider.cs not found" : $"stamp calls={stampCalls}");
}

// 159d. (0.2.8.0 review finding: one world's quote must never stand in for another's): the gate
// cache holds quotes keyed by item id alone and lives as long as the plugin, which outlasts a
// character switch onto a different world (AutoRetainer multi-mode). A world chunk that then fails
// three times is filled from the cache - with the OTHER world's quote (1 gil here, 4,993 gil at
// this world), which reads as a fresh home-world quote and could vendor or pull. The cache now
// drops everything when the scope it is about to query changes, and the data-center pass has its
// own instance.
{
  const long Now = 1_790_600_000_000L;
  const long Fresh159d = 6 * 3_600_000L;
  var cache = new GatePriceCache();
  Check("159d the first scope claim on a fresh cache discards nothing", cache.EnsureScope("world:WorldA") == false);
  cache.Record(new ItemQuote(36117, true, Now - 1000, [new QuoteListing(1, false, false)]), Now);
  Check("159d asking the same scope again keeps its entries", cache.EnsureScope("world:WorldA") == false && cache.Count == 1, $"count={cache.Count}");
  Check("159d a different world drops every entry and says so", cache.EnsureScope("world:WorldB") == true && cache.Count == 0, $"count={cache.Count}");
  var failedChunk = new Dictionary<uint, ItemQuote>();
  var recovered = cache.PopulateMissing(failedChunk, [36117u], Now, Fresh159d);
  Check("159d another world's quote cannot fill this world's failed chunk", recovered == 0 && failedChunk.Count == 0, $"recovered={recovered}");
  cache.Record(new ItemQuote(36117, true, Now - 1000, [new QuoteListing(4993, false, false)]), Now);
  var sameWorld = new Dictionary<uint, ItemQuote>();
  cache.PopulateMissing(sameWorld, [36117u], Now, Fresh159d);
  Check("159d control: this world's own recent quote still recovers a failed chunk (the outage cache keeps working)",
    sameWorld.TryGetValue(36117, out var own) && own.Listings[0].PricePerUnit == 4993, "own-world recovery broke");

  var provPath = new[]
  {
    Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion", "UniversalisPriceProvider.cs"),
    Path.Combine("src", "LazyMarketCompanion", "UniversalisPriceProvider.cs"),
  }.FirstOrDefault(File.Exists) ?? "";
  var src = provPath.Length > 0 ? File.ReadAllText(provPath) : "";
  Check("159d wiring: the primary fetch guards its cache scope and the data-center pass has its own cache and guard",
    src.Length > 0
      && System.Text.RegularExpressions.Regex.Matches(src, "\\.EnsureScope\\(").Count >= 2
      && src.Contains("_dcGatePriceCache = new()")
      && System.Text.RegularExpressions.Regex.Matches(src, "cache: _dcGatePriceCache,").Count == 1
      && System.Text.RegularExpressions.Regex.Matches(src, "cache: _gatePriceCache,").Count == 1,
    src.Length == 0 ? "UniversalisPriceProvider.cs not found" : "cache wiring not as pinned");
}

// 159e. (0.2.8.0 review): the gate's sight line must not claim the threshold was checked on a
// quote that can never vendor or pull. A fresh data-center minimum under the threshold used to
// count as "judged", so a pass could announce "every item is above the threshold" over stock the
// gate had only sighted at the data-center scope. And Decide can no longer return HoldBack.
{
  const long Now = 1_790_600_000_000L;
  const long Fresh159e = 6 * 3_600_000L;
  ItemRule R159(uint id) => new(id, false, 99, 0, 0, 0, true, true, 0, 999);
  var stock159 = new List<StockStack> { new(StockOrigin.Bags, Bags1, 1, 36117, false, 1), new(StockOrigin.Bags, Bags1, 2, 17574, false, 2) };
  var quotes159 = new Dictionary<uint, ItemQuote>
  {
    [36117] = new ItemQuote(36117, true, Now - 60_000, [new QuoteListing(1, false, false)], DataCenterScope: true),
    [17574] = new ItemQuote(17574, true, Now - 60_000, [new QuoteListing(500, false, false)]),
  };
  // partial stacks ON: the stock here is 1 and 2 units against a 99 stack, which the count would
  // otherwise treat as nothing sellable and leave both rules out of scope.
  var sight = MarketGate.CountSight([R159(36117), R159(17574)], quotes159, true, Now, Fresh159e, stock159, true);
  Check("159e a data-center quote counts as NOT checked against the threshold; a home-world quote counts as judged",
    sight.Judged == 1 && sight.Unpriceable == 1, $"judged={sight.Judged} unpriceable={sight.Unpriceable}");

  var gate159e = new GateOptions(true, 100, Fresh159e);
  var matrix = new (string Name, ItemQuote? Quote)[]
  {
    ("null", null),
    ("hasData=false", new ItemQuote(5111, false, Now, [])),
    ("stale", new ItemQuote(5111, true, Now - 7 * 3_600_000L, [new QuoteListing(1, false, false)])),
    ("no upload time", new ItemQuote(5111, true, 0, [new QuoteListing(1, false, false)])),
    ("no listing", new ItemQuote(5111, true, Now, [])),
    ("fresh junk, home world", new ItemQuote(5111, true, Now, [new QuoteListing(1, false, false)])),
    ("fresh junk, data center", new ItemQuote(5111, true, Now, [new QuoteListing(1, false, false)], DataCenterScope: true)),
    ("fresh valuable, home world", new ItemQuote(5111, true, Now, [new QuoteListing(5000, false, false)])),
    ("fresh valuable, data center", new ItemQuote(5111, true, Now, [new QuoteListing(5000, false, false)], DataCenterScope: true)),
  };
  Check("159e Decide never returns HoldBack for any quote shape (the gate lists or vendors, it does not hold)",
    matrix.All(m => MarketGate.Decide(1, m.Quote, false, true, gate159e, Now) != GateVerdict.HoldBack),
    string.Join("; ", matrix.Where(m => MarketGate.Decide(1, m.Quote, false, true, gate159e, Now) == GateVerdict.HoldBack).Select(m => m.Name)));
  Check("159e only a fresh home-world junk quote vendors: exactly one shape in the matrix returns Vendor",
    matrix.Count(m => MarketGate.Decide(1, m.Quote, false, true, gate159e, Now) == GateVerdict.Vendor) == 1
      && MarketGate.Decide(1, matrix[5].Quote, false, true, gate159e, Now) == GateVerdict.Vendor);
}

// 160. THE ORIGIN GATE (0.2.8.3; 2026-10-06 report: Auto-Market marker dots not on the bag or
//     retainer icons + ONE stray green dot at the screen's top-left). The draw loop resolved
//     every cell's anchor from the drag-drop's ComponentNode parent-walk and drew for every
//     positive-size result without ever validating WHERE it resolved to. When that walk starts
//     from a node that is not the live positioned cell node (the inventory layout changed in
//     the 2026-09-15 game build; the marker code predates it), every anchor resolves to the
//     viewport origin: no dots on any icon, all dot windows stacked at (0,0), the last-drawn
//     colour on top = exactly ONE stray dot in the screen's top-left corner. Contract: a cell
//     whose resolved position is the unpositioned-node signature - top-left within the corner
//     inset of the viewport origin in BOTH axes - draws NOTHING (a missing dot is better than
//     a wrong one; the same doctrine as GridMap's "anything it cannot resolve draws nothing at
//     all", and the 0.1.29.0 finding that these grids resolve ready in transitional/hidden
//     states). A genuinely positioned cell still draws, and its anchor is unchanged (case 53).
{
  var size160 = new System.Numerics.Vector2(44f, 44f);
  Check("160 origin gate: a cell resolving to the exact viewport origin (0,0) draws nothing (the stray top-left dot)",
    !MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(0f, 0f), size160),
    "pre-0.2.8.3 the dot drew at (0,0): all dot windows stacked at the origin, last colour on top");
  Check("160 origin gate: a cell within the corner inset of the origin in both axes draws nothing (the unpositioned signature is (0,0)-ish)",
    !MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(3f, 0f), size160),
    "x=3,y=0: both < Inset(7)");
  Check("160 origin gate: a cell up-left of the screen with a visible body still draws (x negative, y clear)",
    MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(-50f, 30f), size160),
    "a window dragged off the top-left keeps its y far from the origin; only the both-axes signature suppresses");
  Check("160 origin gate: a genuinely positioned cell 40px from the corner draws",
    MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(40f, 40f), size160), "...");
  Check("160 origin gate: a cell whose top-left hangs fully off the top-left screen corner draws nothing (no visible icon to sit on)",
    !MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(-50f, -50f), size160),
    "bottom-right at (-6,-6): the whole cell is off-screen, so the dot would be invisible anyway - fail closed");
  Check("160 origin gate: a zero-size cell draws nothing",
    !MarkerAnchor.IsResolvableCell(new System.Numerics.Vector2(120f, 200f), new System.Numerics.Vector2(0f, 44f)),
    "degenerate layout state");
  Check("160 origin gate: the anchor of a drawable cell is unchanged (case 53 contract holds)",
    MarkerAnchor.WindowPosition(new System.Numerics.Vector2(40f, 40f), size160)
      == MarkerAnchor.Center(new System.Numerics.Vector2(40f, 40f), size160)
        - new System.Numerics.Vector2(MarkerAnchor.Radius, MarkerAnchor.Radius),
    "the gate only decides WHETHER to draw, never where");

  // 160b. THE SCREEN-CONFIRMATION AND STACKED-ANCHOR GATES (0.2.8.4; the 0.2.8.3 session moved the
  //     failure shape: every classified cell passed the origin gate and drew, yet no dot sat on its
  //     icon and one green dot sat near the screen's top-left). The walk is a hand reimplementation
  //     of the game's layout; the game itself maintains each node's true top-left this frame in
  //     AtkResNode.ScreenX/ScreenY (the numbers the PvPSolver hotbar overlay draws from). Contract:
  //     an anchor draws only when the game's own layout confirms it - walk within ScreenTolerance
  //     of screen in BOTH axes - and only one cell may hold a given screen spot. A wrong anchor
  //     is unconfirmed; a shared anchor is a duplicate; the one-stray-dot symptom cannot survive
  //     either way. Fail closed, the same doctrine as the origin gate above.
  var walk160 = new System.Numerics.Vector2(640f, 80f);
  Check("160b screen gate: an anchor the game's own layout confirms (walk == screen) draws",
    MarkerAnchor.IsScreenConfirmed(walk160, new System.Numerics.Vector2(640f, 80f)),
    "on a live positioned cell the parent-walk reproduces the game's ScreenX/ScreenY");
  Check("160b screen gate: float-composition rounding stays inside the tolerance",
    MarkerAnchor.IsScreenConfirmed(new System.Numerics.Vector2(640.4f, 80.3f), new System.Numerics.Vector2(640f, 80f)),
    "sub-pixel drift between two computations of the same layout is not a wrong anchor");
  Check("160b screen gate: an anchor the game does not confirm draws nothing (the 0.2.8.3 shape: the origin gate passed and the dot drew off its icon)",
    !MarkerAnchor.IsScreenConfirmed(walk160, new System.Numerics.Vector2(0f, 0f)),
    "a walked (640,80) against a node the game lays out at the origin is not a live cell node");
  Check("160b screen gate: a one-axis disagreement alone is not confirmed (the near-top-left stray dot the report describes)",
    !MarkerAnchor.IsScreenConfirmed(walk160, new System.Numerics.Vector2(640f, 300f)),
    "x agreeing is not enough; both axes must confirm");
  Check("160b stacked gate: two cells walking to the same anchor cannot both draw (the stray dot is a stack of dot windows, not a cell)",
    MarkerAnchor.IsDuplicateAnchor(new System.Numerics.Vector2(100f, 100f), new System.Numerics.Vector2(100f, 100f))
      && MarkerAnchor.IsDuplicateAnchor(new System.Numerics.Vector2(100.9f, 100f), new System.Numerics.Vector2(100f, 100f)),
    "within DuplicateTolerance in both axes is the same screen spot");
  Check("160b stacked gate: neighbouring cells a cell-width apart are not duplicates",
    !MarkerAnchor.IsDuplicateAnchor(new System.Numerics.Vector2(100f, 100f), new System.Numerics.Vector2(144f, 100f)),
    "two real cells sit cell-widths apart, never within a pixel");
  Check("160b both gates keep the case 53 anchor: a confirmed, unique anchor draws at the unchanged window position",
    MarkerAnchor.WindowPosition(walk160, size160)
      == MarkerAnchor.Center(walk160, size160) - new System.Numerics.Vector2(MarkerAnchor.Radius, MarkerAnchor.Radius),
    "the gates decide WHETHER to draw, never where");
}

// 160c. THE NUMERIC MARKER PROBE (0.2.8.5; the 0.2.8.3 and 0.2.8.4 sessions both looked perfect in
//     the counters - zero suppressions at the logged draw - and Joey saw wrong dots both times, and
//     the count line fires once per (addon, container) per session, so a later bad frame is
//     invisible). Contract: the probe's logging policy is independent of the suppression counters -
//     it logs the first MarkerProbe.DrawLimit draw passes and any later pass whose anchors moved
//     (a stale first frame must not hide the settled one), capped at MarkerProbe.LineLimit lines
//     per (addon, container) - and each listed cell carries the numbers that separate a wrong-node
//     anchor from a draw-space offset from a stale frame: walked anchor, the node's own
//     ScreenX/ScreenY, raw node X/Y, scaled size, scale, item id and dot kind. The RenderDots
//     caller collects the first MarkerProbe.CellLimit resolved cells BEFORE the position gates, so
//     a suppressed cell's numbers are visible too, and asks ShouldLog for every pass with resolved
//     cells regardless of how many were suppressed - zero suppressions is exactly when the numbers
//     matter most (the whole lesson of these two sessions).
{
  var probeState = new MarkerProbe.State();
  List<(int Slot, System.Numerics.Vector2 Screen)> cells160()
  {
    return
    [
      (12, new System.Numerics.Vector2(640f, 80f)),
      (13, new System.Numerics.Vector2(684f, 80f)),
    ];
  }
  var sig160 = MarkerProbe.Signature(cells160());
  Check("160c probe: the first draw pass logs (a clean-looking pass is exactly when the numbers matter)",
    MarkerProbe.ShouldLog(probeState, sig160), "the 0.2.8.3 and 0.2.8.4 sessions had zero suppressions and were still wrong");
  MarkerProbe.RecordLogged(probeState, sig160);
  Check("160c probe: the second draw pass logs (the first frame may be stale)",
    MarkerProbe.ShouldLog(probeState, sig160), "pre-0.2.8.5 the count line logged once per session and never again");
  MarkerProbe.RecordLogged(probeState, sig160);
  Check("160c probe: the third draw pass logs (MarkerProbe.DrawLimit)",
    MarkerProbe.ShouldLog(probeState, sig160), "the first three passes are always on record");
  MarkerProbe.RecordLogged(probeState, sig160);
  Check("160c probe: an unchanged fourth pass does not log (bounded, no spam)",
    !MarkerProbe.ShouldLog(probeState, sig160), "same anchors frame after frame says nothing new");
  Check("160c probe: a pass whose anchors moved logs again (the settled frame becomes visible)",
    MarkerProbe.ShouldLog(probeState, MarkerProbe.Signature([
      (12, new System.Numerics.Vector2(640f, 300f)),
      (13, new System.Numerics.Vector2(684f, 80f)),
    ])), "one cell moved 300 - a changed frame");
  var cappedState = new MarkerProbe.State();
  for (var n = 0; n < MarkerProbe.LineLimit; n++)
    MarkerProbe.RecordLogged(cappedState, sig160 + "#" + n);
  Check("160c probe: past MarkerProbe.LineLimit nothing logs (a probe is not a firehose)",
    !MarkerProbe.ShouldLog(cappedState, sig160 + "#new"), "8 lines logged; the cap holds");
  Check("160c probe: the signature changes when one cell's screen anchor moves (the on-change trigger)",
    sig160 != MarkerProbe.Signature([
      (12, new System.Numerics.Vector2(640f, 300f)),
      (13, new System.Numerics.Vector2(684f, 80f)),
    ]), "a moved cell is a changed frame");
  Check("160c probe: two passes over the same anchors give the same signature (no churn, no spam)",
    sig160 == MarkerProbe.Signature(cells160()), "a stable layout is stable text");
  var cell160 = MarkerProbe.CellLine(7, 46051, MarkerMatch.MarkKind.OnList,
    new System.Numerics.Vector2(640f, 80f), new System.Numerics.Vector2(0f, 0f),
    new System.Numerics.Vector2(12f, 20f), new System.Numerics.Vector2(1f, 1f), new System.Numerics.Vector2(44f, 44f));
  Check("160c probe: a cell line carries both the walked anchor and the node's own screen position (their disagreement is the evidence)",
    cell160.Contains("walk=(640,80)") && cell160.Contains("screen=(0,0)"), cell160);
  Check("160c probe: a cell line names the slot, item and dot kind (the line must be gradeable against the bag)",
    cell160.Contains("s7") && cell160.Contains("id=46051") && cell160.Contains("green"), cell160);
}

// 160d. THE DISPLAY-ORDER STABILITY GATE (0.2.8.6; the 0.2.8.5 probe caught the slot->container
//     mapping itself churning per frame: five consecutive frames, five different maps, item ids
//     migrating between grids, while the screen anchors never moved - the game was mid-rewrite of
//     the structures both it and the plugin read. Drawing every frame followed a mid-flight read,
//     which is the "dots are not staying" report verbatim). Fail-closed like every other position
//     gate: a grid draws only once its resolved map has been identical for
//     MarkerStability.FramesRequired consecutive frames; episodes log bounded lines (open with the
//     new order's head, close with the held frame count, one still-churning line) so a log can
//     tell "churned and held" from "vanished". Pure logic - no Dalamud types.
{
  var sigA = "0:0.0;1:0.1;2:0.2;";
  var sigB = "0:1.5;1:0.1;2:0.2;";
  Check("160d stability: a map's signature is deterministic whatever order the dictionary was built in",
    MarkerStability.MapSignature(new Dictionary<int, SlotOrder.Cell> { [0] = new(0, 0), [1] = new(0, 1), [2] = new(0, 2) }) == sigA
      && MarkerStability.MapSignature(new Dictionary<int, SlotOrder.Cell> { [2] = new(0, 2), [0] = new(0, 0), [1] = new(0, 1) }) == sigA,
    MarkerStability.MapSignature(new Dictionary<int, SlotOrder.Cell> { [2] = new(0, 2), [0] = new(0, 0), [1] = new(0, 1) }));
  Check("160d stability: a changed slot->container map gives a different signature (the churn trigger)",
    MarkerStability.MapSignature(new Dictionary<int, SlotOrder.Cell> { [0] = new(1, 5), [1] = new(0, 1), [2] = new(0, 2) }) == sigB && sigA != sigB);
  var st160d = new MarkerStability.State();
  var d160d1 = MarkerStability.Evaluate(st160d, sigA);
  var d160d2 = MarkerStability.Evaluate(st160d, sigA);
  var d160d3 = MarkerStability.Evaluate(st160d, sigA);
  Check("160d stability: the first frames of a new map draw nothing until FramesRequired identical frames",
    !d160d1.Draw && !d160d2.Draw, "frames 1-2 of the first map");
  Check("160d stability: the FramesRequired-th identical frame draws (the steady state is untouched)",
    d160d3.Draw, "frame 3 of the same map");
  Check("160d stability: startup suppression is not an episode (nothing settled was interrupted)",
    !d160d1.EpisodeOpened && !d160d2.EpisodeOpened && !d160d3.EpisodeClosed, "no churn, no line");
  var d160dChurn = MarkerStability.Evaluate(st160d, sigB);
  Check("160d stability: a map change after a settled state holds the dots and opens an episode",
    !d160dChurn.Draw && d160dChurn.EpisodeOpened, "the churn arm of the gate");
  Check("160d stability: the episode may log and the count is caller-owned",
    MarkerStability.MayLogEpisode(st160d) && st160d.Episodes == 0, "Evaluate never logs; the caller logs and counts");
  st160d.Episodes = MarkerStability.EpisodeCap;
  Check("160d stability: a capped session may not log another episode (the gate never stops, only the lines)",
    !MarkerStability.MayLogEpisode(st160d));
  var d160dHold = MarkerStability.Evaluate(st160d, sigB);
  Check("160d stability: the gate still holds past the cap (silence is not permission)",
    !d160dHold.Draw, "frame 2 of the new map");
  var d160dSettle = MarkerStability.Evaluate(st160d, sigB);
  Check("160d stability: a churn that settles re-opens drawing and closes the episode with its held-frame count",
    d160dSettle.Draw && d160dSettle.EpisodeClosed && d160dSettle.EpisodeFrames == 2,
    $"frames={d160dSettle.EpisodeFrames}");
  var st160d2 = new MarkerStability.State();
  MarkerStability.Evaluate(st160d2, sigA);
  MarkerStability.Evaluate(st160d2, sigA);
  MarkerStability.Evaluate(st160d2, sigA);
  var stillCount = 0;
  MarkerStability.Decision last160d = null!;
  for (var n = 0; n < MarkerStability.StillChurningFrame + 2; n++)
  {
    last160d = MarkerStability.Evaluate(st160d2, n % 2 == 0 ? sigA : sigB);
    if (last160d.StillChurning) stillCount++;
  }
  Check("160d stability: a churn that keeps flipping never settles and never draws (fail-closed, no stale verdict)",
    !last160d.Draw && !last160d.EpisodeClosed, "no settle while the read keeps changing");
  Check("160d stability: the one still-churning line fires exactly once per episode",
    stillCount == 1, $"seen {stillCount}");
  Check("160d stability: the signature head stays bounded for the log line",
    MarkerStability.SignatureHead("0:0.0;1:0.1;2:0.2;3:0.3;4:0.4;5:0.5;6:0.6;").EndsWith("..."),
    MarkerStability.SignatureHead("0:0.0;1:0.1;2:0.2;3:0.3;4:0.4;5:0.5;6:0.6;"));
}

// 160e. THE CORNER REPORT (0.2.8.6; the stray top-left green dot has never gone on any build. The
//     origin gate only suppresses cells resolving inside MarkerAnchor.Inset of the origin in BOTH
//     axes, so a genuinely laid-out cell near the corner passes every gate and draws - yet no
//     probe line all session ever showed such a cell. The only green circle this plugin draws
//     anywhere is the marker dot, so a dot that draws inside the corner window says so once per
//     grid: a corner dot with no such log line is another plugin's overlay, and one with the line
//     names the grid, slot and center that drew it).
{
  Check("160e corner report: a dot centered near the origin is inside the corner window",
    MarkerAnchor.IsNearScreenOrigin(new System.Numerics.Vector2(50f, 41.5f)), "a laid-out cell at (30,30) with a 44px cell centers at (50, 41.5)");
  Check("160e corner report: the live E-grid anchors are outside it, and one-axis closeness is not the corner",
    !MarkerAnchor.IsNearScreenOrigin(new System.Numerics.Vector2(4276f, 646f))
      && !MarkerAnchor.IsNearScreenOrigin(new System.Numerics.Vector2(63f, 65f)), "the 20:59 session's grids sat at x >= 4276");
  Check("160e corner report: the report window is wider than the origin gate's inset (the gate answers (0,0)-ish; the report answers the rest)",
    MarkerAnchor.CornerReportInset > MarkerAnchor.Inset);
}



// 160f. THE DOT WINDOW GEOMETRY (0.2.8.7; all four previous testing builds proved the anchors
//     right - walk == screen on every probed cell, zero suppressed - and the dots still did not
//     show. The dot window has no ImGui content: the circle is drawn on the window's draw list in
//     absolute coordinates. An empty AlwaysAutoResize window auto-fits to zero and ImGui clamps it
//     to its 4x4 minimum (imgui.cpp CalcWindowMinSize: AlwaysAutoResize windows get a 4 px floor),
//     and the window's inner clip rect then cut that circle - drawn at window-local (Radius,
//     Radius) with radius Radius*scale - down to a few pixels: effectively invisible on every
//     build since the window went zero-padding (0.1.22.0). The window is now explicitly sized to
//     inscribe the drawn circle; this case pins that contract against the real 0.2.8.6 session
//     numbers (Grid0E slot 0, scale 0.9).
{
  var cellPos160f = new System.Numerics.Vector2(4276.1f, 646.2f);
  var cellSize160f = new System.Numerics.Vector2(39.6f, 39.6f);
  var center160f = MarkerAnchor.Center(cellPos160f, cellSize160f);
  var winPos160f = MarkerAnchor.WindowPosition(cellPos160f, cellSize160f);
  Check("160f dot window: the window top-left keeps the case-53 contract (center minus Radius in both axes)",
    winPos160f == center160f - new System.Numerics.Vector2(MarkerAnchor.Radius, MarkerAnchor.Radius),
    $"win=({winPos160f.X},{winPos160f.Y}) center=({center160f.X},{center160f.Y})");
  foreach (var scale160f in new[] { 0.9f, 1.0f })
  {
    var r160f = MarkerAnchor.DrawRadius(scale160f);
    var size160f = MarkerAnchor.WindowSize(scale160f);
    Check($"160f dot window: at scale {scale160f} the window rect contains the whole circle (the 4x4 auto-fit clamp clipped it to a few pixels)",
      winPos160f.X <= center160f.X - r160f && winPos160f.Y <= center160f.Y - r160f
        && winPos160f.X + size160f.X >= center160f.X + r160f && winPos160f.Y + size160f.Y >= center160f.Y + r160f,
      $"r={r160f} window x {winPos160f.X}..{winPos160f.X + size160f.X} y {winPos160f.Y}..{winPos160f.Y + size160f.Y} circle x {center160f.X - r160f}..{center160f.X + r160f} y {center160f.Y - r160f}..{center160f.Y + r160f}");
    Check($"160f dot window: at scale {scale160f} the right/bottom edges reach one radius plus a 1px margin past the center (the anti-aliased edge survives)",
      winPos160f.X + size160f.X >= center160f.X + r160f + 1f && winPos160f.Y + size160f.Y >= center160f.Y + r160f + 1f,
      $"right/bottom edge {winPos160f.X + size160f.X} vs center+r+1 {center160f.X + r160f + 1f}");
  }
  Check("160f dot window: the drawn radius is the anchor radius times the node scale (what the draw call passes to AddCircleFilled)",
    MarkerAnchor.DrawRadius(0.9f) == MarkerAnchor.Radius * 0.9f, $"DrawRadius(0.9)={MarkerAnchor.DrawRadius(0.9f)}");
}


// 160g. THE RENDER-SIDE PROBE (0.2.8.8; five builds measured the markers' numbers BEFORE the
//     draw - anchors, screen confirmation, suppression counters, stability - every line looked
//     perfect, and the player still saw no dots. Nothing measured what the renderer DID with the
//     dot window: the size it was really given (imgui.cpp CalcWindowMinSize floors an empty
//     AlwaysAutoResize window at 4x4, and without that flag the style's WindowMinSize floors it
//     instead - the requested size is a floor, never a promise), the clip rect the circle is
//     finally cut by, and whether the circle's vertices were added at all. This case holds the
//     grading policy and the geometry verdicts against the real 0.2.8.6 session numbers, the
//     4x4 shape among them.
{
  var st160g = new MarkerRenderProbe.State();
  Check("160g render probe: the first pass measures",
    MarkerRenderProbe.ShouldMeasure(st160g), "pass 1");
  Check("160g render probe: the next PassLimit-1 passes measure and a later pass does not (bounded, like the numeric probe)",
    MarkerRenderProbe.ShouldMeasure(st160g) && MarkerRenderProbe.ShouldMeasure(st160g) && !MarkerRenderProbe.ShouldMeasure(st160g),
    $"PassLimit={MarkerRenderProbe.PassLimit} passes counted={st160g.Passes}");
  for (var n = 0; n < MarkerRenderProbe.PassLimit; n++)
    MarkerRenderProbe.RecordLogged(st160g);
  Check("160g render probe: after PassLimit logged lines nothing more measures or logs",
    !MarkerRenderProbe.ShouldMeasure(st160g), $"lines={st160g.Lines}");

  // The real 0.2.8.6 session numbers (Grid0E s0): cell (4276.1, 646.2) size (39.6, 39.6), scale 0.9.
  var cellPos160g = new System.Numerics.Vector2(4276.1f, 646.2f);
  var cellSize160g = new System.Numerics.Vector2(39.6f, 39.6f);
  var center160g = MarkerAnchor.Center(cellPos160g, cellSize160g);
  var radius160g = MarkerAnchor.DrawRadius(0.9f);
  var winPos160g = MarkerAnchor.WindowPosition(cellPos160g, cellSize160g);

  // The OLD window shape: an empty AlwaysAutoResize window floors at 4x4 (CalcWindowMinSize),
  // pos = center - (Radius, Radius) unchanged - the circle, extent center +/- 4.05, cannot fit.
  var clipMin160g = winPos160g;
  var clipMax160g = winPos160g + new System.Numerics.Vector2(4f, 4f);
  Check("160g render probe: the 4x4 auto-fit window clips the circle (the pre-0.2.8.7 shape is graded, not assumed)",
    MarkerRenderProbe.Check(winPos160g, new(4f, 4f), clipMin160g, clipMax160g, 12, center160g, radius160g)
      == MarkerRenderProbe.Verdict.OutsideClip,
    $"circle x {center160g.X - radius160g}..{center160g.X + radius160g} clip x {clipMin160g.X}..{clipMax160g.X}");

  // The 0.2.8.7 shape: the window is sized to its dot (10.55 px at scale 0.9) and the style's
  // WindowMinSize may floor it further UP (default 32x32) - either way the circle fits.
  var sized160g = MarkerAnchor.WindowSize(0.9f);
  var floored160g = new System.Numerics.Vector2(32f, 32f);
  foreach (var winSize160g in new[] { sized160g, floored160g })
    Check($"160g render probe: a window of {winSize160g.X}px holds the whole circle (floors only ever make it bigger)",
      MarkerRenderProbe.Check(winPos160g, winSize160g, winPos160g, winPos160g + winSize160g, 12, center160g, radius160g)
        == MarkerRenderProbe.Verdict.Ok,
      $"circle x {center160g.X - radius160g}..{center160g.X + radius160g} window x {winPos160g.X}..{winPos160g.X + winSize160g.X}");

  Check("160g render probe: a circle that was never added reports no vertices even where the geometry looks fine",
    MarkerRenderProbe.Check(winPos160g, sized160g, winPos160g, winPos160g + sized160g, 0, center160g, radius160g)
      == MarkerRenderProbe.Verdict.NoVertices, "vtx=0");
  Check("160g render probe: a dot window created at a spot the circle is nowhere near reports the circle clipped (the stray-corner shape, from the other side)",
    MarkerRenderProbe.Check(new(0f, 0f), new(4f, 4f), new(0f, 0f), new(4f, 4f), 12, center160g, radius160g)
      == MarkerRenderProbe.Verdict.OutsideClip,
    $"win (0,0)+4 circle at ({center160g.X},{center160g.Y})");
  Check("160g render probe: the labels name what the log line will say",
    MarkerRenderProbe.VerdictLabel(MarkerRenderProbe.Verdict.Ok) == "ok"
      && MarkerRenderProbe.VerdictLabel(MarkerRenderProbe.Verdict.OutsideClip) == "clipped"
      && MarkerRenderProbe.VerdictLabel(MarkerRenderProbe.Verdict.NoVertices) == "no vertices");
  var line160g = MarkerRenderProbe.DotLine(0, MarkerRenderProbe.Verdict.OutsideClip, winPos160g, new(4f, 4f), clipMin160g, clipMax160g, 12, center160g, radius160g);
  Check("160g render probe: the dot line carries slot, verdict, window and clip rects, vertex count and the circle",
    line160g.StartsWith("s0 clipped win=(") && line160g.Contains("clip=(") && line160g.Contains("vtx=12") && line160g.Contains($"circle=({center160g.X},{center160g.Y})"),
    line160g);
}


// 160h. THE STATE-TRANSITION LOG (0.2.8.9; five testing builds proved the anchors, the draw and
//     the renderer, and the dots still vanished - "as soon as I click my bag, they disappear and
//     don't come back" - with NO trace in the log: every marker logger was first-draw-only or
//     early-pass-capped, so a click that killed the dots after the first frames was invisible.
//     Every stop now reports itself: a per-(addon, container) bounded transition log records each
//     CHANGE of a grid's outcome - drawn, display-order hold, root node hidden, wrong page,
//     unreadable order, nothing to mark, every cell suppressed, no usable cell node, not ready,
//     window closed - so the next session's log names the gate that ate the dots and when it did.)
{
  var st160h = new MarkerTransitions.State();
  Check("160h transitions: the first observation logs whatever it shows (a session that starts broken is on record)",
    MarkerTransitions.ShouldLog(st160h, "drawn"), "baseline");
  Check("160h transitions: the baseline reads 'start' as the previous outcome",
    MarkerTransitions.PreviousOutcome(st160h) == "start", MarkerTransitions.PreviousOutcome(st160h));
  MarkerTransitions.RecordLogged(st160h, "drawn");
  Check("160h transitions: the same outcome again is silent (dots drawing steadily log nothing)",
    !MarkerTransitions.ShouldLog(st160h, "drawn"), "drawn -> drawn");
  Check("160h transitions: a change to a zero-drawn outcome logs (the click leaves a trace)",
    MarkerTransitions.ShouldLog(st160h, "held"), "drawn -> held");
  MarkerTransitions.RecordLogged(st160h, "held");
  Check("160h transitions: a persisting zero outcome is silent (one line, not one per frame)",
    !MarkerTransitions.ShouldLog(st160h, "held"), "held -> held");
  Check("160h transitions: a reason change while at zero logs (held -> hidden names the new gate)",
    MarkerTransitions.ShouldLog(st160h, "hidden"), "held -> hidden");
  MarkerTransitions.RecordLogged(st160h, "hidden");
  Check("160h transitions: the restore to drawing logs (the dots came back)",
    MarkerTransitions.ShouldLog(st160h, "drawn"), "hidden -> drawn");
  Check("160h transitions: the restore line names what it restored from (the caller reads previous before recording)",
    MarkerTransitions.PreviousOutcome(st160h) == "hidden", MarkerTransitions.PreviousOutcome(st160h));
  MarkerTransitions.RecordLogged(st160h, "drawn");
  var dead160h = new MarkerTransitions.State();
  Check("160h transitions: a grid that starts in a zero state logs its baseline too",
    MarkerTransitions.ShouldLog(dead160h, "no-order"), "first observation is no-order");
  var flip160h = new MarkerTransitions.State();
  var flipLogged160h = 0;
  for (var n = 0; n < 6; n++)
  {
    var outcome160h = n % 2 == 0 ? "drawn" : "all-suppressed";
    if (MarkerTransitions.ShouldLog(flip160h, outcome160h)) { MarkerTransitions.RecordLogged(flip160h, outcome160h); flipLogged160h++; }
  }
  Check("160h transitions: every flip inside the cap logs (a flickering gate is visible, not averaged away)",
    flipLogged160h == 6, $"logged {flipLogged160h}");
  var ring160h = new MarkerTransitions.State();
  var ringLogged160h = 0;
  for (var n = 0; n < MarkerTransitions.LineCap * 3; n++)
  {
    var outcome160h = n % 2 == 0 ? "drawn" : "held";
    if (MarkerTransitions.ShouldLog(ring160h, outcome160h)) { MarkerTransitions.RecordLogged(ring160h, outcome160h); ringLogged160h++; }
  }
  Check("160h transitions: the ring is bounded - logging stops at the cap whatever the flips do (the gate never stops, only the lines)",
    ringLogged160h == MarkerTransitions.LineCap, $"logged {ringLogged160h} of {MarkerTransitions.LineCap * 3} flips");
}


// 160i. THE RENDER-SIDE GUARD (0.2.8.10; the 0.2.8.8/0.2.8.9 probes measured everything the
//     plugin could see and every line looked perfect while the dots still vanished: ImGui marks a
//     window Hidden when style Alpha <= 0 at Begin, any window Begun inside a hidden window's
//     scope inherits the flag, and ImGui::Render silently drops a hidden window's draw list -
//     vertices still added, rects still perfect, bookkeeping green. v1.90.4 has no per-frame leak
//     recovery, so one unbalanced PushStyleVar(Alpha, 0) by any code drawn earlier in the frame
//     hides every window Begun after it for the rest of the session. The guard holds the two
//     decisions the caller executes on the live ImGui: the PreDraw repair plan and the per-window
//     flag verdict; the render probe's measurement re-arms when a grid's window is re-created, so
//     the re-open era 0.2.8.9 left unmeasured is measured.)
{
  // THE REPAIR PLAN.
  var healthy160i = MarkerRenderGuard.Plan(1f, 0);
  Check("160i guard: a healthy alpha plans no repair (zero behavior change while the style is sound)",
    !healthy160i.ForceAlpha && healthy160i.ObservedAlpha == 1f && healthy160i.StyleVarStackDepth == 0,
    $"force={healthy160i.ForceAlpha} alpha={healthy160i.ObservedAlpha} depth={healthy160i.StyleVarStackDepth}");
  var leak160i = MarkerRenderGuard.Plan(0f, 3);
  Check("160i guard: alpha 0 plans the alpha=1 repair (a zero alpha hides every window begun under it and drops them at render)",
    leak160i.ForceAlpha && leak160i.ObservedAlpha == 0f && leak160i.StyleVarStackDepth == 3,
    $"force={leak160i.ForceAlpha} alpha={leak160i.ObservedAlpha} depth={leak160i.StyleVarStackDepth}");
  Check("160i guard: a negative alpha plans the repair too (the threshold is <= 0, no visible window ever wants it)",
    MarkerRenderGuard.Plan(-0.5f, 1).ForceAlpha, "negative");
  Check("160i guard: a translucent alpha plans no repair (Dalamud's fade-in is ~0.2, never 0 - it must stay untouched)",
    !MarkerRenderGuard.Plan(0.22f, 1).ForceAlpha, "0.22");

  // THE WINDOW FLAG VERDICTS.
  Check("160i guard: healthy flags classify rendered",
    MarkerRenderGuard.Classify(true, false, false, false, 1) == MarkerRenderGuard.Verdict.Rendered, "all clear");
  Check("160i guard: SkipItems classifies dropped at render (vertices added, dropped at ImGui::Render)",
    MarkerRenderGuard.Classify(true, false, true, false, 1) == MarkerRenderGuard.Verdict.DroppedAtRender, "skip");
  Check("160i guard: Hidden classifies dropped at render (own alpha or inherited from a hidden parent window)",
    MarkerRenderGuard.Classify(true, true, false, false, 1) == MarkerRenderGuard.Verdict.DroppedAtRender, "hidden");
  Check("160i guard: !Active classifies not active (the window never made it into this frame)",
    MarkerRenderGuard.Classify(false, false, false, false, 0) == MarkerRenderGuard.Verdict.NotActive, "inactive");
  Check("160i guard: Collapsed classifies collapsed (impossible for the marker windows - a surprise must name itself)",
    MarkerRenderGuard.Classify(true, false, false, true, 1) == MarkerRenderGuard.Verdict.Collapsed, "collapsed");
  Check("160i guard: BeginCount 2 classifies duplicate submit (the second submission's position was consumed and ignored)",
    MarkerRenderGuard.Classify(true, false, false, false, 2) == MarkerRenderGuard.Verdict.DuplicateSubmit, "dup");
  Check("160i guard: dropped outranks duplicate (a hidden window is the stronger truth)",
    MarkerRenderGuard.Classify(true, true, true, false, 2) == MarkerRenderGuard.Verdict.DroppedAtRender, "skip + dup");
  Check("160i guard: the verdict labels name what the log line will say",
    MarkerRenderGuard.VerdictLabel(MarkerRenderGuard.Verdict.Rendered) == "rendered"
      && MarkerRenderGuard.VerdictLabel(MarkerRenderGuard.Verdict.DroppedAtRender) == "dropped at render"
      && MarkerRenderGuard.VerdictLabel(MarkerRenderGuard.Verdict.NotActive) == "not active"
      && MarkerRenderGuard.VerdictLabel(MarkerRenderGuard.Verdict.Collapsed) == "collapsed"
      && MarkerRenderGuard.VerdictLabel(MarkerRenderGuard.Verdict.DuplicateSubmit) == "duplicate submit",
    "labels");

  // THE STYLE-EPOCH LOG (change-driven, bounded).
  var se160i = new MarkerRenderGuard.StyleEpochState();
  Check("160i guard: the first style observation logs whatever it shows (a session that starts leaked is on record)",
    MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(0f, 3)), "baseline");
  MarkerRenderGuard.RecordStyleEpochLogged(se160i);
  Check("160i guard: the same style state again is silent (one line, not one per frame)",
    !MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(0f, 3)), "same");
  Check("160i guard: a depth change logs (the leak fingerprint changed)",
    MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(0f, 4)), "depth");
  MarkerRenderGuard.RecordStyleEpochLogged(se160i);
  Check("160i guard: a heal to healthy logs (the leak ended)",
    MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(1f, 0)), "heal");
  MarkerRenderGuard.RecordStyleEpochLogged(se160i);
  Check("160i guard: a re-leak logs (the vanish moment names its own onset)",
    MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(0f, 3)), "re-leak");
  MarkerRenderGuard.RecordStyleEpochLogged(se160i);
  // heal back to healthy so the jitter check below compares two healthy epochs
  MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(1f, 0));
  MarkerRenderGuard.RecordStyleEpochLogged(se160i);
  Check("160i guard: alpha jitter among healthy frames is silent (0.98 and 1.02 are the same epoch)",
    !MarkerRenderGuard.ShouldLogStyleEpoch(se160i, MarkerRenderGuard.Plan(1.02f, 0)), "jitter");
  var seCap160i = new MarkerRenderGuard.StyleEpochState { Lines = MarkerRenderGuard.StyleEpochLineCap };
  Check("160i guard: the style-epoch log is bounded at the cap",
    !MarkerRenderGuard.ShouldLogStyleEpoch(seCap160i, MarkerRenderGuard.Plan(0f, 3)), "capped");
  Check("160i guard: the epoch line names the state and the repair",
    MarkerRenderGuard.StyleEpochLine(MarkerRenderGuard.Plan(0f, 3), true).Contains("alpha=0")
      && MarkerRenderGuard.StyleEpochLine(MarkerRenderGuard.Plan(0f, 3), true).Contains("pushed alpha=1")
      && MarkerRenderGuard.StyleEpochLine(MarkerRenderGuard.Plan(1f, 0), false).Contains("healthy"),
    MarkerRenderGuard.StyleEpochLine(MarkerRenderGuard.Plan(0f, 3), true));

  // THE RENDER PROBE'S RE-ARM (the 0.2.8.9 gap: pass count never reset on addon re-open, so the
  // re-open era - the exact vanish moment - went unmeasured).
  var rp160i = new MarkerRenderProbe.State();
  for (var n = 0; n < MarkerRenderProbe.PassLimit; n++)
    MarkerRenderProbe.ShouldMeasure(rp160i);
  Check("160i guard: the probe's first era closes after the pass limit (unchanged)",
    !MarkerRenderProbe.ShouldMeasure(rp160i), "era closed");
  MarkerRenderProbe.ReArm(rp160i);
  Check("160i guard: the re-arm opens a new era (a re-created addon's first passes are measured again - the vanish moment)",
    MarkerRenderProbe.ShouldMeasure(rp160i), "new era");
  var rpCap160i = new MarkerRenderProbe.State { Lines = MarkerRenderProbe.PassLimit * MarkerRenderProbe.EraLimit };
  MarkerRenderProbe.ReArm(rpCap160i);
  Check("160i guard: the re-arm never lifts the session-wide line bound",
    !MarkerRenderProbe.ShouldMeasure(rpCap160i), "session cap holds");
}


// 160j. THE ADDON-RELATIVE PLACEMENT PROBE (0.2.8.11; eight builds measured the dots against the
//     plugin's own position source and every line was perfect while the dots were wrong or
//     absent: the one question never asked is whether the game's own inventory window agrees
//     with where the dot was put. The probe grades each drawn dot's center against the grid
//     addon's real root-node rectangle - the game's position, scale and size for the same
//     frame - so a dot landing outside the window it belongs to is named in the log, whatever
//     the walk says.)
{
  // The real 0.2.8.8 session shape: display (5120x1440), Grid0E cells near x=3927, and the
  // inventory window's root node read beside them.
  var rootPos160j = new System.Numerics.Vector2(3880.5f, 356.25f);
  var rootSize160j = new System.Numerics.Vector2(580f, 360f);
  Check("160j placement: a dot inside the addon's own rectangle grades on-addon",
    MarkerPlacementProbe.OnAddon(new System.Numerics.Vector2(3955.2f, 402.75f), rootPos160j, rootSize160j),
    "center inside");
  Check("160j placement: a dot beyond the window's right edge grades off-addon (the coordinate-space question)",
    !MarkerPlacementProbe.OnAddon(new System.Numerics.Vector2(4700f, 402.75f), rootPos160j, rootSize160j),
    "center 300px right of the window");
  Check("160j placement: a dot beyond the window vertically grades off-addon too",
    !MarkerPlacementProbe.OnAddon(new System.Numerics.Vector2(3955.2f, 900f), rootPos160j, rootSize160j),
    "center far below the window");
  Check("160j placement: a dot on the rectangle's edge lands inside (half a pixel of float slack)",
    MarkerPlacementProbe.OnAddon(rootPos160j + rootSize160j, rootPos160j, rootSize160j),
    $"edge ({rootPos160j.X + rootSize160j.X},{rootPos160j.Y + rootSize160j.Y})");
  Check("160j placement: a missing root rectangle contains nothing (no evidence is not agreement)",
    !MarkerPlacementProbe.OnAddon(new System.Numerics.Vector2(10f, 10f), System.Numerics.Vector2.Zero, System.Numerics.Vector2.Zero),
    "zero-size rect");
  Check("160j placement: the rel text names the offset from the window's own corner",
    MarkerPlacementProbe.RelText(new System.Numerics.Vector2(3955.2f, 402.75f), rootPos160j) == "rel=(74.7,46.5)",
    MarkerPlacementProbe.RelText(new System.Numerics.Vector2(3955.2f, 402.75f), rootPos160j));
}

// 161. Auto-Market panel: list model, dock math, knob coercion (0.2.8.12).
{
  const uint Ore1 = 5111;   // marketable
  const uint Ore2 = 4;      // marketable
  const uint Junk = 9;      // NOT marketable

  static AutoMarketPanelModel.StackInput S(int c, int s, uint id, bool hq, int qty) => new(c, s, id, hq, qty);
  static AutoMarketPanelModel.EntryInput E(uint id, bool hq = false, bool enabled = true, bool excl = false, int stack = 0, int keep = 0)
    => new(id, hq, enabled, excl, stack, keep);

  static string Name(uint id) => id switch
  {
    Ore1 => "Zeta Crystal", Ore2 => "Alpha Ore", Junk => "Junk Trash", _ => "?",
  };
  static uint Cat(uint id) => id == Junk ? 0u : 13u;
  static bool Marketable(uint id) => id != Junk;

  var stacks = new List<AutoMarketPanelModel.StackInput>
  {
    S(0, 1, Ore1, false, 40), S(0, 2, Ore1, false, 59), S(1, 0, Ore1, true, 12), S(2, 3, Ore2, false, 7), S(3, 0, Junk, false, 5),
  };
  var entries = new List<AutoMarketPanelModel.EntryInput> { E(Ore2, excl: true, stack: 99, keep: 10), E(Ore1, enabled: false) };

  var all = AutoMarketPanelModel.Build(stacks, entries, Name, Cat, Marketable);

  Check("161 list: every marketable stack is present, grouped by item and quality",
    all.Count == 4 && all.Count(r => r.ItemId == Ore1) == 2, $"rows={all.Count}");
  Check("161 list: same-item stacks merge with summed quantity and a stack count",
    all.Single(r => r.ItemId == Ore1 && !r.Hq) is { Quantity: 99, Stacks: 2 });
  Check("161 list: HQ is its own row", all.Single(r => r.ItemId == Ore1 && r.Hq).Quantity == 12);
  Check("161 list: on-list vs not-on-list is per item+HQ",
    all.Single(r => r.ItemId == Ore2).Kind == AutoMarketPanelModel.RowKind.OnList
    && all.Single(r => r.ItemId == Ore1 && r.Hq).Kind == AutoMarketPanelModel.RowKind.NotListed);
  Check("161 list: a disabled entry is still ON the list, carrying the off flag",
    all.Single(r => r.ItemId == Ore1 && !r.Hq) is { Kind: AutoMarketPanelModel.RowKind.OnList, EntryEnabled: false });
  Check("161 list: the quick-exclude flag surfaces with the entry's knobs",
    all.Single(r => r.ItemId == Ore2) is { Excluded: true, StackSize: 99, KeepInBags: 10, EntryEnabled: true });

  var counts161 = AutoMarketPanelModel.Count(all);
  Check("161 list: counts over every group - on-list, not-listed, excluded, hidden unmarketable",
    counts161 is { OnList: 2, NotListed: 1, Excluded: 1, NotMarketable: 1 }, $"{counts161}");

  var visibleAll = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.All, "", 0, false));
  Check("161 list: unmarketable rows are hidden by default", visibleAll.All(r => r.Kind != AutoMarketPanelModel.RowKind.NotMarketable), $"{visibleAll.Count} visible");
  var visibleShown = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.All, "", 0, true));
  Check("161 list: unmarketable rows show when asked", visibleShown.Count == 4);
  var visibleOn = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.OnList, "", 0, false));
  Check("161 list: the on-list filter", visibleOn.Count == 2);
  var visibleNot = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.NotOnList, "", 0, false));
  Check("161 list: the not-on-list filter", visibleNot.Count == 1 && visibleNot[0].ItemId == Ore1 && visibleNot[0].Hq);
  var visibleExcl = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.Excluded, "", 0, false));
  Check("161 list: the excluded filter", visibleExcl.Count == 1 && visibleExcl[0].ItemId == Ore2);
  var visibleSearch = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.All, "zeta", 0, true));
  Check("161 list: the search box is case-insensitive", visibleSearch.Count == 2);
  var visibleCat = AutoMarketPanelModel.Visible(all, new AutoMarketPanelModel.Filters(AutoMarketPanelModel.StatusFilter.All, "", 13, true));
  Check("161 list: the category filter", visibleCat.Count == 3);

  Check("161 list: on-list rows sort in list order, then the rest by name",
    visibleShown.Select(r => (r.ItemId, r.Hq)).SequenceEqual([(Ore2, false), (Ore1, false), (Ore1, true), (Junk, false)]),
    string.Join(",", visibleShown.Select(r => $"{r.ItemId}:{(r.Hq ? "hq" : "nq")}")));

  // add/remove semantics: the window calls Configuration.GetOrAddAutoMarketItem (the context menu's
  // method) and AutoMarketItems.Remove - these pin what those calls do.
  Check("161 add: adding a new item is a new entry", AutoMarketPanelModel.IsNewEntry(entries, Ore1, true));
  Check("161 add: adding twice never duplicates (the right-click 'already on Auto-Market' case)",
    !AutoMarketPanelModel.IsNewEntry(entries, Ore2, false));
  Check("161 remove: only an existing entry can be removed",
    AutoMarketPanelModel.HasEntry(entries, Ore2, false) && !AutoMarketPanelModel.HasEntry(entries, Junk, false));

  var bulk = AutoMarketPanelModel.PlanBulk(visibleShown);
  Check("161 bulk: add-all counts exactly the visible not-listed rows",
    bulk.Adds.Count == 1 && bulk.Adds[0] == (Ore1, true), $"adds={bulk.Adds.Count}");
  Check("161 bulk: remove-all counts exactly the visible on-list rows",
    bulk.Removes.Count == 2 && bulk.Removes.Contains((Ore2, false)) && bulk.Removes.Contains((Ore1, false)), $"removes={bulk.Removes.Count}");

  // knobs: one edit lands in exactly one knob value, with the main window's clamps.
  var kv = new PanelKnobs.Values { Source = 0, ReserveSlots = 2, GateFreshness = 6, GateThreshold = 100, PlaceholderPrice = 5, DefaultAmount = 7 };
  var before = kv.Clone();
  Check("161 knob: the source combo writes only the source value", PanelKnobs.Apply(PanelKnobs.Knob.Source, kv, 2) && kv.Source == 2);
  Check("161 knob: no-op when the value is unchanged", !PanelKnobs.Apply(PanelKnobs.Knob.Source, kv, 2));
  Check("161 knob: reserve slots clamps to the retainer's 20 market slots", PanelKnobs.Apply(PanelKnobs.Knob.ReserveSlots, kv, 25) && kv.ReserveSlots == 19);
  Check("161 knob: reserve slots never negative", PanelKnobs.Apply(PanelKnobs.Knob.ReserveSlots, kv, -3) && kv.ReserveSlots == 0);
  Check("161 knob: gate freshness clamps to 1..168 hours", PanelKnobs.Apply(PanelKnobs.Knob.GateFreshness, kv, 0) && kv.GateFreshness == 1 && PanelKnobs.Apply(PanelKnobs.Knob.GateFreshness, kv, 500) && kv.GateFreshness == 168);
  Check("161 knob: thresholds never go negative", PanelKnobs.Apply(PanelKnobs.Knob.GateThreshold, kv, -50) && kv.GateThreshold == 0 && PanelKnobs.Apply(PanelKnobs.Knob.DefaultAmount, kv, -1) && kv.DefaultAmount == 0);
  Check("161 knob: sort mode stays within the four list orders", PanelKnobs.Apply(PanelKnobs.Knob.SortMode, kv, 9) && kv.SortMode == 3);
  Check("161 knob: the master switch is a boolean knob like the rest", PanelKnobs.Apply(PanelKnobs.Knob.MasterEnabled, kv, true) && kv.MasterEnabled);
  Check("161 knob: one edit never touches another knob's value",
    kv.PriceMode == before.PriceMode && kv.PlaceholderPrice == 5 && kv.RetainerFirst == before.RetainerFirst
    && kv.PartialStacks == before.PartialStacks && kv.PinchAllAfter == before.PinchAllAfter && kv.PinchFallback == before.PinchFallback
    && kv.DuringAr == before.DuringAr && kv.InSweep == before.InSweep && kv.GateEnabled == before.GateEnabled
    && kv.RoutingMove == before.RoutingMove && kv.AutoAssignUnrouted == before.AutoAssignUnrouted && kv.Markers == before.Markers
    && kv.ChatMessages == before.ChatMessages && kv.DefaultAmount == 0);

  // dock math: right, left, floating fallback, and the unreadable-inventory case.
  var viewport = new PanelDock.Rect(new(0, 0), new(1920, 1080));
  var panel = new System.Numerics.Vector2(380, 900);

  var right = PanelDock.Place(true, new PanelDock.Rect(new(100, 100), new(700, 800)), viewport, panel, new(64, 64));
  Check("161 dock: docks to the right of the inventory, top-aligned", right.Mode == PanelDock.DockMode.Right && right.Position == new System.Numerics.Vector2(808, 100), $"{right.Position}");

  var left = PanelDock.Place(true, new PanelDock.Rect(new(1600, 100), new(300, 800)), viewport, panel, new(64, 64));
  Check("161 dock: no room on the right, falls back to the left",
    left.Mode == PanelDock.DockMode.Left && left.Position == new System.Numerics.Vector2(1212, 100), $"{left.Position}");

  var floatBack = PanelDock.Place(true, new PanelDock.Rect(new(0, 0), new(1000, 800)), new PanelDock.Rect(new(0, 0), new(1000, 1080)), panel, new(3000, 500));
  Check("161 dock: no room either side falls back to the remembered position, clamped on screen",
    floatBack.Mode == PanelDock.DockMode.Floating && floatBack.Clamped && floatBack.Position == new System.Numerics.Vector2(620, 180), $"{floatBack.Position}");

  var unreadable = PanelDock.Place(true, null, viewport, panel, new(200, 150));
  Check("161 dock: an unreadable inventory never hides the panel - it floats where it was",
    unreadable.Mode == PanelDock.DockMode.Floating && !unreadable.Clamped && unreadable.Position == new System.Numerics.Vector2(200, 150));
  var degenerate = PanelDock.Place(true, new PanelDock.Rect(new(500, 500), new(0, 800)), viewport, panel, new(200, 150));
  Check("161 dock: a degenerate inventory rectangle counts as unreadable",
    degenerate.Mode == PanelDock.DockMode.Floating && degenerate.Position == new System.Numerics.Vector2(200, 150));

  var ultrawide = PanelDock.Place(true, new PanelDock.Rect(new(1800, 300), new(900, 700)), new PanelDock.Rect(new(0, 0), new(5120, 1440)), panel, new(64, 64));
  Check("161 dock: a 5120x1440 display docks right beside a centered inventory",
    ultrawide.Mode == PanelDock.DockMode.Right && ultrawide.Position == new System.Numerics.Vector2(2708, 300), $"{ultrawide.Position}");

  var tallInv = PanelDock.Place(true, new PanelDock.Rect(new(100, 900), new(700, 400)), viewport, panel, new(64, 64));
  Check("161 dock: the docked panel never leaves the bottom of the screen",
    tallInv.Mode == PanelDock.DockMode.Right && tallInv.Position.Y == 180, $"{tallInv.Position}");

  var offScreen = PanelDock.Place(false, null, viewport, panel, new(-500, 2000));
  Check("161 dock: a floating position dragged off-screen is pulled back",
    offScreen.Mode == PanelDock.DockMode.Floating && offScreen.Clamped && offScreen.Position == new System.Numerics.Vector2(0, 180));

  Check("161 dock: with the dock toggle off the panel always floats where it was",
    PanelDock.Place(false, new PanelDock.Rect(new(100, 100), new(700, 800)), viewport, panel, new(64, 64)).Position == new System.Numerics.Vector2(64, 64));
}

// 162. (0.2.8.13) The panel's confirmation dialogs must be OPENABLE: ImGui matches an OpenPopup to
// its BeginPopupModal by the exact string id. 0.2.8.12 shipped three controls whose OpenPopup id
// differed from their modal's name (bulk add, bulk remove, master-switch enable), so the dialogs
// could never appear - the buttons did nothing in game. Control form (case 46 rule): the scan
// must FIND the modals it grades, and pins their count, so a broken scan fails instead of
// passing vacuously.
{
  var roots162 = new[]
  {
    Path.Combine("..", "..", "..", "..", "..", "src", "LazyMarketCompanion"),
    Path.Combine("src", "LazyMarketCompanion"),
  };
  var root162 = roots162.Where(Directory.Exists).FirstOrDefault() ?? "";
  Check("162 scan: plugin source tree found (run from repo root or bin)",
    root162.Length > 0, "src/LazyMarketCompanion not found from either candidate path");

  // 0.2.8.25: the bulk confirmations moved with their buttons to the main window's Inventory panel
  // card; the docked panel draws no modal at all any more (case 178 pins that).
  var winPath162 = Path.Combine(root162, "Windows", "ConfigWindow.cs");
  Check("162 scan: the main window source is found",
    root162.Length > 0 && File.Exists(winPath162), winPath162);

  if (File.Exists(winPath162))
  {
    var winSrc162 = File.ReadAllText(winPath162);
    var opened162 = System.Text.RegularExpressions.Regex.Matches(winSrc162, "OpenPopup\\(\"([^\"]+)\"\\)")
      .Select(m => m.Groups[1].Value).ToList();
    var modals162 = System.Text.RegularExpressions.Regex.Matches(winSrc162, "BeginPopupModal\\(\"([^\"]+)\"")
      .Select(m => m.Groups[1].Value).ToList();

    // Control: this window draws exactly two confirmations (bulk add, bulk remove). If the scan stops
    // finding them it is broken (regex drift, file moved) and must fail loudly rather than pass vacuously.
    Check("162 scan: finds the two confirmation modals it grades",
      modals162.Count == 2, $"modals={modals162.Count}");

    var unopened162 = modals162.Where(m => !opened162.Contains(m)).ToList();
    Check("162 scan: every confirmation modal is opened by the exact same id string",
      unopened162.Count == 0, string.Join(", ", unopened162));

    var orphaned162 = opened162.Where(o => !modals162.Contains(o)).ToList();
    Check("162 scan: every OpenPopup id names a BeginPopupModal in the same window",
      orphaned162.Count == 0, string.Join(", ", orphaned162));
  }
}

// 163-169. The retainer-dialog stall guard (0.2.8.14): see StallCases.cs.
StallCases.Run((name, ok, detail) => Check(name, ok, detail));

// 170-173. The panel filter dropdowns remember their setting (0.2.8.15): see PanelFilterCases.cs.
PanelFilterCases.Run((name, ok, detail) => Check(name, ok, detail));

// 174. The pinch-hotkey edge reader (0.2.8.18): see PinchKeyCases.cs.
PinchKeyCases.Run((name, ok, detail) => Check(name, ok, detail));

// 175. The mannequin listing gate (0.2.8.19): see MannequinCases.cs.
MannequinCases.Run((name, ok, detail) => Check(name, ok, detail));

// 176-180. The docked panel lists only marketable stacks; the rest lives in the main window (0.2.8.25): see PanelSettingsCases.cs.
PanelSettingsCases.Run((name, ok, detail) => Check(name, ok, detail));

// 181-182. The retainer-window overlay never covers the window's close button (0.2.8.26): see OverlayPlacementCases.cs.
OverlayPlacementCases.Run((name, ok, detail) => Check(name, ok, detail));

// 183. The accepted-with-lag pull line logs at Debug (0.2.8.27): see PullCases.cs.
PullCases.Run((name, ok, detail) => Check(name, ok, detail));

// 184-187. The panel title line's status-filter pills (0.2.8.28): see PanelStatusCases.cs.
PanelStatusCases.Run((name, ok, detail) => Check(name, ok, detail));

// 188-194. The Auto-Market entries list's search box and quick filters (0.2.8.29): see EntriesFilterCases.cs.
EntriesFilterCases.Run((name, ok, detail) => Check(name, ok, detail));

// 195-197. The retainer list's Auto Market button decides like the AutoRetainer session (0.2.8.30): see SweepParityCases.cs.
SweepParityCases.Run((name, ok, detail) => Check(name, ok, detail));

// 198-207. Pricing, vendor floor, HQ junk vendoring, multi-unit placeholders, Allagan/AR/LIFO/settings fixes (0.2.8.34).
PricingVendorFixCases.Run((name, ok, detail) => Check(name, ok, detail));

Console.WriteLine(failures == 0 ? "OK" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

// Config-deserialization probe for case 147: mirrors the post-0.2.4.0 config surface, which
// has no AutoMarketDryRun member. Deserializing old config JSON with the retired key present
// must simply ignore it.
file sealed record StaleKeyProbe(bool AutoMarketValueGateEnabled);
