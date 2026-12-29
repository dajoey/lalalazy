## v0.1.1.41 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.1.40 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.1.39 (2026-12-28) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that adds an option for a native window to ignore the game's hide requests (off by default; a real close request from the game still closes the window) and reads the close-request flag once at the top of the window's hide handling instead of after the hide call.
- The hub window does not turn that option on and the close-request flag has the same value at both points, so its hide and close behavior is unchanged: Escape and the close button still close it. No other hub behavior changes.

## v0.1.1.38 (2026-12-26) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that moves the toolkit's full-screen overlay windows onto the game client's own overlay support (Dalamud's native overlay provider) instead of the toolkit's own overlay window code, and adds helper methods for overlay windows. The bundled toolkit is now built against Dalamud 15.0.5.0 (the previous build reference was 15.0.4.0); only the toolkit's overlay-window classes use the new 15.0.5.0 interface, and the hub window never uses those classes.
- The hub window is a regular native window, not one of the toolkit's overlay windows; the base window class it builds on only lost an unused import and had a comment updated, so no hub behavior changes.

## v0.1.1.37 (2026-12-23) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that stops the toolkit's own full-screen overlay windows from being hidden when the game sends them a hide request, and stops the toolkit from counting a node twice when it is inserted before or after all of a parent's existing children.
- The hub window is a regular native window, not one of the toolkit's full-screen overlay windows, so its hide and close behavior is unchanged: Escape and the close button still close it. Its nodes are only appended as a last child or placed right after an existing node, so the corrected child count does not touch it. No other hub behavior changes.

## v0.1.1.36 (2026-12-22) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update that stops the game from closing the toolkit's own full-screen overlay windows when a close request reaches them.
- The hub window is a regular native window, not one of the toolkit's full-screen overlay windows, so its close behavior is unchanged: Escape and the close button still close it. No other hub behavior changes.

## v0.1.1.35 (2026-12-21) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a native window now sets the game's keep-open-on-loading-screen flag when it opens (a new CloseOnZoneTransition option turns the old setting back on), and a hide request from the game now only closes the window when the game asks for a real close (Escape, the close button) - a plain hide keeps the window alive so it can be shown again; numeric input nodes position their parts with vectors and expose focus input, a focus border and a cursor node for controller navigation; and component nodes can hand keyboard or controller focus to another node.
- The hub window now carries the keep-open-on-loading-screen setting, so the game keeps it across a zone change (hidden during the loading screen, back afterwards) instead of closing it; Escape and the close button still close it. The hub builds no numeric input node and never hands focus to a node. No other hub behavior changes.

## v0.1.1.34 (2026-12-20) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a dropdown can no longer run an action right before it opens (the different-label-for-the-selected-entry option from the previous update stays), and the toolkit's node base gains a helper that asks the parent window to refresh its click areas; nothing in the toolkit calls that helper yet.
- The hub window builds no dropdown and defines no node class of its own, and its two window classes derive from the toolkit's window base rather than its node base, so none of the changed lines are on its path and no hub behavior change is expected. No other behavior changes.

## v0.1.1.33 (2026-12-19) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a dropdown no longer toggles itself when it is clicked to open, an open dropdown now closes when you click anywhere outside it, the open list is centered under the dropdown and kept inside the screen even when a custom popup width is set, a dropdown can show a different label for the selected entry than the list entries and can run an action right before it opens, and list nodes can draw thin separators between their entries.
- The hub window builds no dropdown or list node and holds none of the changed node interfaces, so no hub behavior change is expected. No other behavior changes.

## v0.1.1.32 (2026-12-17) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: every node interface now declares the shared node interface as its base, so code holding one of those interface types can reach the common node members (the ratio-split interface is now built on the layout-node interface and no longer declares its own add-node method); the color-display nodes (color square, color image, color edit and the color preview with input) expose the color they show as DisplayedColor and DisplayedColorHsva, and the inherited Color and ColorHsva on those nodes now forward to them instead of being hidden by same-named members; and setting a list node's entries now also refreshes the window's collision node list.
- The hub window builds no color, list or ratio-split node and holds none of the changed node interfaces, so no hub behavior change is expected. No other behavior changes.

