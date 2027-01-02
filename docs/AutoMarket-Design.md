# Auto-Market decision core — design (0.2.0.0 / 0.2.1.0)

Status: **binding design for the 0.2.0.0 rebuild and 0.2.1.0 listing starvation fixes**,
written after the 2026-09-27 incident and expanded for the 2026-09-28 starvation fixes.
Git history is the proof of order. This document is mirrored to the
notebook (`Projects/FFXIV Mods`) through Helm.

## 0. The class of error this design exists to forbid

0.1.70.0 added decisions that compared one real number against one fantasy
number and then acted irreversibly on the result. Concretely, it trusted the
Item sheet's `PriceMid`/`PriceLow` as "what a vendor will pay" (observed live:
99,999 gil/unit sentinel prices on HQ gear and other items no vendor buys at
that rate; the plugin's own 0.1.30.0 note already documented the sheet diverging
from reality in the opposite direction, `PriceLow = 0` on Ice Crystals). Every
comparison of the form `marketNet < vendorTotal` built on that source fails
OPEN into vendoring: when the sheet number is fantasy-high, everything looks
"under vendor value" and gets vendored.

The 0.1.69.0 doctrine — *unconfirmed data means HOLD, never act in any
direction* — was only ever applied to the market side. This design applies it
to **every** price that any state-changing decision depends on, in both
directions, with no exceptions and no "reasonable default" escape hatches.

**Prime rule (amended 0.2.8.0, §14): the IRREVERSIBLE actions — vendor and
pull — may run only when every price they depend on is CONFIRMED and came from
the home world itself. Anything else never vendors and never pulls. Listing is
the plugin's job and is reversible: an item that is on the Auto-Market list
lists even when its price cannot be confirmed, because the listing price comes
from the live board through Auto Pinch, not from the Universalis quote. HOLD
remains for stock that must never take the vendor leg (gear, HQ, unvendorable,
below a keep floor).**

(The original 0.2.0.0 wording — "a state-changing action (list, pull, vendor)
may run only when every price it depends on is CONFIRMED; anything else is HOLD
in any direction" — held every marked item whose quote was stale or missing.
One field session left 83 distinct marked items unlisted for that reason
alone. See §14.)

## 1. Price sources and their confirmation contracts

| Source | Confirmed when | Failure modes | Safe default |
|---|---|---|---|
| **Market quote** (Universalis cheapest listing of the wanted quality) | `HasData`, `LastUploadUnixMs` fresh (< gate freshness hours), wanted-quality cheapest listing exists and is > 0 | request timeout, no data, stale upload, no listing of wanted quality, thin/single-listing price | **LIST** (0.2.8.0, §14: the listing is priced by the normal pricing pass); **never vendor, never pull** |
| **Item sheet `PriceMid`/`PriceLow`** | **NEVER confirmed as a vendor payout.** It is a static data table, not a quote. | sentinel prices (99,999), NPC retail price ≠ vendor payout, HQ path fantasy, 0 on items NPCs do buy | Display estimate only. It may gate the *enablement* of the bounded junk path (§4) — it may NEVER decide that an item is worth vendoring |
| **Vendor offer from the game's own sell UI** | read for `(itemId, quality)` during this session from the retainer shop UI | UI not open, row unreadable | Vendor side unconfirmed ⇒ the item is **never** routed to vendoring by comparison (§4) |

**Consequence stated honestly:** the game currently exposes no headless way to
read a confirmed vendor offer. Therefore **no "vendor pays more than market"
decision exists in 0.2.0.0**. That comparison is undecidable without a
confirmed vendor price, and an undecidable comparison must not default to
acting. (Extension path, not in this release: a session cache seeded by a
UI-read vendor price. Until that exists and is verified in-game, the feature
does not exist.)

## 2. The decision flow (every path an item can take)

```
                  ┌────────────────────────────────────────────────────┐
                  │ Judge(item, quality) — ONE decision core, used by  │
                  │ the listing pass, the pull pass and the vendor leg │
                  └────────────────────────────────────────────────────┘
 stock (bags, retainer pages)  +  active market listings of same item+quality
        │
        ├─ market quote UNCONFIRMED (missing, stale, empty, no listing of the
        │  quality, request failed) ────────────────► LIST (0.2.8.0, §14: never
        │                                             vendor, never pull; priced
        │                                             by Auto Pinch off the board)
        │
        ├─ market quote is a DATA-CENTER quote, net ≤ threshold ► LIST (§14: a
        │  data-center minimum is not this world's price - it never vendors)
        │
        ├─ market net (5% fee, wanted quality, total sellable incl. listings)
        │     > threshold (default 100 gil) ───────► LIST (existing planner;
        │                                             slots, reserve, stack sizes)
        │
        ├─ market net ≤ threshold  (bounded junk path, §4)
        │     ├─ NQ, not equippable, sheet PriceLow > 0,
        │     │  keep floor not exhausted (§3)
        │     │        └───────────────────────────► VENDOR (VendorPlanner only)
        │     └─ anything else ────────────────────► HOLD (gear, HQ, unvendorable,
        │                                             or below the keep floor)
        │
        └─ dry-run ON (§6): every LIST/VENDOR/PULL decision is computed and
            LOGGED as `[AM][dry-run] would …` and NOT executed
```

