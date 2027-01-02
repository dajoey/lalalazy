## v0.2.5.12 (2027-01-02) [testing]
### Fixed
- **Healthy Ninja ticks during Mudra or Ten Chi Jin no longer log false `heldmudra` near-miss entries.** The sequence gate still prevents any item use during Mudra or Ten Chi Jin above the emergency HP floor, and now records `heldmudra` telemetry only when an enabled HP, MP, deep-dungeon regen, or Echo Drops trigger actually crossed its threshold.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.2.5.11 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.2.5.10 (2026-11-27) [testing]
### Added
- A summoned chocobo switches to Healer Stance when three or more hostile mobs target the player. Its previous stance is restored only after the attacker count drops below three and the player reaches full HP.
- Chocobo control is enabled by default and has a dedicated Settings toggle. Existing configurations retain the default unless the feature is explicitly disabled.

## v0.2.5.9 (2026-11-16) [testing]
- `/autopotion debug` now prints a one-line state summary in chat.

## v0.2.5.8 (2026-11-15) [testing]
### Changed
- The HP, MP and regen threshold sliders accept a typed value again (Ctrl+click).
- The active job icon is back in the page header, and stat-card notes show at narrow widths.
- The telemetry switch help text shows the exact command again.
- The What's new window and the Report a problem popup now use the same custom window style as the plugin windows.

## v0.2.5.7 (2026-11-15) [testing]
### Changed
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- On narrow windows the footer status line reads in full instead of ending in an ellipsis, and the Stop button takes its own full-width row, tinted red.
- The threshold value sits at the right of the label line above the slider, so the slider thumb never covers it.
- Stat notes are shorter, and a long note wraps and grows the cards together instead of being cut.
- With the master switch off, rule titles, values and toggles are muted so the stopped state looks different from running; the header, close button and status pill match the other plugin windows.

## v0.2.5.6 (2026-11-15) [testing]
### Changed
- The settings window has a custom close button in the header, and the redundant outer scrollbar is gone; the body, rules and rail regions keep their own scrolling. Settings, profiles, potion decisions and automation behaviour are unchanged.

## v0.2.5.5 (2026-11-15) [testing]
### Changed
- The settings window uses a custom header without the native title bar, pink navigation and toggle controls, responsive rule, requirement and settings cards, live profile counts and a persistent Stop footer. Settings, job profiles, potion decisions and automation behaviour are unchanged, and existing configuration loads as-is.

## v0.2.5.4 (2026-11-14) [testing]
### Changed
- The settings window has been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents across every page. All settings, presets and automation behaviour are unchanged, and existing configuration loads as-is.

## v0.2.5.3 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog - AutoPotion

## v0.2.5.2 (2026-10-10) [testing]
### Fixed
- **Automatic item uses no longer cancel an open action sequence.** Any potion, ether, deep dungeon medicine or Echo Drops that would land while mudra seals or Ten Chi Jin are held is delayed until the sequence completes, instead of cancelling the ninjutsu mid-chain. The delay lasts only while the sequence is up (a mudra window is about six seconds) and lifts immediately after; at or below 25% HP the heal fires regardless - a cancelled jutsu is cheaper than dying. No other job's behaviour changes.
### Notes
- Testing channel only; the production channel is unchanged.
- With the optional decision log enabled, a held use is recorded with the `heldmudra` near-miss reason, rate-limited like every other near-miss line.

## v0.2.5.1 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the master switch, "Only in combat", "Only in a duty", the HP, MP and Regen potion switches with their thresholds, and Cure Silence (Echo Drops) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- The potion settings apply to the active job's profile, as in the settings window.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.2.5.0 (2026-09-05)

- New per-job option: "Auto-use Echo Drops when silenced". When it is on and Silence lands (mob silence spells, AoE silences, deep dungeon traps), AutoPotion uses Echo Drops from inventory to cure it automatically. Item use is not blocked by Silence, so the cure works exactly when nothing else can.
- OFF by default like every option, and per job like the rest: tick the new box in the settings window for the jobs it should apply to. With it off (the default) nothing changes - not even a status check.
- It reuses the same machinery as the potions: HQ Echo Drops are preferred over normal ones, the shared 750 ms cooldown after any potion use applies, and a Silence that arrives during that cooldown is cured on the next tick.
- If the diagnostic tap is enabled, the cure logs as an `e` event; when it cannot fire the near-miss reasons are `edblocked` (on cooldown / blocked) or `ednostock` (none in the bags).
- No change to potion behaviour. HP/MP/regen thresholds, the overshoot guard, the deep dungeon Rehabilitation lockout and the in-combat / in-duty gates all work exactly as before.

## v0.2.4.0 (2026-09-05)

- Added an optional "Log potion decisions" diagnostic, OFF by default. Turn it on with `/autopotion telemetry on` or the new Advanced / Diagnostics section of the settings window, and AutoPotion writes one line to its plugin log every time it uses a potion, plus a rate-limited line when a threshold was crossed and nothing fired.
- Purpose: the log line records the HP%, the MP%, the threshold that was in force and the job, so a threshold can be verified after the fact instead of guessed at. Nothing leaves the machine - the lines only go to the local Dalamud plugin log.
- The "nothing fired" lines say WHY in a short code: `hpover` (a potion was available but the heal would have been wasted), `hpblocked` / `mpblocked` / `rgblocked` (on cooldown or blocked by a status), `hpnostock` / `mpnostock` / `rgnostock` (none left in inventory) and `rgrehab` (Rehabilitation still up in a deep dungeon).
- These lines are heavily rate-limited on purpose: a repeated state logs once, not once per frame. Measured against 214 minutes of real play the near-miss lines come out under one line per minute, so the log stays readable.
- No change to potion behaviour. Thresholds, per-job profiles, the overshoot guard, the deep dungeon Rehabilitation lockout and the in-combat / in-duty gates all work exactly as before, and with the setting off (the default) the plugin does not even build a log line.

## v0.2.3.0 (2026-09-05)

- Added the in-game "What's new" popup. After AutoPotion updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/autopotion changelog` any time to reopen it.
- No change to potion behaviour: thresholds, per-job profiles and the in-combat / in-duty gates all work exactly as before.

## [0.2.2.1] - 2026-07-02
### Fixed
- **Plugin icon now shows in the Dalamud installer.** The manifest (`AutoPotion.json`) had no
 `IconUrl`, so installed copies displayed the "?" placeholder. Added the LalaImages icon URL.

### Notes
- No behavior changes. Part of a repo cleanup pass.
