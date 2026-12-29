## v3.2.3.42 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v3.2.3.41 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v3.2.3.40 (2026-12-28) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that adds an option for a native window to ignore the game's hide requests (off by default; a real close request from the game still closes the window) and reads the close-request flag once at the top of the window's hide handling instead of after the hide call.
- The Wondrous Tails overlay attaches its one text node to the game's own Wondrous Tails window and opens no native window of its own, so none of the changed lines are on its path and no setting or probability-window behavior changes.

## v3.2.3.39 (2026-12-26) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that moves the toolkit's full-screen overlay windows onto the game client's own overlay support (Dalamud's native overlay provider) instead of the toolkit's own overlay window code, and adds helper methods for overlay windows. The bundled toolkit is now built against Dalamud 15.0.5.0 (the previous build reference was 15.0.4.0); only the toolkit's overlay-window classes use the new 15.0.5.0 interface, and this plugin never uses those classes.
- The Wondrous Tails overlay attaches its one text node to the game's own Wondrous Tails window and opens no native window of its own, so none of the changed lines are on its path and no setting or probability-window behavior changes.

## v3.2.3.38 (2026-12-23) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that stops the toolkit's own full-screen overlay windows from being hidden when the game sends them a hide request, and stops the toolkit from counting a node twice when it is inserted before or after all of a parent's existing children.
- The Wondrous Tails overlay attaches its one text node right after an existing node of the game's Wondrous Tails window and opens no native window of its own, so none of the changed lines are on its path and no setting or probability-window behavior changes. No other behavior changes.

## v3.2.3.37 (2026-12-22) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that stops the game from closing the toolkit's own full-screen overlay windows when a close request reaches them.
- The Wondrous Tails overlay attaches its text nodes to the game's Wondrous Tails window and opens no native window and none of the toolkit's overlay windows, so none of the changed lines are on its path and no setting or probability-window behavior changes.

## v3.2.3.36 (2026-12-21) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a native window now sets the game's keep-open-on-loading-screen flag when it opens (a new CloseOnZoneTransition option turns the old setting back on), and a hide request from the game now only closes the window when the game asks for a real close (Escape, the close button) - a plain hide keeps the window alive so it can be shown again; numeric input nodes position their parts with vectors and expose focus input, a focus border and a cursor node for controller navigation; and component nodes can hand keyboard or controller focus to another node.
- The Wondrous Tails overlay attaches its text nodes to the game's Wondrous Tails window and opens no native window, builds no numeric input node and never hands focus to a node, so none of the changed lines are on its path and no setting or probability-window behavior changes.

## v3.2.3.35 (2026-12-20) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a dropdown can no longer run an action right before it opens (the different-label-for-the-selected-entry option from the previous update stays), and the toolkit's node base gains a helper that asks the parent window to refresh its click areas; nothing in the toolkit calls that helper yet.
- The Wondrous Tails overlay builds no dropdown and defines no node class of its own, and holds none of the changed interfaces, so none of the changed lines are on its path and no setting or probability-window behavior changes. No other behavior changes.

## v3.2.3.34 (2026-12-19) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a dropdown no longer toggles itself when it is clicked to open, an open dropdown now closes when you click anywhere outside it, the open list is centered under the dropdown and kept inside the screen even when a custom popup width is set, a dropdown can show a different label for the selected entry than the list entries and can run an action right before it opens, and list nodes can draw thin separators between their entries.
- The Wondrous Tails overlay builds no dropdown or list node and holds none of the changed node interfaces, so no setting or probability-window behavior changes. No other behavior changes.

## v3.2.3.33 (2026-12-17) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: every node interface now declares the shared node interface as its base, so code holding one of those interface types can reach the common node members (the ratio-split interface is now built on the layout-node interface and no longer declares its own add-node method); the color-display nodes (color square, color image, color edit and the color preview with input) expose the color they show as DisplayedColor and DisplayedColorHsva, and the inherited Color and ColorHsva on those nodes now forward to them instead of being hidden by same-named members; and setting a list node's entries now also refreshes the window's collision node list.
- The Wondrous Tails overlay builds no color, list or ratio-split node and holds none of the changed node interfaces, so no setting or probability-window behavior changes.