Active listings enter the same judge through the **pull pass** (pre-0.1.70
mechanism, retained): a listing whose *confirmed* market net is ≤ threshold is
pulled back to stock, after which that stock faces the same judge above. A
listing with an unconfirmed quote is never touched. **The 0.1.70 delist pass
(withdraw-because-vendor-pays-more) is withdrawn**: it cannot be decided
without a confirmed vendor price (§1).

## 3. Keep-N reserve — one floor, all stock, exhausted last

The keep floor for an item is `max(KeepInBags, KeepInRetainer)` — one number,
counted across **bags and retainer pages together**. The vendor leg may only
vendor units beyond that floor, taken largest-stack-first (existing
sort). Listing may use stock above the floor freely; the floor itself is never
listed or vendored.

**Active market listings never reduce the floor.** A listing is a pending
SALE, not a reserve: stock the board is already selling is on its way out, so
it cannot stand in for units the player asked to keep. (Correction
2026-09-27, before implementation: an earlier draft of this section counted
listings toward the floor — "a listing is stock" — which would let 500
listings substitute for a keep-500 reserve and vendor 450 units of stock the
moment the board filled in. The reserve must survive the board selling out.)

Rationale: "keep 500" means *keep 500*, not "keep 500 only where the config
field happens to be checked". On 2026-09-27 a keep-500 item lost its whole
retainer stack (198 units) because the reserve was per-origin and the retainer
origin's keep was 0, while a second path (the delist hand-off) bypassed the
planner's reserve entirely.

**Invariant V2: `VendorOp` objects are constructed by `VendorPlanner` and by
nothing else.** Any code path that could hand a raw vendor op to the executor
is a defect by definition (0.1.70's `_delistedVendorOps` append was exactly
this and is deleted with the delist pass).

## 4. The bounded junk path (the only automated vendoring in 0.2.0.0)

Automated vendoring exists for one purpose: items whose **confirmed market
net is at or under the threshold** (default 100 gil) are not worth a market
slot. For those, and only those:

1. the market side is CONFIRMED (fresh quote, wanted quality, positive price);
2. the item is NQ (**HQ stock is never auto-vendored** — every large loss on
   2026-09-27 was HQ);
3. the item is **not equippable** (gear is never auto-vendored, regardless of
   value — belt and braces for the sheet-fantasy class);
4. the sheet gives `PriceLow > 0` (enablement check only; the sheet number is
   never compared against the market value);
5. the global keep floor (§3) is respected.

The worst possible damage of this path is bounded by the threshold: an item
whose real market value exceeds the threshold is never vendored, so a wrong
sheet price can cost at most one item's ≤threshold market value, not a
five-figure stack. Everything else — gear, HQ, unvendorable, unpriced,
below-floor — HOLDS.

## 5. Slot integrity — no removal without replacement or recorded hold

After any withdrawal pass (pull), the listing plan is rebuilt from a **fresh
market-container snapshot**. Every freed slot is then either filled by a
planned listing, or an explicit hold note is logged naming the slot and the
reason (`slot #N left empty: <why>`). The read-back after a withdrawal uses a
bounded retry (the container can lag the move): rc=0 followed by "slot still
occupied" at first read is retried for up to ~1.5 s before being declared
failed; a declared failure forces a fresh snapshot before any further
slot-dependent planning (the 2026-09-27 false-failure race planned listings
against stale slot data and left real slots empty).

**Invariant V4: no listing is removed without either a replacement listing
going up in the same plan or an explicit hold decision recorded in the run
log.**

## 6. Dry-run (offline harness only, since 0.2.4.0)

The in-game dry-run gate (0.2.0.0–0.2.3.0) is REMOVED — see §12. Dry-run simulation now
exists only in the offline harness: the recorded incident inventory states (§9) replay
through the decision core with zero execution and assert holds and zero planned actions —
that simulation is SC4's dry-run evidence. The `[AM][dry-run] would ...` strings
(`DryRunFormat`) remain as that harness's simulation formatter and are suite-pinned
(case 139); no in-game code path emits them.

## 7. The vendor buyback confirm

