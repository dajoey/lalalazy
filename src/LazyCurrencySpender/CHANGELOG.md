## v1.3.1.12 (2026-12-29) [testing]
- Fixed Mapping The Realm 2.0+ being rejected as too old: Mapping The Realm 2.0 reset its IPC API version to 1; TP routing now accepts Mapping The Realm 2.0+ alongside 1.x (API 6+).

## v1.3.1.11 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v1.3.1.10 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v1.3.1.9 (2026-11-30) [testing]
### Added
- **The TP button can travel with the Mapping the Realm plugin.** When Mapping the Realm is loaded, TP routes all the way to the shop NPC by the shortest walk, flight, ferry or teleport route it plans, instead of teleporting to the nearest aetheryte. Planning can pause for a few seconds; chat shows a routing line. A shop that can only be reached from inside its own zone keeps the aetheryte teleport.
- A new setting, "Use MappingTheRealm for the TP button", on the settings page (on by default).
### Changed
- With Mapping the Realm absent, switched off, busy with another plugin's route or failing, TP is exactly the aetheryte teleport that shipped before. A route that fails after it started falls back to that teleport once and says so in chat.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.3.1.8 (2026-11-15) [testing]
- The windows were polished for the real in-game font and scale: text no longer clips or sits against card borders.
- The main, settings, spending-guide, debug and setup windows share one look: a header bar with brand, status and window buttons, a navigation band, a page title block and a status footer.
- Currency balances and spending-guide tables use fixed, right-aligned number columns and framed Flag, TP and Spend it buttons; long names are shortened with the full name on hover.
- In narrow windows the tables keep their sideways scroll and a readable name column, so every button stays reachable.
- The settings window gains a framed Minimum sales field and a full-width separator list, and the instructions use numbered step cards.

## v1.3.1.7 (2026-11-15) [testing]
### Changed
- The plugin windows now use responsive card-based layouts with custom close and minimize controls in place of the native title bars, clear currency state indicators, and scrollable settings, wizard and table content. Currency calculations, spending behavior and saved configuration are unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.3.1.6 (2026-11-15) [testing]
### Fixed
- The main and debug windows now register under their own window IDs (Windows/MainTabWindow.cs and Windows/DebugTabWindow.cs constructors): since 1.3.1.5 both were created with a blank internal window ID, so on every launch the second registration threw and the plugin's startup stopped before its interface, task manager and currency list were built - the plugin appeared to do nothing. Both windows now open normally every session.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.3.1.5 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v1.3.1.4 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog - Lazy Currency Spender

## v1.3.1.3 (2026-10-17) [testing]
### Fixed
- The configuration wizard's auto-open step now sets the actual auto-open setting instead of toggling the sellables table.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.3.1.2 (2026-10-08) [testing]
### Added
- Added a map location for the Faux Commander (the Faux Hollows vendor in Idyllshire). Its Flag and TP buttons now draw like every other listed shop, and the plugin no longer logs a `Missing location: 1033921` error once at every startup.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.3.1.1 (2026-10-07) [testing]
### Changed
- **Upstream sync through CurrencySpender 1.3.1.** New tracked currencies (Faux Leaf, Achievement Certificate, Oizys Credit, Auxesia Credit) and vendors (Quinnana, Faux Commander), data-driven custom-shop generation (in-code CustomShops replaces the hardcoded Cosmocredit item lists), upstream's config version migrations, and the Service.ObjectTable API rename.
- **New optional integrations:** Lifestream and vnavmesh IPC wrappers with upstream's MovementTask movement helpers, and the NPC/menu highlight services. All are gracefully skipped when the providing plugin is absent.
### Fixed
- Font rendering keeps the fork's Dalamud asset-font setup; the fork keeps its own tab UI (Windows/), teleport flow, Hub integration and Quick Controls.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.2.7.4 (2026-10-05) [testing]
### Added
- Added map locations for the two shop NPCs at the Gold Saucer that had none: the tack & feed trader at Chocobo Square and the euphoric attendant. Both now draw their Flag and TP buttons like every other listed shop instead of having no buttons at all.
### Notes
- Testing channel only; the production channel is unchanged.
- Five shop NPCs remain without a location on purpose: the game's own data places them nowhere (no Level-sheet placement, no placement dataset entry - campaign and seasonal attendants such as Eirene's Rain Exchange and Ermina that only exist while their event runs). They keep the behaviour introduced in 1.2.7.3: one note at debug level, no buttons.

## v1.2.7.3 (2026-10-05) [testing]
### Fixed
- Fixed the log being flooded with `Location not found!` errors while the spending window was open. Shops run by NPCs that have no entry in the plugin's map-location table (for example Eirene's Rain Exchange and Ermina) logged one error per row on every frame, 159,189 lines in a single session. Such a shop is now noted once at debug level, and its Flag and TP buttons are simply not drawn. Currency tracking, shop listings and the spending suggestions are unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.2.7.2 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the table switches (ventures, collectables, missing collectables, items of interest, items eligible for sale, hide empty currencies), opening automatically, the minimum sales for the sellable table and the thousands separator to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v1.2.7.1 (2026-09-22)

- Fixed an error the plugin logged on every game close (the type initializer for ECommons.Automation.Callback threw an exception). The bundled support library predated the current game data layout and failed to initialise during shutdown; it is now current with the rest of the plugin family. No change to currency tracking or the spending suggestions.

## v1.2.7.0 (2026-09-05)

- Added the in-game "What's new" popup. After Lazy Currency Spender updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/cur changelog` any time to reopen it.
- The existing Changelog tab in the settings window still works exactly as before; this is the pop-up on update, not a replacement for it.
- No change to currency tracking or the spending suggestions.

## [1.2.6.1] - 2026-05-25
### Added
- Added a new "Equipment and Gear Exchange" section to the UI to display untradable, non-collectable gear and weapons (like Bygone Brass equipment) purchased with endgame tomestones.

## [1.2.6] - 2026-05-25
### Added
- Enabled weekly capped Allagan Tomestones of Mnemonics currency by default.
- Added automatic SelectedCurrencies migration logic to auto-enable weekly capped tomestones upon updating.

## [1.2.5.1] - 2026-05-25
### Added
- Forked from original CurrencySpender by Blackcatz1911.
- Updated for Dalamud API Level 15 / .NET 10 (FFXIV Patch 7.50 compatibility).
- Registered new command shortcuts: `/lazycur` and `/lazycurrencyspender`.
- Custom premium coin-bag icon added.
- Display clear credits to the original developer inside the settings tab.
