## v0.1.7.27 (2027-01-02) [testing]
### Fixed
- **Unloading LazyCrafter no longer warns on `vnavmesh.Path.Stop` when the vendor walk spike was never active.** `VendorSpike.Dispose` now stops a vnavmesh path only when a spike run is actually in progress, eliminating shutdown warnings when `vnavmesh` unloads first.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.1.7.26 (2026-12-29) [testing]
### Changed
- Gathering now uses GatherBuddyReborn's automation IPC when it is available: a temporary gather list that is removed afterwards, other gather lists switched off only during the run, and per-item progress counts on the Run tab. Older GatherBuddyReborn versions continue using the previous gather hand-off, with the temporary list removed when the gather ends.
- A dispatch is now refused with the reason when GatherBuddyReborn is already busy, instead of mixing into an active gather run.
### Fixed
- Stopping or failing a dispatch abnormally during gathering now stops the active GatherBuddyReborn run so other gather lists are restored.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.25 (2026-12-29) [testing]
### Fixed
- Fixed Mapping The Realm 2.0+ being rejected as too old: Mapping The Realm 2.0 reset its IPC API version to 1; cross-zone travel now accepts Mapping The Realm 2.0+ alongside 1.x (API 6+).
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.24 (2026-12-29) [testing]
### Fixed
- A long craft queue is no longer stopped after 10 minutes while it keeps producing results; it stops only after 10 minutes without a new result.
- If a craft queue stalls after finishing part of a line, the crafts that already landed are credited so a resumed run makes only the remainder.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.23 (2026-12-29) [testing]
### Fixed
- Gather targets now count non-HQ stock only when telling GatherBuddyReborn how much to collect, so HQ copies already in the inventory no longer inflate the list.
- A partly finished craft now credits the crafts that did finish instead of re-making the whole line on the next pass.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.22 (2026-12-29) [testing]
### Fixed
- Finished collectable crafts are now counted, so a cart no longer gathers and crafts the same collectables again.
- Gathering now collects the full missing amount when some of the material is already in the inventory.
### Changed
- Monster-drop hunts now size each batch by the drop rate seen so far, so uncommon drops are given up on less often. Hunts for very rare drops run longer before they end.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.21 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.7.20 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.7.19 (2026-12-29) [testing]
### Fixed
- Fetching materials from retainers works again with Artisan 5.0.5 (updated for Artisan's moved retainer class and task-queue layout). Artisan 5.0.5 or newer is now required for retainer fetching.
- Fixed a null-reference error that could stop Dispatch from starting after viewing a recipe with sub-crafts.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.18 (2026-12-09) [testing]
### Fixed
- The GatherBuddyReborn gather hand-off no longer goes through GatherBuddyReborn's crafting IPC. That IPC creates the LazyCrafter gather list switched off and marks it as GatherBuddyReborn's own, and GatherBuddyReborn only gathers from enabled lists — so the hand-off could report success and then sit in the gather wait with nothing ever gathered: every character or install with no LazyCrafter list yet, on GatherBuddyReborn 7.5.8.14 or newer. The hand-off now always builds the list directly, the way it did before the IPC existed: create the list, switch it on, start auto-gather.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.17 (2026-12-09) [testing]
### Changed
- Re-pinned the GatherBuddyReborn gather hand-off to the crafting IPC as it actually merged upstream. The IPC now manages only gather lists it created itself, so when it declines to replace an existing LazyCrafter list, the plugin falls back to its reflection hand-off — which rebuilds the list — instead of reporting the materials as un-gatherable. The reflection hand-off stays the permanent fallback and its pinned member list is unchanged by the upstream refactor.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.16 (2026-11-30) [testing]
### Added
- **Cross-zone travel can use the Mapping the Realm plugin.** When Mapping the Realm is loaded, a vendor stop routes to the vendor itself, the market-board trip routes to the nearest market board and opens it on arrival, and the summoning-bell trip routes to the nearest summoning bell, each by the shortest walk, flight, ferry or teleport route Mapping the Realm plans. Planning can pause for a few seconds; chat shows a planning line and then a travelling line, and the fetch and shopping holds wait for the trip like they wait for a Lifestream teleport.
- A new setting, "Use MappingTheRealm for cross-zone travel", under Dispatch behavior (on by default).
### Changed
- With Mapping the Realm absent, switched off, busy with another plugin's route or failing mid-route, travel is exactly the Lifestream route that shipped before: the teleport to the aetheryte nearest the vendor, `/li mb` and `/li inn`. A failed Mapping the Realm route falls back once and says so in chat. Stop also cancels a running Mapping the Realm trip.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.15 (2026-11-21) [testing]
### Fixed
- Crafts that were waiting on a material WahTools handed back no longer run into a wall of failed-craft lines in the same pass. They are pulled out of the wave's craft queue the moment the hand-back happens, their rows on the Run tab show them waiting for the next pass, and the re-plan remakes them on the material's new route.
- Crafts no longer start while WahTools Hunter is still driving the character after a hunt. The hand-off to Artisan now waits for WahTools to go idle, the same gate the other WahTools hand-offs use, and logs one line when it does.
- The blocked report now lists the fish and monster-drop materials WahTools was handed, so the Run tab and /lcraft status show what a blocked run is waiting on.
### Changed
- WahTools' Hunter is now offered an item's monsters in a smarter order: the highest-level monster the character can already beat first, then monsters with no known level, then monsters above the character's combat level from the lowest up. The level data comes from the installed WahTools itself; when it cannot be read, a warning is logged once per session and the previous order is kept.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.14 (2026-11-21) [testing]
### Added
- **Monster-drop materials can be hunted with WahTools.** When WahTools is loaded, a material that a known monster drops is handed to WahTools' Hunter instead of going straight to the market-board list. Hunter counts kills, not drops, so the run hunts in batches, recounts the bags between batches, and stops as soon as enough have landed. It gives up after two batches in a row that drop nothing (or eight in total), and the rest goes back on the market-board or manual list on the next pass. Gil-vendor items, and currency-shop items the character can already pay for, are still bought, never hunted.
- **Fish materials can be caught with WahTools.** When WahTools is loaded, a fish that no gathering node yields goes to WahTools' Feesh instead of GatherBuddyReborn. A fish WahTools will not take, such as an ocean fish, goes back to GatherBuddyReborn on the next pass. The caught fish stay protected from WahTools' own discard and desynth rules until the run ends, including while a blocked run waits for Resume.
- Both run after GatherBuddyReborn and before Artisan, and crafts that need them wait for them. Each has its own setting under Dispatch behavior, both on by default; with WahTools absent or both settings off, routing is exactly as before. Stop ends a WahTools fish or hunt in progress.
- The Integrations list shows whether WahTools is loaded.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.7.13 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- The catalog table keeps its sortable, resizable and reorderable columns and its right-click menu for showing and hiding columns; columns that do not fit start hidden.
- Numeric column headers line up with the figures beneath them in the catalog, cart, ledger and run tables, and no header is cut mid-word at larger UI scales.
- Recipe details are organised into summary, ingredient and market cards, with source and unit price under each ingredient and the fulfil buttons beside them.
- The Settings and Run pages no longer repeat the same warning or state word, and short windows get a compact page header that leaves more room for the table.

## v0.1.7.12 (2026-11-15) [testing]
- The plugin window now uses a responsive card-based shell for catalog, cart, run and settings, with integrated area navigation, destination search, live page counts, a close button in the header and persistent dispatch and footer actions. Catalog logic, cart editing, dispatch, integrations and saved configuration are unchanged.

## v0.1.7.11 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.1.7.10 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog
## v0.1.7.9 (2026-10-17) [testing]
### Fixed
- **Market-price lookups no longer log warnings while they retry.** When Universalis is slow or busy it answers with a temporary "try again" status or takes longer than before; the price client already retries those on its own with a pause between tries - that is its designed behavior, not a fault, so those lines now go to the debug log. Only one warning is written when a batch gives up entirely after all retries, and stale cached prices are used meanwhile, exactly as before.
- **The price client now waits up to 60 seconds per request instead of 20.** Under load, Universalis sometimes finishes a large price query just after the old 20-second cutoff; the request was cancelled while the server was still working on it and the prices for that batch were refetched from scratch. The longer budget lets those queries land.
- Market-price log lines no longer paste a hundred item numbers into the log; a batch is described as its item count instead.
### Notes
- Testing channel only; the production channel is unchanged.
- Full harness: 401/401 PASS (6 new).

## v0.1.7.8 (2026-10-07) [testing]
### Fixed
- **Knightshopper no longer buys units that are sitting on a retainer.** The purchase target counted everything the catalog can see, but the fetch-from-retainer step runs after the purchase and brings those units in anyway - with 90 units on a retainer, none in the bags and 9 missing, the run bought 99 instead of 9. The target now counts what is physically in the bags, and the fetch tops the bags up to exactly what the cart needs; every currency routes on the same corrected target.
### Notes
- Testing channel only; the production channel is unchanged.
- Full harness: 395/395 PASS (4 new).

## v0.1.7.7 (2026-10-07) [testing]
### Added
- **Cart dispatches can hand vendor purchases to Knightshopper.** When a dispatch is missing materials that a vendor sells - gil vendors, and currency vendors priced in one currency Knightshopper supports - the run groups that list by currency and buys it through Knightshopper's purchase IPC at target inventory totals, before any shopping stop fires. The run prints each group, its currency and the estimated total cost before anything is spent. Market-board items are never routed, and one attempt per group means a refused purchase never retries; a repeat dispatch asks for the same target totals at most, so nothing is ever bought twice.
- If Knightshopper is missing, busy, refuses LazyCrafter, or has no unlocked vendor for an item, those items fall back to the usual shopping stops - flagged and named in chat exactly as before. Purchases also need LazyCrafter on Knightshopper's allowed-plugins IPC list, which is set in Knightshopper's own settings (IPC permissions); LazyCrafter never changes Knightshopper's settings. The new switch (on by default) is "Buy vendor items through Knightshopper during a dispatch" in the settings.
### Notes
- Testing channel only; the production channel is unchanged.
- With the switch off, or without Knightshopper installed, the run behaves exactly as before.
- Full harness: 391/391 PASS (16 new).

## v0.1.7.6 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the catalog and price settings (recipes above the character's level, the undersupplied thresholds, the revenue basis, pricing at the home world only, the price refresh interval, the price-match message) and the cart-run hand-off switches (fetching materials from retainers, walking to a summoning bell or to vendors, preferring a currency shop) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- The cart-run hand-off switches can only be changed while no cart run is active.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.1.7.5 (2026-09-16)

### Removed
- **The shopping-stop Resume popup window is gone.** The 0.1.7.4 test pass: the full-screen popup opened at every shopping stop sat over the game and blocked mouse input with the client - verdict: remove the resume extra window. The window is removed and nothing else changed: a blocked shopping stop still says the what-to-do message in chat and on the Run tab exactly once, and Resume stays on the Run tab button, in chat (/lcraft resume) and the copied report - keyboard-only resume works

## v0.1.7.4 (2026-09-15)

### Fixed
- **The retainer batch fetch no longer calls every session a zero-move without counting the bags.** The 0.1.6.16 early exit for an instantly-dead bell session sat ABOVE the bag-delta measurement with the moved counter still 0 from wave start, so every batch session ended as "the retainer fetch moved nothing into the bags", the cart held for Resume, and the per-item fallback never ran - the 0.1.7.3 test runs show exactly this shape (batch queued, retainers scanned, 0 counted). The exit now runs AFTER the measurement: a genuinely empty session still stops with the bell named, a session that moved anything trims the remainder into the per-item pass

## v0.1.7.3 (2026-09-10)

### Fixed
- **The venture hand-off to ARC now actually uses ARC's new IPC surface instead of silently falling back to reflection forever.** The adapter subscribed to IPC callbacks named "ARControl.AddItem" and "ARControl.GetInProgress", but ARC registers them under a fixed "ARC" prefix independent of the plugin's internal name - so the subscription could never resolve, even against an ARC build that has the IPC, and every venture hand-off quietly used the older reflection path with no error anywhere. Found while preparing an in-game test of ARC's pending IPC pull request. The channel names are now decoupled from ARC's internal plugin name.

### Notes
- No behavior change for players on the current, unmodified ARC release: it has no IPC surface yet, so the reflection path is exercised exactly as before either way. This only changes what happens once ARC ships the IPC PR - the intended, faster hand-off finally engages instead of silently never firing.
- Full harness: 364/364 PASS (no change in count - this fix touches IPC subscription wiring, not anything the offline harness exercises).

## v0.1.7.2 (2026-09-10)

### Fixed
- **After a vendor-stop teleport across zones, the retainer-bell fetch no longer starts while the character is still loading into the new zone.** The wave-start gate that holds the fetch during a shopping-stop trip checked only whether the character was moving (Lifestream.IsBusy) or a fixed 5-second clock (ShoppingStopGate.SettleWindow) had elapsed - and Lifestream's own teleport call returns the moment it is accepted, well before a cross-zone loading screen finishes. A Kugane vendor stop showed both halves failing together: the busy flag read false and the 5-second clock lapsed while still mid-load, so the fetch queued, Artisan's bell scan answered against stale object-table data from the old zone, and the character right-clicked at nothing for 42 seconds before the run was stopped by hand. The gate now also holds on the game's own 'a zone change' state (ConditionFlag.BetweenAreas), independent of the trip flag and the settle clock, until it clears or the existing 3-minute cap ends the wait

### Notes
- Proved offline before shipping: two new offline harness pins assert a zone change holds even after the settle window has lapsed and even when the trip flag itself already reads false - the exact Kugane failure shape - plus the existing cap-forces-Proceed pin now covers a zone-change hold too. Full harness: 364/364 PASS (361 prior + 3 new).
- This does not change what happens once the character has actually arrived and the zone flag clears - the settle window and every existing at-the-bell exemption (standing at the bell, inside a retainer's inventory, a quantity prompt, a dialogue) are unchanged.

## v0.1.7.1 (2026-09-08)

### Fixed
- **The plugin no longer prints one caught error on the first frame after an update while the client is already running.** The shopping-stop popup (v0.1.7.0) was wired to the UI tick before the dispatch service it reads was built, so an update mid-session could let one draw frame run with the service still null and log a single caught exception - harmless to the run, but exactly the noise this feature was built to remove. The popup is now wired after the service exists.

## v0.1.7.0 (2026-09-08)

### Added
- **A cart run now takes its shopping stops first, with one popup per stop: buy, press Resume, then the run goes unattended.** When a cart needs things the player must buy in person (gil vendors, the market board, currency shops, manual sources), the run makes those stops its first order of business: each blocked wave shows exactly ONE modal - title "LazyCrafter", what to buy and where, a single "Resume" button - instead of a wall of chat errors. Pressing Resume re-checks the bags and continues the same cart; when the run believes the rest needs no player it kicks into unattended mode and behaves exactly as before, with no popups. Error spam is suppressed at the source: a blocked stage emits its popup once, at the stage transition, never per frame
- **New setting "Run shopping stops first with a popup per stop (buy, press Resume, then unattended)" (on by default).** Off restores the pre-0.1.7.0 run exactly: one continuous wave loop, no stage machine, no popups - so a bad stage machine can never brick the plugin

### Notes
- The stage machine is pure Core: it records Done / NeedsUser / Failed per stage and dedupes popup emissions by construction - a blocked stage re-recorded every framework tick still emits exactly one popup. Proved offline by the new `RunStageTests` suite in the harness (16 checks: one emission per blocked stage, no re-emit on 100 re-records, Resume advances without restarting, Done auto-continues, Failed records once, empty order = unattended).
- The modal's Resume button routes into the same `DispatchService.Resume` the Run tab button and `/lcraft resume` already use - the run continues from recorded state (re-plan from the live bags), never a plan restart.
- A wave that blocks with NO shopping work (a fetch dead end, a refused hand-off) does not stage-block: the chat block already names everything, and a popup with nothing to do would be noise.

## v0.1.6.16 (2026-09-07)

### Fixed
- **The fetch phases now wait out the wave's own navigation before queueing a bell session.** The 18:03 run's pass-2 re-plan announced the vendor stop AND queued the batch fetch in the same second: <c>Lifestream.Teleport</c> returns the moment it is ACCEPTED, so <c>IsBusy</c> still read false mid-flight, the session answered 1.5 s later with nothing moved, the run printed "0 material(s) moved", pass-3 read that as "no progress this pass", and the vendor stop re-emitted on top - three contradictory sends in one second. A new wave-start gate holds <c>Phase.BatchRetrieve</c> and <c>Phase.Retrieve</c> from the moment any navigation fires (vendor teleport, market trip) until the trip is over AND a 5-second settle beat has passed, capped at 3 minutes; the character standing AT a bell, in a retainer's inventory or at a quantity prompt does NOT hold - those are the fetch phases' own ignored states
- **A batch session that ends INSTANTLY with zero materials moved is now a blocked run naming the bell, not "no progress this pass".** The 0.1.6.13 stall guard only catches a HUNG session (2-min zero-change while Busy); an instant zero-move session (Busy false ~1.5 s after the queue, mid-teleport in the field) sailed through it. The run now stops with the bell named and the cart held for Resume, and never re-emits the vendor stop on top of it

- Proved offline before shipping: the gate is pure Core, pinned by the offline harness (ShoppingStopGateTests, 16 checks: the just-fired trip holds even while Lifestream still reads idle, the settle beat, the at-the-bell cases do NOT hold, the cap forces Proceed, the zero-move sentence never says "no progress"). The dispatcher wiring is proved by the shipped-DLL artifact scan (as in 0.1.6.8/0.1.6.13). The pre-fix gate (hold on ANY busy state) was mutation-tested: it reds exactly the three at-the-bell checks.
- Full harness: 342/342 PASS (326 prior + 16 new).
## v0.1.6.15 (2026-09-07)

### Fixed
- **A cart that needs a gil vendor is now walked to the VENDOR before the retainer-bell errand starts - the 0.1.6.14 run that froze at the market board instead cannot recur.** The bell walk and the vendor walk both fire from the same live question ("is the character free right now"), so the two navigations can no longer both believe they are first; when a cart needs shopping AND a fetch, the vendor stop goes out first and the fetch phase re-fires its walk when it reaches the bell gate, and every stop still says its own line
- **The summoning-bell walk no longer goes through the market board - it goes to the inn room's bell.** The old `/li mb` trip was never a bell trip: Lifestream's own market-board shortcut ends by interacting with the board, i.e. by OPENING it, which is what put the character at the market board mid-run while the status claimed a bell errand. The bell trip is now `/li inn` (verified in Lifestream's own task code: it ends at the inn keeper without interacting, and a summoning bell stands in every inn room), and a board already open from shopping is closed first so the trip can start
- **"waiting - close the market board to continue" can no longer fire when the plan has zero market stops.** That wait was the 0.1.6.14 run's 49-second freeze: the line is a shopping instruction, and a bell errand on a plan with no market shopping can never make it right. A board open on such a plan is the wrong-NPC state - one log line, the board is closed with the game's own close path, and the fetch carries on without asking anything of the player. A board the trip itself passed on a plan WITH market shopping gets its own wording and one bounded beat before the same close-and-carry-on, so no wait on it can ever reach the red five-minute timeout
- **The board the run itself opened is no longer described as the player's problem.** While a cart run is waiting to shop, the market board hold says the shopping is the run's own errand ("buy the items, then close it to continue") instead of the close-it line, and a resume pressed while the game still reports the just-closed window no longer asks the player to close it a second time - the 0.1.6.14 run's "was closed" followed by "close it" read as a lie

### Notes
- The dispatch plan's channel order was already right - the vendor stop was announced before the deferred work; the defect was two independent senders believing they owned the character. The single-winner gate is one shared live check, no settings change.
- Closing the market board uses the window's own close path (the same call the X button makes), only when the window is actually visible, and never as an error - a window that will not close keeps the plain close-it hold, which still names it.
- Proved offline before shipping: the board classification lives in (pure) and the walk sentences in, both pinned by (ClientWaitTests board15 checks, FetchGateTests fetchgate15 checks) - the zero-market-stop case is pinned as a machine outcome (closed immediately, no chat line, no hold), not just as a wording.

## v0.1.6.14 (2026-09-07)

### Added
- **The cart run now walks to gil vendors - one vendor per stop, buy, press Resume, next vendor.** When a cart is missing gil-vendor items the run sends the character to the vendor NPCs itself instead of only flagging them on the map: the first stop is a Lifestream teleport to the aetheryte nearest the NPC plus the map flag and the shopping line, each remaining stop gets its own chat line naming its NPC and items, and the character walks to them one at a time - buy at the NPC, press Resume, the run re-plans from the bags and walks to the next vendor
- **New setting "Walk to gil vendors during a cart run" (on by default).** Off restores the previous behaviour exactly: vendors are flagged on the map and named in chat, buying and walking stay manual

### Notes
- The walk reuses the per-item vendor hand-off unchanged - same map flag, same clickable shopping list, same refusal behaviour - and never buys anything: the character is brought to the counter, the purchase and the Resume tap stay with the player. A refused walk (Lifestream missing or busy, teleport refused, not attuned) degrades to flag-and-name for that stop, so a cart is never stranded by the walk; it is a convenience, not a dependency.
- A wave whose fetch or gather phases steer the character themselves (the bell walk, Gatheringway) leaves the vendor walking to the run's Blocked stop, where the stop-and-resume cadence lives - two navigations steering at once is how a run gets lost. When a Blocked run is also blocked on the player's own market listings, the vendor stop goes out first and the bell trip degrades to its busy line: first trip wins, never both.

## v0.1.6.13 (2026-09-07)

### Fixed
- **The retainer fetch no longer queues blind mid-teleport and then idles silently.** A run that walks the character to the summoning bell now holds until the trip has actually landed: while Lifestream is mid-trip nothing is queued, and if Artisan's retainer state cannot even be inspected (its own bell scan threw mid-teleport in a 13:01 run, which then sat at 0/7 until manually stopped) the gate treats that as a hold with the bell walk and a 3-minute cap - never as a green light
- **An open window now holds the fetch phases exactly as it holds crafting.** If the market board (or any other window) owns the client when the retainer fetch is about to queue or just after a session ends, the run says `waiting - close the market board to continue`, holds, and resumes by itself the moment the window is gone; five minutes of a still-open window stops the run cleanly with the cart held for Resume
- **A batch retainer session that moves nothing now stops with the reason instead of idling.** Two minutes of continuous Artisan busyness with zero change in every demanded material's bag count aborts the session and blocks the run with the reason (cart held, press Resume); a session that is withdrawing normally resets the guard with every change and is untouched, as is the existing 10-minute abort

### Notes
- The fetch hold deliberately ignores the windows and states a working retainer session opens or rides on - the retainer list, a retainer's inventory, the quantity prompt, dialogue clicks, and the zone-change flag of the summoning-bell trip itself - because gating on those would deadlock the dispatcher against its own session. Everything a player opens is named and waited on.
- Proved offline before shipping: the decision table lives in and is pinned by (FetchGateTests) - preflight-throw holds, Lifestream-busy holds, the 3-minute and 2-minute caps, the refusal wordings, and the ignored-label set - with the cap and wording mutations each turned red before being restored to green. The dispatcher wiring itself is proved by the shipped-DLL artifact scan, as in 0.1.6.8.

## v0.1.6.12 (2026-09-07)

### Changed
- Pressing Dispatch no longer prints a wall of red errors when the only problem is where the character is standing: a cart that needs retainer stock is queued and the character is WALKED to the nearest summoning bell (the same Lifestream market-board trip the end-of-run walk uses), the fetch starts once a bell is actually reachable, and red errors are reserved for real dead ends - retrieval switched off in the settings, Artisan missing, or the bell still unreachable after 3 minutes
- On a cart run, the per-recipe "not crafting X yet" lines at press time are no longer red: the loop re-plans after every wave and the end-of-run report still names whatever is genuinely stuck, once, in red; single-craft commands keep the red line
- The bell-walk setting now covers both trips - fetching materials at the start of a run and pulling the character's own market listings at the end - with a Settings label that says so

### Notes
- The waiting shows in the run status pane ("walking to a summoning bell to fetch your materials") and as one normal chat line when the walk starts; a walk that cannot even start stops trying after three refused launches, and the 3-minute cap ends the hold with a single red refusal.

## v0.1.6.11 (2026-09-06)

### Added
- **LazyCrafter now reports when a material is sold by a currency vendor, and can route there instead of the market board.** A cart short of Emery used to say `needs market Emery` and nothing else; it now says `Emery x1 - or Ixali vendor (North Shroud) for 7 Ixali Oaknots`. Beast-tribe traders, Grand Company quartermasters, scrip and token counters are all read the same way
- New setting, ON by default: *"Prefer a currency shop over the market board when you can already afford it"*. The cheapest affordable offer wins, so 7 Ixali Oaknots beats a 1,500-seal price for the same item. Turning it off keeps the naming and just leaves purchases on the market board
- Currency-shop items get their own line in the blocked report, their own row in the Run tab with a **Flag on map** button, and their own entry in `/lcraft plan` - the instruction is "walk to this NPC and trade", which is not the same instruction as "buy this on the board"
- A craft waiting on one now says `needs currency shop Emery` rather than `needs market Emery`, so the deferral names the counter that actually has to be visited

### Fixed
- **The plugin knew nothing about currency vendors, and the sheets had the answer all along.** `LoadShops` read every `SpecialShop` row, kept the item ids in a `HashSet`, and threw away the shop, the NPC and the price - so the most it could ever say was "some special shop gives this out". It now keeps the shop id, the receive quantity and the cost items, and the shop id is what lets the existing gil-vendor placement chain (shop -> NPC -> map coordinates -> aetheryte) be reused unchanged for currency vendors
- Prices use the game's own plural, so a cost reads `1,500 Storm Seals` and not `1,500 Storm Seal`. Taken from `Item.Plural` rather than derived with an English rule, which would be wrong for exactly the irregular names a currency list is full of

### Changed
- 0.1.6.10's zip embedded the notes under the previous version's heading in the installer list. 0.1.6.11 is the same build with the manifest corrected - nothing in the plugin changed
- The market and manual shopping lines are now rendered in Core (`PlanReport`) instead of inline in the dispatcher, so the offline harness asserts on the sentence that actually reaches chat. Both of the last two defects on this feature were renderer bugs where the right answer sat in memory and was dropped on the way to chat, and a test on the internal value stayed green through both
- A currency-shop item counts towards the wave loop's progress check, so a run cannot end early declaring "nothing changed" while one is being fetched
- Config version 6 -> 7. Nothing is rewritten; `PreferCurrencyShops` is new and existing configs take its ON default

### Notes
- **It will never make a trade that cannot be paid for, and never leaves a material with no source.** The currency shop is preferred only when all of the following hold: the item resolves to a named NPC, that NPC is placed, the placement is in a zone with a teleportable aetheryte, the price is known, the balance of that currency can be read, and it already covers the cost. If any one of those fails, the item stays on the market board exactly as it did in 0.1.6.6 - and the vendor is still named. A balance that cannot be read counts as "cannot afford", so the only way the currency read can be wrong is by falling back to the market board.
- **That fallback is the normal path, not an edge case.** Measured against the installed game data: 12,886 items are receivable from a special shop, 6,364 have any handler NPC, and only 668 have one that is actually placed somewhere standable. The great majority of currency-shop items therefore keep their existing routing untouched.
- **This is not the "move SpecialShop above Market" change it was originally described as, and that change would have made things worse.** There was no special-shop route to reorder: `SourceKind.SpecialShop` mapped to `Route.Manual`, the fall-through, so promoting it above Market would have turned an actionable market listing into `needs a manual source: Emery x1`, a dead end. A real route had to be built, with the fallback as its load-bearing behaviour. There is a harness check pinning exactly that regression.
- **It never opens a shop window or makes a trade.** It names the vendor, flags them on the map and prints the price; spending the seals remains a manual decision, and the plugin has no exchange rate between a currency and gil to make it with.
- Grand Company quartermasters do not appear for Emery specifically - the sheets list only the Ixali vendor (7 Ixali Oaknots) and Talan (1 Fluorite Lens), and Talan is in no placement table at all, so only the Ixali vendor is offered for it. The quartermaster path exists for the many items where the sheets do carry it.
- Proved offline before shipping: 290/290 in (40 new checks for this change, on top of the suites that shipped in 0.1.6.7 and 0.1.6.8 earlier today) that assert on the RENDERED plan and report text rather than on an internal value. Every fix was individually reverted and the matching checks confirmed to fail before being restored to green, including the two that matter most: the naive "reorder" (which reds 14 checks, among them the market-board fallback) and the removal of the affordability gate (10 checks). Verified against the live sheets on the incident's own worked example - Emery 7601, needed x1 for Iolite r30406.
## v0.1.6.9 (2026-09-06)


- Superseded within the hour by 0.1.6.10, then 0.1.6.11 - the same build republished with corrected version headers (0.1.6.9's header carried a doubled date). All fixes from 0.1.6.7/0.1.6.8 remain present.
## v0.1.6.8 (2026-09-06)

### Added
- **Before every craft, LazyCrafter now checks whether the game can actually accept a command - and if a window is holding the client, it WAITS instead of erroring out.** If a shopping cart finishes at the market board and the board window is still open, the run now says `waiting - close the market board to continue` and holds there, re-checking. The moment the window closes it resumes the cart BY ITSELF - no button, no re-plan, nothing lost. The cart now survives a shopping trip untouched
- **If a window is left open unattended, the run stops cleanly after five minutes** with `stopped - the market board blocked crafting for 5 minutes - close it and press Resume (or /lcraft resume) to continue the same cart.` The cart is preserved, so Resume re-plans and continues exactly as before; the hold never outlives the cap
- **The same check now guards Resume.** Pressing Resume with the market board still open used to re-enter the identical broken state (observed in a 11:58 run: Resume at 11:59:11, still spinning at 12:02). Now the resumed cart holds first and waits for the window, exactly like a mid-cart block

### Changed
- The client-busy check itself got sharper: the addon half now requires the window to be VISIBLE, not merely loaded (some game windows stay loaded after closing - holding the cart for one would be the exact "walked away" failure the cap bounds), and it recognises more windows by name: the market-board purchase window, the retainer venture prompt and result, desynthesis, repair, materia meld, the bank, quantity input and dialogue boxes
- The condition-flag half of the check is now Artisan's own refusal set, verbatim: the nine `Occupied*` conditions Artisan itself treats as "the game will not take a craft command", plus trade / cutscene / zone-change. The crafting conditions (`Crafting`, `PreparingToCraft`, `ExecutingCraftingAction`) are deliberately NOT in it - they are what a working craft looks like, and gating on them would deadlock the dispatcher against itself
- While held, the Run tab status counts the hold (`waiting - the market board (1:30)`) and a "still working" heartbeat fires every 3 minutes, so a hold never reads as a hang; the waiting line is printed to chat ONCE on entering the hold (and once more if a DIFFERENT window takes over), not on every poll

### Notes
- **Exactly the behaviour picked: wait-and-resume.** Not stop-immediately, not a setting, not a different cap. The five-minute hold and the exact `waiting - close... to continue` wording are what was shipped.
- **Nothing about genuine shortages or the 0.1.6.7 diagnosis changed.** A material that really is missing is still reported exactly as in 0.1.6.7; a refused craft is still never called a missing material. This build adds the hold in front of the craft, it does not touch the reporting behind it.
- Proved offline before shipping: 264/264 in (was 250/250), with 14 new checks that drive the hold through a fake clock and assert on the RENDERED chat and status text - entry line, resume line, timeout reason, the never-outlives-the-cap property, and the flag table itself (Artisan's refusal set verbatim, disjoint from the crafting conditions). Two negative controls were run: disabling the craft gate and shrinking the cap to 2 minutes each turned exactly the matching checks red before the code was restored to green.

## v0.1.6.7 (2026-09-06)

### Fixed
- **A craft the game refused because a window was open is no longer reported as a missing material.** If buying finishes at the market board and Resume is pressed with the board still open, the game refuses every craft command ("Unable to execute command while occupied") and Artisan bounces instantly. LazyCrafter recorded only "expected 98, made 0" - the reason was thrown away - so on the next pass it saw the intermediates were not in inventory, concluded they must be somewhere else, and directed a retrieval of two materials that had never existed, then routed to a summoning bell for them. It now says the true thing instead: the craft was refused, the window that was holding it up is named, and it states plainly that nothing is missing from inventory
- **A material that only failed to exist because its craft was blocked no longer appears in the "pull these off sale" list.** In the 11:58 run the only material really listed for sale was Cloud Mica x3 on retainer C; Adamantite Nugget x98 and Cloud Mica Whetstone x99 were noise the bug generated, and they were named as things to unlist even though no retainer was holding any of them. Only genuinely listed materials reach that list now
- **The walk to the summoning bell no longer fires for a problem that does not exist.** With nothing genuinely listed for sale, the run now ends without moving. When something really is on the board, the walk still happens exactly as before
- **A blocked craft no longer opens a retainer bell session on the next pass.** The deferral reason for a refused craft no longer carries the internal `retrieve #` marker, which is what queues an Artisan retainer withdrawal - so the next pass no longer tries to fetch a material that is nowhere

### Added
- LazyCrafter now checks whether the game can actually accept a command before blaming inventory, and can name what is holding it: the market board, a retainer's inventory, the retainer bell, a shop, a dialogue box, a yes/no prompt, a trade window, a cutscene or a zone change

### Notes
- **This build does not wait for the window to close, and does not stop the run when it finds one.** It only stops lying about what went wrong. Whether a blocked craft should wait for the window to close, or stop the run cleanly, is a separate question and is not answered here.
- **Nothing about a genuine shortage changed.** A material that really is sitting on a retainer, in the saddlebag or on the market board is reported exactly as it was in 0.1.6.6, with the same wording, and is still retrieved, still named and still walked to. Both halves are pinned by tests.
- Proved offline before shipping: 250/250 in (was 231/231), with 19 new checks that replay the 11:58 run and assert on the RENDERED chat text rather than on an internal value - the defect is a reporting defect, and a test on the internal shortfall list would have stayed green right through it. Two negative controls were run: reverting the diagnosis turned exactly 5 of those checks red, and "fixing" it by silently dropping the phantom materials instead of explaining them turned 4 red - so the suite cannot be satisfied by suppression.

## v0.1.6.6 (2026-09-06)

### Added
- **When a cart is blocked because the material is listed for sale, LazyCrafter now names exactly which retainer to visit and how many units to pull off sale.** One line per retainer, so a single summoning-bell trip clears the whole group: `Retainer C: Silver Ore x7, Iron Ore x6, Cloud Mica x3`. Previously only a count was given, leaving it to be worked out which of a dozen materials was actually stuck and where it had gone
- `/lcraft blocked` prints the full per-item detail of the last run's blocked list on demand - every material, its units, the retainer holding it, and the verbatim reason for anything blocked for some other cause. It keeps working after the run has ended, so the end-of-run block can stay short
- **After a run ends blocked on the player's own listings, LazyCrafter walks to the nearest summoning bell** via Lifestream's own "go to market board" (`/li mb`) - the bells stand with the market boards at every aetheryte plaza. New setting, ON by default: *"When a run ends blocked on your own market listings, walk to the nearest summoning bell"*. It fires ONLY when a run has ENDED and something really is listing-blocked - never mid-craft, never on a clean run, never for a material that was merely slow

### Fixed
- **The finishing path threw the whole explanation away.** A run that FINISHED rendered only `", 12 could not be retrieved"` while the retainer names, item ids and quantities sat in memory and were discarded; a run that STOPPED rendered the full detail. The two endings disagreed because `Finish` and `FinishBlocked` each rendered the blocked list their own way and only one of them had been taught about retrievals. Both now call one shared `BlockedListings.MergeIntoBlocked` in Core, so `/lcraft status`, the Run tab and the chat block say the same thing whichever way the run ended
- **A material that was merely slow was about to be reported as "go unlist something".** The unfetched list mixes six unrelated causes - a market listing, a settings/preflight blocker, a 10-minute batch session timeout, an Artisan start error, a 4-minute per-item timeout, and an exhausted partial pull - and only the first means anything is listed for sale. The "pull these off sale" instruction is now decided from the DATA (every place holding the stock is unreachable, which only a market-board listing ever is), not from the wording of the reason. Everything else is reported separately, under its own heading, explicitly marked as NOT listed for sale
- **An item that came back partially could be counted twice.** A partial retainer pull re-queues the remainder, so the same material could appear in the blocked list twice with different quantities. Entries are now folded per item and reported once. The kept figure is the larger of the two, not their total: the second entry is a *remainder of* the first, so adding them would overstate what has to be pulled

### Changed
- **The twelve-line wall is gone.** A cart short of twelve materials printed twelve near-identical multi-clause warnings, each in error red, and the actual instruction was in none of them. Each refusal is now one short line at normal level - kept, because silence during a long run reads as a hang - and the one actionable summary prints once at the end
- `StoredElsewhere` carries the retainer's bare name alongside the display text, so the summary can group by retainer without parsing a sentence back apart. Set by the producer in `AllaganInventory` (both the retainer-bags and the market-listing splits); falls back to the place name when the retainer names could not be read
- Config version 5 -> 6. Nothing is rewritten; `WalkToBellWhenBlocked` is new and existing configs take its ON default

### Notes
- **This build takes no game actions and unlists nothing.** It names what to pull and walks to a bell; opening the retainer window and taking the item off sale remains manual. Assisted pulls (Tier 2) and automatic unlisting (Tier 3) were deliberately left out of this build.
- **HQ vs NQ is not distinguished, and that is a known limitation.** The AllaganTools inventory bridge has no HQ dimension, so the advice reads "pull 7 Silver Ore from retainer C" and cannot ask for the HQ ones specifically.
- The bell walk adds no navigation of its own. Lifestream exposes no summoning-bell IPC - there is no "bell" string anywhere in its assembly - so this reuses the existing `/li mb` market-board destination, which arrives at the same plaza. No vnavmesh, and if Lifestream is missing or busy the destination is printed and the walk is skipped rather than faked.
- Proved offline before shipping: 231/231 in (was 209/209), with 22 new checks that assert on the RENDERED report rather than on an internal value - the defect being fixed was a renderer defect, and a test on the internal list would have stayed green throughout it. Each of the three fixes was individually reverted and exactly the matching checks were confirmed to fail (A: 3 checks, B: 4 checks, C: 4 checks).

## v0.1.6.5 (2026-09-05)

### Added
- a one-off test command that walks to five gil vendors and reports what happened. It exists so the walk-to-vendor feature can be judged from a real run instead of guessed at: type `/lcraft spike all` anywhere, in any job, with nothing in the cart, and LazyCrafter teleports to Limsa, Ul'dah and Gridania in turn, walks to a named shopkeeper in each, and opens their shop. It takes roughly three to five minutes for all five. Then `/lcraft spike results` prints a short block and copies it to the clipboard - pasting that back decides whether the real feature gets built
- The result block names every vendor separately: pass or fail, how long it took, and on a failure the exact step that broke - the teleport, the zone loading, the navmesh, the walk, the shop menu, or the shop window itself. A bare score with no reasons is no use to anyone
- `/lcraft spike list` names the five vendors, `/lcraft spike 1`..`5` runs just one, `/lcraft spike stop` aborts the current one

### Notes
- **Nothing else changed.** The spike command is inert: no cart run, dispatch, shopping list, map flag or vendor hand-off behaves any differently from 0.1.6.4, and LazyCrafter still never teleports or walks anywhere during a normal run. This build exists only to carry the test command
- vnavmesh and Lifestream are both required. If either is missing or not answering, the command says so in one plain sentence naming the plugin and stops - it never silently does nothing, and a missing plugin is never counted as a failed vendor
- The shop menu entry is now chosen by its TEXT, using each NPC's own shop names read from the game's data files, instead of by position in the list. The earlier draft picked the first entry, which is wrong for four of these five NPCs - Bango Zango's first entry is a quest, and Rianne has no "Purchase Items" entry at all
- All five vendor positions were re-verified against the installed game data from two independent sources, which agreed to within 0.1 yalms. Two of them - Bango Zango and Gerulf - are not in the file the first draft read, so those coordinates had never actually been checked
- The `Walk to vendors with vnavmesh` setting stays absent. It comes back only if all five vendors pass; four out of five is not enough
- Tests: 12 new offline checks on the result block, including controls proving four-of-five never reads as a pass and that a failure always names its step

## v0.1.6.4 (2026-09-05)

- Fixed: a `retrieve` line could route to the market board for materials that were actually sitting on a retainer. If more of an item was listed for sale than the retainer was holding, LazyCrafter named the listing as the place to fetch from - so a run said things like `8x from the market board (listed by retainer C)` when those 8 were on retainer B and could be pulled at any summoning bell
- Nothing was miscounted: the amount, the `have` total and the routing were all correct, and no craft was blocked that should not have been. Only the place name was wrong - but it reads exactly like the older bug where listings counted as stock held, so it cost time to diagnose every time it appeared in a log
- The cause was that the places were sorted purely by how much each held, with no notion of whether it can actually be fetched, so a big listing outranked a small retainer stack. Places that can actually be fetched from are now always offered first, and a listing is named only when nothing reachable holds the item
- Listings are still shown exactly as before - the fix changes which place is chosen, not what is reported
- The ingredient tree's Retrieve button no longer counts listed stock towards what it offers to fetch, so it cannot offer a retrieval the run would then refuse; the same correction applies to a single-item Retrieve and to materials re-queued after a retainer pass
- Tests: 10 new harness checks, including the reported case, a control at the size where the old code happened to be right, a control proving a listing alone is still never a retrieval, and one proving a listing is still named - so this cannot be `fixed` by hiding listings

## v0.1.6.3 (2026-09-05)

### Fixed
- The cart run and the `Flag on map` / `Vendor` buttons could route to two DIFFERENT vendors for the same item, and whichever printed last won the map flag: on a run the chat block said Engerrand in Limsa Lominsa while the map flag landed on a traveling material supplier in The Azim Steppe, both for Tallow Candle. There was one vendor picker for cart runs (which ranked by lowest internal NPC id, so on a single-item list it never looked at distance at all) and a different one for the per-item buttons (which ranked by map distance to the nearest aetheryte). There is now exactly ONE ranking and every button and every chat line goes through it.
- Vendor choice now considers the current position: a vendor in the zone the character is already in wins outright, then the cheapest teleport (read from the attuned aetheryte list, so somewhere never attuned never wins), then the shortest walk after landing. Previously `nearest` meant `nearest to some aetheryte`, which happily routed to Stormblood for a candle buyable in the city being stood in.
- The vendor named in the Run tab's blocked list is now the same vendor the chat line and the map flag name. It was resolved separately per item, so grouping several items onto one stop could leave the tab pointing somewhere else.

### Removed
- The Settings checkbox `Walk to vendors with vnavmesh after a Lifestream teleport (experimental)`. Nothing ever read it: the vnavmesh walk-to-vendor spike was skipped, so there was no walking to switch on, and the checkbox has been tickable and inert since it shipped. Its own help text claimed it was gated on that spike passing. If the walk feature is ever built the toggle comes back with it.

### Notes
- Ranking degrades safely: not logged in, or if the teleport list cannot be read, it falls back to the old walk-from-aetheryte order rather than failing the hand-off.
- Covered by 25 new offline regression tests ( suite `vendor`), including the exact Tallow Candle fixture from the run and two negative controls that fail if the two old rankings are ever reintroduced.

## v0.1.6.2 (2026-09-05)

- Fixed: putting more than one item in the cart could send materials that can obviously be gathered or crafted to the "needs a manual source" list, and then refuse to craft anything that used them. In the reported run, Iron Ore, Silver Ore, Moko Grass and Adamantite Nugget were all declared manual and 49 recipes were deferred behind them - the exact same items had been gathered normally by a single-item cart thirteen minutes earlier
- The cause was a label being reused, not a quantity being counted twice. When two cart lines need the same material, LazyCrafter merges them into one total. If the first line was fully covered by stock, that line's verdict - "you already have this" - was kept for the merged total even after the second line made it short. Nothing else in the plan knows where to get a material supposedly already held, so it fell through to manual, and every recipe above it was blocked
- Each merged total is now re-checked against the combined amount needed and the combined amount held, so a material short across the whole cart is sourced the same way it would be in a cart of one
- Single-item carts were never affected - there was nothing to merge - which is why this only showed up when adding several things at once
- Tests: 4 new harness checks, including a control proving the routing code itself was never wrong, so the fix had to be made where the bad label is produced

## v0.1.6.1 (2026-09-05)

- Fixed: an item listed for sale on the market board counted as stock already held, which could stop a whole cart. LazyCrafter saw the listing, decided nothing was missing, and asked for a "retrieve" from the board - something a summoning bell cannot do - so every craft above that item sat waiting forever. A run for one Alpine Chandelier stalled on a single listed Hardsilver Nugget it could simply have made
- Listings are still shown, just no longer counted: the plan says "on the market board (listed by retainer X)" as information, and the item is treated as one still needed - so it gets crafted, gathered or bought like anything else
- Fixed: many gatherable materials were being sent to the market board instead of to GatherBuddy. Node contents are listed in two places in the game data and LazyCrafter only read one of them, so 79 items - Titanium Ore and Hardsilver Ore among them - looked like they had no node at all. The same Alpine Chandelier run was told to buy 15 Titanium Ore it could have mined
- Materials from the two retired Diadem versions (the Grade 2 and Grade 3 Skybuilders' sets, 70 items) are no longer offered as gathers, matching what GatherBuddy itself will accept; the two Oddly Delicate items that are still gatherable there are kept
- The startup line about GatherBuddy data now says how many of its entries actually have a reachable node, instead of a raw total that could not be compared with anything
- Tests: 24 new harness checks covering both fixes, including negative controls that reproduce the original stall and confirm each fix is needed on its own
## v0.1.6.0 (2026-09-05)

- Fixed the stutter while LazyCrafter-directed gathering: picking up items used to force a full catalog recompute that froze the game for about a fifth of a second every ~30 seconds - the crafting-log re-read (all 13,892 recipes) now happens once per login instead of on every inventory change
- Inventory changes now refresh only item counts and the rows built from them - gather an item and its row still updates within a couple of seconds, without touching the crafting log at all
- While a dispatch is running, the inventory watcher waits 10 seconds of quiet (instead of 2) before refreshing the catalog, so a gathering route no longer queues a refresh per node; it returns to 2 seconds when the run ends
- Crafting a recipe for the first time still updates its crafting-log status immediately - the completed flag for just that recipe is re-read after each successful craft, so the Log Completion list needs no relog and no full refresh
- The Refresh button in the window still does a full recount and re-read of everything, crafting log included - only the automatic background passes got cheaper



## v0.1.5.1 (2026-09-05)

- Cart edits are now instant: adding an item, changing a quantity or clearing the cart updates the window immediately, even while the full catalog pass is still running - previously an edit stayed invisible until the whole 13,892-recipe pass finished, which after a craft run meant a couple of minutes of what looked like a frozen cart
- Dispatch now always plans against the cart as it is RIGHT NOW: pressing Dispatch (or hovering it for the preview, or `/lcraft plan` / `/lcraft fetch`) reads the live cart, so what runs is the cart as it stands, never a stale snapshot
- Finishing a craft run no longer kicks off a full catalog recompute: the refresh now arrives through the normal debounced inventory update a couple of seconds later instead of freezing the window behind a two-minute pass right after every run
- The dispatcher's internal bag-count refreshes no longer force a catalog recompute each time - thirteen per run used to each queue a full pass
- Internal: the cart rebuild reads the published snapshot's immutable row copy instead of the worker's live dictionary, the recipe-expansion memo is concurrency-safe, and the snapshot publish is under a lock - cart edits while a pass runs are now race-free by construction



## v0.1.5.0 (2026-09-05)

- Added the in-game "What's new" popup. After LazyCrafter updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/lcraft changelog` any time to reopen it.
- No change to crafting: the catalog, the cart, the Run tab from 0.1.4.2 and the Artisan / GatherBuddy / AutoRetainer hand-offs all behave exactly as before.

## v0.1.4.2 (2026-09-05)

### Added

- New **Run** tab in the LazyCrafter window: it becomes the first tab and opens automatically whenever a dispatch starts or stops on a blocker, with the phase (Retrieving / Gathering / Crafting / Blocked / Done / Failed) shown in the tab label, plus elapsed time, start time and the cart name in the header
- Run tab step list: every retrieve / gather / craft / venture / vendor / market step with item, quantity, state (pending / running / done / failed / blocked) and a plain-English **Reason** column ("needs market Titanium Ore x15", "GBR no progress 10 min", "Artisan did not start within 15 s"); the running row is highlighted and carries the external plugin's own status text (GBR status, "Artisan busy 1:12", "retainer session 0:40")
- Run tab Blocked section (only while a run is stopped on a blocker): the market items with estimated gil and an **Open market board** button, and the vendor items with a **Flag on map** button per NPC - the same lists the end-of-run chat block prints, now clickable
- Run tab buttons: **Stop**, **Resume** (enabled only when a stopped run can continue) and **Copy report**, which puts a plain-text dump of the whole run on the clipboard for pasting into a note
- `/lcraft status` prints that same report to chat, so a run can be checked without opening the window
- Cart panel: while a run is active the one-line status keeps working and gains a **Run tab** button next to Stop

### Notes

- The Run tab only reads the dispatcher's immutable `RunSnapshot` (from 0.1.4.0); nothing is computed during draw
- Offline proof: renders a synthetic Blocked run and checks the report names every blocked step with its reason, the market total and the vendor NPC location (`run-report probe: OK`)

## v0.1.4.1 (2026-09-05)

### Changed

- The post-craft price-match hand-off now targets Lazy Market Companion (DagobertPriceMatcher was retired): the `Installed` check reads LMC's InternalName `LazyMarketCompanion` instead of Dagobert's, and the file is renamed (property `Dispatch.Dagobert` -> `Dispatch.PriceMatch`)
- Config `DagobertAfterCraft` is renamed `PriceMatchAfterCraft` (Configuration v4 -> v5): existing saved configs keep the value - a Newtonsoft `[JsonProperty("DagobertAfterCraft")]` legacy shadow property reads the old key on load and `MigrateIfNeeded` copies it across exactly once; the resave writes only the new key. `/lcraft debug` and the Settings tab rename with it; `/pricematch` still works (LMC answers it as a legacy alias)
- Settings tab copy names Lazy Market Companion and notes `/pricematch still works`

### Fixed

- The guard status line (`/lcraft guard`) and the dispatch debug line no longer report a "Dagobert" plugin that no longer exists

### Notes

- New regression proof compiles the real against stubs and asserts a v4 config (old key) round-trips through the rename: 16/16 cases, including a negative control proving the value would be silently lost without the shadow property
- No in-game behavior change beyond the names: the hand-off still only prints instructions (LMC has no IPC for its sell list)

## v0.1.4.0 (2026-09-05)

### Added

- Dispatch is now a LOOP of waves, not one pass: after every wave (retrieve, ventures, gather, crafts) the cart's remaining lines are re-assessed against the LIVE bags and re-planned, and while the fresh plan has work the plugin can do on its own, the next wave runs. This is the fix for the Alpine Chandelier run: the ore was gathered and one nugget crafted, then the run ended silently with four crafts never attempted, because deferrals were decided at plan-build time and never revisited
- New terminal phase `Blocked`, distinct from Done and Failed: when nothing is runnable the run stops and prints ONE red block at the END naming what to buy - market list with est. gil, vendor NPCs flagged on the map, manual sources, venture items still out - then "press Resume (or /lcraft resume) to continue the same cart"
- `Resume` + `/lcraft resume`: re-plans the same cart from the live bags and continues after the player has bought / fetched the blockers; with nothing runnable it prints the same blocked block again, never silence. A manual Stop is not resumable
- GBR stall guard: if GBR's status text AND the gathered items' bag counts are unchanged for 10 minutes (while not merely waiting for a timed node window), GBR is stopped and the run goes Blocked with the reason - the gather wait previously looped forever with no timeout
- Per-craft 10-minute cap: an Artisan craft that never finishes gets a stop request and the run fails with the reason - the craft wait previously had no timeout
- Heartbeat: while any wait is in flight, one chat line every 3 minutes ("still working: gathering 2/5 (Titanium Ore), 7:12 elapsed") so a long gather never looks dead; deduped, never spam
- an immutable per-run picture (phase, elapsed, pass, step list with per-step state / reason / external status, blocked shopping list, CanResume) published as `Plugin.Dispatch.Snapshot` for the UI to read per draw without touching game state, plus `/lcraft status`-shaped `Report` text

### Changed

- Cart runs are dispatched through the wave loop; the single-item entry points (craft / gather / retrieve one, `/lcraft fetch`) keep their one-wave behaviour
- A craft wave's completion line counts root cart lines ("2 cart lines finished, 5 crafts made"), not the one-pass "crafts finished 1/1" that read as done while four crafts were never attempted
- The GBR wait reports how many gathered items actually landed in the bags ("GBR auto-gather finished - 5 of 5 gathered items landed") instead of a bare "finished"

### Fixed

- Zero-progress waves can no longer spin: a wave that changes nothing in the bags ends the run as Blocked with "no progress this pass" instead of re-planning forever; belt-and-braces cap of 12 passes even with progress

### Notes

- Offline proof: suite `loop` drives the Alpine Chandelier shape end to end - sub-craft + market leaf -> pass 1 crafts the sub-craft, re-plan, Blocked naming the market item and quantity; fake-buy the item, Resume -> remaining crafts run, Done; a never-changing fake ends Blocked with "no progress" and the pass count asserted (no infinite loop); the stall guard fires on a signal that never changes. Suite `snapshot` asserts the `RunSnapshot.Report` text names every blocked item.
- Why Core: the loop decision (re-plan, progress, blocked-why) and the snapshot record are pure, so the harness can prove them without Dalamud; `DispatchService` only executes.

## v0.1.3.1 (2026-09-05)

### Fixed

- GBR gather hand-off threw `ArgumentException: Object of type 'System.Object' cannot be converted to type 'System.Boolean'` on every dispatch that had a gather: `SetActiveArgs` already returns the parameter array and the call wrapped it in a second array (`Invoke(manager, [SetActiveArgs(m)])`), so `SetActiveItems(bool)` received one `object`
- A GBR hand-off that fails after `CreatePersistentGatherList` now deletes the half-created "LazyCrafter" list and saves before reporting, instead of leaving it for the next dispatch to clean up
- Retainer stock that is a MARKET-BOARD LISTING (AllaganTools container 12002 `RetainerMarket`) was named "N on retainer X" and queued for a fetch Artisan then refused ("no retainer is holding any") - Artisan's retainer count reads bags 10000-10006 + crystals 12001 only, and a summoning bell cannot hand over a listing. `StoredWhere` now reports it as "N on the market board (listed by retainer X)" and the refusal line names listings as unreachable. Catalog counts (Scope 0) are unchanged - listings still count as owned.

### Notes

- Why no probe caught the GBR bug: proved members exist and never built an argument array. It now builds the real `SetActiveItems` arguments, asserts `args.Length == parameters.Length` and `args[0] is bool`, checks each argument is an instance of its parameter type (the check `MethodBase.Invoke` makes), and runs the 0.1.2.0 nested-array shape as a negative control that must be rejected.
- Evidence: an FFXIV chat log 00000007.log ("GBR gather hand-off refused: ArgumentException..."); AllaganTools inventories.csv row for Star Quartz (36186): container 12002, retainer A (same character, world 95, known to Artisan's RetainerIDs), qty 1, listed at 788 gil.

## v0.1.3.0 (2026-09-04)

### Added

- Batch retainer fetch: when a dispatch needs retainer stock, ONE Artisan session (`RestockFromRetainers(NewCraftingList)`, decompiled + pinned) walks the retainers once for the whole cart instead of one bell cycle per material
- Fallback preserved: items with no recipe row, and any remainder after the batch pass, still go through the 0.1.2.0 per-item path

### Fixed

- `RetrieveFromRetainers` setting was a no-op - a nested `if` in `WhyNoFetch` made the config check dead, so switching retrieval off still fetched; the toggle now gates every fetch path

### Notes

- The batch session is measured, not assumed: bag counts per demanded item are snapshotted at queue time and compared when Artisan goes idle, and anything still short stays in the per-item queue (trimmed to the remainder).
- Both overloads are proved offline by (the list overload rides on the pin as an alias - ) against the installed Artisan 4.0.5.19 (SHA-256 of the decompiled DLL matches the test machine's installed copy).
- Queue decision tests: (deferred-because-of-retrieval crafts queue their rows; mixed-reason deferrals queue; non-retrieval deferrals stay out; unknown rows are dropped).
- ARC reflection pin ceiling raised 8.7 -> 8.8: the test machine ships ARControl 8.7 and the exclusive ceiling flagged the installed build as unverified even though every pinned member resolves on it (GuardProbe against the test machine's installed DLLs).

## v0.1.2.0 (2026-09-03)


### Added


### Changed


### Notes

- The guard-style refusal from 0.1.1.0 is untouched and still the safety net: a craft whose materials are not in the bags at the instant of hand-off is never sent to Artisan.
- Bullets in this entry are deliberately unwrapped single lines. 's CHANGELOG parser only keeps lines starting with `-`, `**` or a digit, so a hard-wrapped bullet loses everything after its first line in the user-facing `Changelog` field (visible in older entries above).

## v0.1.1.0 (2026-09-03)

Testing-channel fix build (production pointer stays 0.0.0.0). **"Owned" is not "in the bags."** Fixes the defect
a retainer, Artisan could not start, and LazyCrafter reported `1/1 craft finished` 1.25 s later. Early testing showed the same gap: the stock has to be fetched into the bags before the craft can start.

### Fixed