## v0.1.1.31 (2026-12-16) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a list node gains an option-confirmed callback (the confirm input on a highlighted entry now selects it only when it is not selected yet and then calls the callback) and plays a sound effect when up or down input scrolls it, once per press; the window-list entry shows Visible or Hidden as text on its right edge instead of dimming an icon, and is 36 high instead of 48; switching tabs in a tabbed content area refreshes the window's draw and collision node lists; the UI-layout part loader checks the part-set and part-id bounds in two steps with the same result; and the node visibility setter now does its collision and clickable-cursor handling itself, with the same behavior as the previous release (the helper method is gone).
- The hub window builds no list, tabbed-content or window-list node and calls no UI-layout part loader; it shows and hides many nodes through the visibility setter, which keeps the same collision and cursor result as before, so no hub behavior change is expected. No other behavior changes.

## v0.1.1.30 (2026-12-15) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a node's collision area and clickable cursor now follow its visibility (hiding a node switches both off, showing it puts them back as they were set, and the node's flag properties keep reporting the set values instead of the hidden state); the old visibility-toggle callback is gone; and a node given a text tooltip now gets its collision area when the tooltip is registered (component nodes excepted, as before) instead of on each visibility change.
- The hub window shows and hides many text, image and button nodes through the changed visibility setter, but those nodes carry no collision area or clickable cursor of their own (a button keeps its click area on its inner collision node, which is not toggled) and none has a text tooltip, so no hub behavior change is expected. No other behavior changes.

## v0.1.1.29 (2026-12-14) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a texture part now counts as ready only when its texture and the texture file handle behind it both exist, so cleanup and size queries skip a part whose texture is missing; a texture loaded by game path keeps the path exactly as given (the lower-casing step was reverted); opening a context menu now needs the node it is opened from, assigns that node's window as the menu owner, and does nothing when there is no such node or window; and a hotbar slot node ignores its keybind while it is not visible.
- The hub window builds no context menus and no hotbar slot nodes; its image nodes are released through the changed texture check when the window closes. No other behavior changes.

## v0.1.1.28 (2026-12-13) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a native window must now declare its internal name and title when it is created (the checks that logged an error when a window was opened without them are gone), the ready-made search windows (class job, currency, gearset, item, string, territory type and window) are marked as setting those themselves, and the hotbar slot node now remembers an item slot by its item ID instead of its inventory position, with reworked keybind and click handling.
- The hub window already names itself when it is built, so it opens as before; no other behavior changes.