## v3.2.3.32 (2026-12-16) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a list node gains an option-confirmed callback (the confirm input on a highlighted entry now selects it only when it is not selected yet and then calls the callback) and plays a sound effect when up or down input scrolls it, once per press; the window-list entry shows Visible or Hidden as text on its right edge instead of dimming an icon, and is 36 high instead of 48; switching tabs in a tabbed content area refreshes the window's draw and collision node lists; the UI-layout part loader checks the part-set and part-id bounds in two steps with the same result; and the node visibility setter now does its collision and clickable-cursor handling itself, with the same behavior as the previous release (the helper method is gone).
- The Wondrous Tails overlay builds no list, tabbed-content or window-list node and its one text node is created already visible and the plugin never calls the visibility setter, so no setting or probability-window behavior changes.

## v3.2.3.31 (2026-12-15) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a node's collision area and clickable cursor now follow its visibility (hiding a node switches both off, showing it puts them back as they were set, and the node's flag properties keep reporting the set values instead of the hidden state); the old visibility-toggle callback is gone; and a node given a text tooltip now gets its collision area when the tooltip is registered (component nodes excepted, as before) instead of on each visibility change.
- The Wondrous Tails overlay only sets the enabled and visible flags on its probability text node and never hides it or gives it a tooltip, so no setting or probability-window behavior changes.

## v3.2.3.30 (2026-12-14) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a texture part now counts as ready only when its texture and the texture file handle behind it both exist, so cleanup and size queries skip a part whose texture is missing; a texture loaded by game path keeps the path exactly as given (the lower-casing step was reverted); opening a context menu now needs the node it is opened from, assigns that node's window as the menu owner, and does nothing when there is no such node or window; and a hotbar slot node ignores its keybind while it is not visible.
- The Wondrous Tails overlay does not use the changed parts, so no setting or probability-window behavior changes.

## v3.2.3.29 (2026-12-13) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a native window must now declare its internal name and title when it is created (the checks that logged an error when a window was opened without them are gone), the ready-made search windows (class job, currency, gearset, item, string, territory type and window) are marked as setting those themselves, and the hotbar slot node now remembers an item slot by its item ID instead of its inventory position, with reworked keybind and click handling.
- The Wondrous Tails overlay does not use the changed parts, so no setting or probability-window behavior changes.