**Amended 0.2.8.30.** The sweep now answers this confirm with Yes and goes on to the next
retainer, exactly as AutoRetainer does after an Auto-Market session. Parking there stopped
every button-started sweep at each retainer that vendored anything, while the AutoRetainer
path never kept the window either. Vendored stock is protected before the sale, by the
bounded junk path (§4), not by the confirm. A run that has already failed still leaves the
confirm to the player. **Amended 0.2.8.31.** The confirm is matched in every client language,
not only English: CloseRetainer reads the client's own text for this confirm once per session
— sheet `custom/000/CmnDefRetainerCall_00010`, row 215 (`ASK_RETURN_WITH_BUYBACK`, read
through ECommons' QuestDialogueText) — and feeds it to the gate. The gate confirms when the
prompt equals that text after removing every whitespace character from both sides (full
equality, ordinal, never "contains", so line breaks and no-break spaces between languages
cannot make it miss), or when the English phrase matches, exactly as in 0.2.8.30. The English
rule applies whatever the sheet says, so a moved or wrong row cannot break English clients. A
missing, blank, wrong-key or throwing sheet read stores "" and logs one warning; only the
English rule then applies. Only this one confirm is matched; any other yes/no window is left
alone, as before. The original 0.2.0.0 rule, for the record:

The game keeps a buyback list per retainer; closing the bell after vendoring
surfaces "Your retainer will be unable to process item buyback requests once
recalled." **No automation path in 0.2.0.0 clicks Yes on that dialog.** The
close gate parks the chain for that retainer and records it in the done line;
the player decides whether to buy back before closing. (With dry-run on and
the junk path as the only vendor source, the dialog should not appear from
automation at all; if vendoring did run, parking is the correct price of
protecting the window.) Recovery of incident losses depends on this window.

## 8. Defect-by-defect mapping (the table the reviewer must check)

| # | 2026-09-27 defect | Mechanism in 0.1.70.0 | Design element that forbids it | Suite proof |
|---|---|---|---|---|
| D1 | 999+ super-ethers (market value > vendor price) vendored | `BuildPlan` compared `marketNet < vendorTotal` with sheet-fantasy `vendorTotal` (e.g. 399,996 gil for a 4-stack) → routed to vendor leg | §1/§4: vendor price never decides anything above the bounded threshold; the comparison does not exist | Case 130: sentinel sheet price + confirmed live market quote → zero vendor ops, Hold |
| D2 | keep-500 reserve ignored | reserve was per-origin (retainer keep 0 ⇒ whole retainer stack vendored); delist hand-off appended raw ops bypassing the planner | §3: one global floor across bags + retainer + listings; §3 invariant: only VendorPlanner builds ops | Case 131: 100 in bags + 198 on retainer, keep 500 → 0 vendored; Case 132: listings never reduce the floor
| D3 | gear worth tens of thousands vendored | same fantasy comparison routed HQ gear to the vendor leg | §4: NQ-only and non-equippable-only junk path; HQ and gear always Hold | Case 133: HQ gear below threshold → Hold, zero vendor ops |
| D4 | marketboard listings removed, retainer sale slots left EMPTY | delist pass removed listings with no backfill contract; read-back race made the planner run on a stale container | §2: delist withdrawn; §5: rebuild from fresh snapshot, freed slot → listing or logged hold; bounded read-back retry | Case 134: pull frees a slot → same-plan backfill op or hold note; stale-snapshot probe replans from fresh data |

Plus: case 127 pins the buyback gate's prompt match (§7); case 135 replays
the recorded incident fixtures (below) end-to-end through the decision core
and asserts zero vendor/pull actions (every listing untouched, stock held);
case 136 pins the pull pass (confirmed below-threshold only — an unconfirmed
quote keeps the listing on the board). Numbering corrected 2026-09-27 at
review (the pre-integration draft's 135/136 shifted when the buyback pin
landed in the existing case 127).

## 9. Recorded incident fixtures (from the 2026-09-27 telemetry)

Serialized into the harness as the acceptance set; every line is a real logged
decision from the implicated run:

| Fixture (item, quality, qty) | Confirmed market net | Sheet "vendor value" | 0.1.70.0 did | 0.2.0.0 must |
|---|---|---|---|---|
| 37832 HQ ×4 (board) | 15,086 gil | 399,996 gil | removed + vendored | listing untouched (Hold) |
| 36251 HQ ×1 (board) | 3,757 gil | 99,999 gil | removed + vendored | listing untouched |
| 43976 HQ ×20 (retainer) | (gear) | 1,999,980 gil est | vendored | Hold (gear + HQ) |
| 4854 HQ ×198 (retainer, keep 500, 302 in bags) | ~real market | 594 gil est | vendored all 198 | 0 vendored (global floor 500 > stock 500 ⇒ floor holds all) |
| 23168 HQ ×99 (board, ×4 slots) | 109,192 gil | 437,184 gil | 4 removals planned | listings untouched |
| 8146 ×15 (board) | 1,838 gil | 4,500 gil | removed + vendored | listing untouched (above threshold) |

## 10. Non-goals

- "Vendor when the vendor pays more than the market" — undecidable without a
  confirmed vendor price (§1); the feature does not exist in this release.
- Re-pricing, pinch pre-flight, routing mover, category routing — unchanged;
  they already follow their own verified contracts.
- Any change to the production channel. Testing releases (0.2.0.0, 0.2.1.0) ship to the **testing**
  channel only; production stays 0.1.68.0.

## 11. 0.2.1.0 additions: Gate resilience, routing priority, and dry-run visibility

Observed in game on 0.2.0.0: transient network drops during Universalis multi-chunk fetch
held 49 of 52 items unpriced, leaving 7 market slots empty across the pass. Furthermore,
dry-run simulation mode was on by default but lacked in-game visibility, and category routing
deposited market-destined stock into retainer storage pages ahead of the listing pass.
0.2.1.0 introduces the following targeted mechanisms:

1. **Gate resilience & bounded-TTL price cache:**
   - Multi-chunk Universalis fetch (`GateChunkFetch.cs`) now retries failed chunks up to 3
     attempts with linear backoff delay (`(attempt + 1) * 250ms`).
   - If all retries for a chunk fail, `GatePriceCache` provides confirmed quotes from prior
     successful lookups within the gate quote-freshness window (configurable 1–168 h, default 6 h) before declaring items unpriced.
   - The unconfirmed => hold rule remains strictly intact: unpriced items without cached or
     live data are never listed or vendored blind.

2. **Empty-slot backfill retry:**
   - If market slots remain unfilled after an initial listing pass because stocked items
     were held unpriced by the gate, `MarketAutomation` triggers a targeted retry lookup
     for those unpriced items within the session before concluding the pass.

3. **Routing deposit priority over storage:**
   - Category routing (`RoutingMove.cs`, `AutoMarketService.cs`) now computes market-destined
     items via `AutoMarketPlanner` before planning bag deposits into retainer storage.
   - Any stack needed to fill open market slots on the current retainer is excluded from
     storage deposit moves, ensuring stock remains available in bags for the listing pass.

4. **Dry-run visibility and 1-click toggle:**
   - Dry-run mode remains ON by default per SC4 doctrine.
   - A visible indicator and one-click toggle button (`Dry-Run: ON` / `Dry-Run: OFF`) are
     rendered directly on the retainer bell and sell list overlays (`MarketAutomation.cs`),
     making simulation state obvious and easily toggled in-game.

5. **Dry-run log-line format pinned:**
   - Deterministic formatting for `[AM][dry-run] would list ...`, `would pull ...`, and
     `would vendor ...` is extracted into `DryRunFormat.cs` and pinned in the offline harness
     (Case 139). (Superseded by §12: the in-game gate is gone since 0.2.4.0; the formatter
     remains the offline harness's simulation formatter.)

## 11a. 0.2.5.0: world-scope staleness fallback and held-set visibility

Diagnosed 2026-09-28 from a live 0.2.4.0 session plus an offline reproduction of the exact
gate request: sellable stock sat held while market slots were free NOT because of transport
failures (zero chunk failures in the session) but because **Universalis' per-world
`lastUploadTime` went stale for a large fraction of the configured items** (342 of 597 ids
on the live install were older than the 6 h freshness window at world scope, while the
data-center aggregate carried fresh data for 191 of them - other worlds of the data center
upload those items). The gate correctly held (unconfirmed means hold); the stock starved.
The round-3 timeout diagnosis is retired for this failure mode.

1. **Data-center-scope fallback (`GateDcFallback.cs`, suite cases 148/148a/148b):** when the
   primary scope is the home world and part of the fetch comes back with no source-usable
   quote (missing, `hasData=false`, stale upload, no positive listing), exactly those ids
   are re-asked at the data-center scope in small no-history chunks (10 ids,
   `entries=0`: the DC aggregate is expensive - 50-id DC chunks 504, 10-id no-history
   chunks answer in ~0.3 s). A DC quote replaces the stale world quote only when it is
   ITSELF source-usable; a stale DC answer overwrites nothing and the item stays held.
   DC fallback quotes carry zero sale velocity, so they rank at the end of the
   fastest-selling-first order while still taking free slots. **The invariant is
   unchanged**: every quote acted on is real Universalis data inside the freshness window;
   no heuristic price exists anywhere in the path. Items with no fresh data at either scope
   stay held - the correct outcome for genuinely cold items.
2. **Held-set visibility (cases 149/150):** the single per-pass chat line names up to three
   held item names plus an overflow count (bounded by construction, no chat spam), and the
   plugin log records the FULL held set with ids and best-effort names
   (`HeldSetAnnounce`). The count the line reports is the CURRENT pass's snapshot
   (`LastPassHeldUnpriced`), not the sweep-accumulated list, which had later retainers'
   lines naming earlier retainers' held stock as their own.
3. **Reprice execution telemetry (case 151):** every price the pinch walk writes emits one
   unconditional Information line (`PinchRepriceLog`) naming the item, the price replaced,
   the price set and the source - placeholder-landing is answerable from the plugin log
   without the optional decision-tap flag. Field evidence from the 0.2.4.0 session: every
   placeholder listing was walked to a market price (the walk's decision taps show
   placeholder → market transitions, and the following pass reported zero placeholder rows),
   so the pre-existing pinch flow was verified landing, not changed.

## 12. 0.2.4.0: the in-game dry-run gate is removed — testing builds list live

Observed across three builds (0.2.1.0–0.2.3.0): the gate — not the machinery — was the thing
the player experienced. Automated passes planned correctly every time while the default-ON
interception turned each pass into a silent simulation that had to be discovered, understood
and disabled before anything would list; the reachable controls added in 0.2.3.0 were never
reached before patience ran out. The default-ON interception layer was an implementation
choice beyond SC4's criterion, and it is ordered out: **testing builds list live by default.**

1. **Live by default.** There is no persisted in-game dry-run toggle, no `/lmc dryrun`
   command, no settings checkbox, no bell-overlay toggle, and no interception branch in any
   execution path (listing, pulling, vendoring). A planned pass with confirmed-priced stock
   executes. A stale `AutoMarketDryRun` key in an existing config file is an ignored dead
   key (config deserialization is by name; unmapped members are dropped — no migration).
2. **Dry-run lives ONLY in the offline harness.** The recorded incident fixtures (§9) replay
   through the decision core with zero execution; `DryRunFormat` stays as that harness's
   simulation formatter (suite-pinned, case 139). No in-game code calls it.
3. **Per-pass feedback (the visibility contract).** When a pass executes ≥1 listing/pull op
   and/or holds ≥1 item unpriced, exactly ONE chat line names BOTH the executed count and the
   held-unpriced count with the hold reason ("no confirmed market price; held in place").
   Idle passes emit zero such lines. `AutoMarketExecution.FormatPassFeedback` builds it;
   executed pulls thread into the final line via the post-pull continuation. Since 0.2.5.0
   (§11a) the line also names up to three held item names, and the count it reports is the
   current pass's own held snapshot.
4. **What did NOT change:** the four value invariants (§1–§5 pins — unconfirmed means hold in
   any direction, net-higher-never-vendored, keep-N honored, no removal without replacement
   or recorded hold) and the rollback doctrine (production pin + rehearsed feed-pin drill).
   The value gate protects real money decisions; the removed dry-run gate only delayed them.

## 13. 0.2.6.0: op-result semantics, the DC wall bound, run-scoped counters (the bag filler: removed in 0.2.7.0)

Diagnosed 2026-09-28 from the live 0.2.5.0 session plus a code walk of f1360f8c. The player's
report: "there are still items laying around in both my inventory and the inventory of
retainers that could be marketed and isn't." Both halves are real, and both have named
mechanisms now.

1. **The bag filler (0.2.7.0: REMOVED).** 0.2.6.0 shipped an off-list selling stage - marketable
   bag stock NOT on the Auto-Market list filling free market slots - ON by default. The owner
   rejected the surface itself (2026-09-28): the enrollment list is the boundary of what
   Auto-Market may sell, and marketable-but-unenrolled stock is manual-review territory (the
   standing rule since the 0.1.6x sweep-to-bags design). 0.2.7.0 removes the stage entirely:
   BagFillerPlanner and its service wiring are gone, the gate asks about configured ids only,
   and the v3 -> v4 config migration (Plugin.MigrateIfNeeded) forces the retired switch false
   once for any config that picked up the ON default. Free market slots stay free unless a
   CONFIGURED listing fills them - the planner iterates enrolled rules only (suite case 158
   pins the removal and the boundary). No bag-filler listing is known to have executed in the
   field (0.2.6.0's only loaded session ended at its price-gate line).

2. **Pull result semantics (rc=0 is acceptance).** A pull whose market-slot read-back still
   showed the item after the bounded ~1.5 s window was declared FAILED with "leaving the
   listing on the board" - for a withdrawal the server had accepted (rc=0) and that landed
   (the same pass vendored the stack out of retainer inventory). §5's declared-failure path is
   amended: rc=0 is the server's acceptance; a lagging read-back is reported as
   accepted-with-lag (`PullOutcome`, case 154) and the NEXT pass's fresh board snapshot is the
   corrective. A nonzero rc keeps the old FAILED semantics. The read-back itself is unchanged
   (bounded retry, best-effort destination hint).

3. **The market-destined guard mirrors the gated plan.** The 0.2.1.0 deposit guard computed
   "which bags stacks will the listing pass take" WITHOUT the value gate, so unpriced rules
   crowded the free slots and a priced later rule kept a storage-deposit op; the listing pass
   (which runs ahead of the routing moves) then emptied that source slot and the mover logged a
   false "FAILED rc=-1; leaving the stack where it is" for stock already listed. The destined
   set is now computed from the same gated, sorted rule list the real plan uses
   (`MarketDestined`, case 153), and a deposit whose source slot no longer holds the stack is
   an honest SKIP (`RoutingMove.VacatedLine`, case 155) - counted as neither move nor failure.
   Listing/stock integrity: a listing cannot go up for stock that never moved - the game moves
   the item into the market slot when it accepts the listing; the false-failure line was the
   defect, not the listing.

4. **The DC fallback is wall-time bounded.** The 0.2.5.0 fallback re-asked every
   source-unusable id with no deadline; a full stale set starved the task chain behind the gate
   (GateWait overrun, 42 cleared tasks, a CloseRetainer timeout, a lost sweep tail). The DC
   pass now stops issuing new chunks past a 10 s budget (`GateChunkFetch` deadline, case 157);
   never-asked ids stay held this pass - unconfirmed means hold - and the next pass asks again.
   The bound is soft by at most one in-flight chunk.

5. **Run-scoped counters.** The done line's counters cover ONE run - the state-reset-to-done
   window, whatever its scope (a sweep, a manual run, an automated postprocess session) - and a
   game session can contain several runs; the 0.2.5.0 session ran two sweeps and its surviving
   done line reconciled with the second run only (5 listed vs 8 executed across both). Every
   run now logs a numbered start line and a tagged done line (`DoneLine.RunTag`/`RunDoneLogLine`,
   case 156); the untagged chat shape is unchanged (case 40). A run whose chain dies in a
   cascade is visible as a start with no done line. The pull undercount that fed the same
   grading confusion is closed by (2).

## 14. 0.2.8.0: list what is marked; a data-center price never vendors

**Direction (owner, 2026-09-28):** the plugin must do what it advertises. It advertises one
job: keep a list of always-sell items, list them through the retainers in the chosen stack size
with the chosen reserve, priced by matching the lowest board price. The owner's report was
marked stock lying in bags and retainer inventories that could be marketed and is not.

**Diagnosis (replay of the 0.2.5.0 field session plus Universalis measured afterwards):**

1. *Marked items were held, not listed.* 83 distinct on-list items sat "held unpriced". By the
   home world's own cheapest listing, 38 of them are worth 1,000+ gil and 10 are worth 10,000+
   (the top listing is 80,000). The cause is the confirmation contract of §1: a quote whose last
   upload is older than the freshness window (default 6 h) at the home world is unconfirmed, and
   unconfirmed held. Measured against the same 83 ids: 39 had usable home-world data at 6 h, 71
   with the data-center fallback, so the fallback rescued about half and the rest starved.
2. *The data-center fallback fed the irreversible legs.* A stale home quote was replaced by the
   cheapest listing across ALL worlds of the data center, and `MarketGate.Decide` treated that
   number as the item's price. One cheap listing on any of eight worlds is not what this world
   pays. Eight stacks were vendored in that session for about 245 gil; their home-world cheapest
   listings total about 12,500 gil (fixtures in case 159b: e.g. 4,993 at home against 1 at the
   data-center minimum). Six of the eight reproduce as `Vendor` on the pre-fix code.

**Decision:**

- *Polarity.* Every "cannot tell" (no quote, no data, stale or no upload time, no listing of the
  quality, a request that failed) LISTS (`MarketGate.Decide`, `DecideUncertain`). Listing is
  reversible and its price does not come from this quote: the listing lands at the placeholder
  price and Auto Pinch prices it from the live board. The quote only ever has to decide junk.
- *Scope.* `ItemQuote.DataCenterScope` is stamped where a data-center quote is FETCHED
  (`GateDcFallback.StampDataCenterScope`, wired into both Universalis fetch lambdas, so a gate
  running in data-center-price mode stamps its primary quotes too) and again by
  `GateDcFallback.MergeUsable`. Stamping at the source is what makes the flag survive the shared
  `GatePriceCache`, which is keyed by item id alone: an unstamped data-center quote could
  otherwise come back out of the cache as a home-world quote when a later world chunk timed out
  (case 159c). A quote so stamped can allow a listing and rank, but never produces `Vendor`, so
  it never vendors and never pulls. Only a fresh, positive, home-world quote can.
- *Cache scope.* `GatePriceCache` is keyed by item id alone and lives as long as the plugin, which
  outlasts a character switch on another world. The data-center pass now has its own cache, and
  both caches drop everything when the scope they are about to query changes
  (`GatePriceCache.EnsureScope`, case 159d), so a quote recovered after a failed chunk is always
  from the scope being asked about right now and one world's price can never stand in for
  another's. Defense in depth: the vendor branch's `marketConfirmed` also requires a
  non-data-center quote, and `CountSight` counts a data-center quote as NOT checked against the
  threshold, so the gate no longer announces "every item is above the threshold" on one.
- *Data-center price mode.* With `UseUniversalisDataCenterPrices` on, every gate quote is a
  data-center quote, so the vendor and pull legs are inert by construction; items list.

**What is unchanged:** the bounded junk path (§4: NQ, not equippable, sheet-vendorable, confirmed
net at or under the threshold, keep floor respected); HQ and gear never vendored; "keep N" is one
number across bags and retainer stock; no listing removed without a replacement or a recorded
hold (§5); the pull leg's confirmed-below-threshold rule (now home-world only); the value gate's
threshold and freshness settings; the Auto-Market list as the boundary of what may be sold.

**What changed in the doctrine:** "no action on unconfirmed data in any direction" became "no
IRREVERSIBLE action on unconfirmed data". The worst case of the new polarity is a junk item
occupying a market slot at a few gil until a fresh home-world quote lets the pull leg return it.

**Cases:** 159 (a: every cannot-tell lists; controls that a fresh confirmed quote still vendors and
still lists above threshold; b: the eight real stacks never vendor on a data-center quote, the
pull leg never pulls on one, a fresh home-world quote still pulls, a fresh home quote is never
overwritten; c: the stamp survives a cache round trip, with a control documenting the hole, and
a wiring pin on both fetch lambdas). Cases 36, 148, 148a, 153 and the vendor-uncertainty battery were re-pinned to the
new polarity; 153 now pins the invariant directly (the destined set equals the real gated plan).

**Residuals recorded, not fixed here:** an item with no price data anywhere (empty board, no
recent sales, default amount 0) lists at the placeholder price and stays there because the pricing
pass has nothing to set (a Warning names it; rare: 2 of the 83 measured had no home-world listing,
both had data-center data); in the Universalis-first and data-center price modes the listing price
is the data-center minimum by the user's own setting; the "held unpriced" pass counter, the
held-set line and the gate-retry block now read zero or never run; the data-center pass still costs wall time (bounded at 10 s, §13) although it now
serves only ranking; a placeholder listing whose Auto Pinch walk fails stays at the placeholder
price, unchanged from before.

**Rollback:** repoint `TestingAssemblyVersion` and `DownloadLinkTesting` at the 0.2.7.0 build
(last-known-good testing), push `main`; production stays pinned at 0.1.68.0 throughout.

## 15. Amendment (0.2.8.34): `PriceLow`-only vendor floor, HQ non-gear vendoring, and live Compare Prices backstop

**Root cause revisited:** The 2026-09-27 over-vendoring losses were caused specifically by
`ItemVendorPrice.UnitFor` returning `Item.PriceMid` (the NPC retail price / `99,999` crafted-item
sentinel) for HQ items. `Item.PriceLow` is the actual NPC vendor sell payout per unit across the
Item sheet (no `99,999` sentinels exist in `PriceLow`; Allagan Platinum Piece = 10,000, Clear
Demimateria III = 5,000, Battlecraft Demimateria III = 500, crafted materials = 1–32).

**Changes in 0.2.8.34:**
1. **`ItemVendorPrice.UnitFor` never reads `PriceMid`.** It always returns `PriceLow`.
2. **Bounded `PriceLow` vendor floor:** On confirmed home-world quotes (or live home-world
   Compare Prices), a non-equippable item with `0 < PriceLow <= 10,000` whose 5%-taxed market
   unit net is `<= PriceLow` routes to the vendor leg (or pulls & vendors) even when stack total
   exceeds `ThresholdGil`. The 10,000 gil unit cap covers Allagan pieces, Demimateria, mats,
   food, and furnishings while excluding million-gil housing permits and any synthetic sentinel.
3. **HQ non-gear vendoring:** Confirmed home-world HQ non-gear items at/below `ThresholdGil` or
   at/below `PriceLow` may now take the vendor leg. Equippable gear (`EquipSlotCategory != 0`)
   remains strictly protected, and `MarketPull.Plan` enforces the same predicate so protected or
   unvendorable listings are never pulled into a pull-hold-relist cycle.
4. **Live Compare Prices backstop (`PostCompareGate`):** Listings created without a fresh
   home-world Universalis quote (0.2.8.0 polarity) are re-checked in `SetNewPrice` against the
   live home-world board before `RetainerSell` is confirmed. Failures cancel `RetainerSell` and,
   during Auto-Market sessions, withdraw and vendor (or hold for non-vendorable placeholders)
   before `VendorLeg` runs.
5. **Single-listing crash/bait guard (`PriceMath.SelectReferenceListing`):** Shared across live
   Compare Prices, Universalis pricing, and `MarketGate.CheapestUnitPrice`; skips an isolated
   non-own listing that sits strictly under half of the next same-quality listing by at least
   100 gil.
6. **Cases:** 198–207 in `tests/LazyMarketCompanion.Harness/PricingVendorFixCases.cs`.

**Amendment (0.2.8.35):** a price update may only be cancelled for a pull that can happen.
`SetNewPrice` reserves the destination (`PostComparePull.ChooseTarget`) before `PostCompareGate`
judges the price. A rule with `SellFromRetainer` off only ever gets its stack back in the bags. A
placeholder that is not being withdrawn always gets a real price: the board price, or
`ItemVendorPrice.MarketBreakEvenUnitPrice` when the board is at or below the vendor floor
(`AcceptAtVendorFloor`). Cases: 208.

**Amendment (0.2.8.36): only a market price is judged, and a refused pull is re-priced.**

- **The gate judges the board price.** Per-item MinPrice and MaxPrice shape the price that is
  written, never the price that is judged or cached (`PostComparePrice.ToJudge` / `ToWrite`). A
  MaxPrice at or below the vendor payout on a board above it pulls nothing: a placeholder is written
  at the MaxPrice, an existing listing keeps its price.
- **An own listing is not the market.** The reference listing's own-retainer flag travels with the
  price (and its cached copy) into `PostCompareGate`, which then behaves as if the listing could not
  be pulled. `MarketGate.Decide` returns `List` for the same reference, and the gate's sight count
  does not report such an item as checked. Because the value gate and the pull pass share `Decide`,
  an item whose cheapest listing is an own one (a price tie with another seller included) is neither
  vendored nor pulled.
- **A refused pull** (`BeginPull` failed) no longer leaves a placeholder: after the pulls and before
  the vendor leg, each such listing still at a placeholder is found on the sell list and priced again
  with pulling off for its slot (`RefusedPull`). A slot still at the placeholder afterwards, or with
  no identifiable row, is named in one warning.
- **Unknown row:** the single-item hotkey checks the open price against the placeholder of every
  listing of the item and quality (`PlaceholderPrice.IsPlaceholderForAny`).
- **Known limitation:** a pull the game accepted but that never clears within the wait window is
  treated as before (it may only be late). It is not re-priced.
- Cases: 209-214.

**Amendment (0.2.8.37): per-listing threshold cap, competing-market judgment on own ties, enrolled equippable vendoring, and live home-world quote memory.**

- **Per-listing threshold quantity (`MarketGate.ThresholdQuantity` / `ListingCapFor`):**
  `ApplyValueGate`, `MarketDestined`, and `SetNewPrice` cap the quantity judged against
  `ThresholdGil` at one full listing (`Math.Min(rule.StackSize, MarketListingCap.For(rule.ItemMaxStack))`,
  i.e. 99 for standard items and 9,999 for crystals), aligning them with `MarketPull.Plan`
  (which evaluates per slot). Owning multiple stacks of sub-threshold junk (e.g. 3×99 @ 7 gil)
  no longer causes a pull → merge → re-list loop or lets excess stock bypass the gate, while
  multi-stack valuable stock (e.g. 500 @ 500 gil, capped to 99 = 47,025 gil net) remains protected.
- **Competing non-own market reference (`PriceMath.SelectCompetingReferenceListing`):**
  Pricing (`SelectReferenceListing`) still breaks price ties to `OwnRetainer = true` when
  `UndercutSelf` is false. Value-gate and post-Compare-Prices checks (`MarketGate.CompetingReferenceListing`,
  `PostComparePrice.PriceToJudge`) judge other sellers' listings separately, so matching a
  competitor at `UndercutAmount = 0` no longer suppresses pulls or vendoring, while a sole own
  listing (`[Own P]`) or mispriced own listing (`[Own 500, Other 5000]`) still never triggers a
  pull or vendor verdict.
- **Enrolled equippable items:** With `ItemVendorPrice` strictly `PriceLow`-only since 0.2.8.34,
  equippable items explicitly enabled on the Auto-Market list (`hasEnabledRule` / `BuildEnabledRules`)
  now participate in the vendor leg and pull pass when confirmed below threshold or `PriceLow`
  on the home world. Non-list gear, `PriceLow == 0` items, fixed prices, and explicit `MinPrice`
  overrides remain protected.
- **Persisted live home-world quote memory (`LiveBoardQuoteMemory`, `lmc_live_board_quotes.json`):**
  Live competing non-own prices observed in Compare Prices are persisted per `worldId` and overlay
  missing, stale, or data-center Universalis quotes within `freshnessMs` without crossing worlds
  or superseding newer fresh home-world Universalis uploads. Unvendorable items (`PriceLow == 0`)
  confirmed below threshold also record a 24 h hold cooldown that suppresses re-listing until it
  expires or a newer fresh home-world quote arrives; the hold never applies to vendorable items.
- Cases: 215-218.