## v0.1.1.27 (2026-12-12) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: the addon event controllers now share one event handler and can hook every addon lifecycle event (open, close, show, hide, move, focus, mouse over and out, receive event, draw, update, refresh and requested update, before and after) instead of only setup, refresh, update and draw; the old setup, refresh and update event names are now post-setup, post-refresh and post-update, with post-requested-update split out of refresh; enabling or disabling a controller twice is now ignored; the overlay controller starts through an explicit enable call; and a text-input row, an icon-with-count node, a refresh-size helper and toggle functions were added.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.26 (2026-12-11) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: game texture paths are now lowercased before they are looked up and loaded, so a path written with different letter casing no longer fails to load its texture, the cache of which game files exist is now safe to use from several threads, and the resize-edge texture name now matches the game file's casing.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.25 (2026-12-10) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: setting a node's size and rebuilding a list layout no longer allocate a callback object each time, and the color picker node now updates its ring, preview and alpha bar through one shared routine.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.24 (2026-12-09) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: popup windows and the search popups (class job, currency, gearset, item, string, territory and window) are now built on a shared modal popup system, list items come in a standard compact form and a Large form, the node builder gains more settings-row helpers (color rows, several rows added at once), sliders pick their step automatically, and integer inputs accept negative values.
- Native windows no longer need an internal name and title at compile time; a window opened without them now logs an error instead of opening. Disposing a node tree now refreshes the draw lists only after the nodes are detached, a detached node updates its parent's child count correctly, and a scroll area recalculates its range before restoring its scroll position after a resize.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.23 (2026-12-08) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: the search popups (class job, currency, gearset, item, string, territory and window) now share one search interface and set their own names and titles, the icon picker gains a Browse Icons button that opens the game's icon list and a reworked layout, and drop-down nodes can have their value set without triggering their change callback.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.22 (2026-12-07) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a window opened asynchronously now waits one game frame per check instead of a fixed 16 ms delay, windows get a hook that runs after their placeholder texts are set up, placeholder text is also set up when a node holding such text children is attached and when a lazy tab is built, and the toolkit gains a currency search popup, a centered icon node, icon builder extensions and a compact item list item.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.21 (2026-12-06) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: a window that is closed asynchronously now waits one game frame per check instead of a fixed 16 ms delay, tab bars also run the selected tab's own click action, and the toolkit gains a list builder without a selection callback, a checkbox-row builder and a compact class-job list item.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.20 (2026-12-05) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: text inputs refresh the string they display, overlays dispose asynchronously and warn when attached more than once, drop-down lists no longer crash in a reported case, and the combo builder accepts a missing initial value.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.19 (2026-12-04) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream update: timeline label sets now free their key-frame memory when disposed (a memory leak fix), and the toolkit's component nodes and tab controls share a common component interface.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.18 (2026-12-03) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream disposal rework: when the hub window closes, its nodes are now taken out of the game's resource lists in one batch instead of one node at a time, and the toolkit's tab controls build tabs lazily by default.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.17 (2026-12-02) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream cleanup that drops the duplicate tooltip interface list from the base node class; every node still exposes the text, action, item and inventory-item tooltips through the common node interface, and the hub window builds through the same nodes as before.

## v0.1.1.16 (2026-12-01) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream interface fixes: every node now exposes the text, action, item and inventory-item tooltip interfaces and the node builder gains a stand-alone tab bar; the hub window builds through the same nodes as before.

## v0.1.1.15 (2026-11-30) [testing]
- Lists the new LazyHunt plugin with its icon, status, Open button and quick controls (hunt on/off, which A ranks).

## v0.1.1.14 (2026-11-30) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream fixes for drop-down list navigation, list item sizing, collapsing-header collapse state and text-input focus handling; the hub window builds through the same nodes as before.

## v0.1.1.13 (2026-11-29) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream automatic navigation layout: hub window controls can now be reached and moved between with directional input; the toolkit's configuration and search windows were simplified.
- No other behavior changes; the hub window builds through the same nodes as before.

## v0.1.1.12 (2026-11-28) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream fixes for loading ULD window parts, focus handling and collapsing-header state; the hub window builds through the same nodes as before.

## v0.1.1.11 (2026-11-24) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream code reorganization; the hub window builds through the same nodes as before.

## v0.1.1.10 (2026-11-23) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream interface rework; the hub window's scroll area builds through the same nodes as before.

## v0.1.1.9 (2026-11-22) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream layout-engine rework; the hub window's scroll area follows the toolkit's reworked layout path.

## v0.1.1.8 (2026-11-21) [testing]
- Refreshed the bundled native-window toolkit (KamiToolKit) to the upstream api16-era release; the hub window's scroll area now recalculates its layout through the toolkit's new layout path.
## v0.1.1.7 (2026-11-16) [testing]
- The Lazy Hub window now has the same dark, rounded look as the other lalalazy windows, with crisp edges instead of blurry ones.
- Settings buttons show the full word, and the buttons and switches now match the style of the other plugin windows.
- The window no longer shows the game's blue background between panels, has a status bar at the bottom, and rows and sections line up evenly with consistent spacing between the two columns.
- The What's new window now uses the same custom window style as the plugin windows.

## v0.1.1.6 (2026-11-15) [testing]
- Lazy Hub now presents quick controls and plugin details in a responsive card-based shell with clear live state and automatically hidden inner scrolling.