## v3.2.3.28 (2026-12-12) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: the addon event controllers now share one event handler and can hook every addon lifecycle event (open, close, show, hide, move, focus, mouse over and out, receive event, draw, update, refresh and requested update, before and after) instead of only setup, refresh, update and draw; the old setup, refresh and update event names are now post-setup, post-refresh and post-update, with post-requested-update split out of refresh; enabling or disabling a controller twice is now ignored; the overlay controller starts through an explicit enable call; and a text-input row, an icon-with-count node, a refresh-size helper and toggle functions were added.
- The Wondrous Tails overlay now uses the new event names and still reacts to setup, refresh, requested update and update, and removes its node when the journal closes, as before.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.27 (2026-12-11) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: game texture paths are now lowercased before they are looked up and loaded, so a path written with different letter casing no longer fails to load its texture, the cache of which game files exist is now safe to use from several threads, and the resize-edge texture name now matches the game file's casing.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.26 (2026-12-10) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: setting a node's size and rebuilding a list layout no longer allocate a callback object each time, and the color picker node now updates its ring, preview and alpha bar through one shared routine.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.25 (2026-12-09) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: popup windows and the search popups (class job, currency, gearset, item, string, territory and window) are now built on a shared modal popup system, list items come in a standard compact form and a Large form, the node builder gains more settings-row helpers (color rows, several rows added at once), sliders pick their step automatically, and integer inputs accept negative values.
- Native windows no longer need an internal name and title at compile time; a window opened without them now logs an error instead of opening. Disposing a node tree now refreshes the draw lists only after the nodes are detached, a detached node updates its parent's child count correctly, and a scroll area recalculates its range before restoring its scroll position after a resize.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.24 (2026-12-08) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: the search popups (class job, currency, gearset, item, string, territory and window) now share one search interface and set their own names and titles, the icon picker gains a Browse Icons button that opens the game's icon list and a reworked layout, and drop-down nodes can have their value set without triggering their change callback.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.23 (2026-12-07) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a window opened asynchronously now waits one game frame per check instead of a fixed 16 ms delay, windows get a hook that runs after their placeholder texts are set up, placeholder text is also set up when a node holding such text children is attached and when a lazy tab is built, and the toolkit gains a currency search popup, a centered icon node, icon builder extensions and a compact item list item.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.22 (2026-12-06) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a window that is closed asynchronously now waits one game frame per check instead of a fixed 16 ms delay, tab bars also run the selected tab's own click action, and the toolkit gains a list builder without a selection callback, a checkbox-row builder and a compact class-job list item.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.21 (2026-12-05) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: text inputs refresh the string they display, overlays dispose asynchronously and warn when attached more than once, drop-down lists no longer crash in a reported case, and the combo builder accepts a missing initial value.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.20 (2026-12-04) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: timeline label sets now free their key-frame memory when disposed (a memory leak fix), and the toolkit's component nodes and tab controls share a common component interface.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.19 (2026-12-03) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream disposal rework: when a window closes, its nodes are now taken out of the game's resource lists in one batch per window instead of one node at a time, and the toolkit's tab controls build tabs lazily by default.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.18 (2026-12-02) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream cleanup that drops the duplicate tooltip interface list from the base node class; every node still exposes the text, action, item and inventory-item tooltips through the common node interface.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.17 (2026-12-01) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream interface fixes: every node now exposes the text, action, item and inventory-item tooltip interfaces, the checkbox node interface extends the common node interface, and the node builder gains a stand-alone tab bar.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.16 (2026-11-30) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream fixes for drop-down list navigation, list item sizing, collapsing-header collapse state and text-input focus handling.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.15 (2026-11-29) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream automatic navigation layout: window controls can now be reached and moved between with directional input, and the toolkit's configuration and search windows were simplified.
- No setting or probability-window behavior changes; the overlay builds through the same nodes as before.

## v3.2.3.14 (2026-11-28) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream fixes for loading ULD window parts, focus handling and collapsing-header state.
- No setting or window behavior changes; the probability overlay builds through the same nodes as before.

## v3.2.3.13 (2026-11-24) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream code reorganization, which regroups the toolkit's types into Core, UI and Services namespaces.
- No setting or window behavior changes; the probability overlay builds through the same nodes as before.

## v3.2.3.12 (2026-11-23) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream interface rework, which splits node capabilities into dedicated interfaces (attachable, colour, position, rotation, scale, size, visibility, silent set) and adds a window frame node.
- No setting or window behavior changes; the probability overlay builds through the same nodes as before.

## v3.2.3.11 (2026-11-22) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream layout-engine rework, which rebuilds the internals of the list, grid and tab layout nodes and adds a shared layout base class (LayoutNodeBase) plus size-change batching on the node base.
- No setting or window behavior changes; the probability overlay renders through the same text and collision nodes as before.

## v3.2.3.10 (2026-11-21) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream api16-era release, which reorganizes how native game windows and nodes are built.
- The probability overlay keeps its journal-matched background, text colours, font size and spacing through the toolkit's new node layout.
## v3.2.3.9 (2026-11-16) [testing]
- Fixed a crash risk while logging in or out with the Wondrous Tails journal open.
- The probability overlay no longer recomputes every frame.

## v3.2.3.8 (2026-11-15) [testing]
### Changed
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- Cards keep their content height, so the sticker map, Shuffle average, About and Journal overlay no longer stretch into empty space at large sizes.
- At the default size the whole sticker map is visible in the Idle, Empty and Failed states too, and the three line-chance cards stay in one row down to the narrowest width.
- The header has a bordered name chip, a neutral status pill showing only the state word and a What's new button.
- The Close button shows an accent cross and outline on hover, with its tooltip directly beneath it.

## v3.2.3.7 (2026-11-15) [testing]
### Changed
- The Dalamud Open actions now show a responsive probability window with a custom header without the native title bar, a close control, a live sticker count and sticker map, line chances and the solver-supplied shuffle averages. What's new in the header reopens this changelog. The probability text beside the journal uses higher-contrast colours. Solver results, configuration and commands are unchanged.

