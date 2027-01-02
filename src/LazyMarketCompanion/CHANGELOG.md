## v0.2.8.38 (2027-01-02) [testing]
### Fixed
- **Closing the retainer sell list mid-pinch no longer stalls every remaining row for 7 seconds each.** After two consecutive `OpenItemContextMenu` stalls with `RetainerSellList` closed, the remaining pinch chain stops cleanly through deferred recovery instead of waiting out the soft budget on every remaining row; a single transient stall still skips that row and continues (AutoMarket/StallGuard.cs, MarketAutomation.cs).
### Changed
- **Per-rule planner notes now log at `Debug` with one `Information` summary line per pass.** Detailed "no stock in bags or retainer" and stack-clamping lines stay available at `Debug` while normal play logs a single summary count per pass, sharply cutting plugin log volume (AutoMarket/StallGuard.cs, MarketAutomation.cs).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.37 (2027-01-02) [testing]
### Fixed
- The value gate and the post-Compare-Prices check now judge at most one full market listing's quantity against the gil threshold (99 units for standard items, 9,999 for crystals) instead of summing every stack in stock. Multi-stack sub-threshold items can no longer bypass the gate or bounce between the pull pass and re-listing on the next step, while higher-value multi-stack stock still stays above the threshold (AutoMarket/MarketGate.cs, AutoMarket/MarketDestined.cs, AutoMarket/AutoMarketService.cs, MarketAutomation.cs).
- Matching another seller's price with zero undercut no longer blinds the value gate, pull pass, or post-Compare-Prices check. Pricing still treats a tied own listing as own, while the gate judges the competing non-own market price separately; a lone own listing or an underpriced own listing still never triggers a pull or vendor decision (AutoMarket/PriceMath.cs, AutoMarket/MarketGate.cs, AutoMarket/PostCompareGate.cs, MarketBoardHandler.cs, NewPriceEventArgs.cs, MarketAutomation.cs).
- Confirmed live home-world Compare Prices observations are now saved per home world and overlay stale, missing, or data-center Universalis quotes within the freshness window. Unvendorable items (no NPC vendor price) confirmed below threshold carry a 24-hour hold cooldown that yields immediately to any newer fresh home-world quote, stopping repeat blind-list and pull loops when Universalis goes stale (AutoMarket/LiveBoardQuoteMemory.cs, AutoMarket/AutoMarketService.cs, AutoMarket/MarketDestined.cs, MarketAutomation.cs).
### Changed
- Equippable items explicitly enabled on the Auto-Market list now take the retainer vendor leg (and pull pass) when confirmed at or below the value-gate threshold or the NPC sell value (`PriceLow`) on the home world, instead of cycling through listing and withdrawal. Items not on the Auto-Market list, items with `PriceLow` of 0, fixed-price entries, and explicit minimum-price overrides remain untouched (AutoMarket/AutoMarketService.cs, MarketAutomation.cs).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.36 (2026-12-30) [testing]
### Fixed
- A per-item maximum price no longer sends stock to the vendor. The check after Compare Prices now judges the price on the board, and the limit only changes the price that is written. When the maximum is at or below the vendor payout and the board is above it, a new listing is priced at the maximum and an existing listing keeps its price (AutoMarket/PostCompareGate.cs, MarketAutomation.cs).
- A listing on one of the character's own retainers is no longer treated as the market price. When the reference listing is an own listing, nothing is pulled or vendored because of it, either before listing or after Compare Prices (AutoMarket/MarketGate.cs, AutoMarket/PostCompareGate.cs, MarketBoardHandler.cs, MarketAutomation.cs).
- The list of the character's own retainers is now recorded on the full sweep and AutoRetainer runs too, so a new retainer's listings are recognised as own listings there (MarketAutomation.cs).
- When the game refuses to withdraw a rejected listing, a new listing no longer stays at the 999,999,999 gil placeholder. It is priced again without pulling, and a warning in the log names the slot if the placeholder is still there afterwards (AutoMarket/PostCompareGate.cs, MarketAutomation.cs).
- The single-item price hotkey recognises the placeholder of a stack when the same item has more than one listing (AutoMarket/PlaceholderPrice.cs, MarketAutomation.cs).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.35 (2026-12-30) [testing]
### Fixed
- New listings no longer stay at the 999,999,999 gil placeholder when the live price is too low and neither the retainer nor the inventory has room to take the stack back. The plugin now checks for room first; without room, the listing gets the market price, or a price just above the vendor payout when the market pays less than a vendor (AutoMarket/PostCompareGate.cs, MarketAutomation.cs).
- Items set to sell only from the inventory are no longer moved into the retainer's inventory when a new listing is withdrawn. They go back to the inventory, where Auto-Market can list them again (AutoMarket/PostCompareGate.cs, MarketAutomation.cs).
- Auto Pinch on its own now prices a leftover placeholder listing even when the market pays less than a vendor, at a price just above the vendor payout. Before, it left the placeholder in place (AutoMarket/PostCompareGate.cs).
- The configured default price is no longer remembered as a market price. Before, a second listing of the same item on the same retainer could be judged on it and sent to the vendor without a real market price (MarketAutomation.cs).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.34 (2026-12-29) [testing]
### Fixed
- Vendor payouts and the vendor floor now use the Item sheet's actual NPC sell value (`PriceLow`) exclusively rather than `PriceMid`. Confirmed home-world non-gear items whose 5%-taxed market board net per unit is at or below `PriceLow` (capped at 10,000 gil/unit, covering Allagan pieces, Demimateria, materials, food, and furnishings while excluding housing permits) are routed to the retainer vendor leg instead of selling at a guaranteed loss (AutoMarket/VendorPlanner.cs, AutoMarket/VendorPolicy.cs, AutoMarket/MarketGate.cs).
- Added a live-board value-gate and vendor-floor backstop after Compare Prices before confirming a price. When a live home-world board check reveals that a listing falls at or below the value-gate threshold (evaluated across total sellable stock) or the `PriceLow` vendor floor, the price dialog is cancelled instead of confirming the bad price; inside an Auto-Market session the slot is withdrawn after the pinch pass and vendored (or held back in inventory for newly listed equippable or unvendorable placeholders) in the same session. Items with explicit per-item minimum price limits or fixed prices stay protected from automated vendoring and pulling (AutoMarket/PostCompareGate.cs, AutoMarket/MarketPull.cs, AutoMarket/AutoMarketService.cs, MarketAutomation.cs).
- Confirmed below-threshold or below-vendor-floor HQ non-gear items are now eligible for the retainer vendor leg now that vendor estimates never read `PriceMid`. Equippable gear remains protected from auto-vendoring, and the market pull pass enforces the same vendor-eligibility checks (skipping gear, unvendorable items, fixed prices, and explicit minimum-price limits) so listings are no longer pulled into a pull-hold-relist loop (AutoMarket/VendorPolicy.cs, AutoMarket/VendorPlanner.cs, AutoMarket/MarketPull.cs).
- Added a single-listing crash/bait outlier guard shared across live Compare Prices (with batch-of-10 buffering), Universalis pricing, and the value gate: when at least two same-quality listings exist and the cheapest non-own listing sits strictly under half of the next listing by at least 100 gil, the isolated outlier is skipped in favor of the next listing (AutoMarket/PriceMath.cs, MarketBoardHandler.cs, UniversalisPriceProvider.cs, AutoMarket/MarketGate.cs).
- Multi-unit placeholder prices clamped by the market board's 999,999,999 gil listing-total cap (such as 499,999,999 for stacks of 2) are now recognized across pre-flight, new-only scans, and price confirmation, and slots freshly listed at a placeholder in the current pass are always marked for pricing even if container prices lag by a tick (AutoMarket/PlaceholderPrice.cs, AutoMarket/SellListRows.cs, MarketAutomation.cs).
- Raised the home-world value-gate Universalis query depth from 10 to 50 listings per item (and data-center fallback depth to 20) so HQ listings are no longer hidden behind 10 cheaper NQ listings (UniversalisClient.cs, UniversalisPriceProvider.cs).
- Fixed AllaganMarket settings path lookup to check `<pluginConfigs>/AllaganMarket.json` before falling back to `<pluginConfigs>/AllaganMarket/AllaganMarket.json`, so custom update periods and undercut settings are applied (AutoMarket/AllaganFlags.cs, MarketAutomation.cs).
- Fixed an AutoRetainer IPC load-order race by subscribing to Dalamud IPC channels unconditionally at startup and checking whether AutoRetainer is loaded at call time, so loading before AutoRetainer no longer disables postprocess integration for the session (AutoRetainerIPC.cs).
- Fixed LIFO task insertion order during per-retainer planning so category routing moves execute before pulls and listings instead of running afterwards, and replaced blocking `Thread.Sleep` loops during market withdrawals with non-blocking task retry steps (MarketAutomation.cs, AutoMarket/AutoMarketService.cs).
- Wired the retainer-list Auto Market overlay button to honor the "Include in 'Auto Market' sweep" setting, and wired the category routing mover switch into the mover with a toggle under Category Routing (MarketAutomation.cs, AutoMarket/AutoMarketService.cs, Windows/ConfigWindow.cs).
### Notes
- Untried build: verified against offline harnesses only, not yet tested in-game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.33 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.2.8.32 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.2.8.31 (2026-12-21) [testing]
### Fixed
- The buyback confirm is now also answered on German, French and Japanese clients. The gate matches the client's own text for the confirm (sheet custom/000/CmnDefRetainerCall_00010, row 215, read through ECommons' QuestDialogueText) and confirms the prompt when it equals that text after removing all whitespace from both sides, so line breaks and no-break spaces cannot make it miss. The English phrase match stays as before and applies whatever the sheet says, so a moved or wrong row cannot break English clients (AutoMarket/BuybackConfirmGate.cs, AutoMarket/RetainerCloseGate.cs; MarketAutomation.cs, CloseRetainer).
- After a sweep stops, the chat message now says when a yes/no window is still open on screen (the buyback confirm a failed run leaves to the player), and the no-active-sweep variant no longer claims "its dialogs were closed" when one of them is not. With the window closed, the messages are unchanged (AutoMarket/InterruptedSweepMessage.cs; MarketAutomation.cs, ReportInterruptedSweep).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.30 (2026-12-21) [testing]
### Fixed
- The "Auto Market" button on the retainer list no longer stops at the game's buyback warning after a retainer vendors something. It answers Yes and carries on to the next retainer, the same as a run started by AutoRetainer. Only that one warning is answered; any other yes/no window is left alone (MarketAutomation.cs, CloseRetainer; AutoMarket/RetainerCloseGate.cs).
- The button now starts every retainer with a clean slate, as an AutoRetainer run does. Before, the list of low-value items to vendor, the prices already looked up and the record of moved stacks carried over from one retainer to the next, so a later retainer could be handled by an earlier retainer's decisions (MarketAutomation.cs, BeginRetainerSession).
### Changed
- Leaving a retainer after vendoring gives up the chance to buy those items back from it. This was already the case for runs started by AutoRetainer.
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.29 (2026-11-30) [testing]
### Added
- Auto-Market page, "Auto-Market entries" list: a search box now sits at the top of the card ("filter the list: type part of an item name"). Typing narrows the list as it is typed to the entries whose item name contains the text, ignoring capital letters; an X button beside the box empties it. Next to it are three quick filters: On / Off (entries switched on or off), HQ / NQ, and a market-board category picked from the categories that are on the list. Every filter starts on "any", and while one is active the card's count reads "showing N of M" instead of the plain entry count. The wide table and the narrow card layout are both filtered, and every control on a shown row (the On toggle, stack, keep, max, source, fixed price, skip routing, Remove) edits that entry exactly as before. Removing an entry while filtered removes only that entry, and a toggle or removal takes effect from the next frame, so the rows never shift under the cursor mid-frame (AutoMarket/AutoMarketEntriesFilter.cs; Windows/ConfigWindow.cs, DrawEntriesTable and DrawEntriesFilterBar).
- Each change to the search or the quick filters writes one line to the Dalamud log (`[LMC] entries filter -> text="..." on=.. hq=.. cat=.. showing=N of M`), so a log read shows what the filter matched.
### Changed
- The entries list now draws only the rows in view and keeps its sorted order between frames, instead of resolving the name of every entry and re-sorting the whole list on every frame. The narrow layout skips the cards scrolled out of view the same way. Both are lighter with over a thousand entries (Windows/ConfigWindow.cs, DrawEntriesTable and DrawEntryCards).
- The search text and the quick filters are not saved: they reset when the window closes.
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.28 (2026-11-30) [testing]
### Added
- The docked Auto-Market panel's title line now carries the status filter as three pills with counts: "All", "Not on list" and "On list". One click narrows the panel to the marketable stacks the Auto-Market list is missing, to the ones already on it, or back to everything, with no trip to the main window. The pills set the same remembered setting as the Status dropdown in the main window's "Inventory panel" card, so a choice made in either place shows in both (Windows/AutoMarketPanelWindow.cs, DrawFrame; AutoMarket/AutoMarketPanelModel.cs, StatusPills and StatusFromPill).
### Changed
- When a filter hides every stack, the panel now says which side of the list is empty ("everything marketable in your bags is already on the list", "nothing in your bags is on the Auto-Market list right now") instead of a generic no-match notice (AutoMarket/AutoMarketPanelModel.cs, EmptyStateText).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.27 (2026-11-28) [testing]
### Changed
- A market pull the server accepted but whose market slot still read occupied right after the pull (the game's market data updating a moment late) now logs at debug level instead of warning. The pull itself succeeded and is treated as done; the next board pass corrects any stale slot state exactly as before, so only the log line changed (AutoMarket/AutoMarketService.cs, ApplyPullResult).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.26 (2026-11-16) [testing]
### Fixed
- The buttons drawn on the retainer list and the retainer sale list (Auto Pinch, Auto Market, Sweep to Bags, and Running with Stop while a run goes) no longer cover the window's close button or the venture count beside it (issue #12). They are now laid out from the right and kept clear of the window's close, help and settings buttons and of the game's own text and icons in that corner, so wider buttons extend left over empty header space instead (MarketAutomation.cs, ImGuiSetup and KeepClear; AutoMarket/OverlayPlacement.cs).
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.25 (2026-11-15) [testing]
### Changed
- The Auto-Market panel docked beside the inventory window now lists only the marketable bag stacks, each with its existing per-row controls (list switch, Add/Remove, Stack, Keep, Skip category routing), under a title line with a close button. The statistics cards, the placement card, the filter and search card, the bulk buttons, the Auto-Market settings card and the state footer are gone from the panel (Windows/AutoMarketPanelWindow.cs, DrawFrame).
- The main window's Auto-Market page has a new "Inventory panel" card with "Dock to inventory", "Stay open when the inventory closes", the Status and Category filters that narrow the panel's list, the On list / Not listed / Excluded counts, and the "Add all marketable stacks in bags" and "Remove all" actions, each still confirming first (Windows/ConfigWindow.cs, DrawInventoryPanelCard). The saved settings keep their names, so existing choices carry over.
- While a status or category filter is set, the bulk actions read "Add all shown" and "Remove all shown" and only touch the stacks the panel lists (AutoMarket/AutoMarketPanelModel.cs, PanelRows and PlanSettingsBulk).
### Removed
- The panel's search box, its "Show unmarketable" switch (unmarketable stacks are no longer listed), its docked or floating status line, its Stop button and its "Turn Auto-Market on?" confirmation. Every Auto-Market setting the panel repeated is on the main window's Auto-Market page, whose footer Stop and the /lmc cancel command still stop a running action. "Enable Auto-Market" switches on from the main window without a confirmation, as it already did there.
### Notes
- Untried build: tested offline, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.24 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- The window has a new look with a header showing the plugin name, a status pill and a close button, sub-pages as pill tabs, and a status footer that shows the current state and a Stop button while an action runs.
- Settings are grouped into cards, and the Auto-Market panel and the entries list show each item as its own card with its full name, switch, stack and keep fields. Long item names are shortened in the middle so the "(HQ)" marker always stays visible, and hovering shows the full name.
- Narrow windows stack the controls and wrap captions and notices instead of cutting them, and long tables keep their column headers visible while scrolling.
- The shared What's new window and Report a problem popup were restyled and now use the same custom window style as the plugin windows.

## v0.2.8.23 (2026-11-15) [testing]
### Changed
- The main window, the docked Auto-Market panel, the inventory page, the ownership tooltip, the confirmation prompts and the retainer overlay buttons now use responsive card-based layouts with pink navigation, track-style toggles and rounded controls, and running, idle, empty and ready states are worded the same way everywhere. All settings and behaviour are unchanged.
- The main window and the Auto-Market panel each have a custom close (X) button, wide tables scroll only inside their own area, and the Auto-Market panel gained a persistent state footer with a Stop button for a running action.
- The Report a problem button moved from the tab bar to a Support section on the Retainers & Hotkeys page; it writes the same local report as before.
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.22 (2026-11-14) [testing]
### Fixed
- **Mannequin detection no longer skips every real listing on German, French and Japanese clients.** The check compared the context menu against the price window title text (Addon sheet row 930) instead of the menu's own Adjust Price action text (row 959). On English clients the two read the same, but on German, French and Japanese clients they differ, so each real listing looked like a mannequin and was skipped. The check now reads the menu action text (the fix is ported from upstream Dagobert's Auto Pinch).
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.21 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.2.8.20 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