## v0.1.1.5 (2026-11-14) [testing]
- The bundled interface toolkit no longer carries an unused image-processing library, so the plugin installs fewer files and no longer ships a package with known security advisories. No behavior changes.

## v0.1.1.4 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.1.1.3 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog

## v0.1.1.2 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The hub window is unchanged.
- Testing channel only; the production channel is unchanged.

## v0.1.1.1 (2026-11-05) [testing]

## v0.1.1.2 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The hub window is unchanged.
- Testing channel only; the production channel is unchanged.

- Updated the bundled KamiToolKit UI library to the current upstream version; the hub window is built on the framework's current internals now, and the window-frame tint targets the framework's texture-backed chrome nodes.
- The native window is created on the game's main thread after the UI framework finishes initializing, instead of during plugin load.
- Kept the fork's hot-reload safety guard: teardown disables the hooks, lets any call already inside them finish, and only then disposes.
- Testing channel only; the production channel is unchanged.

## v0.1.1.0 (2026-10-03) [testing]

## v0.1.1.2 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The hub window is unchanged.
- Testing channel only; the production channel is unchanged.

### Added
- **Switches and settings for the whole suite.** Plugins that offer controls can be turned on or off and have their common settings changed from the hub, over Dalamud IPC. Each change does exactly what the matching setting in the owning plugin's own window does; the hub never writes another plugin's configuration.
- **Quick tab:** a Gluttony Combo tray with the Auto-Rotation switch and hotbar buttons (click a button, then click a hotbar slot to place the action; Escape cancels), then one switch per plugin that offers one. Switches with real consequences (Auto-Market, the FATE bot) ask for a second click within a few seconds.
- **Plugin page:** the plugin's settings in groups: switches, number steppers (`-` and `+`) and option pickers (`<` and `>`). A setting that another plugin or a running task holds is shown as locked with the reason and refuses changes.
- **Plugins tab:** all fifteen plugins with status, Settings and Open. A plugin on a version that does not offer controls yet has Open only.
- **Safe mode:** `/lazy safe` switches to the plain window and back. The choice is remembered.
- **Look:** the window frame is tinted toward lalalazy green with forest-green panels, gold accents and each plugin's icon.

### Fixed
- **Plugin icons fit their slot.** They were drawn at their full 64-pixel size instead of the 44-pixel slot, which covered the first letters of each name and status line and touched the row below.

### Notes
- Testing channel only. Plugins offer controls from the versions released with this one: update them to see their settings here.
- The hub asks each plugin for its controls about once a second while the window is open and not at all while it is closed.
- After an update the "What's new" window shows these notes once. `/lazy changelog` reopens them.

## v0.1.0.0 (2026-10-03)

## v0.1.1.2 (2026-11-07) [testing]

- No plugin-code changes: the plugin now builds against a fixed Dalamud library set (the pinned staging 15.0.3.9 payload) instead of whichever libraries the build machine happens to have installed, so packaging this plugin works reliably again. The hub window is unchanged.
- Testing channel only; the production channel is unchanged.

### Added
- **First release: one in-game window for the whole lalalazy suite.** `/lazy` (or `/lazyhub`) opens a native game-style window with two tabs.
- **Plugins tab:** all fifteen lalalazy plugins in a grid, each with its icon, its name, a live status and an Open button. Status reads as Loaded, Loaded (testing), Not loaded or Not installed, and refreshes about once a second. Open launches that plugin's main window (or its settings window when it has no main window) and is available only while the plugin is running.
- **Quick tab:** shows whether Gluttony Combo's auto-rotation is on or off, read from Gluttony Combo itself. The card says so when Gluttony Combo is not running.
- **Server info bar entry** showing how many of the suite's plugins are running, for example `13/15`. Clicking it opens or closes the window.
- The plugin opens from the Dalamud plugin installer's Open button as well.

### Notes
- This is a testing-channel first release. It reads status and opens windows; it does not change any plugin's settings yet.
- The window uses the stock game window frame. The icons are the repository's pixel-art plugin icons.
- After an update the "What's new" window shows these notes once. `/lazy changelog` reopens them.
