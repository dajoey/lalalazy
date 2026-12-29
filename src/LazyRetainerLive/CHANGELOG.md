## v0.1.0.10 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.0.9 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.0.8 (2026-11-16) [testing]
- Fixed the local listener spinning a CPU core after the port changed; the port now applies when Enter is pressed.

## v0.1.0.7 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- Endpoint and continuity values sit in one aligned column and no longer break letter by letter; requirement rows keep a fixed pitch with the status word on the right in its state colour.
- Stat cards show larger values at equal heights, with a progress track only on cards that have a real ratio, and collapse to compact cards at narrow widths.
- The window body is a single scroll area with a soft fade at the bottom and thin scrollbars, and columns end at the same height.
- The header has a bordered brand chip, a fixed-width neutral status pill and a close button with a small tooltip beneath it; the Stop listener button sizes to its label with a red outline and dims when the listener is already off.

## v0.1.0.6 (2026-11-15) [testing]
- The settings window has a custom close button in the header, next to the state pill, that closes the window directly. The outer window scrollbar is removed; the body and the wide columns keep their own scrolling, so every card and setting stays reachable at narrow sizes while the footer and the Stop listener button remain in view.

## v0.1.0.5 (2026-11-15) [testing]
- The settings window has a new card-based layout: a custom header with a live state pill, summary cards for retainers, active ventures and free inventory slots, and cards for the loopback endpoint, snapshot continuity, requirements and settings. The layout wraps responsively at narrow and wide window sizes, and the body scrolls.
- The window no longer has a native title bar. A footer pinned to the bottom shows the current listener state and keeps the "Stop listener" button reachable at every size.
- Listener state, retainer details, inventory, venture progress and endpoint information are all taken from the live snapshot and listener status. Saved settings, the listener, automatic port rebinding, commands, Lazy Hub controls and the HTTP response format are unchanged.

## v0.1.0.4 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.1.0.3 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog

## v0.1.0.2 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the switch that serves retainer data (the port stays in the plugin's own window) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.1.0.1 (2026-09-05)

### Fixed

- Corrected a wrong claim in the v0.1.0.0 notes below (and on the mod's web page): **the endpoint does not answer 503 on logout.** Once logged in, it keeps serving that character's last known retainer state - including at the title screen - and only ever answers 503 if it has never read the retainer table at all since the plugin loaded (i.e. it started at the title screen and no login has happened yet). That freeze is deliberate and is the better behaviour: measured previously the frozen live snapshot was still *newer* than AutoRetainer's file, so falling back to the file on logout would have shown the dashboard **older** data, not fresher. No behaviour was changed here - only the description was wrong.
- The settings window no longer reports "serving live snapshot" while logged out. It now distinguishes three states: no snapshot yet, serving a live snapshot, or serving the last-known snapshot while the game is in transition.

### Notes

- For anything scripting against this endpoint: `readAt` is the time the request was **served**, not the time the data was read from the game, so it does not reveal how stale a frozen snapshot is. Use the settings window (or `/lazyretainerlive debug`) to tell live from frozen.

## v0.1.0.0 (2026-09-05)

### Added

- First release. LazyRetainerLive reads the logged-in character's LIVE retainer table (the same in-memory data AutoRetainer uses to drive its own countdowns) and serves it as JSON on `http://127.0.0.1:10504/retainers`, so the ffxiv dashboard's retainer panel can show venture countdowns that update the moment a venture is collected instead of whenever AutoRetainer next saves its config file.
- When not logged in (or the live table has no data yet) the endpoint answers HTTP 503, which tells the dashboard relay to fall back to AutoRetainer's file. Loopback only - the port is never reachable from other machines.

### Notes

- Companion of AutoRetainer - it reads, it never writes, assigns, or collects anything. Settings: Enabled (default on) and loopback port (default 10504). Commands: `/lazyretainerlive` opens settings, `/lazyretainerlive debug` dumps listener + snapshot state, `/lazyretainerlive changelog` reopens this popup.
- Why this exists: AutoRetainer's `DefaultConfig.json` (which feeds the dashboard today) is saved only at AutoRetainer's own save points, so its venture rows can be tens of minutes stale while ventures are actually completing. The countdown for the logged-in character lives in the game's memory - this plugin is a small read-only window onto it.