## v0.2.8.19 (2026-11-10) [testing]
### Fixed
- **Mannequin listings are now detected on clients in any language.** The mannequin check matched a hardcoded English/German/French list of the context menu's "adjust price" label, so on a client in any other language a mannequin listing was never detected and the automation clicked "adjust price" on a mannequin item. The check now compares the menu against the client's own localized Adjust Price label (the fix is ported from upstream Dagobert's Auto Pinch, whose absorbed price formula this plugin already carries).
- **The manual post hotkey now starts from fresh prices.** Opening a retainer's sell dialog while the post hotkey was held kept whatever the previous session had left behind - cached board prices, an in-flight price lookup, per-session gates - so the price written into the dialog could be stale. The session state is now cleared when the sell dialog opens, before the post chain runs (the fix is ported from upstream Dagobert's Auto Pinch).
- **The manual post chain no longer fires from unrelated windows.** The listener behind the post hotkey was registered for every addon opening, so any window that opened while the hotkey was held could queue a manual post chain for a window that was not the retainer sell dialog. It is now scoped to the retainer sell dialog itself (the fix is ported from upstream Dagobert's Auto Pinch).
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.18 (2026-11-09) [testing]
### Fixed
- **Holding the pinch hotkey no longer re-fires the pinch.** The hotkey was read as a level: on every frame the key stayed down the retainer list and sell list draws each re-ran their pinch check, so holding the key queued a new Auto Pinch every drawn frame - and fired again the moment a finished run freed the busy guard. The key is now read as an edge: one press is one fire, and a held key stays quiet until it is released and pressed again (the fix is ported from upstream Dagobert's Auto Pinch, whose absorbed price formula this plugin already carries). Cancelling a run is unchanged: the Cancel button and the /lmc command; the upstream press-again-to-cancel shortcut was deliberately not adopted.
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.
## v0.2.8.17 (2026-11-06) [testing]
### Fixed
- **The overlay buttons no longer have to cover the retainer windows' own controls.** The Auto Pinch, Auto Market and Sweep to Bags buttons are pinned to the top-right corner of the retainer list and retainer sell list windows, where they can cover the venture currency and the windows' close button (reported in issue #12). Each of the three buttons can now be hidden individually under Settings -> Retainers & Hotkeys -> "Retainer window buttons". A hidden button's action stays reachable through the /lmc subcommands, and the Cancel button shown while a run is in progress is never hidden. All three default to shown, so existing settings keep working exactly as before.
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.16 (2026-10-17) [testing]
### Fixed
- **Fresh installs no longer show an import notice for a plugin that was never installed.** A leftover line in the configuration loader set the "imported from Dagobert Price Matcher" flag true on every load that created a new configuration, so a brand-new install showed the import notice and the uninstall hint even though no settings were ever imported. The flag now keeps its false default; a genuine import from a found Dagobert configuration still sets it, and the load log's imported= field reports the real value.
### Notes
- Untried build: tested offline against the plugin's offline test suite, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.15 (2026-10-10) [testing]
### Changed
- **The Auto-Market panel's two filter dropdowns remember their setting between sessions.** The status filter (every stack / on the list / not on the list / excluded) and the market-category filter used to reset to "every stack, every category" every time the plugin loaded or the game restarted; they now save as soon as they are changed and come back that way. A saved category the current bags do not contain still shows as "every category" instead of silently hiding everything, and the saved choice comes back when the bags hold that category again.
### Notes
- Untried build: tested offline against a saved-configuration round trip (the plugin's offline test suite), not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.14 (2026-10-08) [testing]
### Fixed
- **A pinch row that cannot get its dialog or its price is now skipped; it no longer aborts the whole retainer with the price dialog left open.** Each row step waits for a dialog or a market price. When one never arrived, the wait ran into the task manager's hard 10-second limit, which discards every remaining task of the run and leaves the dialog on screen. Each row step now has a shorter budget of its own: when it runs out, the row is skipped with a log line naming the stage and row, the row's dialogs are closed, any late market reply is dropped, and the run carries on with the next row. A skipped row keeps its current price.
- **A Universalis timeout is no longer mistaken for a cancellation.** The sale-history lookup used when the market board is empty (and the data-center price lookup) swallowed the HTTP client's own 8-second timeout as if the run had been cancelled, so no answer was ever delivered and the row waited out the hard limit. A timeout is now reported as a failed lookup ("Universalis did not answer in time") and the row falls back to the normal no-price handling.
- **The empty-board sale-history wait now actually times out.** Its 6-second deadline could never be reached because the pending candidate price was cleared on every retry; the candidate is now kept while the lookup is pending.
- **A run that does stop (a step timeout, a session cap, a vendoring halt) closes what it left open before AutoRetainer is handed back.** The price dialog, item menu, market result, sell list and retainer inventory panel are closed innermost-first within a few seconds, the retainer menu is left for AutoRetainer, and the buyback-abandon confirm is never touched. The log names the last stage and what was closed.
- **The AutoRetainer session cap grows with the number of rows the session queued** instead of staying a flat five minutes, so a long pinch list at slow market-board delays is not cut off.
- **A manual sweep that reaches a retainer's buyback-abandon confirm now parks there with a plain report** instead of letting the next retainer's click wait out the hard limit and abort with a generic timeout. The report names the retainers that did not run.
- **An interrupted manual sweep can be resumed.** Starting the sweep again within 30 minutes runs only the retainers that had not finished; retainers that finished are not re-priced.
### Notes
- Untried build: the guard was tested offline against a simulated task chain and the plugin source, not yet in the game.
- Testing channel only; the production channel is unchanged.

## v0.2.8.13 (2026-10-08) [testing]
### Fixed
- **The Auto-Market panel's confirmation dialogs open now.** In 0.2.8.12, "Add all visible", "Remove all visible" and the panel's Enable Auto-Market switch each tried to show a confirmation dialog under a different name than the one they opened it with, so no dialog could ever appear and those controls did nothing when clicked. The names now match, and a regression test scans the panel's code so a button and its dialog cannot drift apart silently again.
### Notes
- Correction to 0.2.8.12's notes: the panel's Enable Auto-Market switch asks for confirmation before turning Auto-Market on. That confirmation is the panel's own safety - the main window's switch has never had one, and 0.2.8.12's notes wrongly implied it did.
- Testing channel only; the production channel is unchanged.

## v0.2.8.12 (2026-10-07) [testing]
### Added
- **A new Auto-Market panel window lists every marketable stack in your bags and whether it is on the Auto-Market list** - the same two states the bag dots mark (plus what a dot cannot show: entries whose tick is unticked, and the quick-exclude flag), as a table with quantities. Each row has quick Add/Remove, and entries expose the same stack-size, keep-in-bags and skip-routing edits as the main window's table. The panel covers your four bag containers, which is what Auto-Market's bags stock source draws from.
- **"Add all visible" / "Remove all visible" add or remove exactly the rows the filters currently show**, with the count on the button and a confirmation dialog before anything changes.
- **The panel carries the global Auto-Market knobs** in a collapsible section: master switch, markers, AutoRetainer, stock source, pricing, reserve slots, pinch behaviour, listing order, the value gate and auto-assign - the same controls as the Auto-Market tab, writing the same settings. What the main window does not expose is not exposed here either. The master switch keeps its confirmation on turning on and stays locked while a run is in progress.
- **Status filters, a name search, a category filter, and an optional count of unmarketable stacks** (hidden by default, like the dots' "no dot at all"). On-list rows keep the list's own order; everything else sorts by name. The panel never fetches prices, so the price-based listing orders are not applied here.
- **The panel docks beside the inventory window**: to its right when the screen has room, else to its left, else it floats at a position it remembers (clamped on screen, so it can never drift out of reach). It opens with the inventory, closes with it unless pinned, and `/lmc panel` toggles it any time. An inventory window that cannot be read is just the floating case - the panel always appears, and the plugin log's open line carries the dock mode, position, size, the inventory rectangle and scale it read, and the row counts.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.11 (2026-10-07) [testing]
### Fixed
- **Auto-Market marker dots are now drawn through a single full-screen drawing layer instead of one window per dot.** Every dot is painted directly onto one transparent overlay that covers the game's window - the same drawing path other screens in this plugin family use for game-anchored overlays - at exactly the same position as before. One window per dot could report itself healthy while nothing appeared on screen; that layer is gone entirely.
### Added
- **The markers log now checks each drawn dot against the inventory window's own position.** The game reports where the inventory window itself is (position, size, scale) in the same frame the dots are drawn; every measured dot is graded on-addon or OFF-ADDON against it, with its offset from the window's corner, so a placement mismatch names itself.
- **The markers log now reports the drawing viewport beside the game window's size** (window size, viewport size, display scale factor), so a scaled or letterboxed buffer shows up as two different sizes for the same screen.
- **`/lmc markertest` is now an A/B pair across the old and new drawing paths.** Dot A is drawn through the new single-overlay path every marker uses; dot B through the old one-window-per-dot path. A visible without B means the old per-dot windows were the problem; both means the drawing works; neither means something outside the marker layer blocks the overlay too.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.10 (2026-10-07) [testing]
### Fixed
- **Auto-Market marker dots no longer disappear for the rest of the session after a UI state that hides windows.** A window drawn with a zero drawing-opacity leaves every marker window invisible from that point on, while the plugin's own log keeps reporting the dots as drawn. The plugin now detects that state before its marker window is created and shields its own windows from it for that frame; healthy sessions are untouched.
### Added
- **The log now records the drawing layer's own verdict on the marker windows.** When the style state changes (for example a zero-opacity leak from another addon), one bounded line names the state and the repair; each marker window's real flags after creation are graded (rendered, dropped at render, not active, collapsed, duplicate submission) and a window that will not reach the screen is reported as its own state change instead of a green silence. Re-created inventory panels are re-measured again after they reopen.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.9 (2026-10-07) [testing]
### Added
- **The marker log now reports every change of a grid's state, not just its first draws.** Each panel's dots now report what happened as it happens: when they start drawing, when they stop and why (display-order hold, hidden page, unreadable item order, nothing to mark, every cell suppressed, window closed), and when they come back - one bounded log line per change, so a click that kills the dots mid-session leaves a trace naming the exact moment and reason instead of silence.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.8 (2026-10-07) [testing]
### Added
- **The marker log now reports what the renderer actually did.** For the first dots each panel draws, one log line records the marker window's real position and size, the rectangle the drawing engine clips the dot by, and whether the circle's vertices were added - each dot graded ok or clipped. A testing session's log shows whether the circles were drawn and where they could appear, instead of only where they were aimed.
- **`/lmc markertest` draws two labeled green dots for about five seconds.** One sits at the screen's center through the same kind of window every marker uses; a second sits just to its right, painted directly on the screen layer with no window at all. Both visible: the window drawing works. Only the right one: windows are being hidden. Neither: the renderer itself is blocked. The log records the measured numbers of the window dot.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.7 (2026-10-07) [testing]
### Fixed
- **Auto-Market marker dots render again.** Each dot is a borderless window with no content of its own - the circle is painted onto the window's internal draw list - so the window, told to auto-size itself, collapsed to the drawing engine's minimum empty-window size of 4x4 pixels, and the engine's clipping then kept only a few pixels of the circle: dots have been effectively invisible since the windows lost their padding in 0.1.22.0, through four fix attempts whose position math was provably correct every time. The windows are now explicitly sized to their dot.
### Added
- **`/lmc markertest`** draws one labeled green test dot at the center of the screen for about five seconds and writes its position and size to the plugin log - a one-command check that the marker drawing itself renders, independent of the marker settings.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.6 (2026-10-07) [testing]
### Fixed
- **Marker dots stay put while the inventory updates.** While the game was rewriting its internal display order, the dots followed that in-progress order and could briefly land on the wrong items or jump between them. A panel's dots now draw only once its display order has been stable for a few consecutive frames, hold off while an update is in progress, and return once it settles. Each such episode is recorded in the log with which display slot pointed at which storage page, so a remaining report can be answered with evidence instead of guesswork.
- **Dots from different panels can no longer share one screen spot.** The one-dot-per-position rule previously applied within a single panel, so a hidden retainer storage page could draw its dots exactly onto the page being viewed. The rule is now frame-wide: the first panel to claim a screen position keeps it, and any other panel's dot for that same spot is skipped and counted.
### Added
- **A source line for dots near the screen's top-left corner.** If a marker dot ever draws within a small corner window of the screen, the log names the panel, slot and exact position, once per panel. A stray corner dot without such a log line is not drawn by this plugin.
- **The retainer window's page state is logged whenever its set of live storage grids changes**, which is the evidence a shown-page filter for retainer storage needs.
### Notes
- The marker probe's line budget rises from 8 to 32 lines per panel, so a longer stretch of unusual frames stays visible.
- Testing channel only; the production channel is unchanged.

## v0.2.8.5 (2026-10-06) [testing]
### Added
- **A diagnostic probe for the marker dots.** Two fixes in a row removed every way the marker log could detect a misplaced dot, and the dots were still landing in the wrong place, so the log now records the numbers themselves: for the first few draws and any later moment the anchors move, one line per grid lists each marked item's exact position data - where the marker computed the dot, where the game itself says the cell sits, the cell's rectangle and scale, and which dot it drew. No drawing behavior changed; every gate from the previous build stays.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.4 (2026-10-06) [testing]
### Fixed
- **Auto-Market marker dots can no longer draw away from their items.** A follow-up case to the previous fix remained: every dot drew at one spot near the screen's top-left instead of on its item, because the marker's own position math and the game's layout could disagree without the marker noticing. A dot now draws only when the game's own layout confirms the position computed for it, and only one dot may occupy a screen position, so a wrong or shared position skips the dot instead of placing it somewhere wrong. When dots are skipped, one log line counts how many and reports the position the node claims next to the position the game computed, so a remaining report can say exactly which half disagrees.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.3 (2026-10-06) [testing]
### Fixed
- **Auto-Market marker dots are back on the item icons.** After the game's inventory layout change on 2026-09-15, the node each dot was anchored to stopped carrying a live position, so every dot drew at the same place on the screen instead of on its item: no dots on the bag or retainer icons, and one stray dot left in the screen's top-left corner. Each dot is now anchored to the node the game actually places in the inventory window, and a cell whose position does not resolve draws no dot at all instead of a dot at the screen's edge. When positions cannot be resolved, one log line counts how many cells were skipped and reports the position the node claims, so the next report can say which half of the anchor is wrong.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.2 (2026-10-04) [testing]
### Fixed
- **A rare game crash when the plugin updates while the game is running.** While a retainer venture item command hook is active and the plugin is updated again, it is disabled only after any call still inside it has finished, so a call can no longer land on a hook that is already gone. Auto-Market and everything else is unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.2.8.1 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the Auto-Market switch and the display settings (bag markers, Auto-Market chat messages, errors in chat, price adjustment messages, retainer names, the inventory owner tooltip, the inventory right-click entry and price decision logging) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- The Auto-Market switch asks for a confirmation before it turns on and is locked while a run is in progress. Nothing that changes what Auto-Market lists, prices, vends or pulls is offered.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.2.8.0 (2026-09-28) [testing]

### Fixed

- **Items on the Auto-Market list are no longer left in place just because their price could not be confirmed.** The value gate held every listed item whose Universalis quote was missing, stale or empty, which left sellable stock sitting in bags and retainer inventories while market slots stayed free. Those items now list like any other. The listing is priced by the normal pricing pass (the live board through Auto Pinch by default), so the quote only ever has to decide whether an item is junk. A price request that fails or times out no longer keeps items off the board either.
- **A data-center price can no longer send stock to the vendor or pull a listing.** When a stale home-world quote was replaced by the data-center fallback, the fallback's number was the cheapest listing across every world of the data center, so items worth many times more on the home world were judged as junk and vendored. Only a fresh quote from the home world itself can vendor an item or pull a listing now. A data-center quote can still let an item list. With the data-center price setting on, every price is a data-center price, so nothing is vendored or pulled at all.
- The value-gate settings tooltip, the gate log line and the chat line now describe what actually happens to an item whose price is unconfirmed: it lists at the live board price and is never vendored or pulled.

## v0.2.7.0 (2026-09-28) [testing]

### Removed

- **Auto-Market no longer sells anything that is not on the Auto-Market list.** The off-list "bag filler" stage added in 0.2.6.0 is removed entirely. Free retainer market slots stay free unless a configured listing fills them; marketable items that are not enrolled on the list are never listed, deposited or vendored automatically - they are manual-review territory, exactly as before 0.2.6.0. A configuration migration retires the stage's switch and turns it off once for any install that picked it up, so returning to list-only behaviour needs no action.

## v0.2.6.0 (2026-09-28) [testing]

### Added

- **Marketable bag stock that is not on the Auto-Market list now sells too.** Free retainer market slots left over after the configured listings are filled by marketable items sitting in the character's bags, listed from the bags at a confirmed market price only (world or data-center scope, inside the freshness window). Off-list stock is never vendored and never parked into retainer storage; items with no confirmed price anywhere stay in the bags, named in the log. Category routing divides off-list stock the same way as configured stock; a board already selling an item does not get a second listing of it. One chat line per pass names how many off-list stacks were listed, and a configuration switch ("bag filler", on by default) turns the stage off entirely.

### Fixed

- **A market withdrawal is no longer reported as failed when the server accepted it.** A pull whose market slot still read occupied after the bounded confirmation window logged "FAILED ... rc=0; leaving the listing on the board" for a withdrawal that had landed. The return code is now treated as what it is - the server's acceptance - and a lagging slot read is reported as accepted-with-lag; the next pass re-reads the board.
- **A storage deposit no longer reports failure for stock the listing pass already listed.** The deposit guard now mirrors the real, price-gated listing plan (it used to plan without the price gate, so unpriced items crowded the free slots and a priced item kept a doomed deposit). A deposit whose source slot is already empty is logged as a skip with the reason, not as a failure claiming the stack stayed put.
- **The data-center price fallback is wall-time bounded.** A fully stale price set no longer extends the fallback re-asks without limit; past the bound the remaining items stay held (unconfirmed means hold) and are retried on the next pass. This removes the task-chain starvation a large fallback run could cause.
- **The closing "Auto-Market run done" line is run-scoped.** Every run (a full sweep, a single-retainer run, an automated postprocess session) now logs a numbered start line and its done line carries the same number, so the counts reconcile against that run's operations - a game session with several runs no longer reads as undercounted.

## v0.2.5.0 (2026-09-28) [testing]

### Fixed

- **Auto-Market no longer strands sellable stock when the home world's market data is stale.** The value gate's price lookup asks the player's home world first; when an item's world-side upload data is older than the freshness window (the board's own listing data may be perfectly fine - the coverage gap is in the price source), the gate re-asks the data-center aggregate for exactly those items, in small chunks. Only confirmed market data is ever used: a stale data-center answer changes nothing and the item stays held, never listed, pulled or vendored on a guess. Items with genuinely no fresh data anywhere stay held - that is the safe default, now visible by name.

### Added

- **The held-unpriced set is visible in game.** The per-pass chat line now names up to three of the held item names alongside the held count, and the plugin log records the full held set with item ids (and names), so a starved pass is diagnosable per item without guesswork. The held count in the line is the current pass's own count.
- **Every price the re-pricing pass writes is logged.** One log line per executed re-price names the item, the price it replaced, the price it set and the price source - so whether a new listing landed at a real market price (instead of the placeholder) is answerable directly from the log, without enabling optional decision telemetry.

## v0.2.4.0 (2026-09-28) [testing]

### Changed

- **Auto-Market lists live by default.** The in-game dry-run mode and every one of its control surfaces (the chat command, the settings checkbox, the bell-overlay toggle) are removed: updating to this version is the only step - no setting to change, no command to run, no box to untick. A planned pass with confirmed market prices executes its listings; unconfirmed prices still hold stock exactly where it is, in any direction (nothing is ever listed, pulled or vendored on a guess).
- **Per-pass chat feedback now reports what a pass actually did.** When a pass executes at least one listing or pull and/or holds at least one item unpriced, exactly one chat line names the executed action count AND the held-unpriced item count with the hold reason ("no confirmed market price; held in place"). Passes that execute nothing and hold nothing stay silent.
- **A leftover dry-run value in an existing configuration file is ignored** (dead key - no migration, no reset).
- Dry-run simulation of recorded inventory states remains part of the offline test harness only; it no longer gates anything in game.

## v0.2.3.0 (2026-09-28) [testing]

### Added

- **Reachable dry-run controls across automated sessions.** Dry-run mode can now be toggled via chat command (`/lmc dryrun [on|off|toggle|status]`) or in the plugin configuration window under Auto-Market settings, in addition to the retainer bell / sell list overlay button. All three controls flip the same persisted configuration and confirm the resulting state in chat.
- **Per-pass dry-run chat feedback.** When an Auto-Market pass simulates one or more listing actions while dry-run mode is active, a chat notification is emitted stating the simulated action count and the command to enable live execution (`/lmc dryrun off`). Live passes and passes with no planned actions emit no simulation messages.

## v0.2.2.0 (2026-09-28) [testing]

### Fixed

- **Value gate log level on unpriced stock.** When market price data for stocked items is unconfirmed or missing, the gate safely holds stock in place (unconfirmed means hold). This handled operational condition is now logged at Debug rather than Warning, preventing expected market data gaps from generating spurious warning-level telemetry alerts.

## v0.2.1.0 (2026-09-28) [testing]

### Fixed

- **Gate resilience and timeout recovery.** Multi-chunk Universalis gate lookups now retry up to three times with linear backoff. If all attempts fail, the gate falls back to confirmed valid quotes within the gate quote-freshness window (default 6 hours) before declaring items unpriced, preventing transient network timeouts from starving listing passes.
- **Empty-slot backfill retry.** If market slots remain unfilled because some eligible stocked items were held unpriced during initial gate lookup, the listing pass performs a targeted retry for those unpriced items within the session before concluding the pass.
- **Routing inventory deposit order.** Category routing no longer deposits items from bags into retainer storage pages when those items are destined for open market slots on the active retainer, keeping them available for the market listing pass.
- **Dry-run visibility and 1-click toggle.** A visible indicator and one-click toggle button on the retainer bell and sell list overlays display dry-run status (`Dry-Run: ON` / `Dry-Run: OFF`), making the gated simulation state clear and easily flippable while keeping the default ON.
- **Dry-run format pinned.** Offline test suite now suite-pins deterministic formatting for simulated listing, pulling, and vendoring decisions.

## v0.2.0.0 (2026-09-27) [testing]

### Changed

- **Auto-Market's market and vendor decisions were rebuilt around one rule: no action on unconfirmed price data.** Automated vendoring is now restricted to the bounded junk path - items whose confirmed market value is at or under the value-gate threshold, NQ and non-equippable only. High-quality stock and gear are never auto-vendored, whatever any price source claims.
- **"Keep" amounts are one number across bags and retainer inventory.** A keep-N item keeps N units in total wherever they sit, and the reserve is consumed last. Market listings never count toward or reduce it.
- **Unpriced or stale market data now holds stock in place** instead of listing it unchecked.
- **The under-vendor delist pass is withdrawn.** Market listings are only removed when their confirmed value is under the threshold, every withdrawal is re-verified before planning continues, and every market slot left empty by a pass is either refilled by a new listing or reported with the reason.
- **Dry-run mode is on by default.** Every listing, pulling and vendoring decision is computed and logged as "[AM][dry-run] would ..." without executing anything; turn it off in settings once the logged decisions look right.
- **The retainer buyback window is protected.** If the buyback-abandon confirmation appears after vendoring, automation leaves it on screen instead of dismissing it, so vendored stock can still be bought back.

## v0.1.71.0 (2026-09-27) [testing] - emergency reversion to v0.1.68.0

- **Reversion build: plugin code is identical to v0.1.68.0.** The v0.1.69.0 and v0.1.70.0 Auto-Market changes are withdrawn from the testing channel while a serious defect observed on v0.1.70.0 (market items vendored when their market value was higher, the keep-in-bags reserve bypassed, and withdrawn marketboard slots left empty) is investigated and fixed offline. This build is versioned above the withdrawn ones only so clients on those updates roll back automatically (Dalamud ignores downgrades); behavior returns exactly to v0.1.68.0.
## v0.1.68.0 (2026-09-22)

### Fixed

- **A Universalis request that times out no longer blinds its whole batch of items.** The gate asks about items in groups of 50; when one group died on the 8-second request timeout, all 50 items listed with the price threshold unchecked, and on a slow Universalis evening nearly every group timed out at once (125 of 129 items unpriced). A group that fails is now asked once more before it is declared failed - the gate already waits up to 25 seconds for prices, so the second ask fits inside that wait. Items whose group fails twice behave exactly as before: they list, never vendor, and the warning names how many went unchecked.

- Offline suite: new case 129 pins the retry - a group that fails once then answers prices everything with no failures recorded; a group that never answers costs only its own items while the rest price; all groups dead still returns the declared blind gate rather than an empty result.

## v0.1.67.0 (2026-09-21)

- **New "Inventory" tab.** Nothing in it changes Auto-Market, category routing or Sweep to Bags.

- **Who handles this stack.** Hovering a stack in the bags, a retainer or the Armoury Chest lists every plugin that moves, sells, discards or protects it, or "Nothing handles this stack" (AutoRetainer's lists are read from its config file).

- **Space at a glance.** Free slots for bags, Armoury pages, saddlebags and retainers, the Quick Exploration intake and an estimate of when each retainer fills.

- **Venture loot.** Quick Exploration rewards logged by AutoRetainer, shown per retainer with the reason each is kept. Marketable stock is never vendored or sorted; unmarketable loot is marked as a GC delivery or desynth candidate (preview only).

- **Gear to the Armoury.** "Move N piece(s) to the Armoury" and "Undo last batch", plus an optional idle mode ("Move gear on its own when everything is idle"), off by default.

- Every Inventory action is logged to lmc_inventory_actions.log.

## v0.1.66.0 (2026-09-21)

- **Problem reports.** `/lmc report <what happened>` or the "Report a problem" button in the settings window writes a report to the plugin log: zone, job, the automation state, a settings summary (counts only, no names), the recent price decisions and the windows that are open.

- **Structured error lines.** An error is written as one line carrying the plugin version, build, zone, job and the full stack with file and line numbers.

- **Automation pauses instead of repeating an error every frame.** Retainer automation, the inventory markers and the market-board price watcher each stop after repeated errors with one chat notice and retry on their own. While retainer automation is paused, AutoRetainer sessions are released untouched instead of being started with nothing watching them.

## v0.1.65.0 (2026-09-21)

- **Retainer exit no longer stalls on the retainer menu or exits prematurely.** The leave flow now properly waits for the retainer menu to appear before closing it, completes only once the retainer list is restored, and correctly acknowledges the post-vendoring buyback confirmation dialog when present.

- Offline suite: new case 128 pins the retainer close state machine across sweeps (waits for menu to open, issues single close command with bounded retry, confirms buyback prompt, and declares completion only at the retainer list).

## v0.1.64.0 (2026-09-21)

- **Leaving a retainer after Auto-Market vendoring no longer stalls on the buyback warning.** After "Have Retainer Sell Items", the game asks whether to recall the retainer and lose the buyback list. Auto-Market now confirms that specific prompt and continues; it does not dismiss other yes/no dialogs and it never opens buyback or re-buys what was just vendored.

- Offline suite: new case 127 pins the prompt match (including multiline text), refuses unrelated yes/no and bare "Buy Back" labels, and keeps empty prompts as a no-click.

ï»¿## v0.1.63.0 (2026-09-19)

### Fixed

- **"Sweep to Bags" now sweeps the right stock: marketable items that are NOT on the Auto-Market list.** The button's first release pulled the opposite set - enrolled Auto-Market stock sitting in retainer inventory - and with a full market board that meant one press dragged the entire sell backlog into the character's bags, where the next automatic run routed all of it straight back to the retainers. The pass now targets exactly the stacks the bag markers shade grey: items that CAN be sold on the market board but have no enabled Auto-Market entry - stock nothing automated will ever look after. That is what manual review is for.
- **Enrolled Auto-Market stock is an explicit never-touch rail for the sweep.** Anything the enabled Auto-Market list names (item and quality) stays exactly where it is, whether or not it is currently listed. Items already on the market board remain structurally out of reach as before - the pass only reads retainer pages.
- The completion line now reports both sides: how many marketable stacks moved, how many stayed because they are on the Auto-Market list, how many were not marketable, how many were left because bags were full, and any failures. Stops cleanly at full bags, same as before. Still manual-only: nothing but the button starts it.

### Notes

- Offline suite: case 126 now pins the corrected target - a marketable unenrolled stack moves; an enrolled stack, an unmarketable stack, crystal-container stock and character-bags stock never move; a one-slot or empty bag budget leaves the remainder in place; and quality is part of enrollment (not marketability), so an HQ stack whose item has only an NQ entry still sweeps.

## v0.1.62.0 (2026-09-19)

### Added

- **A "Sweep to Bags" button on the retainer list moves Auto-Market-list items that are sitting in retainer inventory into the character's bags for manual review.** Listed items on the market board are never touched - the pass only reads retainer pages. Items that are not on the enabled Auto-Market list are never touched. When bags are full, the pass stops cleanly, leaves the remaining stacks where they are, and reports what moved and what was left. The button is the only way this runs: no schedule, no idle loop, and no AutoRetainer hook starts it.

### Notes

- Offline suite: new case 126 pins eligibility (item and quality), the skip of ineligible and crystal-container stock, that bags stock is never a candidate, and that a full or empty bag budget leaves remaining stacks in place rather than dropping them.

## v0.1.61.0 (2026-09-19)

### Changed

- **No behaviour change in game.** The rule that decides where a routed stack lands - merge onto an existing stack of the same item and quality if the two fit within that item's real stack size, otherwise take the first empty slot, otherwise leave the stack alone - was separated from the code that reads inventory, so the offline suite can test it directly. It was previously written in among those reads, where no test could reach it, and that is where the stack-size fault fixed in v0.1.60.0 was able to sit unnoticed. The rule itself is unchanged, including its preference for merging into an existing stack anywhere over taking an empty slot, which keeps stock together rather than spread across pages.

### Notes

- Offline suite: new case 125 covers the destination rule on its own - an item that stacks to one never merges onto another stack of itself and takes an empty slot instead, or nothing at all when the destination is full; a merge that exactly reaches the cap is allowed and one unit over is not; quality is part of the match; a mergeable stack in a later container still beats an earlier empty slot; an unreadable slot counts as empty and never as a merge target.

## v0.1.60.0 (2026-09-19)

### Fixed

- **Items that do not stack to 999 can reach their assigned retainer again.** When Category Routing had a stack to move and the destination already held another stack of the same item, the move worked out whether the two would fit together by assuming every item stacks to 999. Gear stacks to one, and plenty of other items stack to less than 999, so for those the game was asked to combine two stacks it can never combine: it declined, the stack stayed where it was, and the move was graded as refused. The destination is chosen the same way every time, so the next sweep picked the same impossible one, and so did every sweep after it - stock of such an item could never reach the retainer its category is assigned to. The item's real stack size is read from the game now, exactly as the listing path already read it.
- **A listing that landed is no longer reported as one that never confirmed.** Every listing is given fifteen seconds to appear on the retainer's board before it is retried once and then reported as failed. That countdown was started for all of a run's listings at the moment the run was planned, rather than when each listing was actually made - and listings are made one after another, each with its own waits. By the third or fourth listing the fifteen seconds had already elapsed before the board was read even once: the listing was sent a second time and then announced in chat, and logged as an error, as never confirmed, for stock that had listed correctly. Each listing now gets its full fifteen seconds from the moment it is made.
- **Nothing is listed onto a market board that could not be read.** When the retainer's market container had not finished loading, it was read as a board with twenty empty slots instead of as a board with no answer yet, and the plan handed those twenty imaginary slots to listings. The check that refuses to plan against a board that cannot be seen existed but had not been connected to the listing plan since v0.1.47.0; it is connected again, and a session that cannot read the board now lists nothing and says so.
- **The amount held back from vendoring is taken from the smallest stacks.** With more than one stack of the same item in the same place, the keep amount was applied to whichever stack happened to sit in the lower inventory slot, so a large stack in a low slot was kept whole while a small one further along was vendored entirely. The keep now falls on the smallest stacks and the largest ones vendor first, which is what the setting has always described. The quantity vendored is unchanged - only which stacks it is taken from.

### Notes

- The routing auto-fill no longer builds an entire movement plan and discards it to find items no routing rule covers; it asks that question directly. Two full planning passes ran per retainer visit before, of which only the second was ever used.
- Internal tidy-up with no effect in game: the category lookups the routing gate and the routing mover each built separately are now built once and shared, so the two cannot drift apart on which retainer owns a category; an unused listing-confirmation helper whose description promised a reconciliation pass that was never written has been removed.
- Offline suite: new case 122 pins that the direct uncovered-stock question and the full movement planner classify identically (marketable, excluded, non-marketable, retainer-side and crystals stock all put through both); new case 123 pins the vendoring keep order from both stack arrangements, including the quantity being unchanged and equal stacks breaking the tie on the lower slot.

## v0.1.59.0 (2026-09-17)

### Fixed

- **A hold can no longer land on a stack that was never moved.** The check that decides whether a transfer survived records its result against the inventory slot the stack left, but it does not run until the retainer's next session, and Auto-Market empties and refills inventory slots throughout a run. Where another stack of the same item at the same quality had been pulled into that slot in the meantime, the hold fell on it instead: two stacks that had never been moved sat in the inventory for a day, skipped on every run and reported as transfers the game had refused. An inventory slot Auto-Market has refilled itself now cancels the pending check that names it, the same way such a slot already releases a hold recorded there.
- **A deposit the retainer keeps in a different page slot is no longer read as a transfer the game refused.** A deposit was judged only on the exact page slot it was written to. After a session that empties dozens of slots around it, the game can hold the stack in another one - in one run all four deposits into a retainer were marked refused although not one of them had come back to the inventory. A deposit now counts as kept while the retainer holds the stack anywhere on its pages. This deliberately errs toward not holding: a retainer that already carries another stack of the same item reads as kept, which costs one re-planned move rather than a day-long hold on stock that is in the right place.
- **The existing hold list is discarded once on update.** Every entry in it was recorded under the rule above, so an entry can name the wrong stack, and the two cannot be told apart after the fact. Held stacks are planned again on the first Auto-Market run after the update.

### Notes

- The settled-placement rule, the 24-hour retry, the Quarantined moves list and its release buttons are unchanged, and no move path was added or widened.
- Offline-suite change: new case 120 pins that a pending check is cancelled when Auto-Market refills the slot its key names with the same item at the same quality, that a different item or a different quality in that slot leaves it alone, that a withdrawal's check is never cancelled by an inventory-slot refill, and the widened deposit verdict on both legs; new case 121 pins that a hold list written in the previous format is discarded whole while one written by this build still loads.

## v0.1.58.0 (2026-09-17)

### Fixed

- **Stock the value gate vendors at the retainer, or a listing moves onto the market board, is no longer recorded as a transfer the game refused.** A deposit is judged on the retainer's next session by whether its page slot still holds the stack. The vendoring leg runs at the end of that same session and sells stacks that were deposited into those pages seconds earlier, and a listing takes its stack out of a page the same way, so those page slots are legitimately empty by the time the check runs - and the inventory slots they came from were put on hold, with a warning and a chat line, for transfers that had in fact landed. In one run every stack the gate vendored was held this way. A page slot Auto-Market itself emptied on purpose is no longer evidence about the transfer that filled it.

### Added

- **Held stacks can be released from the Quarantined moves list.** Every row carries a retry button and the list carries one for all of them. A hold whose cause was momentary would otherwise sit out its full 24-hour retry window while the stack visibly stays put. Releasing removes the hold only - nothing is moved from the window - and the stack is planned again on the next Auto-Market run, with the result reported in the log the way a 24-hour retry is.

### Notes

- The settled-placement rule, the hold list the planner respects and the 24-hour retry are otherwise unchanged, and no move path was added or widened.
- Offline-suite change: new case 119 pins that the pending check for a page slot this run vendored or listed out of is cancelled, that the other queued checks are left alone, that a page slot nothing here emptied is still judged, and the guards for an unrelated slot, an unresolved destination and an empty queue.

## v0.1.57.0 (2026-09-17)

### Fixed

- **Auto-Market's stock routing no longer shuffles the same stacks out of the retainers and back every run.** A routing move was graded a second after it fired, while the client still showed the plugin's own view of it, so every move was recorded as successful. It was not: the game log of one run shows the second pass depositing into the exact page slots the first pass had filled fifty-five seconds earlier, and a run an hour later re-issuing all fifty of the previous run's withdrawals from the identical page slots. Nothing the mover moved was being kept, and because each run started from the same inventory it repeated the same work forever - stock leaving the inventory and being back in it on the next run. A move is now judged only once the retainer's session has closed and the game has sent that retainer's pages again, by re-reading the retainer side of the move: the page slot a deposit filled must still hold the stack, and the page slot a withdrawal emptied must not hold it again.
- **The item transfer itself is now sent the way the game's own inventory move sends it.** The move call had been made with its final argument left at the library default; it is passed the way the working item-move paths elsewhere in this plugin family pass it. If that turns out not to be why the transfers were dropped, the new check above catches it on the very next retainer session instead of hiding it for another release.
- **A move the game did not keep is held once and named, instead of being re-issued every run.** It goes into the same hold list the planner already respects, so the stack stops shuttling, appears in Auto-Market's Quarantined moves list with the time it was held, gets its one retry per 24-hour window, and is written out with its page slot and item in the log. A chat line reports it once per run.

### Notes

- The settled-placement rule is unchanged: a stack already on the retainer its category is assigned to is never taken out, and no move path was added or widened.
- Offline-suite change: new cases 117-118 pin the persistence verdict for both legs (including high quality as part of stack identity and an empty slot never reading as a match), that a rejected move is skipped by the next plan on both legs, and that its hold survives a ledger save and load.

## v0.1.56.0 (2026-09-17)

### Fixed

- **Auto-Market only holds back a stack when a move was actually refused, so marked stock stops piling up in the inventory.** The reconciliation ledger was recording every routing move that reported OK, not only the ones that failed to stick, and the planner skipped any stack matching one of those entries for the next half hour. Because the mover relays stock through the inventory, the same item legitimately lands back in a slot an earlier move emptied, which made those entries fire against work that was perfectly fine. One set of sweeps recorded 179 entries, graded all 179 as landed, and then skipped 96 stacks on them - the inventory simply stopped draining. Only a move graded still-in-place on the re-read now enters the ledger; a move that landed leaves no trace behind it.
- **A ledger saved by the previous build is discarded once on load.** Those files hold one entry per move that landed, and a landed move cannot be told from a refused one after the fact, so the file is dropped and rewritten rather than carried forward. Every stack it held re-plans on the next sweep. Older builds still read the newer file - they skip the marker line as malformed.
- **The routing log names every held stack instead of counting them.** A bare count read the same whether one stack was held or a hundred, which is how a quarantine covering most of the inventory stayed invisible in the log. Each skipped stack is now written out with its container slot and item alongside the note, on both the pull-out and the deposit leg.

### Notes

- Auto-Market's Quarantined moves list, the 24-hour expiry with one visible retry, and the settled-placement rule are unchanged. With the ledger narrowed to refused moves the list is expected to be empty on a healthy sweep.
- Offline-suite change: new cases 115-116 pin that a ledger file from the previous format is discarded whole while the current format still loads, and that the skip note names the held stack on both legs and is absent when nothing is held.

## v0.1.55.0 (2026-09-17)

### Fixed

- **Auto-Market no longer quarantines stock because of its own relaying, which was why marked items sat in the inventory sweep after sweep.** The reconciliation ledger identifies a stack by the slot it was moved out of, and the mover fills the first empty slot at the destination - so a deposit that frees an inventory slot, followed by a pull-out of the same item from another retainer, puts that item straight back into the slot the deposit had just emptied. The next sweep then read the deposit's own ledger entry as a stack still sitting in place, graded it a move the server had refused, and held it; because an entry whose stack is present is never pruned, that hold was permanent. The game log shows this accounting for nearly every entry in a fully quarantined ledger. A slot Auto-Market filled itself is no longer evidence of a refused move: every ledger entry naming such a slot is released whichever retainer session recorded it, and a source slot that reads occupied only because a later move in the same batch relayed the same item back into it is graded as landed. Both releases are named in the reconcile log line. Only a slot Auto-Market did not touch can now put a stack into quarantine.
- **A ledger saved by an earlier build is discarded once on load instead of carried forward.** Those entries were recorded while the plugin's own relaying still counted as a refused move, so a saved ledger mostly held stacks that were never stuck - and held them for good. The file now carries a format marker; a file without one is dropped and rewritten, every stack it held re-plans normally on the next sweep, and older builds still read the newer file (they skip the marker line as malformed).

### Notes

- Offline-suite change: new cases 112-114 pin slot matching across retainer sessions (including the separator anchor that keeps a longer container id from matching), the release of every session's entry for a refilled slot, and the ledger format marker - a file without it discarded, a marked file loaded, and the marker always written.

## v0.1.54.0 (2026-09-17)

### Notes

- Reissued the 0.1.53.0 release notes without source-file path lists in the changelog text. Quarantine expiry, the one visible retry, and the in-game Quarantined moves list are unchanged from 0.1.53.0.

## v0.1.53.0 (2026-09-17)

### Fixed

- **Auto-Market quarantine now expires with a visible retry, and the held stacks are listed in-game.** The reconciliation ledger previously held a stack forever once its move reported OK without sticking server-side, silently, with no re-attempt - so a fully quarantined inventory looked like Auto-Market had stopped moving stock. Ledger entries now drop 24 hours after the last move even when the stack is still in place, and the next sweep re-plans each held stack exactly once in the routing move plan line. A retry that reports OK yet still does not stick goes back into quarantine with a fresh stamp, bounding a permanently failing move to one retry per 24-hour window instead of one attempt every sweep. The reconcile log line now reports the retry outcome (how many 24-hour retries landed vs went back into quarantine), which is the remaining evidence on the moves-pass-locally-but-do-not-stick residual. The Auto-Market tab carries a Quarantined moves section naming every held stack with its retainer, slot, held-since stamp, and age, so this state is never silent again. The ledger file format is unchanged - the same key and last-move stamp lines load in older and newer builds alike.

### Notes

- Offline-suite change: new cases 109-111 pin the 24-hour expiry boundaries, the ledger-key parse round trip for both move legs, and malformed-key rejection for the quarantined-list data path.

## v0.1.52.0 (2026-09-17)

### Fixed

- **Auto-Market reconciliation ledger survives plugin reloads, so a reload no longer re-fires every quarantined move at once.** The game log proved the remaining churn: an earlier sweep moved a full relay of pull-outs with rc=0/OK grades, the in-memory ledger suppressed them on the next sweeps as designed, then a plugin reload wiped the ledger and the following sweep re-planned the identical pull-outs at identical slots - filling the bags to zero free slots mid-run. The ledger now persists to a text file beside the plugin config (same session-qualified keys with last-OK UTC stamps): it loads on startup with a one-line log count, saves on every record and every prune, and drops entries older than 24 hours on load so a stale slot-reuse key re-plans once instead of staying skipped forever. All file IO is best-effort - a missing or half-written file degrades to an empty ledger, never to a failed sweep.

### Notes

- Offline-suite change: new cases 106-108 pin the ledger round trip, the 24-hour max-age drop on load, and malformed-line tolerance with newest-duplicate-wins.

## v0.1.51.0 (2026-09-17)

### Fixed

- **Auto-Market reconciliation entries survive absence for 30 minutes, so a slow server rollback stops re-firing the move it just made.** The 0.1.50.0 log proved prune-on-absence racy: five pulls from retainer C (items 44933, 15926, 14068, 28132, 44877) verified empty seconds after firing, were pruned mid-run as landed, then sat back in the same retainer slots on the next sweep two minutes later and re-fired - joined by six pulls from retainer B the same way, 21 re-moves on a run already graded delivered. The ledger now stamps every OK with its UTC time and prunes an absent entry only after a 30-minute sticky window; entries for stacks still sitting in place are still never pruned, and genuinely new misplaced stock still routes once the window lapses.

### Notes

- Offline-suite change: new cases 103-105 pin the sticky-window boundaries (young-absent kept, old-absent pruned, present never pruned).

## v0.1.50.0 (2026-09-17)

### Fixed

- **Auto-Market reconciles routing moves after executing them, so a move the server silently refuses stops re-firing every sweep.** The 0.1.49.0 log proved the remaining loop: Retainer A planned the identical 16 pull-outs at identical slots twice, and retainer B 52 then 51 differing by one slot, with rc=0/OK executions in between - while every `routing session:` line read clean (live==plan-session, settled, zero guard skips). The 0.1.48.0 unsettled-session and 0.1.49.0 wrong-identity mechanisms did not occur; locally-OK moves simply do not stick server-side and no pass ever re-checks. Every move that reports OK is now recorded in a cross-sweep ledger and its source slot re-read once for the per-session `routing reconcile:` landed/stuck evidence; a stack back in the same slot on the next sweep is skipped on both legs instead of re-moved, and ledger entries leave as soon as a fresh snapshot no longer shows the stack (it landed or moved on), so genuinely new stock still routes.

### Notes

- Offline-suite change: new cases 99-102 pin the reconcile key format, pull-out and deposit skips with the `did not stick` note, and session qualification across shared page containers.

## v0.1.49.0 (2026-09-17)

### Fixed

- **Auto-Market stamps every routing move with its planning session, so the per-move retainer identity guard finally fires.** The 0.1.44.0 guard was built to refuse moves planned against the wrong retainer's pages, but the planner only ever stamped the plan - the ops it checked carried an empty session and the check always skipped, so a plan built while the session name was stale still fired blind. Every op now carries the planning session from the pure planner itself, and the executor refuses a move whose stamp no longer matches the live retainer (rc=-3, stock stays put). Retainer-name identity is also normalized (trimmed, still case-sensitive) across the mover, the routing gate, the settle check, and the auto-assign load count: rule names persisted from the RetainerList UI and the live name from RetainerManager are two different game sources for the same name, and a stray-whitespace mismatch re-pulled correctly-placed stock on every sweep.
- **Inventory-read audit: are any unsupported methods used to read retainer inventory?** Audited every retainer-inventory read in the plugin: all of them are session-scoped `InventoryManager.GetInventoryContainer` calls over RetainerPage1-7 / RetainerCrystals / RetainerMarket plus `RetainerManager.GetActiveRetainer` for the session name - the same calls the listing path and the vanilla sell UI use. No code path addresses another retainer's inventory; the client only ever exposes the open retainer's pages, so pulling from one retainer while another is open is always a plan built under the wrong session identity, never a cross-retainer read. No illegal method exists to remove.

### Notes

- Extended move logging: every routing plan line and every `MoveItemSlot` line now carries what moved, from/to whom, and which rule authorized it (`session`, `mapped`, `cat`), plus a per-session `routing session: live=... settled=...` identity line before planning - the next report of a move that should not have happened pins the authorizing rule from the log alone.
- Offline-suite change: case 83 now pins the op session stamp (previously pinned its absence); new cases 95-98 pin name normalization, padded-session planning, padded-rule eligibility, and normalized auto-assign load.

## v0.1.48.0 (2026-09-16)

### Fixed

- **Auto-Market no longer plans inventory moves for a retainer session that never finished loading.** The routing settle step proceeded to planning after its 6-second soft deadline even when the retainer pages were still swapping, and a plan built from the previous retainer's still-loaded pages pulled stock that was already on the correct retainer - then re-pulled it on every sweep. The per-move identity check could not catch this because it only compares the retainer name, which can already read as the new retainer while the pages are still the previous one's. A session that never settles now moves nothing: the stock stays put and the next sweep retries, while the pull and listing legs run unchanged. The final deposit lap follows the same gate, since depositing into a half-open session is the rollback source that re-fed the shuffle.

### Notes

- No offline-suite change: the skip is game-side session state; the pure planning functions behave as before. A skipped session is visible in the log as `routing: session ... never settled`.
- Reverses the 0.1.44.0 "the sweep never stops over this" trade-off for routing moves only: skipping moves for one session is not stopping the sweep, and moving from an unconfirmed view is how correctly-placed stock got re-moved.

## v0.1.47.0 (2026-09-16)

### Fixed

- **Auto-Market organizes retainer inventory even when the market boards are full.** The 0.1.46.0 board-budget skip stopped every inventory move on a full board, so with all boards full each sweep was a no-op and the assigned division never happened, so no inventory management took place at all. Pulling misplaced stock out of the open retainer and depositing assigned stock into its pages needs no free market slot, and a retainer holding every assigned item in its pages counts as satisfied whether or not the board has room to list it. Sweeps now pull, deposit, and run the final deposit lap regardless of board budget; the listing plan still lists only what the board has room for. The shuffle stays shut through the 0.1.44.0 settle-before-plan, per-move retainer identity, and once-per-run pull guards.

### Notes

- The Category Routing tooltip no longer claims an item in the wrong retainer needs a manual move first - the mover handles that leg every sweep.
- No offline-suite change: the pure planning functions never saw the board, so all existing cases pin the same behavior; the gate function keeps its cases 91-94 for the listing plan.

## v0.1.46.0 (2026-09-12)

### Fixed

- **Auto-Market no longer moves items between retainers when the open retainer's market board cannot accept a listing.** With all four boards full, every sweep planned and executed ~150 routing moves that produced no listing at all - "plan: no free market slots" on every session all day - and because a deposit into retainer pages can be rolled back while the retainer-switch window is still closing (the rc=0 success grade only verifies the local view, and the next sweep found the same stacks back at the same slots), the identical stock was pulled out and re-deposited on every sweep, so each run appeared to shuffle the same stacks back and forth. The mover now snapshots the open board before planning and, when there is no free slot beyond the configured reserve, skips every move for that session with one log line; stock stays exactly where it is until a slot actually frees, and the move that then runs ends in a real listing in the same session.

### Notes

- The final deposit lap follows the same gate: a retainer whose board is full receives no deposits this sweep - bags stock lists directly from the bags the session a slot frees, so nothing is stranded by skipping.
- An unreadable board snapshot (the retainer market container not loaded) fails closed - no moves - so a half-open session can never re-open the shuffle loop.
- Offline suite: cases 91-94 pin the gate - a full board is gated, one empty slot allows moves, the reserve eats the last empty exactly as the listing planner counts it, and unloaded or short snapshots fail closed.

## v0.1.45.0 (2026-09-12)

### Added

- **Category Routing now fills its own gaps: an uncovered category is auto-assigned to the least-loaded retainer, no manual rows.** A sweep that finds marked, marketable, non-excluded bags stock whose market-board category has no routing rule no longer stops at naming it - the category is assigned to the sweep-enabled retainer already carrying the fewest routed categories, the rule is saved, and the stock is deposited and listed in the same pass, exactly as if the row had existed all along.
- **A switch in the Category Routing settings turns the auto-fill off and returns to report-only.** The added row is an ordinary CategoryRetainerRule afterwards - reassign or clear it in the list like a hand-made row. New config key, on by default, no Version bump.

### Fixed

- **Routed stock can never again be stranded by an assignment the sweep cannot reach.** Auto-fill only ever picks a retainer the sweep actually visits: a rule pointed at a disabled or unknown retainer would block the category's stock on every visited retainer while no session ever deposits it - the exact invisible-stock failure category routing was built to end, strictly worse than uncovered.

### Notes

- The mover's 0.1.43.0 uncovered report is the probe: the auto-fill runs before the routing plan is built, so the same pass moves the stock the new rule just assigned.
- Offline suite: cases 84-90 pin the projection, least-loaded gap-fill, the deterministic tie-break, never-duplicating an existing row, no-candidates-means-nothing-added, off-candidate rules not disturbing the pick, and the end-to-end probe-assign-plan deposit.

## v0.1.44.0 (2026-09-12)

### Fixed

- **Auto-Market's item-moving now waits for a retainer's inventory to finish loading before moving anything, instead of firing on a fixed delay.** The mover planned its moves from whatever retainer pages happened to be loaded when the session started - right after the sweep clicks the next retainer, that is still the PREVIOUS retainer's pages. Moves fired against them appeared to succeed and were rolled back when the game swapped the real inventory in, so the same stacks were pulled out and re-deposited every pass, shifting retainer inventories around on every run. Every mover entry point (each retainer's session and the final deposit lap) now waits, up to 10 seconds, until the open retainer's name matches the session and all seven of its inventory pages are loaded and unchanged for a quarter second before planning a single move.
- **Every routing move now re-verifies which retainer is open at the moment it fires.** A move planned during one retainer's session is refused outright if a different retainer is active when it executes - the retainer-switch window where moves landed against the wrong pages - instead of firing and being rolled back.
- **A stack is never pulled out of a retainer more than once per sweep.** Even when a deposit is rolled back mid-switch and a stack reappears where it came from, later passes and the final lap leave it in place for that sweep - the cycle that shuffled the same ~150 stacks forever is broken by construction. The next sweep, with fresh state, retries normally.

### Notes

- When the settle window expires without the session stabilising (very slow load), the mover still plans from the live containers and every individual move remains protected by the per-move identity check - the sweep never stops over this.
- A stack skipped by the once-per-run guard says so in the log ("already pulled to bags once this run"), so a rolled-back deposit is visible instead of silent.
- Offline suite: cases 79-83 pin the guard - a pulled stack is never re-pulled, deposits are never blocked, skips are explained, the key format is pinned against a wrong-format control, and the session stamp defaults empty.

## v0.1.43.0 (2026-09-12)

### Fixed

- **An Auto-Market-enabled item in the bags whose market-board category has no Category Routing rule is now named instead of passed over in silence.** The mover only relocates stock whose category is assigned to a retainer, so an enabled, marketable, non-excluded bags stack with no matching rule was never moved and never mentioned - one sweep deposited 195 stacks with no other fault while one Heavy Metal Culverin (Machinist's Arms) sat in the bags, marked for Auto-Market, touched by nothing. Such stacks are still never moved (with no rule there is no destination, and the listing gate keeps them eligible on every retainer, fail-open as always), but the sweep now logs and announces them once by name so the missing rule is visible: "routing: N marked item(s) match no category rule (left in bags, still listed when a slot frees): ...".

### Notes

- The remedy for a reported item is one row in the Category Routing section: assign its category to a retainer and the next sweep deposits and lists it there like the rest of the routed stock.
- Offline suite: cases 75-78 pin the report - a marked, marketable, non-excluded bags stack with no category rule is reported and never moved; retainer-side unrouted stock, and excluded, unmarketable, or rule-disabled stacks, are not; and PlanDepositsOnly reports the same gap for the final lap.

## v0.1.42.0 (2026-09-12)

### Fixed

- **Routed stock pulled during a later retainer's session no longer strands in the bags until the next sweep.** The mover ran only inside each retainer's own Auto-Market session, but the sweep visits each retainer exactly once: stock pulled out of a later retainer (everything pulled during the last retainer's session, for instance) had no later session to deposit it, so it sat in the bags. The 2026-09-12 02:32 EDT sweep pulled 71 stacks and deposited only 16 while its closing line claimed "87 routed into place" - the count totalled raw moves, not items that reached their assigned retainer. The sweep now ends with a final deposit lap: after the last retainer's session, each retainer with assigned bags stock still waiting is reopened and runs the mover in deposit-only mode, so pulled stock reaches its home in the same sweep.

### Notes

- The lap is deposit-only by design: it never pulls, so it cannot strand anything itself. A retainer whose pages fill up is skipped with a log line, not an error - the stock deposits on a later sweep.
- The AutoRetainer-driven path is unchanged: AutoRetainer decides which retainer is last in its own cycle, and this plugin cannot append sessions to it.


## v0.1.41.0 (2026-09-12)

### Fixed

- **Category-routing moves now land in a real empty slot instead of swapping through one slot.** The 0.1.40.0 mover fired every move at destination slot 0 of the first destination container, treating it as a hint for the game to resolve. The slot is literal: when slot 0 held a different stack, the game swapped the two, so a run of pull-outs churned a single bag slot and pushed each earlier item back into the retainer, and a deposit could shove a retainer stack into the bags. The executor now resolves a concrete destination at execution time - an existing same-item stack that can absorb the whole move, else the first empty slot - and skips the move (with a log line) when neither exists.
- **A routing move now only counts as a success when its source slot is empty after the move.** 0.1.40.0 accepted "the source slot no longer holds this item", which a swap satisfies because the displaced stack sits there instead - so a chain of swaps graded itself as 45 successful moves. Anything still sitting in the source after the call is now a failure and the stack is left where it is.

### Notes

- Items that appeared to shuffle in place during a 0.1.40.0 run were swaps, not losses: every stack is still in a retainer or the bags, and the next sweep with this build re-routes them correctly.


## v0.1.40.0 (2026-09-12)

### Added

- **Category Routing now MOVES items between retainers, not just gates where they may list.** Since 0.1.37.0 a category assigned to a retainer could only be LISTED on that retainer - an enabled item sitting in a different retainer's inventory was silently skipped there and invisible during the assigned retainer's session, so routed stock in the wrong place never sold anywhere and never said why. During each retainer's Auto-Market session the new mover now pulls routed-elsewhere items out of that retainer's pages into the bags and deposits routed-to-it items from the bags into its pages, before the listing plan is built, so the division the routing rules describe physically happens.
- Every move is logged and counted: one INFO line per move (`routing move:` prefix), a per-session chat summary (`routing: moved N stack(s) as assigned`), and the run's closing line now carries `N routed into place`.

### Changed

- Movement is whole-stack only, by the game's own inventory-move call: `InventoryManager.MoveItemSlot` moves an entire stack (there is no quantity-split form of that call), so a keep floor that would leave part of a stack behind keeps the whole stack put instead.
- The mover never touches: items without an enabled Auto-Market entry, non-marketable items, items with the per-item "Skip routing" checkbox set, crystal/shard/cluster stacks (they move and stack through their own containers), and stacks whose rule's stock source excludes the destination side - each of these keeps exactly the behaviour it had in 0.1.39.0.
- Full bags stop the pull-out leg and full retainer pages stop the deposit leg for that session, each announced in the log; neither ever stops the sweep or the listing pass.

### Notes

- Ship testing channel only, pending in-game verification. What to look for: with categories assigned and routed stock sitting in the wrong place, the next Auto-Market sweep should log `routing move:` lines pulling those stacks into the bags, and the assigned retainer's session should deposit and list them; the closing line should count them as `routed into place`. A retainer whose pages are full keeps its stock until a later sweep - that is the designed stop, not a failure.
## v0.1.39.0 (2026-09-11)

### Fixed

- **The Category Routing list in the Auto-Market config window could grow tall enough to push the item table (prices, stack limits, and the other columns) off-screen or squeeze it down to almost nothing, once enough categories were represented on the Auto-Market list** - each category rendered as a full-height row in the same unscrolled column as the item table below it, with no height limit, unlike the search-results list just above it which already caps its own height.
- Category Routing now scrolls inside its own fixed-height box (capped around 200 pixels) no matter how many categories are on the list, so the item table below it always gets the rest of the window.

### Notes

- Ship testing channel only, pending in-game verification. What to look for: opening the Auto-Market tab with many categories routed should show Category Routing as a small scrollable box, with the item table (On / Item / Skip routing / Stack / Keep bags / Keep ret. / Max/ret. / Source / Fixed price columns) visible and usable below it, even at the window's minimum size.

## v0.1.38.0 (2026-09-10)

### Fixed

- **A retainer session that both vendored below-threshold items and pinched new listings could hang for 10 seconds and wipe the rest of the run's queued work, leaving the newly-listed items stranded at the 999,999,999 gil placeholder price.** ECommons' `TaskManager.Insert()` always pushes to the front of the task queue (last-in-first-out), so whichever of the pinch pass or the vendoring leg called `Insert()` LAST in the `PinchAfterMarket` step's code ended up running FIRST at runtime - the reverse of what the surrounding code comment assumed. Since 0.1.28.0 the vendoring leg's trigger was inserted after the pinch pass's own steps in source order, which put the vendoring leg first in the actual queue: it closed the retainer sell list on its way to the bell menu before the pinch pass's `OpenItemContextMenu` step ever got to read it. That step then retried against a closed sell list for its full 10-second time limit before the task manager gave up, logged "Clearing N remaining tasks because of timeout", and discarded the rest of the session - including the pinch rows for the items this run had just listed.
- The vendoring leg's trigger is now queued before the pinch pass's steps in source order, which places it correctly AFTER the pinch pass in the actual run-time queue: the pinch pass now always sees the sell list still open, and the vendoring leg closes it afterward exactly as intended.

### Notes

- Ship testing channel only, pending in-game verification. What to look for: a retainer that both vendors below-threshold items (Auto-Market value gate on) and lists new items to the market board in the same pass should show the pinch pre-flight's log line completing normally, followed by the vendoring leg, with no "Clearing N remaining tasks because of timeout" line and no listing left at the 999,999,999 gil placeholder afterward.
- Any listing stranded at the placeholder price from a session before this fix is not retroactively corrected; running Auto Pinch (or another Auto-Market pass) on that retainer will price it normally.
- Offline suite: case 61 (new) reproduces the exact `Insert()` call shape both orderings use and asserts the resulting queue order directly, plus a control proving the pre-fix source order really does put the vendoring leg first - so a future edit that silently reverts the call order trips a test instead of shipping broken again.

## v0.1.37.0 (2026-09-10)

### Added

- **Category routing: whole item categories can now be assigned to a specific retainer, and Auto-Market routes eligible items there when it lists them.** New "Category routing" section under the Auto-Market tab shows one row per market-board search category (Item.ItemSearchCategory - the market board "section" grouping, not the finer per-item UI category) currently represented on the Auto-Market list, each with a combo defaulting to "(any retainer)" plus every known retainer name.
- A new "Skip routing" checkbox sits next to each Auto-Market item's existing on/off toggle: it keeps that one item out of category routing while Auto-Market still sells it normally from wherever it already sits, on every retainer.
- The routing filter runs on the rule list handed to each retainer's plan, before a free market slot is claimed, so an item routed elsewhere never consumes another retainer's scarce slots; it reliably divides only items still sitting in bags when Auto-Market runs, not items already sitting in the wrong retainer's own inventory.
- Marketability is the same test the two-dot marker system already uses (`!item.IsUntradable && item.ItemSearchCategory.RowId != 0`): a non-marketable item is always eligible on every retainer regardless of any category mapping, and an item whose category could not be resolved from the Item sheet fails open the same way rather than being silently blocked from listing anywhere.

### Notes

- Not yet verified in game. What to look for when verifying: map a category to one retainer, confirm Auto-Market only lists that category's items there and leaves them untouched (not listed, not vendored) on every other enabled retainer; tick "Skip routing" on one mapped item and confirm it now lists normally everywhere.
- Scope limit worth knowing: this only divides new listings created from bag stock during an Auto-Market pass. An item of a routed category already sitting in the wrong retainer's own inventory is not moved by this feature and needs a manual transfer first.
- Offline suite: case 60 pins `CategoryRouter.EligibleForRetainer` and `CategoryRouter.FilterForRetainer` - empty `CategoryRetainerRules` restricts nothing (the required regression guard for every existing install), `ExcludeFromCategoryRouting=true` bypasses an active mapping, a non-marketable item is eligible on every retainer regardless of mapping, and a rule with no matching sheet entry (a sheet miss) fails open rather than being blocked.

## v0.1.36.0 (2026-09-10)

### Fixed

- **Retainer inventory dots showed the wrong color for many items, and the player's own bag dots disappeared entirely while a retainer's storage window was open.** The 0.1.34.0 retainer-dots feature assumed the retainer storage view reuses the player's own bag grid addon names ("InventoryGrid"/"InventoryGrid0"/"InventoryGrid1"); that assumption was wrong. While a retainer's inventory is open, the game keeps the player's own bag window open alongside it (so items can be dragged between them), and the retainer branch was scanning for and finding the PLAYER's own grid addon under those names - then painting the RETAINER's stock, sorted by the retainer's own item order, onto the PLAYER's bag cells. Whether a given cell's color happened to look right depended entirely on chance overlap between two unrelated inventories' item order - matching the report exactly: colors that did not track automarket status, some items marked and others not, and the player's own bag dots vanishing the moment a retainer's storage was open.
- The retainer storage grid is now correctly resolved by its own, distinct addon names ("RetainerGrid" for a normal retainer's tabbed storage view, "RetainerGrid0" through "RetainerGrid6" for an expanded retainer's simultaneous multi-page view) rather than the player's bag addon names, so there is no longer any name collision to resolve incorrectly.
- The player's own bag markers and the retainer's own markers now draw independently every frame instead of one standing down whenever the other is active, so opening a retainer's storage no longer hides the dots on the player's own bags.

### Notes

- Not yet verified in game. What to look for when verifying: open a retainer's storage with the player's own bag window visible alongside it - both windows should show correct, matching-colored dots (green for on the Auto-Market list, grey for marketable but not listed), and switching between retainer storage tabs should keep the retainer's dots on the right items without disturbing the player's own bag dots.
- Fail-closed throughout, unchanged from 0.1.34.0: an unreadable item order, an out-of-range page, or an unresolved retainer window draws nothing for that grid rather than guessing.
- Offline suite: case 58 (RetainerGridMap) rewritten to pin the corrected addon names, including a core-fix case asserting the player's own bag addon names ("InventoryGrid"/"InventoryGrid0"/"InventoryGrid1") are never bound as retainer grids, and cases for the expanded retainer view's fixed-name-identity binding across all seven possible storage pages.

## v0.1.35.0 (2026-09-10)

### Fixed

- **A retainer's new listing that took the game longer than 6 seconds to confirm was silently dropped: Auto-Market never retried it, never told the player, and the listing could be left sitting unlisted in the retainer's own inventory - never for sale and never accounted for.** The confirmation step waited a flat 6 seconds for the server to reflect a listing before giving up with nothing but a debug-level "took too long to execute" line; a retainer's own value-gate price check and its market listings share the same network path, so the first retainer of a sweep - the one still waiting on that price check - was the one most likely to starve. One confirmed case: three listings on the same retainer all missed the 6-second window while three concurrent price lookups were in flight, and one of those three items turned up almost two hours later still sitting unlisted in the source retainer's own inventory.
- Listing confirmation now waits up to 15 seconds and retries the listing once, at the 7.5-second mark, if it has not landed yet. A listing that still has not confirmed after the retry is reported loudly - an error in the log and, when chat messages are enabled, a chat line naming the item and slot - instead of disappearing without a trace.
- A retainer session whose task chain dies mid-run (a step timing out and the queue clearing itself) used to end completely silently - visible only as a debug line in the Dalamud log. It is now reported the same way any other Auto-Market failure is: an error in the log and, when chat messages are enabled, a chat line warning that retainers still queued for that AutoRetainer cycle may not have run.
- The closing "done" line now reports a listing that never confirmed as its own count, separate from "skipped (stock moved)" - the two are different failures with different causes, and folding one into the other would misname the reason.

### Notes

- Not yet verified in game. Grading recipe: replay the two sessions from the original report (2026-09-10 11:45 and 13:37 on ffxivdb `plugin_log_lines`, context `LazyMarketCompanion`) against a fresh sweep under similar Universalis contention - success is either no "took too long to execute" WRN for `Listed{N}`/`OpenItemContextMenu{N}` at all, or a chat/log line naming any listing that still could not be confirmed, and no more silent `AR session end (... timeout/abort)` lines with nothing else in the log or chat.
- This does not change what happens when the source stock itself changed since planning (`AutoMarketService.Execute` returning false, counted as `failures`/"skipped (stock moved)") - that is a different, already-handled case. It also does not change the vendor-leg stop-on-failure halt, which already announces itself in chat; that path is untouched.
- Offline suite: new case 59 pins `ListingConfirmation.Unconfirmed` (which planned ops never got the server's confirmation) and `ListingConfirmation.ShouldRetryNow` (fires exactly once, at or after the halfway deadline, never before and never twice); case 40 gains coverage for the new `unconfirmed` clause in the closing line.

## v0.1.34.0 (2026-09-10)

### Added

- **Auto-Market bag markers (green/grey dots) now draw while browsing a RETAINER's inventory too, showing which of the retainer's own items are on the Auto-Market list.** Until this version the feature stood down entirely the moment a retainer's inventory window opened, because the retainer view reuses the same grid addons as the player's own bags and painting player-bag data over them would have shown the wrong items. The two-state marker (green = on the Auto-Market list and enabled, grey = marketable but not listed) now reads the ACTIVE retainer's own storage pages instead, using the retainer window's own tab to identify which page is on screen and the game's own item order for that retainer to resolve each on-screen cell to the right stack.
- A retainer's inventory can span up to seven storage pages rather than the player's fixed four bags; the resolver takes the page count as a parameter so the same fail-closed slot-order logic serves both without duplicating it.

### Notes

- The retainer's inventory window is assumed to always show one storage page at a time (like the player's own tabbed bag view), never several pages at once side by side. If that assumption turns out to be wrong for some retainer size, the affected grid simply draws no dots rather than a wrong one.
- Fail-closed throughout, as in the player-bag version of this feature: an unreadable item order, an out-of-range page, or an unresolved retainer window draws nothing for that grid rather than guessing.
- Offline suite: new case 58 covers the retainer page resolver and the 7-page slot-order generalisation, including that a page index only valid for a retainer is still rejected on the player's own four-page bags.
- What to look for when verifying in game: open a retainer's inventory and look at its items - each marketable item should carry the same green/grey dot the player's own bags show, and switching between the retainer's storage tabs should keep the dots on the right items.

## v0.1.33.0 (2026-09-10)

### Fixed

- **Bag-marker dots are now placed on the slot the game is actually displaying, instead of on the slot of the same number in the underlying bag. Until this version an inventory whose display order differs from its storage order put dots on the wrong cells entirely - including on bag pages that were showing nothing at all, which placed dots in seemingly random locations.** The inventory window draws the four bag pages from the game's own item order, which is free to show any slot of any page at any position on screen; the markers assumed position N on screen was always slot N of that page's storage. When 60 stacks were packed into the first two pages on screen while storage held them as 35/15/7/3 across all four pages, the dots computed for the third and fourth pages were painted onto the third and fourth grids, which were empty.
- The marker overlay now reads the display order once per frame and resolves each grid cell to the bag page and slot behind it, so a sorted, condensed, or manually rearranged inventory marks the correct cells.

### Notes

- The 0.1.31.0 anchor fix is unchanged and was not the cause: every dot was already being drawn correctly inside its own cell - it was simply the wrong cell.
- Fail-closed, as elsewhere in this feature: if the display order cannot be read, or does not cover a whole page, that grid draws no dots at all rather than falling back to the old assumption. A missing dot is preferable to a dot on the wrong item.
- Verification (from the plugin logs / ffxivdb): each grid's one marker line now ends with `order=identity` or `order=sorted`, naming whether that page's display order matched its storage order; a grid whose order could not be read logs `no item order resolved`.

## v0.1.32.0 (2026-09-09)

### Added

- **The Auto-Market value gate can now see the retainer's own live listings: a below-threshold listing is pulled off the board and vendored in the same session (the pull pass).** Until now the vendoring leg only ever saw unlisted stock (`MarketGate.PotentialSellable` is stock-only), so an item listed at 1-4 gil sat on the board forever unless someone bought it. At the top of each retainer's plan build, every occupied market slot whose ENABLED rule's gate verdict is Vendor is pulled back into the retainer's own inventory - the game's own withdrawal call (`InventoryManager.MoveFromRetainerMarketToRetainerInventory`, verified against the live client structs), with a one-shot fallback to the player's own bags when every retainer page is full and the rule also sells from bags - and the unchanged snapshot/plan/vendor leg then vendors it like any other below-threshold stock.
- The gate's Universalis fetch now also asks about LISTED items under enabled rules (`MarketGate.GateFetchIds` gains a `market` parameter): a listed-only item had no sellable stock, so the stocked-only fetch never requested a quote for it - no quote meant uncertainty, uncertainty always lists, and the floor could never trigger on exactly the items that needed it.
- The closing "done" line and the plugin log now report a pulled count between skips and vendored, e.g. "done: 2 pulled, 2 vendored.".

### Notes

- The uncertainty polarity is untouched: a listing with no fresh, quality-matched price data NEVER pulls (it stays listed exactly as before), and vendoring still fires only on a confirmed, fresh price under the threshold. A pull failure leaves the listing on the board with a WARN line and the sweep continues; only running out of somewhere for a further stack to land ends the pull pass early for that retainer, and even that never stops the sweep.
- Behaviour change to know about: the floor now covers hand listings too - an item listed manually whose enabled rule prices it below the threshold will be pulled and vendored. Items under no enabled rule (or a disabled one), or a rule with "sell from retainer" off, are never touched.
- Verification (from the plugin logs / ffxivdb): one "[LMC] pulled RetainerMarket:..." line followed by its own "[LMC] vendored ..." line, and the done line's pulled count matching the vendored count for that session.

## v0.1.31.0 (2026-09-09)

### Fixed

- **Bag-marker dots now sit inside the top-right corner of the slot they mark: until this version the dot's center was placed 2.5 pixels above its own cell, so most of the circle hung outside it. In the expanded inventory the four bag grids are stacked, so a dot on a top-row slot visually landed on the bottom row of the grid above it (a different bag); in sparse bags the dot read as attached to whatever item sits in the cell above, which looked like dots on nearby or empty slots.**.
- The dot's drawn center is now computed from the cell's own screen position instead of the ImGui cursor position, so the dot lands on the marked cell whatever the window style state is.

### Notes

- The anchor arithmetic (center CornerInset px in from the cell's right edge and CornerInset px below its top edge, window one radius up-left of the center) lives in `AutoMarket/MarkerAnchor.cs`, a Dalamud-free file the offline suite compiles.
- Offline suite: new case 53 pins the anchor contract - the dot's center is inside the cell, the window is one radius up-left of it, the legacy top-right-corner anchor provably centers the dot above the cell, and a doubled cell rect keeps the circle inside - so the old anchor cannot silently return.
- What to look for when verifying in game: open the bag and look at the dots - each dot should sit inside the top-right corner of the item it marks, green for items on the Auto-Market list, grey for marketable items not on it.
## v0.1.30.0 (2026-09-09)

### Fixed

- The "every item is above the ... gil net threshold" line now also requires that nothing was held back for the no-vendor-price reason, so it can no longer claim a clean sweep on a run that held an item back.

### Notes

- The announce and the vendor plan now share one predicate (`ItemVendorPrice.Vendorable`), so they cannot drift apart again.
- Offline suite: new case 52 pins the split on the real 2026-09-08 22:25 fixture plus an all-priced control, and pins that `VendorPlanner.Plan`'s own guard still refuses an unpriced rule handed to it directly.
- What to look for when verifying from the logs: a sweep's "gate: vendoring N item(s)" line no longer names item 9, no "no Item-sheet price for 9" plan line follows it, and the closing "Auto-Market run done" vendored count equals the announced N.

## v0.1.29.0 (2026-09-09)

### Fixed

- **Bag-marker dots were still drawn over the "Key Items & Crystals" page of the expanded inventory window: the 0.1.24.0-0.1.28.0 root-node visibility gate cannot distinguish the pages, because a page switch never clears the hidden bag grids' root-node Visible flag at all.** Live disassembly of the game's AddonInventoryExpansion.SetTab shows a page switch flips child-addon control flags and unit bookkeeping bytes only; the four bag grids keep reporting their root node Visible while another page is displayed, so the gate admitted every grid and the dots landed on whatever occupied those screen positions. The marker gate now reads the page state directly: bag-grid dots draw only while the expanded parent window is live, ready, and on its Items page (its own TabIndex field, 0 = Items, 1 = "Key Items & Crystals"); any other page - or a parent that cannot be resolved while the grids are live - suppresses all bag-grid dots, and the root-node check stays only as a secondary guard.
- The normal tabbed-mode single-panel markers are unchanged: the page gate applies only to the four expanded E-grids, and the retainer-inventory stand-down is untouched.

### Notes

- Offline suite: new case 51 pins the page-gate contract - only a live-and-ready parent on tab 0 admits the bag grids; tab 1 ("Key Items & Crystals"), any out-of-range tab, and an unresolvable parent all suppress.
- What to look for when verifying from the logs: on the "Key Items & Crystals" page the markers log "[LMC] markers: expanded inventory not on the Items page - bag-grid markers suppressed" (once per session) and draw nothing; on the Items page the per-grid marker lines appear exactly as before.

## v0.1.28.0 (2026-09-08)

### Fixed

- **In a session that both lists and vendored, the retainer's new listings were never price-matched: they sat at the 999,999,999 gil placeholder until a later sweep happened to re-price them.** The vendoring leg's trigger was queued ahead of the session's remaining steps, so the leg ran before the pinch pass - and on its way to the bell menu it closes the retainer sell list, which the pinch needs open to find the rows the run just listed. The pinch that followed read a closed list ("the sell list could not be read at all") and left every new listing at the placeholder. On 2026-09-07 a retainer vendored five stacks and left two new listings unpriced (18:50), and another vendored one and left its new listing unpriced (21:06); every non-vendoring session priced its new listings correctly. The vendoring trigger is now inserted from the pinch step itself, AFTER the pinch pass has queued its rows: the pinch runs on the still-open sell list, then the leg closes the list itself and goes to the menu exactly as before.
- A session that vendored without listing anything is unchanged, and so is a session that listed without vendoring: the reorder only moves the trigger relative to the pinch pass, and both of those shapes never had a pinch to displace.

### Notes

- Offline suite: new case 50 pins the ordering contract (the pinch decision reports the vendor leg must wait for it, and the three pinch-scope decisions are unchanged by the reorder), so a future edit cannot silently put the leg back in front of the pinch.
- What to look for when verifying from the logs: a vendoring session now shows both its vendored stack lines AND a pinch that read the sell list ("pinch new-only: pricing N new listing(s)..." or "all N new listing(s) were opened on the expected row") - not the "sell list could not be read at all" pair the 2026-09-07 sessions printed.

## v0.1.27.0 (2026-09-08)

### Changed

- The Auto-Market closing line is now also written to the plugin log (Communicator.cs PrintSweepDone): it was chat-only, so the run summary - including how many stacks were vendored - never reached the harvested plugin logs and could not be checked from them after the fact. The log line carries the "[LMC] Auto-Market run" prefix and is written whenever the run listed, skipped, vendored, or failed at least one operation; a run that did nothing stays silent in both channels.

### Notes

- Chat output is unchanged: same line, same "Show Auto-Market messages" setting. Only the plugin log gains the twin line, which is what makes the vendored count checkable from plugin log history.

## v0.1.26.0 (2026-09-08)

### Fixed

- The Auto-Market done line now survives a session that vendored (MarketAutomation.cs CloseRetainerSellList): the vendoring leg closes the sell list on its way to the bell menu, so by the time the session's own close step ran the addon was already gone; the step treated the absent addon as not-yet-done, retried into its time limit, and the timeout discarded the session's remaining steps - including the closing line that reports how many stacks were vendored. Both vendoring sessions on 2026-09-07 (five stacks on one retainer, one on another) ended with no done line at all. An absent sell list now counts as closed.
- A false "the leg did not run" warning after a successful vendoring run (MarketAutomation.cs ClearState): the planned-op count was the one vendoring counter not reset between retainers, so every later retainer's closing line re-tested the first retainer's plan against its own zeroed counters and reported 0 of 5 planned stacks vendored for a run that vendored 5 of 5. The planned count and the plan itself are now cleared with the rest of the per-session state.

# Changelog

## v0.1.25.0 (2026-09-07)

### Fixed

- Closed the marker-gate bypass left by v0.1.24.0: the per-binding root-node visibility check ran only while the "InventoryExpansion" parent window resolved and was ready (AutoMarketMarkers.cs Draw), so a frame where that parent could not be resolved drew dots over every resolved grid with no visibility check - the same Key Items & Crystals bleed-through the gate was meant to stop. The check is now unconditional per resolved binding (AutoMarketMarkers.cs Draw gate), with no dependency on the parent unit resolving that frame.

### Notes

- No change to GridMap.cs, dot semantics, the padding fix, or the per-grid marker log line; this release only removes the conditional around the visibility check introduced in v0.1.24.0.

## v0.1.24.0 (2026-09-07)

### Fixed

- **Bag-marker dots bled through onto the "Key Items & Crystals" page of the 7.x inventory window: with that page open, dots for the player's four bags were drawn across the key-item and crystal slots.** The 7.x window owns every grid (all four bags plus the key-item/crystal grids) as CHILD addons, and switching pages only hides the hidden grids' root NODE - the hidden grid's addon itself stays alive, ready, and even reports IsVisible, so the marker pass still found it, still read the right container, and drew its dots at the stale node positions of a grid that was not on screen (which is exactly where the key-item page's cells now sit). Each resolved grid is now gated on its own RootNode's Visible flag (AtkResNode::IsVisible, the same per-node flag the game toggles per page) before any dot is drawn, so a dot only ever appears over a grid that is actually on screen this frame; the "Key Items & Crystals" page carries none, and every visible bag page is unchanged.

## v0.1.23.0 (2026-09-07)

### Fixed

- **A sweep that was about to vendor its first-ever below-threshold items stopped itself 181 ms into the retainer sell-list close: "the retainer bell menu is open but has no 'Entrust or withdraw items' entry".** The vendor leg's menu matcher compared the Addon sheet's TEMPLATE ("Entrust or withdraw items. (Slots filled: 0)") against the RENDERED menu entry with a whole-text StartsWith - and the bracketed number is a live count of the retainer's occupied market slots, so on a full board the entry reads "(Slots filled: 20)" and the comparison fails even though the menu is perfect. The leg now compares the stable prefix before any bracketed payload, so every board state matches.
- **That same failure carried a secondary crash: "Object reference not set to an instance of an object at ECommons.Automation.LegacyTaskManager.TaskManager.Tick", 3 ms after the stop.** The stop-on-failure path tore the whole task queue down from INSIDE the step the task manager was executing; the task manager's next line read its just-nulled current task for a completion log line and threw. The NRE was caught and the abort still landed, so the stop worked - but it logged a crash that was not one. The teardown now runs from the plugin's own per-frame watcher, one frame later, outside any task-manager iteration.
- **A first-tick "menu is up but has no entry" is now a WAIT, not a verdict.** The 15:06 stop fired 181 ms after the sell-list close was queued - mid menu transition, when the entrust menu may simply not be back yet. A mismatch now waits out a 2-second grace window before the verdict; only a mismatch that survives it stops the sweep, so the named stop line fires on a genuinely wrong menu, never 181 ms into a close.
- **The value gate's "no price data" announce was itself miscalibrated: on a fully sighted sweep it warned "no price data for ~230 of 257 item(s)" and the clean "every item is above the threshold" line was unreachable.** The sight count ran over the WHOLE enabled list; the gate's own 0.1.19.0 fetch asks only about items with stock to sell, and an item with nothing to sell can never be listed or vendored, so it is not blindness to have no price for it. The count (and both announce branches) now runs over the stocked set, the log line reports the stocked count explicitly, and no-stock rules can no longer make a good sweep print a warning.

### Notes

- The gate's uncertainty polarity is untouched: no price data still LISTS (never vendors), vendoring still fires only on a confirmed, fresh, quality-matched price, and a missing-entrust menu that survives the grace window still stops the sweep on purpose with the same named reason.
- Offline suite: new case 49 pins the menu matcher (rendered full-board/empty-board/bare-sheet text against the template, with wrong-menu and empty-sheet controls), the 2 s grace window constant, the unchanged decision table, and the stocked-set sight count (fully sighted reads Unpriceable 0, null quotes still read fully blind, partial blindness still named, and the old whole-list shape is pinned as the no-stock-map control).

## v0.1.22.0 (2026-09-07)

### Fixed

- **Bag-marker dots could land on empty slots: each dot window kept the default ImGui window padding, shifting every dot a full padding-size off its own cell corner onto the neighbour cell.** Each dot is its own borderless overlay window positioned at its cell corner, and unlike the retainer-button overlay (MarketAutomation.cs ImGuiSetup) the marker windows never zeroed WindowPadding/WindowBorderSize, so the drawn circle started down-right of the intended corner - on the neighbouring cell, which in a half-empty bag is an empty slot. The marker windows now pin both to zero around every dot, so each dot lands inside its own cell corner.

## v0.1.21.0 (2026-09-07)

### Changed

- **Bag markers now cover EVERY marketable item, not just Auto-Market list items - two-dot system.** A marketable stack with no dot meant "this cannot go on the board", but most stacks in a bag CAN be put on the market board, so most of the bag showed nothing and the feature read as broken. Now every stack in the player's four bags carries exactly one of: a GREEN dot (this stack is on the Auto-Market list, enabled - the meaning from 0.1.17.0, unchanged), a GREY dot (this stack can go on the market board but is not on the Auto-Market list), or no dot at all (the item cannot be listed ever - untradable or no board category). Grey is derived from the same marketability test the inventory right-click menu uses (`!item.IsUntradable && item.ItemSearchCategory.RowId != 0`); an on-list stack stays green even if the item sheet calls it untradable, so a config-entry bug is shown rather than hidden. An entry that is on the list but DISABLED reads as not-on-the-list: grey when the item is marketable, no dot when it is not. The summary line now reports both colours, e.g. "3 on-list (green) + 27 marketable not listed (grey) of 35 stacks on InventoryGrid0E (Inventory1)". The marker still draws only on the player's four bags, never on a retainer's inventory view.

## v0.1.20.0 (2026-09-07)

### Fixed

- **Release-notes correction, no plugin code changed from 0.1.19.0 - the offline test count in the 0.1.19.0 notes said 372; the shipped suite measures 366 PASS / 0 FAIL.** These notes are what the in-game update popup shows, so the number is corrected and the build republished under a new version number (never a same-version zip overwrite - clients cache by version). The fix itself is unchanged: the value gate no longer goes silently blind (0.1.19.0).
- The offline test file itself also failed to compile as shipped in 0.1.19.0 - two fixture mistakes in the new blind-gate case (a one-unit stack read as nothing-to-sell with partial listings off, and a sighted-run expectation that ignored the fixture's own two no-stock rules) plus a lowercase helper call. The case now compiles and passes: the suite measures 366 PASS / 0 FAIL with all ten blind-gate checks green, including the controls (a stale quote does not count as judged; a fresh quote without a listing of the needed quality does not judge an HQ rule).

## v0.1.19.0 (2026-09-07)

### Fixed

- **The Auto-Market value gate could run BLIND and say nothing about it - below-threshold items were listed at the market price (the 1-gil listings) while the gate announced "every item is above the 100 gil net threshold".** On 2026-09-07 the gate's single Universalis request (which carried every enabled list id - 243 of them) timed out at the gateway on 9 of 10 sweeps; the wait step expired, the plan was built with no price data, and under the gate's uncertainty rule every item LISTED. The same blind run printed the fully-checked announce, so nothing anywhere said the threshold had not actually been judged. Items the gate had itself priced under the threshold hours earlier (item 19990 at ~79 gil net, 12593 at ~23) were listed and sold at 1 gil. The gate now asks only about items that have stock to sell (243 ids down to the ~25 stocked ones), asks in chunks of 50 so one dead request cannot blind the whole gate, waits up to 25 s instead of 10 s, and - when items went unchecked - says so: "value gate: no price data for N of M item(s); they will list unchecked - vendoring still only fires on a confirmed price".
- **A timed-out gate request died in total silence - the designed warning line could never fire.** The HTTP client's own timeout throws a cancellation-shaped exception, which the old lookup code caught with a bare "cancelled - return" arm that also matched it: no warning was logged, the wait step was never told the fetch had failed, and it burned its full limit polling a dead request. The cancel arm now only matches a genuine cancel (a new lookup superseding this one, or the sweep aborting); a timeout is logged as the lookup failure it is and completes the wait with no data - a declared blind gate, never a silent one.

### Notes

- Vendoring still only fires on a confirmed, fresh, quality-matched price - a blind or partially blind gate lists unchecked items exactly as before, by design (uncertainty lists, never vendors). What changed is that the run now SAYS which items were unchecked, and the fetch is small enough to actually land on days Universalis is struggling.
- Offline test suite at 372 checks including the new case. The new case pins the blind-gate facts: the fetch list is stocked-only (and agrees with the verdict's own sellable arithmetic, including partial-stack flooring), and the sight count distinguishes a fully-judged run (old announce wording kept) from a partially or fully blind one (the new no-data line). Control cases: a stale quote does not count as judged, and a fresh quote without a listing of the needed quality does not judge an HQ rule.
## v0.1.18.0 (2026-09-07)

### Fixed

- **Auto-Market bag markers drew over the wrong bag page: dots could land on gear and furnishings that are not on the Auto-Market list while actual Auto-Market items got none.** The markers paired each bag-grid window with an inventory container using a fixed table that was wrong in both display modes: in the expanded (armoire-style) view each expanded grid page was treated as a different bag page than the one it shows, and in the normal tabbed view the single panel was treated as four fixed pages when it actually shows whichever page the inventory tab is on. The pairing now lives in `AutoMarket/GridMap.cs` (new, offline-tested) and follows the display mode: expanded grids pair with their pages by name, the tabbed panel follows the parent Inventory window's selected tab, and a grid that cannot be resolved draws no dot at all rather than guessing. The markers summary line in the log now also names the container it marked (\"... on InventoryGrid0E (Inventory1)\") so the pairing is visible when verifying.

## v0.1.17.0 (2026-09-07)

### Added

- **Auto-Market markers in your bags: every stack that is on the Auto-Market list and enabled now wears a small green dot in the corner of its bag slot, so the list is visible at a glance without opening the settings.** HQ and NQ are marked separately (they are separate list entries), an item whose list tick is unticked gets no dot because it would not be listed, and a fully listed item keeps its dot while it is on the list. The markers follow the game's own bag windows, stand down while you are browsing a retainer's inventory (there the grids show the retainer's items, not yours), and can be switched off with "Show Auto-Market markers in bags" on the Auto-Market tab. The dot colour is fixed green for now; tell me if it fights your HUD.
## v0.1.16.3 (2026-09-07)

### Fixed

- **Auto-Market stalled for two minutes on the first retainer with new items to list before it listed anything - the sweep looked hung, with the cancel button still showing as if work were in progress, while nothing happened.** The 0.1.16.2 session-end vendoring trigger was inserted on every retainer session, and when the value gate held no vendor items (the common case: everything above the threshold) it answered the task manager "not done" - which means RETRY - so the dead trigger re-ran every tick for its full 120-second time limit at the FRONT of the queue, ahead of the retainer's own listing steps, and only then got dropped ("Task VendorLeg took too long to execute"). Measured on the 2026-09-07 10:13 run: gate decision 10:13:02, first listing step 10:15:02 - exactly 120 s of dead air per listing retainer.
- A trigger with no vendoring plan now completes as a no-op: the task manager continues the queue immediately. Only a genuinely failed vendoring leg stops the sweep (stop-on-failure, unchanged from 0.1.15.2); this path emits no stop. The decision table is pinned Dalamud-free in `VendorMenuGate.NoPlanTriggerCompletes`.
- The duplicate trigger insert on the listing path is gone: the gated insert at the top of the plan builder already queues the trigger on both the listing and the nothing-to-list path, so the second, ungated insert was pure duplication and double-inserted the trigger on every listing retainer. A retainer whose gate holds no vendor items now inserts no trigger at all; the no-op return remains as the race guard.

## v0.1.16.2 (2026-09-07)

### Fixed

- **The vendoring leg fix, republished with corrected release notes - no plugin code changed from 0.1.16.1.** The 0.1.16.1 notes overclaimed the offline test count (they said 348; the shipped suite measures 334 PASS / 0 FAIL), and these notes are what the in-game popup shows, so the number was corrected and the testing build republished under a new version number.

### Notes

- What 0.1.16.1 fixed (details in its section below): the vendoring leg now WAITS for the retainer bell menu to come back instead of glancing at it once, and when the leg genuinely cannot run the sweep stops ON PURPOSE with a named reason in chat and log instead of dying in a "Clearing N remaining tasks because of timeout" abort.
## v0.1.16.1 (2026-09-07)

### Fixed

- **The vendoring leg's menu-open step glanced at the bell menu ONCE instead of waiting - and when its check failed, the whole retainer sweep died in a cascade of task timeouts.** On the 2026-09-07 01:45 run the plugin closed a retainer's sell list and looked for the bell menu 135 ms later, found it not yet rendered, and treated that as the final answer; the 10-second wait for the inventory panel then expired, the queued close step timed out after it, and the task manager aborted with "Clearing 53 remaining tasks because of timeout" - so the sweep never visited the remaining retainers.
- The menu-open step now WAITS: while the bell menu has not come back yet it retries until its own 10-second limit, like every other wait in the chain. A menu that is up but has not rendered its entries yet also waits instead of failing - "not yet" can never be treated as a verdict again.
- **When the vendoring leg genuinely cannot run, the sweep now stops ON PURPOSE, cleanly, instead of dying in a timeout cascade.** The leg logs one line naming the exact reason ("the retainer bell menu is open but has no 'Entrust or withdraw items' entry" / "the bell menu never reopened after the sell list closed"), says the same in chat, and then stops the whole sweep deliberately - no further retainer is touched, and AutoRetainer postprocess sessions are refused until the next manual start. A controlled halt with a human-readable reason, as chosen on the report card: an unexplained vendoring failure means an unjudged sale is still possible, so nothing else should happen until it is looked at. The old failure mode - a timeout abort wiping the queue with "Clearing N remaining tasks because of timeout" and no reason - cannot happen from this leg anymore.

### Notes

- When a sweep stops this way, the chat line reads "value gate: vendoring stopped the sweep - <reason>" and the log carries the same reason with "Stopping the sweep here on purpose (stop-on-failure)". Start the sweep again once the cause is clear - a bell menu that did not come back usually just needs the game window focused again.
- Offline test suite at 334 checks including the new cases. The new cases pin the menu-open decision table (including the negative control that a real menu with the entrust entry still clicks through) and the stop-on-failure wording, so neither can silently regress.

## v0.1.16.0 (2026-09-07)

### Changed
- **Auto Pinch now re-prices ONLY the listings AllaganMarket flags - its red (undercut) and yellow (stale pricing) marks on the retainer sell list - and never touches anything else.** Every full Auto Pinch pass reads AllaganMarket's own saved price data for the home world, and a row AllaganMarket does not flag - including items it has never checked - is skipped without opening a single window, even once. This replaces the Universalis-prediction rule set of 0.1.9.0-0.1.15.0: the pre-flight checkbox is now "Only re-price listings AllaganMarket has flagged" (still on by default; untick for the old walk-everything pass).
- Rows AllaganMarket DOES flag always walk, even when the price would come back unchanged - a yellow (stale) mark means "go re-check this", and the pass's own price window is what feeds AllaganMarket fresh data. The old gil/percent "skip when the price would move less than" thresholds, the "Only trust Universalis data newer than" freshness slider and the "Only skip when nobody else is undercutting you" mirror no longer take part in that decision. The pre-flight also no longer waits on Universalis before walking flagged rows, so passes start pricing immediately.

### Removed
- **The price memory from 0.1.13.0 is gone, on request.** The "Remember confirmed prices for (hours)" setting, the `AutoMarket/PinchBoardMemory.cs` store and its `LazyMarketCompanion.pinch-memory.json` file were a wrong turn: Auto Pinch now goes strictly by AllaganMarket's flags instead of remembering its own past verdicts. The stored keys and the old store file are simply left behind unread.

### Notes
- AllaganMarket has no IPC, so its verdicts are read from its saved price file (`pluginConfigs/AllaganMarket/MarketPriceCache.csv`, with its undercut and staleness settings from `AllaganMarket.json`), world-scoped to the home world exactly like its overlay. This is file coupling: if AllaganMarket changes its save format, this breaks silently. If AllaganMarket is not installed, or has no cached price for an item, that item reads as unflagged: a full Auto Pinch pass then walks nothing but placeholder-priced new listings. That is the point - unflagged means untouched - but it does make Auto Pinch depend on AllaganMarket being installed and having checked prices.
- The nine exact no-op listings from the 2026-09-06 21:22 report (Twilight Apple, Rock Salt, Cloudsail, HQ Adamantite, HQ Titanium Alloy, HQ Bronze Rings, Tiny Bronco, 2x Paissa Rug) will NOT be walked again until AllaganMarket itself flags them.
- Offline test suite now at 315 checks. The new ones replay the two measured sweeps through AllaganMarket's cache format (the 39-row night: 17 own-lowest skipped, 3 threshold-class rows that AllaganMarket flags red now walk; the 23-row night: the 9 no-ops never walk, not even once), pin the never-checked-never-walked polarity, the own-price never-red rule, world scoping, the quality comparison setting, and parse robustness against junk or missing data.
## v0.1.15.1 (2026-09-07)

### Fixed

- **The vendoring leg is silent-skipped on a retainer whose market board is FULL - the most common shape for it (the board fills with the items worth listing).** On a full board the Auto-Market plan has zero listings, and the 0.1.15.0 code ended the retainer session on that path BEFORE reaching the vendoring trigger, so the gate announced what it would vendor, listed nothing, vendored nothing, and printed no failure - "planned 1 op, executed 0, said nothing".
- The deeper defect under it: 0.1.15.0 defined the vendor-plan builder (`BuildVendoringSteps`) but never CALLED it - no code path anywhere invoked it, so no retainer ever had a vendor plan to run. The builder is now called on every Auto-Market retainer session, on the nothing-to-list path as well as the listing path, and the session-end trigger is queued on both.
- The trigger also moved: it was queued at the END of the whole sweep queue, after every remaining retainer and after the closing "done" line - the done line would have reported vendored counts before the leg ran. It is now inserted to run at the end of EACH retainer's own session, closing the sell list if that step has not run yet, so the vendored count in the closing line reflects the retainer it just visited.

### Notes

- What a full-board retainer does now: the gate prices the items, announces the vendoring, the plan records the stacks, and at the end of that retainer's session the plugin closes the sell list, opens the retainer inventory panel from the bell menu, sells the planned stacks, and closes the panel - all before the next retainer starts. If the leg cannot run (the bell menu never comes back), the closing line still says "0 of N planned stack(s) were vendored" - never silence.
- The offline test suite is now at 352 checks, up from 346. Case 41 pins the run shape: a full board (0 free slots) still yields a vendor op for held-back stock, the listing planner plans zero ops on it, the pinch scope for "listed nothing" stays "leave it alone", and the done line for a planned-but-unexecuted leg carries the failure clause.


## v0.1.14.0 (2026-09-07)

### Changed
- **"Price from recent sales when nothing is on the board" is now ON by default, for everyone.** The 0.1.8.0 fallback was opt-in and stayed unticked in existing configs, so empty-board listings kept ending at "no price to set, please set manually" while Universalis was up and answering - the exact case the fallback was built to answer (2026-09-07 testing note: that message should only ever appear when Universalis is effectively down). Existing settings are migrated automatically on first load: the tick box turns on unless it was already on, and can be unticked again in the Price Matching tab.

- The "no price to set" and "no board price found" chat messages now name WHY Universalis had no price - "newest sale is N day(s) old (limit 30)", "Universalis has no sale history for it", "the Universalis request failed", or "Universalis did not answer within 6 s" - instead of leaving "set it manually" with no reason attached. These are the only remaining paths to that message: stale or absent history, or Universalis itself failing.

### Notes
- What an empty board does now, end to end: the in-game Compare Prices path finds nothing, the plugin asks Universalis for the item's recent data-centre sales, and lists at the median of those sales when the newest is inside the 30-day freshness window - the behaviour ratified on the 0.1.8.0 decision card, now standard. The freshness guard still refuses to price off years-old data, and an item with no usable history at all still gets the message - with the reason in it.
## v0.1.15.0 (2026-09-07)

### Fixed

- **The value gate's "Have Retainer Sell Items" vendoring never ran: it skipped every stack on "retainer inventory panel not open", while chat had already announced the vendoring.** Two defects, both in the 0.1.12.0 build.
- The vendoring plan recorded WHICH stack to sell as the planner's own origin tag (bags = 0, retainer = 1) instead of the stack's real inventory id (RetainerPage1-7 = 10000+, Inventory1-4 = 0-3). The pre-call safety re-read then looked in the wrong container, found no matching stack, and every op aborted - the "slot 1:10" in the log was Inventory2, not the retainer page the item lived in. The ops now carry the real container id, the executor refuses any op outside the containers the retainer's sell action can address, and the log names containers ("RetainerPage1", "Inventory1") instead of bare numbers, so this class of defect can never hide behind "slot 1:10" again.
- The vendor call also needs the retainer inventory PANEL open (the window with the retainer's own bags), and the 0.1.12.0 build only ever opened the sell list - a different window - so even a correctly-addressed op would have been skipped. The leg now runs at the end of each retainer's Auto-Market session, after the sell list closes and the bell menu is back: it selects the menu's "Entrust or withdraw items." entry (the same path AutoRetainer uses for its own junk-selling), waits for the panel, sells the planned stacks, and closes the panel - all inside the same bell session, no extra walking.
- **The run now tells the truth about vendoring in chat.** The closing line reports failed vendoring ops ("done: 0 new listing(s), 7 vendoring op(s) failed (see log)") instead of only warning in the log, and a run that announced vendoring and then executed none of it says "0 of N planned stack(s) were vendored - the leg did not run" instead of going quiet.

### Notes

- What a below-threshold run does now, end to end: the gate prices the items, announces what it will vendor, lists the keepers, then - at the end of that retainer's session - opens the retainer inventory panel and feeds it the planned stacks one at a time, re-reading each slot immediately before the sell call exactly as before. Anything that moved since the plan aborts that one op and is reported in the closing line. The safety polarity is unchanged: uncertain data still LISTs, never vendors.
- The offline test suite is now at 346 checks, up from 344. The new ones pin the container-id fix (a retainer op must carry 10000+, a bag op 0-3, and the planner may never emit the origin-tag values), the container-name rendering, the executor's unknown-container refusal, and the done-line format including the new failure clause.

## v0.1.13.0 (2026-09-06)

### Added
- A remembered price for the listings the board data cannot answer. When Auto Pinch opens a listing and the price check confirms the price already on it, that verdict is now kept per item and quality for 12 hours (setting: "Remember confirmed prices for (hours, 0 = off)"). While the listing still carries exactly the confirmed price, later passes skip it without opening the price window again.
- This closes the long-tail gap: slow items nobody uploads to the crowd-sourced board used to be walked by every pass. Each is now walked once, its price confirmed by the very window the pass opened, and every later pass skips it for as long as nothing changes. The first pass still walks - the memory starts empty and is written from real confirmations, never guessed.

### Notes
- Every other rule is untouched: new listings at the placeholder price, real undercuts, threshold skips, the overlay mirror, and stale-data walks all behave exactly as before - the memory is only consulted where the board had no usable answer.
- When the price check produces a different price than the one remembered, the memory for that listing is dropped immediately, so a changed market re-prices on the next pass.

## v0.1.12.0 (2026-09-06)

### Changed
- **CORRECTION of a wrong claim in the 0.1.11.0 notes.** That release said the retainer has no vendor option and held below-threshold items back instead. **That was wrong.** In the retainer's sell-items menu, right-clicking an item offers "Have Retainer Sell Items" - the retainer sells the stack to a vendor at the vendor price, with no market fee, no market slot used, and zero travel. This release actually VENDORS the below-threshold items, as originally asked.
- With the value gate on and the request successful, an item whose total sellable value is at or under the threshold is now VENDORED at the retainer in the same Auto-Market session - the stock moves out of bags and retainer pages through the "Have Retainer Sell Items" action, gil arrives, and no market slot is touched.
- The per-item estimate uses the vendor price (the number the sell window autofills). The run's closing chat line now reads "done: N new listing(s), M vendored", and the gate's line names every vendored item.

### Fixed
- The record, not just the code: the 0.1.11.0 note above said the retainer bell has no vendor capability at all. The check that missed it was at the wrong depth: the vendor action is one right-click inside the sell-items menu this plugin already drives.

### Notes
- THE SAFETY RULE IS UNCHANGED IN DIRECTION ONLY: uncertain data still LISTs, never vendors. No Universalis data, data older than the freshness window, no listing of the wanted quality, or a failed request - the item lists as normal. Vendoring an item on a guess would be irreversible, so the gate NEVER calls the vendor leg without a fresh, definite price. Every one of those cases is pinned by case 37, a mirror of case 36's uncertainty battery for the vendor side.
- A slot is re-read immediately before the vendoring call and any mismatch (a different item, less stock, a moved slot) aborts that one op, so a plan built on stale information cannot vendor the wrong thing. Auto-Retainer drives the same game call for its own junk-selling, which is the production proof the leg works headlessly.
- Vendoring does not consume a market slot and pays no 5% fee, but it earns the vendor price, not the board price - usually far less. That is the value gate's own trade: at-or-under the threshold means the board was not better than the vendor number.
- No new settings and no defaults changed: the gate switch, the threshold and the freshness window are the same ones. Gate off or threshold 0 behaves exactly as 0.1.11.0.
- Offline test suite is now at 301 checks, up from 258. The new ones pin the vendor verdict polarity (priced + at/under threshold = VENDOR), the full uncertainty battery for the vendor leg (stale, no data, no listing, null quote, gate off, threshold 0 - every one must LIST, never vendor), the vendor estimate math, and the vendor planner (keeps honoured per origin, no split of a kept stack, unpriced items left alone, disabled origins contributing nothing).

 (2026-09-06)

### Added
- **Auto-Market can now decide which items are worth listing.** New setting in the Auto-Market tab: "Only list items worth more than [N] gil, net of fees". When it is on, Auto-Market checks every item on the list against current Universalis prices BEFORE anything is listed, and skips the ones whose total sellable value (current board price x everything it could sell of that item, after the market's 5% fee) is at or under the configured number. The setting ships OFF and the number ships at 0, so nothing changes until it is turned on.
- A held-back item is NOT sold, vendored or destroyed. It stays exactly where it was - inventory or the retainer inventory - and the closing chat line of the run says how many were held back. If that is ever unwanted, the items are still exactly where they were.
- Why it holds instead of selling to a vendor: the original request was for below-threshold items to be vendored at the retainer. Checked in the game's own data: the retainer bell menu has no vendor option at all - a retainer sells on the market board and that is all it does - and every shop in the game that buys items is an NPC that must be walked to. So at the retainer, holding an item is the only safe thing this plugin can do with it; selling it for vendor pennies somewhere else would mean walking, which was explicitly out of scope.
- **A listing order for when the retainer's market is nearly full.** New dropdown in the Auto-Market tab: when there are not enough free market slots for everything on the list, "Fastest selling first" (the default) sends one Universalis request, ranks the items by how many of that item's quality actually sell per day, and gives the scarce slots to what moves. "Cheapest first" and "Most expensive first" rank by current board price from the same request, and "List order" is how it worked before.
- Items Universalis has no fresh data for keep their list position and sort last, and a failed request changes nothing: everything lists, in list order, exactly as before.

### Notes
- THE SAFETY RULE, because it decides everything: uncertain data always LISTs, never holds. No Universalis data for an item, data older than the freshness window (6 hours by default, same idea as the Auto Pinch pre-flight), no listing of the right quality on the board, or the request failing - in every one of those cases the item is listed as normal. Holding an item on a guess would be the irreversible side; listing an item the gate should have held only costs a market slot until it sells.
- The value check and the listing order share one Universalis request per retainer, fired before the plan is built, so an item the gate holds back cannot take a market slot another item could have used.
- The gate asks the same board the price matching uses - the home world unless "Use Universalis data center prices" is on.
- Universalis' per-item "sales per day" numbers only come back when the request also asks for recent sales; the gate's request does (the Auto Pinch pre-flight request is unchanged, byte for byte).
- New settings are new fields with defaults, so existing settings are untouched and there is nothing to re-tick after updating.
- Offline test suite is now at 258 checks, up from 221. The new case pins the gate math (the 5% fee, net-at-the-threshold holds, one gil above lists), the sort fixture (cheapest/fastest/dearest each reorder the same four items, ties and unknowns keep list order), the scarce-slot integration (with 2 free slots, fastest-first gives both to the fast item AND a control proves list order gave them to the first item), the per-quality velocity split, and the full uncertainty battery: stale, no timestamp, no data, no listing of the quality, null quote, gate off, threshold 0 - every one must LIST.

## v0.1.10.0 (2026-09-06)

### Fixed
- Auto Pinch's "skip listings that do not need pricing" check was asking the wrong market board. It asked about the whole data centre while prices actually come from the in-game Compare Prices window, which is the home world - so the price it predicted almost never matched the price on the listing and it walked nearly every row anyway.
- It now asks whatever board the price matching uses: the home world normally, or the data centre if "Use Universalis data center prices" is turned on. Replayed over 80 live listings, this alone takes the skip count from 17 to 66.

### Added
- New setting "Only skip when nobody else is undercutting you", on by default, at the bottom of the Price Matching tab. It makes Auto Pinch judge a listing the same way the green/yellow/red overlay does: the player's own retainers' listings are ignored when working out the price to beat, and a row nobody else has undercut is left alone.
- That covers two cases the scope fix alone does not: a listing whose only cheaper competition is another of the player's own retainers, and a listing nobody is undercutting at all.
- The setting does nothing while "Undercut my own retainers" is on. That setting means the player's own listings are treated as competition, so ignoring them would make Auto Pinch skip a row it should have re-priced.

### Notes
- Every uncertainty still walks the row, exactly as before: no Universalis data, data older than the freshness window, an unreadable row, a failed or slow request, and a brand-new listing still at the placeholder price is never skipped under any circumstances.
- The "Market Board Price Check Delay" and "Market Board Keep Open Time" settings remain the biggest single lever on how long a sweep takes. They have not been touched.
- The log line to look for is "pinch pre-flight: walking N of M row(s)", and it now names not-undercut skips separately.

## v0.1.9.0 (2026-09-06)

### Added
- Auto Pinch can now skip listings that do not need pricing. Before it opens a single listing it asks Universalis about every item on the retainer in one request, works out what price this plugin would set, and walks past the rows where that price is the price the listing already has.
- Measured on the 2026-09-06 11:26-11:36 sweep: of the 39 existing listings it re-priced, 17 came out at exactly the price they already had and 3 moved by a rounding error (243 to 242, 400 to 399, 30,971 to 30,951). That is 20 of 39 rows, about 3 minutes of a 9.5-minute sweep, spent writing numbers back unchanged.
- The reason those 17 are no-ops is not a bug: the player is already the cheapest on the data centre for those items and "Match Self" is off, so the matched price IS the player's own price. That is exactly the condition this checks for.
- A "not worth it" threshold, shipping at 1%: a listing whose price would move by less than 1% of what it is priced at is left alone. That covers all three of the rounding-error moves above. There is also a gil threshold, shipping at 0 (off), for an absolute floor instead.
- Four new settings at the bottom of the Price Matching tab: the on/off switch (on), how fresh Universalis data has to be before it is trusted (6 hours), the gil threshold (0 = off) and the percentage threshold (1%). Nothing needs re-ticking after the update - existing settings are untouched.

### Notes
- THE HONEST CATCH, because it decides whether to enable this: prices do NOT come from Universalis. "Use Universalis data center prices" is off in the measured config, so the real price comes from the in-game Compare Prices window. This pre-flight uses Universalis regardless, because it has to judge 20 items before opening any of them. So it PREDICTS what the pricing pass would do, and it can be wrong when Universalis and the in-game board disagree.
- The specific risk in one sentence: someone undercuts, nobody has uploaded that to Universalis yet, so it still reads as "cheapest", and that listing sits at its old price until the next sweep.
- Everything uncertain walks the row rather than skipping it, deliberately: no Universalis data, data older than the freshness window, an unreadable row, a request that fails or times out, or the whole request coming back empty. A needless walk costs about ten seconds; a wrong skip can cost a sale.
- A new listing still at the 999,999,999 gil placeholder is never skipped under any circumstances, whatever the board says. That rule is checked first, before anything else is even looked at.
- The pre-flight only applies to the full-row pinch passes - the Auto Pinch button, the Auto Pinch sweep, and "Pinch everything after listing". The "price only what I just listed" pass from 0.1.6.0 is untouched.
- One log line per pass says what it did, e.g. "pinch pre-flight: walking 19 of 39 row(s); skipped 17 already at the right price, 3 under the threshold" - so the skip decisions can be checked directly rather than taken on trust.
- SAID AGAIN BECAUSE IT MATTERS MORE THAN THIS FEATURE: the measured "Market Board Price Check Delay" is 5,069 ms and "Market Board Keep Open Time" is 5,041 ms, against defaults of 3,000 and 1,000. Those two ARE the 10.5 seconds per row. Halving them would save more time than this whole feature does. Both remain untouched.
- The price formula moved into one place so the pre-flight's prediction and the pricing pass cannot drift apart. If they ever differed, the pre-flight would skip rows the pass would really have re-priced, which is the one failure mode worth caring about here.
- No settings were changed, so there is nothing to migrate. The four new ones are new fields with defaults, which existing configs pick up as-is.
- Offline test suite is now at 221 checks, up from 171. The new ones replay the 39-row sweep and assert exactly 17 already-right skips, exactly 3 threshold skips and 19 rows still walked - plus a control that the old behaviour walked all 39, a check that the shared price formula matches the pre-0.1.9.0 one over 320 inputs, and cases proving stale data, missing data, an HQ row, and a placeholder listing all still get walked.

## v0.1.8.0 (2026-09-06)

### Added
- **Price from recent sales when nothing is on the board.** New tick box in the Price Matching tab, off until enabled. When a price check finds NOTHING listed on the data centre, the listing is priced at the **median of the recent data-centre sales** from Universalis instead of being abandoned at the 999,999,999 gil placeholder with "no board price found".
- **A freshness guard, set to 30 days.** If the newest sale is older than that, no price is invented: the listing keeps the placeholder price and the same chat message appears as before. Some items last sold years ago - one measured item's newest data-centre sale is from June 2022 - and pricing off that is a guess, not a price. The window is editable under the tick box (1-365 days).

### Changed
- Universalis requests now ask for recent sales (`entries`) as well as live listings, but **only while the new tick box is on**. From 0.1.0.0 to 0.1.7.0 every request said `entries=0`, which is why Universalis' own average and sale-velocity numbers always came back as 0. The sales ride along in the same request as the listings, so an empty board still costs one call, not two.

### Notes
- **Nothing changes until it is ticked.** The setting ships off, the request shape is byte-for-byte what it was while it is off, and an item with a live board is priced exactly as before - matching the cheapest listing, as always.
- **The median, not the average.** Universalis' `averagePrice` is skewed by outliers: measured on item 16644 (empty board, 2026-09-06) it reported 1,824,207 gil, while the median of the same 10 sales was 53,550. The average is not usable as a listing price, so it is not used.
- **The undercut/match setting is not applied to a history price.** There is no competing listing to undercut, and the median already is what the item has been clearing at. Per-item minimum/maximum price limits DO still apply, and they remain the safety net here - the max-cut percentage guard has never applied to a brand-new listing.
- An item with an empty board *and* no sale history at all (they exist) is still left at the placeholder. Nothing can price those.
- If Universalis does not answer within 6 seconds the listing is left unpriced and the sweep carries on, rather than stalling the run.
- Offline test suite is now at 169 checks, up from 147. The 22 new ones replay real Universalis data pulled on 2026-09-06: item 16644 must price at 53,550, item 30037 (2022 sales) must be refused, an item with no history must be distinguished from a stale one, the 30-day boundary is asserted from both sides, HQ pricing must ignore NQ sales, and a control asserts the number really is the median and not the newest/cheapest/mean sale.

## v0.1.7.0 (2026-09-05)

### Fixed
- Auto Market no longer re-prices a retainer it did not put anything up on. If a retainer's market board is already full there is nothing to list, and until now that made the plugin fall through to re-pricing all 20 of that retainer's existing listings - the exact behaviour reported for removal, on the retainers where it had done no work at all.
- This was never a new bug: it is how "Auto Market" behaved from the very first release, when the button meant "list, then Auto Pinch everything". The three previous fixes all lived in the code that prices new listings, and a retainer with nothing to list never got that far.
- On a retainer where nothing was listed, the log now says so ("nothing was listed on this retainer, leaving its listings alone") instead of silently starting a 20-row re-pricing pass.

### Notes
- Nothing is lost: re-pricing an entire retainer is still available two ways, and both are deliberate actions - the Auto Pinch button, and the "Pinch everything after listing" setting in the Auto Market tab.
- The "Pinch everything after listing" setting is unchanged and still means exactly what it says, including on a retainer that had nothing to list.
- Both Auto Market button tooltips were still promising the old behaviour ("Auto-Market then Auto Pinch every enabled retainer") and now describe what actually happens.
- No settings changed, so there is nothing to migrate and nothing to re-tick after updating.
- Offline test suite is now at 147 checks, up from 137. The new ones replay the 4-retainer sweep (3 listings, full, 1 listing, full) and assert that 2 retainers price only their new listings, 2 price nothing, and none re-price everything - plus a control that the old condition really did re-pass exactly the 2 full ones, and a control that "Pinch everything after listing" still re-prices the lot.

## v0.1.6.0 (2026-09-05)

### Fixed
- Auto Market was STILL re-pricing the whole retainer, even after 0.1.5.0. It now picks its listings as requested: it reads back what every one of the retainer's 20 listings is currently priced at, and the ones it just created are the ones still sitting at the 999,999,999 gil placeholder. That comes from the game's own retainer data, so it does not care what order the sell list is in, whether a row is scrolled off screen, or how an item's name is spelled.
- A listing priced by hand is never at the placeholder price, so it is now impossible for this pass to re-price one. That is a stronger promise than the name-matching it replaces, because it is a number the game gives us rather than text read off a label.
- The specific failure on 2026-09-05 at 20:37: one new listing went into market slot 10, the plugin found its row correctly, and then threw the whole thing away and re-priced all 20 anyway - because an unrelated row further up the list disagreed with itself. Rows not being priced can no longer cancel the ones that are.
- That unrelated row disagreed because the plugin misread it. Its item was "Snow Cotton Ushanka of Scouting", the sell list clipped the name to fit the column, and the leftover text was read as a completely different real item called "Snow Cotton". Item names are now only accepted when nothing else fits the text just as well - a clipped name reads as "cannot tell", never as the wrong item.
- A listing that already carries a real price is left alone instead of being re-priced, and if every listing this run created is already priced the pass now simply finishes rather than falling back to re-pricing everything.

### Notes
- If a listing happens to be sitting at 999,999,999 gil and this run did not create it, it is deliberately left untouched and mentioned in the log. Being at the placeholder price is not on its own permission to re-price something.
- The safety checks from 0.1.3.0 all still run, and the per-listing confirmation just before any price is written is unchanged - it has never once let a wrong listing through.
- The "If a new listing can't be found" setting added in 0.1.5.0 is unchanged and still defaults to re-pricing everything. It now applies to a much narrower set of situations, and on a normal run it should never come up at all.
- Offline test suite is now at 137 checks, up from 93. The new ones replay the 20:37 failure with the real item ids from the log and assert both halves: that the old logic vetoed it and that the new logic prices only the one new listing. There is also a check that a placeholder-priced listing this run did not create is never selected.
## v0.1.5.0 (2026-09-05)

### Fixed
- Auto Market was still re-pricing the entire retainer on every run. 0.1.3.0 was supposed to price only the listings it had just created, but it worked out which row of the sell list to click by ASSUMING the list is shown in the same order as the retainer's 20 market slots. On the measured client it is not, and it never was: on all four Auto-Market runs on 2026-09-05 the row it picked held something else entirely (an Ice Crystal, a Heavens' Eye Materia VII, a Zormor Stone Lantern, a Table Orchestrion, a Liquid Glass). The safety check caught it every time - which is why no listing was ever mis-priced - but the safety net was "re-price everything", so what was actually observed was the old behaviour with extra waiting.
- Auto Market now FINDS its new listings by reading the sell list instead of assuming its order, so it stops re-pricing the whole retainer. Each row of the open list is asked which market slot it is showing, and the listings created this run are matched to those rows exactly - so the order of the sell list, and whether it is sorted at all, no longer matters.
- If two listings are the same item, the new one is identified by its asking price: a listing still sitting at the 999,999,999 gil placeholder is by definition one this run just created.

### Added
- New setting, "If a new listing can't be found", under Auto Market (only shown when "Pinch everything after listing" is off). It decides what happens in the case that should now never arise. "Re-price every listing" is what the plugin has always done and stays the default, so this update changes nothing on its own; "Leave it at the placeholder and tell me" touches nothing and says so in chat, at the cost of a listing that will not sell until it is priced; "Re-price only my Auto-Market items" re-prices just the listings whose item is on the Auto-Market list, so a listing made by hand is never touched.

### Notes
- All three of 0.1.3.0's safety checks are unchanged and still run - they are the reason no listing has ever been re-priced by mistake. The only thing that changed is where the row comes from: read from the game, not worked out from the slot.
- The sell list only draws about half its rows at a time, so identifying rows by NAME alone cannot see the ones scrolled off screen. That is why the slot each row reports is the primary reading and the name is a cross-check; a row that reports a slot but names a different item than the game has in that slot causes the whole batch to be refused rather than half-applied.
- Harness now at 93 checks, including a replay of all five failed row identifications from 2026-09-05: each one asserts that the old order-based guess picks the wrong row AND that reading the rows picks the right one.
## v0.1.4.0 (2026-09-05)

### Added
- New off-by-default price-decision log: when enabled, one diagnostic line is written to the plugin log for every price decision the matcher makes - both the prices it sets and, just as importantly, the writes it REFUSES because they would undercut by more than the maximum, which previously left almost no trace. Each line carries the item, its quantity, the old price, the new price before and after the per-item min/max limits, where the price came from (market board, Universalis, or the default-amount fallback), and the percentage change.
- Turn it on with `/lmc telemetry on` or the "Log price decisions" checkbox under Advanced / Diagnostics in the Price Matching tab. It is off by default, changes no pricing behaviour, and sends nothing anywhere - the lines only go to the local plugin log.
- The line format is designed to be joined against retainer sale messages ("...have sold for X gil") so it can finally be answered, with data, whether matched prices actually earn more than fallback prices and how long listings take to sell.

### Notes
- Quantity on a line is 0 (unknown) when the retainer holds two listings of the same item and quality, because the open price dialog does not say which row it is; otherwise it is the listing's stack size.
- Fixed-price Auto-Market listings do not appear in the log: they are priced when listed and never pass through the matcher.
## v0.1.3.0 (2026-09-05)

### Changed
- Auto Market now re-prices ONLY the listings it just created, instead of walking the retainer's entire sell inventory. "Pinch everything after listing" is now OFF by default and is the opt-in; re-tick it in `/lmc` settings to get the old behaviour back. On a retainer holding 20 listings where 7 are new, that is roughly 22-45s of price matching instead of 60-125s, because each item priced costs a context menu, a price dialog and the market-board open/price delays.
- Existing installs are moved to the new behaviour by a config migration, not just the changed default: a C# field initializer only ever reaches a fresh config, because Newtonsoft deserializes the saved value straight over it. Config schema is now v2 and `Plugin.MigrateIfNeeded` turns the setting off once, logs one line saying so, and saves.

### Fixed
- "Pinch only the new listings" could leave a brand-new listing stranded at its 999,999,999 gil placeholder price while re-pricing an unrelated listing instead. The path was shipped in 0.1.0.0 but never ran in production (the setting had never been off), and it addressed listings by inferring a sell-list ROW from the market container SLOT, on an assumption the game does not guarantee: that the list shows occupied slots in container order. In placeholder-then-match mode a wrong row is silent - no error, the new listing simply never sells.
- That mapping is now checked three times, and every failure falls back to re-pricing every row rather than pricing the wrong one. Before clicking: the sell list must show exactly one row per occupied market slot, and every slot just listed must map onto a row that holds the item that was listed there. Per row, once the game has the listing open: the item in the price dialog must be the item the mapping promised, or that row is cancelled out of, unpriced. At the end: any new listing that was never reached triggers a full re-price of the retainer, so nothing is left at the placeholder.
- Fixed-price listings are skipped by the new pass, as they were before - they are already at their final price and never need matching.

### Added
- New `MarketRowMap` holds the row/slot mapping and its guards as Dalamud-free code, so it is covered by the offline harness. Harness cases 18-20 cover the slot-ordered layout including a real 2026-09-05 run shape (7 new listings into slots 3,7,9,10,11,12,15 of a 20/20 retainer), lists with gaps, a list that is NOT in slot order, a row count that disagrees with the occupied count, and a partially-bad batch being refused whole rather than half-applied.
- `AutoMarketService.MarketPrice(slot)` reads a market slot's current unit price back from the client (`InventoryManager.GetRetainerMarketPrice`), used to log any new listing still sitting at the placeholder price after a pass.

### Notes
- If the old behaviour is preferred - re-pricing everything on every Auto Market run - tick "Pinch everything after listing" in `/lmc` settings. Its tooltip now states which way is the default.
- The fallback is deliberately the SLOW path, never a skip: leaving a listing at 999,999,999 gil means it silently never sells, which is worse than spending the extra time.

## v0.1.2.0 (2026-09-05)

- Added the in-game "What's new" popup. After Lazy Market Companion updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/lmc changelog` any time to reopen it.
- No change to selling: the per-listing cap fix from 0.1.1.1 (99 units, 9999 for crystals/shards/clusters) and every Auto-Market and price-match setting are unchanged.

## v0.1.1.1 (2026-09-05)

### Fixed
- Auto Market could disconnect the client from the game: a listing larger than the market accepts (99 units for normal items, 9999 for crystals/shards/clusters) is not refused by the server, it drops the connection. On 2026-09-05 15:04 the plugin sent Kukuru Butter HQ x297 in one MoveToRetainerMarket call and the client was kicked to the title screen 312 ms later (the test machine's dalamud.log; ffxivdb plugin_log_lines). Root cause: the per-listing stack size was only clamped to the item's BAG stack size (999 since patch 4.2), but patch 4.2 left "the maximum of 99 for items sold in markets" unchanged (Lodestone 4.2 notes); DailyRoutines' PriceAdjustWorker applies the same 99 / 9999 rule. Fix: new `MarketListingCap` and the planner now clamps every listing to it, so a 999 or "0 = max" stack size lists in 99s.
- Pre-flight guard right before the game call: `AutoMarketService.Execute` refuses any op above the cap with an error log instead of sending it.
- Config window: the per-listing stack input is clamped to the market cap and the tooltip states it.

### Notes
- Crystal rules at 500 per listing are unaffected: seven Ice Crystal x500 listings went through on 0.1.1.0 at 15:12 without a disconnect, and the cap for 9999-stack items is 9999.
- Existing rules with stack size 100-999 (or 0 on a 999-stack item) now produce several 99-unit listings instead of one big one; the plan log says "stack size N clamped to the market's 99 per listing" once per rule.
- Harness cases 15-17 reproduce the 297 HQ incident, the crystal exception and the stack-0 case.

## v0.1.1.0 (2026-09-05)

### Fixed
- Crystals, shards and clusters were never listed by Auto Market: the stock snapshot only scanned Inventory1-4 and RetainerPage1-7, but crystals live in the Crystals (2001) and RetainerCrystals (12001) containers, so every crystal rule saw zero stock and was skipped without a word.

### Added
- Planner note when an enabled rule has no stock in any source it may sell from ("<item>: no stock in bags or retainer"), and when both sources are disabled.
- Planner note when a source holds less than one full listing and "list partial stacks" is off ("<item>: N sellable in Bags is less than one full listing of M (partial stacks are off)"), instead of a silent skip. Relevant for crystals: a rule with stack size 0 defaults to the item's max stack, which is 9999 for crystals, so set a stack size on crystal rules or turn partial stacks on.
- Harness cases 12-14 cover the crystal containers, the no-stock notes and the below-full-listing note.

## v0.1.0.1 (2026-09-05)

### Fixed
- Plugin failed to load ("A window with this name/ID already exists"): the config window and the retainer-list button overlay were both registered as "Lazy Market Companion" in one WindowSystem; the overlay is now "Lazy Market Companion##overlay". Found in the test machine's dalamud.log at 12:14:27 on the first install attempt.
- `/pricematch` alias is only registered when no other plugin (Dagobert) already owns it, and only removed on unload if we registered it.

### Notes
- The Dagobert settings import DID run on that first attempt (4 retainers, 0 price limits) and is idempotent, so a reinstall picks up the imported config.

## v0.1.0.0 (2026-09-05)

### Added
- New plugin. Successor to Dagobert Price Matcher (fork of SHOEGAZEssb/Dagobert, AGPL-3.0; the price-matching engine, Universalis lookup, per-item min/max limits, retainer selection and hotkeys are carried over unchanged in behaviour). Files: `MarketAutomation.cs`, `MarketBoardHandler.cs`, `UniversalisPriceProvider.cs`, `Configuration.cs`.
- Auto-Market list: items to always sell, each with stack size per listing, keep-in-bags, keep-in-retainer, max listings per retainer, stock-source override and optional fixed price. Add from the config window search or the inventory right-click menu ("Add to Auto-Market"). HQ and NQ are separate entries. Files: `Configuration.cs` (`AutoMarketItem`), `Windows/ConfigWindow.cs`.
- Auto-Market engine: while a retainer's sell list is open, snapshots bags + the retainer's inventory + the 20 market slots, plans listings (Dalamud-free `AutoMarket/AutoMarketPlanner.cs`, unit-tested in `tests/LazyMarketCompanion.Harness`), lists each via `InventoryManager.MoveToRetainerMarket` at a placeholder price, waits for the server to confirm the slot, then runs the normal price match on the new listings (or on everything, toggle). File: `AutoMarket/AutoMarketService.cs`, `MarketAutomation.cs` (`InsertAutoMarketThenPinch`).
- "Auto Market" button next to "Auto Pinch" on both the retainer list (all enabled retainers) and the sell list (this retainer). `/lmc market`, `/lmc pinch`, `/lmc sweep`, `/lmc cancel`, `/lmc debug` subcommands.
- AutoRetainer integration: with "Run during AutoRetainer ventures" on, the plugin claims each enabled retainer through AutoRetainer's postprocess IPC (`OnRetainerAdditionalTask` -> `RequestPostprocess` -> `OnRetainerReadyForPostprocess` -> `FinishPostprocessRequest`), opens Sell Items, auto-markets, pinches, closes, and hands the retainer back. Watchdog releases AutoRetainer on abort/timeout and after a 5-minute cap. File: `AutoRetainerIPC.cs`, `MarketAutomation.cs` (`OnArReadyToPostprocess`).
- New-listing price mode: placeholder-then-match (default) or Universalis-first. Global toggles: stock source, retainer-stock-first, list partial stacks, reserve N market slots, pinch-all-after, chat messages.
- One-time settings import from `pluginConfigs/DagobertPriceMatcher.json` on first load (price limits, retainer selection, seen retainers, all matching options). File: `Plugin.cs` (`LoadOrImportConfiguration`).

### Changed
- Command is `/lmc`; `/pricematch` kept as a hidden alias.
- Chat prefix `[LMC]`. Windows System.Speech TTS removed (Dalamud chat notifications only); the plugin no longer ships `System.Speech.dll`.
- "Sell items" menu entry is matched by Addon-sheet text (row 2380) with the old index-2 fallback.
- The max-price-cut guard is bypassed for listings still at the Auto-Market placeholder price, so a fresh listing always drops to the matched price.

### Notes
- Ships on the TESTING channel first. Dagobert Price Matcher stays published until this is verified in-game, then gets retired (P3).
- `MoveToRetainerMarket` / `SetRetainerMarketPrice` / `RetainerMarket` container facts verified against FFXIVClientStructs and DailyRoutines' AutoRetainerWork (2026-09-05).