## v3.2.3.6 (2026-11-14) [testing]
- The bundled interface toolkit no longer carries an unused image-processing library, so the plugin installs fewer files and no longer ships a package with known security advisories. No behavior changes.

## v3.2.3.5 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog - Lazy WT Math

## v3.2.3.4 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The Wondrous Tails probability readout is unchanged.
- Testing channel only; the production channel is unchanged.

## v3.2.3.3 (2026-11-05) [testing]

## v3.2.3.4 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The Wondrous Tails probability readout is unchanged.
- Testing channel only; the production channel is unchanged.

- Updated the UI framework bundled inside the plugin to the current upstream KamiToolKit; the Wondrous Tails probability readout is built on the framework's current internals now.
- Kept the fork's hot-reload safety guard: the plugin's hooks disable, let any call already inside them finish, and only then dispose, so an update while the game is running can no longer crash the game from a call landing on a hook that is gone.
- Testing channel only; the production channel is unchanged.

## v3.2.3.2 (2026-10-04) [testing]

## v3.2.3.4 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The Wondrous Tails probability readout is unchanged.
- Testing channel only; the production channel is unchanged.

- Fixed a rare game crash when the plugin updates while the game is running: while its hooks are active and the plugin is updated again, they are disabled only after any call still inside them has finished, so a call can no longer land on a hook that is already gone. The Wondrous Tails math readout is unchanged.
- Testing channel only; the production channel is unchanged.

## v3.2.3.1 (2026-09-07)

## v3.2.3.4 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The Wondrous Tails probability readout is unchanged.
- Testing channel only; the production channel is unchanged.

- Removed the `/lazywtmath` command introduced in 3.2.3.0. It existed only to reopen the "What's new" popup, and this plugin's only interface is the probability readout inside the Wondrous Tails window itself.
- The changelog popup itself is unchanged: it still opens once automatically after an update, and it can be reopened any time from the Dalamud plugin installer (the plugin's "Open" button).
- No math, plugin behaviour or configuration changed.

## v3.2.3.0 (2026-09-05)

## v3.2.3.4 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The Wondrous Tails probability readout is unchanged.
- Testing channel only; the production channel is unchanged.

- Added the in-game "What's new" popup. After Lazy WT Math updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read.
- New command `/lazywtmath` reopens that popup. This plugin had no command at all before: the probabilities still appear inside the Wondrous Tails window itself, exactly as before, and nothing about how they are calculated has changed.
- The rebuild against current FFXIVClientStructs from 3.2.2.10 (which stopped the Wondrous Tails crash loop) is included.

## [3.2.2.10] - 2026-09-05
### Fixed
- **Rebuilt against current FFXIVClientStructs (7.55.1.8875) to stop the WeeklyBingo crash loop.** The 3.2.2.9 binaries (built 2026-07-02) threw `System.TypeLoadException: Could not load type 'FFXIVClientStructs.FFXIV.Client.System.Memory.ICreatable'` from `AddonWeeklyBingoController.AddonRefresh` on every WeeklyBingo PostUpdate (3,032 errors in one session on 2026-09-05), because the bundled KamiToolKit.dll was compiled against an older FFXIVClientStructs whose `ICreatable<T>` shape no longer matches the one Dalamud ships. No source changes; clean Release rebuild of LazyWTMath + KamiToolKit against the Dalamud 15.0.3.2 hooks currently loading in the client (files: `KamiToolKit.dll`, `LazyWTMath.dll`).

### Notes
- If the crash persists after updating, the next step is merging upstream MidoriKami/EzWondrousTails and its current KamiToolKit.

## [3.2.2.9] - 2026-07-02
### Fixed
- **Plugin icon now shows in the Dalamud installer.** Installed copies were built before
  `IconUrl` was added to `LazyWTMath.json` and displayed the "?" placeholder. This release
  exists to push the corrected manifest to installed clients; no code changes.

### Notes
- Part of the 2026-07-02 lalalazy repo cleanup pass.
