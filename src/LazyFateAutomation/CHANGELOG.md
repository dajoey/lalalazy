## v0.0.3.24 (2027-01-02) [testing]
### Fixed
- **FATE automation no longer shuts itself off when handing off from a Mapping The Realm flight to a Preparing FATE activation NPC.** When a FATE's activation NPC came into range mid-flight, `MtrTravel` cancelled Mapping The Realm via fire-and-forget `Stop()` and immediately handed off to `ActivateFate` -> `vnavmesh.SimpleMove.PathfindAndMoveTo` on the same frame, ~12 ms before Mapping The Realm finished releasing its active route on the next tick. Under Mapping The Realm's `/mtr vnavipc` bridge, `CanMove()` rejects `PathfindAndMoveTo` while `IsPathing` is still true, throwing `"Failed to start pathfinding to destination"` and turning the bot off silently. `MtrTravel` now cancels via `StopAsync()` and drains `IsBackendPathing` on the framework thread before returning, and `TaskBase.MoveTo` waits for MTR/pathfind handoff with bounded retries at every start and remount-resume site.
- **Transient navigation start hiccups and vanished activation NPCs no longer stop the FATE loop silently.** `ActivateFate` re-validates the FATE and activation NPC after approaching and skips cleanly if either disappears before interaction, `Dismount` falls through to manual dismount if local descent cannot start, `FateGrind` tolerates transient navigation start failures (stopping after three consecutive failures), and any unrecoverable stop now prints the reason to in-game chat and resets `Running` immediately.
- **Chain FATEs now reliably wait for and prioritize their next stage instead of flying away right before it spawns.** Previously, chain detection only fired if a FATE visibly sat at 100% progress before clearing (most kill/boss FATEs jump straight from `<100%` to cleared on the final hit, leaving immediately), only matched follow-ups that reused the exact same `Location` ID (missing over 95% of real chains such as *Domo Arigato* -> *Mr. Roboto*, *It's Super Defective* -> *Running of the Katobleps*, and *Scattered Memories* -> *Critical Corruption*), waited only 15 seconds, and let the normal sort order fly away to another FATE once Part 2 spawned at 0%. The automation now uses a verified ARR–Dawntrail sequential chain table (excluding 24–72 h rare world-boss RNG spawns and respecting excluded FATE rules, blacklist, and player level), detects completion on the exact frame a FATE clears, waits up to 45 seconds (polling every 0.25 s) while deferring AutoRetainer bell trips, and immediately prioritizes the spawned follow-up FATE.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.0.3.23 (2027-01-01) [testing]
### Added
- **Automatic summoning-bell trips when AutoRetainer reports ready retainers.** Between FATEs (out of combat, once any active Twist of Fate buff is spent, and with at least two free inventory slots), the automation saves the current FATE zone, releases BossMod and Gluttony Combo, travels to a summoning bell, waits until AutoRetainer finishes processing retainers (including any retainer postprocess such as Lazy Market Companion), and returns to the saved FATE zone to resume grinding.
- **Configurable bell destination and toggle.** Adds "Pause for AutoRetainer" (on by default; also exposed in Lazy Hub) and "Summoning bell destination" (`Auto (Lifestream priority)`, `Personal Home`, `Inn`, `Apartment`, `FC Estate`, or `Nearest bell (Mapping the Realm)`) on the Sorting & display settings page. AutoRetainer and Lifestream remain optional soft dependencies; when AutoRetainer is absent or suppressed, FATE grinding runs unchanged.
- **Loop and stop safety guards.** Full bags, an unreachable bell, or an AutoRetainer run that stops with retainers still ready trigger a five-minute cooldown instead of looping back to the bell. Stopping the FATE bot mid-visit leaves AutoRetainer running cleanly without aborting it.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.0.3.22 (2027-01-01) [testing]
### Fixed
- **Characters no longer hover indefinitely above FATEs when Mapping The Realm handles flight (issue #53).** Guarded optional vnavmesh IPC calls that Mapping The Realm's `/mtr vnavipc` compatibility bridge does not register (`Path.SetMovementAllowed`, `Path.GetTolerance`, and `Nav.PathfindCancelAll`), which previously threw `IpcNotReadyError` right before dismount and during stop/teardown, halting FATE automation in mid-air.
- **Improved landing and dismount handoff with Mapping The Realm 2.0+ (issue #53).** Long same-zone FATE flights and airborne dismounts now use Mapping The Realm 2.0+'s `PathToArea` with `LandAndDismount` when enabled, the local dismount descent falls back to floor queries and is bounded without recursion, and entering an active FATE while still airborne lands and dismounts before engaging.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.0.3.21 (2027-01-01) [testing]
### Changed
- **Added BossModReborn IPCV2 (7.5.8.40+) support for FATE automovement and targeting.** On BossModReborn 7.5.8.40+, where presets were removed, FATE grinding configures BossModReborn through temporary `LazyFateAutomation`-owned automovement settings (`Config.SetTemporary` / `Config.ClearTemporary` and `AI.SetEnabled`) and restores prior settings on stop or duty entry. Compatibility with original BossMod and BossModReborn 7.5.8.39 and earlier presets is preserved.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.0.3.20 (2026-12-29) [testing]
### Fixed
- Fixed Mapping The Realm 2.0+ being rejected as too old: Mapping The Realm 2.0 reset its IPC API version to 1; cross-zone and long-distance routing now accepts Mapping The Realm 2.0+ alongside 1.x (API 6+).
### Notes
- Testing channel only; the production channel is unchanged.

## v0.0.3.19 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.3.18 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.3.17 (2026-12-29) [testing]
### Fixed
- **"Receive plugin testing versions" can now be enabled from Dalamud's Installed Plugins tab.** The plugin's manifest carries its repository URL. Dalamud uses that URL to match an installed plugin to its feed entry, and a manifest without it never matched, which left that option grayed out on the Installed Plugins tab; the testing build was reachable only through the All Plugins tab, which pairs by name alone (issue #44).
### Notes
- No behaviour change. The automation, the settings and the 0.0.3.16 fix are exactly as before; only the manifest differs.
- Testing channel only; the production channel is unchanged.

## v0.0.3.16 (2026-12-29) [testing]
### Fixed
- **Switching from Settings back to FATEs no longer throws a NullReferenceException (issue #44).** The FATE list is now populated after top-bar navigation is processed, so returning to the live FATE list via the FATEs tab or the header brand chip renders cleanly on the same frame without triggering Dalamud's error screen.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.0.3.15 (2026-11-30) [testing]
- Zone swaps, the trip back after a revive and long hauls to a far FATE now use the Mapping the Realm plugin when it is loaded. It plans the shortest route (walk, fly, ferry or teleport) instead of the fixed aetheryte teleport. It pauses 3-4 seconds to plan; the status line says so and that wait is never counted as being stuck.
- Zones with no teleport aetheryte, such as The Dravanian Hinterlands, can now be picked by automatic zone swaps while Mapping the Realm is available. Without it they stay excluded, as before.
- A new setting, "Use Mapping the Realm for cross-zone travel" (Display page, on by default), turns this off. When it is off, or the plugin is missing or fails, the aetheryte teleport and vnavmesh run exactly as before. FATE pathing, the stuck handling and the combat movement stay on vnavmesh.

## v0.0.3.14 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- The header has a bordered brand chip, outlined FATEs and Settings tabs, a Minimise button, a status pill and a drawn Close button, each with a tooltip; the tabs stack in two rows when the window is narrow.
- Page headers show a larger title with the description and counts, and the footer shows a status dot, a two-line status and a fixed-width Start, Stop or Stopping button.
- Every FATE sits in a card list with the whole row clickable, and stat cards show a progress bar only where a real ratio exists.
- The FATE hover card says first whether a FATE will be automated and why it is blocked, followed by every event detail; dropdowns and the zone filter are bordered fields, and the Grind mode and Add sort criterion popups open below their buttons and scroll when room is short.

## v0.0.3.13 (2026-11-15) [testing]
- The FATE window has been redrawn with a responsive card layout, custom close, settings and minimise controls in place of the native title bar, grouped settings, and persistent Start and Stop actions. Automation, saved settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.0.3.12 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.0.3.11 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog - Lazy Fate Automation

## v0.0.3.10 (2026-10-31) [testing]
### Fixed
- **The FATE grind no longer starts FATEs above your level.** Level sync only lowers your level to match a FATE, it never raises it, so a FATE above your level could not be contributed to and walking to it only wasted time. FATEs above your level are now skipped; the tracker's unavailable list shows "FATE level N is above your level M". FATEs at or below your level run exactly as before.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.0.3.9 (2026-10-18) [testing]
### Fixed
- **Display name format and sort order changes are now saved.** Edits in the FATE tracker's "Sorting & Display" settings previously lived only in memory and reverted on the next plugin load; every change now persists immediately.
- **Reset to Default restores the actual default sort order.** The reset button dropped the Time Remaining criterion and put Time Remaining Urgent in ascending order (urgent FATEs last); it now restores the shipped six-entry default, shared with the config's own default so the two cannot drift apart.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.0.3.8 (2026-10-13) [testing]
### Fixed
- **BossMod Reborn no longer runs its own job rotations beside Gluttony Combo during FATEs.** The FATE grind creates and uses its own BossMod preset, "LazyFateAutomation", holding only the movement, FATE-targeting, level-sync and stay-close-to-target modules (melee and tanks close in, other roles hold at 10 yalms), and rewrites it each time the grind starts so an old or edited copy cannot bring job rotations back.
- **The grind no longer clears a BossMod preset another plugin (such as AutoDuty) or the player set.** It turns its preset on and off with BossMod Reborn's standard preset calls and only ever clears its own. Two calls BossMod Reborn does not provide, which failed on every attempt, are gone, and a failing call is logged once per run.
### Changed
- The BossMod preset named "Gluttony" that earlier versions created is no longer used. It is left untouched in BossMod's preset list and can be deleted there by hand.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.0.3.7 (2026-10-05) [testing]
### Fixed
- **The boss FATE icon on the server info bar entry now actually renders.** The previous testing build showed no icon at all because the glyph reference pointed at an empty slot instead of the boss FATE icon; the icon value is now pinned so it stays the boss glyph.
### Notes
- Testing channel only; the production channel is unchanged.
- Click behavior, the confirming second click and every other part of the server bar entry are unchanged.

## v0.0.3.6 (2026-10-05) [testing]
### Changed
- **The server info bar entry shows the boss FATE icon instead of the sword glyphs.** The same icon is used in every state; the bot's on/off state stays in the text (": On", ": Off" and the rest), exactly as before. No other entry is affected.
### Notes
- Testing channel only; the production channel is unchanged.
- The click behavior, the confirming second click and everything else in the previous build are unchanged.

## v0.0.3.5 (2026-10-05) [testing]
### Added
- **Server info bar (Umbra) toggle for the FATE bot.** The plugin adds a "Lazy Fate Automation" entry to the game's server info bar, which Umbra renders as a button. It shows the bot state with the sibling entries' sword icon: On, Off, "(stopping)" while a soft stop is pending, or the live state such as "Paused (in instance)". Clicking it stops the bot (Ctrl+click waits for the current FATE to finish, like the window's soft stop); when stopped, the first click arms the start and a second click within 10 seconds confirms it, so a stray click cannot start the automation. Starting still requires a logged-in character, exactly like the Lazy Hub switch.
- New display setting "Show server info bar entry" (on by default) hides or shows the entry; it can also be hidden per-plugin in Umbra or under /xlsettings -> Server Info Bar.
### Notes
- Testing channel only; the production channel is unchanged.
- The Lazy Hub quick controls, the snapshot endpoint and all other behavior are unchanged.

## v0.0.3.4 (2026-10-05) [testing]
### Fixed
- **The currency-focus fallback setting now takes effect.** In the previous version both fallback options kept rotating the focused zones identically. Zone swaps now first pass through every focused zone; once a full pass finds no FATE to run, "Continue normally" (default) resumes the usual zone rotation (achievement-guided / same expansion), while "Idle in zone" stays put and waits for focused-currency FATEs instead of grinding other FATEs.
- Excluding every focused zone now falls back the same way instead of waiting in place.
- The fallback setting's in-game help describes the new behavior.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.0.3.3 (2026-10-05) [testing]
### Added
- **All FATE zones are supported and selectable.** The zone list is now built from the game's own data: every A Realm Reborn through Dawntrail zone with FATEs and a teleport aetheryte (47 zones), grouped by expansion in the settings, so future zones appear with no plugin update. Zone swaps no longer pick zones the aetheryte network cannot reach; automation inside foray zones (Bozja, Eureka, Occult Crescent, cosmic exploration) is unchanged when the character is already there.
- **FATE type selection.** The settings offer a switch per FATE type: kill & boss, item collection (turn-in), escort, defend, seasonal event, chase, and the two Firmament types. Unchecked types are never started. Defaults unchanged: every type runs.
- **Currency focus.** A new setting focuses the automation on a FATE reward currency: Company Seals (A Realm Reborn through Stormblood zones), Bicolor Gemstones (Shadowbringers and later) or Yo-kai Medals (the Yo-kai Watch event zones). While a focus is set, zone swaps prefer zones whose FATEs reward that currency, and a fallback setting chooses between continuing normally (default) and idling until a focused FATE is up. A grind mode with its own zone list still wins over the focus.
- **Settings reorganized into collapsible sections** (FATE selection, currency focus, swap zones, sorting & display). The zone list is grouped by expansion with a text filter, two-column checkboxes and per-expansion all/none buttons instead of one long checklist.
### Notes
- Existing configs load unchanged: every new setting defaults to the previous behavior.
- Lazy Hub quick controls and the local dashboard snapshot (port 10505) are unchanged.
- Testing channel only; the production channel is unchanged.

## v0.0.3.2 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the FATE bot switch (starting asks for a confirmation), "Stop when safe", "Prioritize Forlorn Maidens", "Swap zones when empty", the three FATE filters (longest duration, least time left, furthest progress) and the grind mode to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- The zone swap, the FATE filters and the grind mode can only be changed while the bot is stopped. The filters have limited ranges that still let FATEs through.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.0.3.1 (2026-09-12)

### Added

- Combat now prioritizes a Forlorn Maiden or the Forlorn (the rare bonus mob that can spawn mid-FATE and despawns quickly if not killed) over the FATE's normal targets. When one is present it becomes the automation's hard target until it is defeated or disappears; normal nearest-target behaviour resumes automatically afterward. New setting "Prioritize Forlorn Maidens" (on by default).
- Debug log line when a Forlorn is detected or clears, for troubleshooting.

### Fixed

- The fate-priority sort order list could grow duplicate entries over repeated updates (harmless to ordering, just clutter in the settings window). Existing installs are cleaned up automatically on the next load.

## v0.0.3.0 (2026-09-07)

### Added

- Dashboard snapshot endpoint: the plugin now serves a read-only JSON snapshot of FATE and hunt state at http://127.0.0.1:10505/fates on the game host (new FateSnapshot service types). Loopback-only, no settings. The home dashboard relay polls it; nothing in the plugin's FATE automation behaviour changes.
- The snapshot lists each active FATE with progress, seconds remaining, bonus flag, and whether the player is inside it, capped at the 12 most relevant (joined FATE first, soonest to expire next).
- The snapshot carries a session counter of FATEs completed (a joined FATE that reaches 100% and then ends counts once) and the number of unlocked hunt bills with their total monster kills so far.
- The snapshot names one live elite hunt mark present in the current zone (the game's own hunt-target check, MobHunt.IsHuntTarget); no name when none is up.
- New debug command: "/lazyfate snapshot" prints the current snapshot state to the plugin log for troubleshooting.

### Notes

- The snapshot endpoint answers 503 only before the first character loads (title screen); afterwards it always serves the latest snapshot, matching LazyRetainerLive's behaviour.

## v0.0.2.0 (2026-09-05)

- Added the in-game "What's new" popup. After Lazy Fate Automation updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/lazyfate changelog` any time to reopen it.
- No change to FATE grinding: zone swapping, the duty pause, the Gluttony lease and every sort/blacklist setting are unchanged.

## [0.0.1.45] - 2026-08-17
### Fixed
- **Pauses inside instanced content and RELEASES the Gluttony lease.** `FateGrind` had no duty gate: queuing
 into a dungeon/trial/raid while the grind was running left the Gluttony lease live for the whole duty
 (FATE config overlay - `DPSAlwaysHardTarget`, `DPSRotationMode=Nearest`, `InCombatOnly=false`,
 `OnlyAttackInCombat=false` - plus every job combo forced into auto-mode), and every out-of-combat loop
 iteration cleared the player's target. In an 8-man raid on WHM that snapped the hard target back to the
 boss on every DPS GCD and every heal fell through the heal stack to Self. The loop now detects
 `BoundByDuty && !PublicEvent.IsFateTerritory` (forays / Bozja / Occult Crescent / Cosmic still run), tears
 down the BossMod preset, stops vnavmesh, calls `GluttonyComboIPC.Release` (Auto-Rotation falls back to
 the user's own settings for the duty), does NOT touch the target, and idles with status
 `Paused (in instance)` until back in a FATE zone, where a fresh lease is acquired on the next engage.
- **Auto-Rotation control actually works now.** `GluttonyComboIPC.Enable` called `SetAutoRotationConfigState`
 x7 before the first `SetAutoRotationState`; Gluttony's `AddRegistrationForAutoRotation` (through 1.0.4.141)
 then threw `KeyNotFoundException` on every `SetAutoRotationState`, so the plugin never turned Auto-Rotation
 on/off (the user had to toggle it by hand, and it stayed on afterwards) and logged
 `Gluttony Combo: Enable failed: Exception has been thrown by the target of an invocation` every frame
 (70 MB LazyFateAutomation.log). `SetAutoRotationState` is now sent first, which works against both the
 fixed Gluttony 1.0.4.142 and older builds.
- **`InvalidLease` handled on every IPC call** (`SetAutoRotationState`, `SetAutoRotationConfigState`,
 `SetCurrentJobAutoRotationReady`), not just the last one - a lease suspended by Gluttony (job change) is
 forgotten immediately and re-acquired (still throttled to one registration per 10s).
- IPC warnings are throttled to one per 10s.

## [0.0.1.44] - 2026-06-27
### Fixed
- **Stop now halts vnavmesh immediately.** Hitting Stop (or `/lazyfate stop`) while the bot was pathfinding/flying to a FATE previously left vnavmesh navigating to the destination on its own - cancelling the plugin's task does not stop vnav's in-flight movement. `FateToolKit` Running=false and the `FateGrind` task teardown now call `Svc.Navmesh.PathfindCancelAll` + `Svc.Navmesh.Stop` (cancel any in-progress pathfind AND stop following the current path), so the character stops the moment Stop is pressed.

## [0.0.1.43] - 2026-06-27
### Fixed
- **Stop now fully releases the Gluttony Combo lease** instead of only disabling auto-rotation. Previously, Stop (and `/lazyfate stop`, and auto-complete) left Gluttony "controlled by Lazy Fate Automation" with the lease still held, so manual/macro control of Gluttony stayed locked out. `FateToolKit` Running=false now calls `GluttonyComboIPC.Release` (which calls `ReleaseControl`) instead of `Disable`; a fresh lease is acquired on the next grind start. Between-FATE pauses still use `Disable` (keep the lease, just stop the rotation).

## [0.0.1.42] - 2026-06-27
### Changed
- Renamed the BossMod combat preset `CBT - Gluttony` -> `Gluttony` (dropped the leftover "CBT -" prefix that came from the original "CBT - DwD" community preset). The status bar now reads just "Gluttony".

## [0.0.1.41] - 2026-06-27
### Fixed
- **Critical: Gluttony Combo lease churn that crashed Gluttony and tanked FPS.** `GluttonyComboIPC` re-registered a new lease on every transient IPC hiccup; because Gluttony's `CreateRegistration` dedups on `PluginName == internalPluginName` (and `PluginName` stores the *display* name), the dedup never matched and duplicate "Lazy Fate Automation" registrations piled up. Two or more registrations make Gluttony's `Search.AllJobsControlled` `ToDictionary` (keyed by plugin name) throw on every UI render and rotation tick - dead framerate, an error dialog in Gluttony's settings window, and a non-functional toggle macro. The lease is now acquired exactly once (throttled, only when none is held) and is never dropped on a transient error - only when Gluttony itself reports the lease invalid (by then it is already removed, so re-acquiring cannot duplicate).
### Changed
- Renamed the BossMod combat preset `CBT - DwD` -> `CBT - Gluttony` so the status bar reflects the new combat engine. Preset JSON re-brotli-compressed in `FateGrind._presetCompressed`; `_presetName` updated to match.
### Notes
- After updating, **reload Gluttony Combo** (or restart the game) once to clear any orphaned duplicate registrations left behind by v0.0.1.40.

## [0.0.1.40] - 2026-06-27
### Changed
- Combat is now driven by **Gluttony Combo** instead of BossMod's "DwD" autorotation. BossMod is kept only for movement and danger avoidance; Gluttony Combo's lease-based Auto-Rotation now owns the combat rotation **and** target selection.
- `FateGrind.HandleIntegrations` enables Gluttony Combo Auto-Rotation on FATE engage via the `GluttonyCombo` IPC (RegisterForLease -> SetAutoRotationState -> SetCurrentJobAutoRotationReady), configured for FATE grinding: DPSRotationMode=Nearest, FATEPriority=on, DPSAlwaysHardTarget=on (so BossMod movement follows Gluttony's hard target), InCombatOnly=off, BypassFATE=on, DPSAoETargets=3.
- BossMod `MiscAI.AutoTarget` now yields target authority to Gluttony: `Retarget=NoTarget` (only auto-targets when the player has nothing targeted) plus `FATE=Enabled` for the bootstrap case. The `MaxTargets` pull cap is retained.
- `FateGrind.DeactivateIntegrations` and the run-stop path disable Gluttony Combo Auto-Rotation so it never fires while travelling between FATEs.
### Added
- IPC subscriber for Gluttony Combo's lease-based Auto-Rotation (prefix `GluttonyCombo`) with lease lifecycle (register/enable/disable/release) and FATE-grinding config.
- `Ipc.GluttonyCombo` flag; `Service.Gluttony` instance wired into plugin start/dispose.
### Notes
- Requires Gluttony Combo installed; the current job's Single-Target + AoE combos are enabled in Auto-Mode automatically. If Gluttony Combo is not loaded, the IsLoaded guard skips the integration and combat falls back to BossMod's prior behavior.
- Version jumped 0.0.1.39 -> 0.0.1.40 (no 0.0.1.39 CHANGELOG entry existed; this entry covers the combat-engine switch).

## [0.0.1.38] - 2026-06-09
### Fixed
- Prevented mounting and dismounting loops after FATE completion by keeping the bot in Engaging state (clearing remaining combat) before transitioning to BetweenFates or deactivating integrations.

## [0.0.1.35] - 2026-06-07
### Changed
- Stop movement and remove dismount/landing logic from `TeleportTo` pre-cast checks. Teleport casts will now initiate directly while remaining mounted.
- Exclude city hubs (where mounting is disabled) from random zone swapping, gemstone allowed zones, relic allowed zones, and the UI zone selector.

## [0.0.1.34] - 2026-06-07
### Added
- Added stuck check mitigation for combat/engage pathfinding fallbacks.
- Wait for combat to end before mounting.

## [0.0.1.33] - 2026-06-07
### Added
- Only dismount before teleporting if the player is flying (`Player.InFlight` is true). If the player is mounted on the ground, they will now remain mounted while teleporting, which makes travels faster and more natural.
- Added robust mounting verification and retry loops inside `MoveTo`. If the player is in combat, the bot stands still and waits for combat to end before attempting to mount.
- Added mid-travel dismount checking inside `MoveTo` pathfinding loops. If the player is dismounted mid-travel (e.g. from getting aggroed/hit), the bot halts movement, waits for combat to end, mounts up, and resumes pathfinding rather than walking on foot.
- Rewrote combat/engage stuck detection in `HandleCombatStuckDetection`. Instead of depending on `InCombat` (which is false when running between FATE mobs) or `IsMoving` (which returns false when stuck against a wall), it now tracks position changes relative to the current target and activates `vnavmesh` pathing fallback if progress towards a distant target stops for 1.5 seconds.
- Added explicit landing and dismounting calls at the beginning of `TeleportTo`, and wait for `!Player.IsBusy` to prevent teleport casts from immediately failing when mounted/flying.
### Fixed
- Fixed task crashing on teleport failures by replacing `ErrorIf(!ActionManager.Teleport)` with a robust 3-attempt retry loop that falls back to the `/return` recovery gracefully.

## [0.0.1.26] - 2026-06-07
### Added
- Added combat stuck detection and mitigation in `HandleCombatStuckDetection`. If BossMod's straight-line movement gets the player stuck on trees/obstacles in combat for 1.5 seconds, the bot disables BossMod movement and uses `vnavmesh` to pathfind around the obstacle to the target.
- Added auto-skipping for NPC dialogue SelectString option lists in `TaskBase.WaitUntilSkipping`.
### Fixed
- Gated teleporting and mounting on `!Svc.Condition[ConditionFlag.InCombat]` in to prevent getting stuck in combat.
- Prevented rapid mounting and dismounting loops during chain FATEs while waiting for the next FATE to spawn.

## [0.0.1.23] - 2026-06-06
### Changed
- File logging now suppresses DBG/TRC scope tracing by default; only WRN/ERR are written to the plugin log file. Set VerboseFileLogging to true in the plugin config (LazyFateAutomation.json) to restore full debug logging for troubleshooting.
- Fixes ~28 MB log growth observed from FATE-grind DebugContext scope enter/exit tracing.

## [0.0.1.19] - 2026-05-31
### Added
- Added a 30-second cooldown on empty-zone teleports to prevent rapid infinite teleporting loops when all selected/mode zones are empty.
### Changed
- Moved the checkable swap zones list exclusively to the Settings panel (hidden by default) rather than showing on the main tracker window to keep the UI clean.

## [0.0.1.18] - 2026-05-31
### Added
- Added ability to list and selectively restrict/exclude teleport zones directly in the main UI and settings panel.
- Added Select All and Clear All quick-configuration controls.
- Added custom filtering to relic item target zone swapping to strictly honor user restrictions.

## [0.0.1.17] - 2026-05-31
### Fixed
- Fixed same-zone teleport race conditions where the bot would immediately proceed and start moving before the teleport cast actually began or completed.
- Added a robust 2-second timeout safeguard to detect if the teleport cast failed to start.
- Added an automatic recovery mechanism that executes the `/return` command to reset the client state if it detects the client is stuck in the FFXIV "another teleport is underway" bugged state.

## [0.0.1.15] - 2026-05-30
### Fixed
- Fixed an issue where the bot would mount, dismount, and then get stuck saying "Automation: Dismounting" during zone swaps or same-zone teleports.
- Added a wait condition to ensure the dismount animation lock has fully decayed and player movement momentum has stopped before executing the teleport cast.
- Corrected task status reporting to reset back to "Teleporting" after a dismount completes.

## [0.0.1.12] - 2026-05-24
### Added
- Added proactive landing and dismounting checks before initiating any teleportation action. If the player is mounted/flying in the air, the bot will safely descend, land, and dismount before casting Teleport, preventing silent casting blocks and infinite zone-change hangs.

## [0.0.1.10] - 2026-05-18
### Fixed
- Wrapped all BossMod/BMR and TextAdvance IPC calls in robust try-catch blocks to prevent unhandled IpcNotReadyError exceptions from crashing the plugin during start/stop state changes.

## [0.0.1.9] - 2026-05-11
### Added
- Routed all internal Automation task state machine events, errors, and cancellations through Svc.LogToFile.
- Improved Svc.LogToFile path resolution to dynamically detect Proton/Wine home directory structure under Linux/Bazzite (`Z:\home\<username>\.xlcore\logs\`) for live diagnostics.
