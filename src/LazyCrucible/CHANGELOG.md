## v0.1.9.28 (2027-01-01) [testing]
### Changed
- **Stale AutoDuty BossMod recovery now supports BossModReborn IPCV2 (7.5.8.40+).** When a stalled AutoDuty loop leaves BossModReborn 7.5.8.40+ automovement overrides active, recovery clears temporary overrides owned by AutoDuty and turns automovement off only when AutoDuty held active overrides, leaving manual automovement untouched. Legacy preset recovery for original BossMod and BossModReborn 7.5.8.39 and earlier is preserved and guarded so absent preset endpoints raise no errors.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.1.9.27 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.9.26 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.9.25 (2026-11-16) [testing]
- The suggestion note now stays on screen at the screen edges.

## v0.1.9.24 (2026-11-15) [testing]
- Time-critical notices (incoming cast, AutoDuty standby, conflict and low HP) stay pinned above the scrolling page in both windows.
- Both windows can be made small again, with a compact header and footer at short sizes.
- The Run roster card shows the plain count again, and help text on the Treasure and Display pages is back.
- The What's new window and the Report a problem popup now use the same custom window style as the plugin windows.

## v0.1.9.23 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders, in both windows.
- The current battle in the advisor battles list is shown in the accent colour with a "current" label instead of a raw marker, and "Show in the loadout rail" is a rounded accent-tinted row like the other lists.
- The close button is a drawn cross in a rounded box with an accent hover state and a "Close" tooltip that sits beneath the button.
- The Idle, Empty and Needs setup pills read clearly on the dark pill, the Home page no longer shows a one-item navigation band, and stat cards without a real ratio no longer draw an empty progress track.
- Both windows keep a minimum height so the header, body and footer always fit.

## v0.1.9.22 (2026-11-15) [testing]
- LazyCrucible now uses the approved custom shell with pink navigation and track toggles, responsive cards, aligned battle-plan and guide columns, and persistent footer actions.
- Main and guide windows now open at 1280×840 on first use, without the native title bar and with a drawn close button.

## v0.1.9.21 (2026-11-15) [testing]
- LazyCrucible's settings and fight guide now use card-based panels, a structured battle plan, and clearer grouped requirements.
- Main-window guide pages follow the actual focused fight and incoming casts, with persistent footer actions and improved narrow-window wrapping.

## v0.1.9.20 (2026-11-15) [testing]
- LazyCrucible's settings and fight guide use a searchable, card-based layout with live status, clearer requirements, and grouped controls.
- Battlehorn picks, fight mechanics, and recent choices are easier to scan at large and small window sizes.

## v0.1.9.19 (2026-11-15) [testing]
- Internal: added an offline test harness (tests/LazyCrucible.UiHarness) that renders the real main window, guide window and suggestion overlay to PNG images for UI review. The plugin itself is unchanged; no functional changes.

## v0.1.9.18 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.1.9.17 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# LazyCrucible â€” Changelog


## v0.1.9.16 (2026-10-13) [testing]
### Added
- **"Score: three familiars" run-roster mode, off by default.** For score runs. A run roster of one to three familiars scores the Beast Squad III bonus on every board, so with the option on the run roster is the best three familiars for the whole board instead of the board's full roster. The three are chosen from the familiars you own and that are not knocked out: they cover as many of the board's required interrupt, dispel and cleanse needs as any three can, then the damage the board calls to be blunted, then three of one kin when that costs no required cover (the Gambit bonus), then the rest by points. A roster of three saved for a different board is rewritten for the board you enter. Whatever the three cannot answer on the board is named on the window's summary line; nothing pops up. With three or fewer familiars the game registers the battlehorns itself, so the plugin leaves them alone. Found in the settings window and the Lazy Hub as "Score: three familiars".
### Notes
- With the option off, nothing changes. While AutoDuty drives the run roster the plugin stands by there, option on or off.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.1.9.15 (2026-10-13) [testing]
### Added
- **Mitigation in the horn picks.** Fights with a damage wall now field a familiar that blunts it, ranked below every interrupt, dispel and cleanse need, and counted only for a familiar above the danger HP line. Durga's Atomic Ray gets a magic answer (drake's Smoldering Scales, pugil's Water Wall or a Scalekin's Scaleskin); Borgny gets coblyn's Vulcanize for the poison plus a magic answer; Gargoyle's Sweeping Evisceration gets a physical answer (a Beastkin's Beastskin, coblyn's Vulcanize or adamantoise's Harden Shell). The fight guide lists these under "Calls for".
- One telemetry line per fight names the team on the horns and the needs it cannot answer (`uncovered=`).
### Changed
- **Works with AutoDuty.** While AutoDuty runs, it handles the run roster, shop, treasure, spoils and campsite itself, so the plugin stands by there; the battlehorns are AutoDuty's only with its "Fight picks" on, and the plugin picks them otherwise. AutoDuty's active profile is read through AutoDuty's own interface (its config file when that is unavailable), never changed; when neither can be read, every screen stands by, as before. The window shows one quiet line naming the screens it is standing by on.
- **No more corrections on top of AutoDuty's familiar picks.** AutoDuty re-applied its own picks every time, so they never reached a fight.
- **Fight guide: the Snarl -> Parting Blow advice is gone** (Parting Blow no longer dodges a hit since the September 17 hotfix). Plain tankbusters say to let a familiar with enough HP take them under Snarl; poisoning ones (Deadly Thrust, Cold Caress, Toxic Vomit) say to Parting Blow right after the hit so the poison leaves with the familiar; Gargoyle's Sweeping Evisceration says to save the Blink tome for it.
- Item values: Beastly Knife is valued like the elemental axes; Hero's Crown counts its Excellence proc (9 s of nullified attacks); Rapid Recast gear is valued; reraise items are worth a little less at Third Degree.
### Fixed
- **Patch 7.57: battlehorns the game registered itself (teams of three or fewer) are left alone**; a knocked-out member of a three-familiar team is no longer toggled off the horns.
- **Patch 7.57: the board's degree survives a job change** (the game now keeps the Crucible Mode until logout), so the degree passed to Gluttony Combo is no longer reset when the character returns to Beastmaster. It is forgotten at logout.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v0.1.9.14 (2026-10-06) [testing]
### Fixed
- **The board's difficulty degree now reaches Gluttony Combo during a fight.** The degree is set in the lobby (by a click or by AutoDuty) and the character then zones into the duty; the plugin used to forget it at every loading screen, so a fight always read as an unknown degree. It is now kept across loading screens and still forgotten when the Beastmaster job is left or the plugin unloads.

## v0.1.9.13 (2026-10-06) [testing]
### Added
- **The board's difficulty degree is now read and shared with Gluttony Combo.** The Crucible board layout reports the degree whenever it is set, by a click or by AutoDuty; the plugin keeps the last one (Standard, First, Second or Third) and offers it to Gluttony Combo 1.0.4.288 or newer, which uses it to price the hits a familiar or the character will take. The degree is forgotten when the Beastmaster job is left, and until the first time it is set the plugin reports none. The change is logged as one `PS|` line (`note=degree`).
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.12 (2026-10-05) [testing]
### Changed
- **The run-roster need-coverage correction no longer fires while AutoDuty drives the screen.** AutoDuty re-asserts its own roster through a confirm sequence that removes unfamiliar rows one per pass and holds its acceptance until they are gone; every correction written on that surface was removed before entry, and the acceptance follows the build's last pick by about half a second with nothing the plugin can observe in between â€” a guess there only spent the correction budget on rows that were going to be removed anyway. The surface is now left to AutoDuty entirely. The battlehorn surface is unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.11 (2026-10-05) [testing]
### Fixed
- **The run-roster need-coverage correction now waits for the roster itself to stop changing.** The previous fix judged a settled roster by edit timestamps, but the roster AutoDuty builds is driven through the monster notebook, whose selection writes never register as edits â€” so the timestamp stayed at screen-open while the build was still adding picks, and the correction still fired mid-build, where AutoDuty's continuing build and its confirm passes removed the added rows. The correction is now due only once the selected roster has been unchanged for 1.5 seconds â€” what the plugin sees every frame â€” never on an empty roster, and it still re-arms after any later AutoDuty write. The screen log's roster needfix line now also carries the age of the last edit (`adedit=`), the roster's quiet time (`adstb=`) and the selected count (`flutes=`).
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.10 (2026-10-05) [testing]
### Fixed
- **Run-roster need coverage no longer fires while AutoDuty is still building its team.** The roster correction used the battlehorn's three-pick threshold, so any selection of four or more familiars counted as a finished team and the correction could fire in a quarter-second pause mid-rebuild â€” AutoDuty's continuing build then removed the added rows (five runs on 2026-10-05: every roster correction was torn down and no answerer reached the run). The roster now waits for its own capacity (10/12/14/12/15 per board) to be selected, or for the long quiet, before it corrects. A roster AutoDuty has wiped empty is also left alone: an empty selection is the start of its build, not the end of one.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.9 (2026-10-03) [testing]
### Fixed
- **A rare game crash when the plugin updates or reloads while the game is running.** The screen-recorder and agent-probe hooks could still be mid-call on the game's thread at the moment the plugin was unloaded, and the game then closed on an unhandled error. Every hook now counts the calls inside it, the unload waits (up to one second) for them to finish before the hooks are released, and a call that arrives after release returns harmlessly instead of failing.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.8 (2026-10-03) [testing]
### Fixed
- **Need coverage on top of AutoDuty waits for AutoDuty to finish building its selection.** The previous version wrote the correction after AutoDuty's first toggle, when only one familiar was picked; the selection reverted within a fraction of a second and all four allowed corrections were spent in 1.5 seconds, before AutoDuty had even built its team. A fight that needs a dispel (the Strix Piece) then ran with no dispeller on the horn, five fights in a row. The correction now waits until AutoDuty's selection holds three picks (or has been quiet for 1.5 seconds if it stops short) before it is made. The same applies to the run roster, where AutoDuty clears the selection one pick at a time.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.7 (2026-10-03) [testing]
### Added
- **One line per fight names what the horn can answer.** When a formation pass settles for an identified fight, a new `HC|` line lists the rows actually standing on the horn and grades the fight's needs against them (`I/D/C:R/U:row` per need, or `miss` when no row answers), including picks an external driver made. The grade is re-stated whenever the settled horn changes while the screen is open, so answer coverage can be read from one line.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.6 (2026-10-03) [testing]
### Fixed
- **Need coverage on top of AutoDuty now reaches the fight's horn slots.** AutoDuty sets its Battlehorn picks one toggle at a time and confirms shortly after the last one. The correction was written once, after the first toggle, and every later toggle overwrote it, so the dispel or interrupt answer a fight calls for never stayed on the horn. The correction is now made again after each AutoDuty toggle (at most four per screen) and the last one lands after AutoDuty's last toggle and before its confirm. The run log's `adn=` field counts the corrections made on a screen.
### Notes
- Testing channel only; the production channel is unchanged.

## v0.1.9.5 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the selection switches (filling the familiar roster, setting the Battlehorns, picking who rests) and the display switches (opening the guide automatically, announcing picks in chat, recording screens to the log) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- The switches that buy, feed, choose treasure or take loot are not offered.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.1.9.4 (2026-10-03)

- **Need coverage is corrected on top of AutoDuty's picks.** AutoDuty runs whole boards with its own leveling familiars, and its battlehorn picks and roster rebuilds are blind to what the fights call for: in a full automated evening, every enemy buff that ran its whole duration was a fight where no dispeller was on the horns even though one sat in the roster, and the healer fight often had no interrupter in the roster at all. The plugin no longer stands down entirely while AutoDuty drives: once its selection on a screen has settled (its writes come one toggle at a time), a minimal correction swaps an answerer in for one pick that answers nothing â€” its leveling picks are otherwise kept, and a fight whose needs are already covered is never touched. The roster gets the same treatment at the board entry: when none of the board's fights' needs has a healthy answerer in the built roster, one is appended (room permitting) or swapped in. The log names every correction (`autoduty-needfix`, with the exact swap) and every need that could not be covered and why (`miss=`). One correction per screen; a later AutoDuty write still wins. Screens played by hand are unchanged.

## v0.1.9.3 (2026-10-02)

- **Fight guide checked against recorded runs.** Entries the runs disprove are corrected: Sand Tempest's blind (Lakhamu + Golem), Borgny's Toxin and petrification (Catoblepas) are never cleansable, so they are no longer cleanse counters and Scouring Ash is no longer listed for petrify; resist items are the counter. Black Eruption is the Bishop's cast. Fanaticism's cast is 6 s and Sweet Steel's 4 s (the game panel's values), Blood Sword is not interruptible, and seven cast times that the recorded castbars contradict by a second or more follow the castbars. Where a run could not settle a claim (the Golem's Might dispel), the guide says no run has shown it.
## v0.1.9.2 (2026-10-02)

- **Fight guide (First Master's Board, Strix Piece)**: the guide no longer lists Soul Crush as a counter for the Aero III knockback. The game never flags either Aero III cast as interruptible (none of the five recorded casts was), so no interrupt can stop it. The line now says the only counter is killing the Plume add before its 12-second cast ends, and the fight's kill order names the Plume.
- **Battlehorns**: with that need gone, Strix Piece picks a dispeller for Ultimate Focus and spends no horn on a Soulkin for the knockback.

## v0.1.9.1 (2026-10-02)

- **Run roster**: the team filled at the entry menu is chosen by the abilities the board's fights need. Each familiar answering an interrupt, dispel or cleanse that a fight of the board requires is placed first (Required before Useful, per fight), and only the remaining places go to the point score. Previously the whole team was ranked by the point score alone, so a board's only Soulkin or Wavekin could be left off the team behind elemental-weakness hitters, and the fight guide's own counters were never considered.
- **Advisor window**: the "Roster" line (familiars in the most battles' picks) is built from the same need-first picks as the Battlehorns, so it matches what each fight actually selects.

## v0.1.9.0 (2026-10-02)

- **Battlehorns**: the three familiars are chosen by the abilities the fight needs. Interrupt (Soul Crush), dispel (Quelling Wave) and cleanse (Scouring Ash) needs are covered first, Required before Useful; the elemental weakness, crowd control and stats only decide between familiars that cover the same needs. Previously a single point score let an elemental-weakness match outvote an interrupt or dispel the fight called for, and the guide could report a need the picker never considered.
- **Fight guide**: the picks and the guide read one need list per fight. A need is Required when the game's enemy panel calls for it or sources agree, and Useful when it is single-sourced or disputed. Each need shows the familiar that covers it. The warning mark appears only for a Required need nothing can cover and gives the reason (not captured, knocked out, or the horn slots went to other needs); an uncovered Useful need is shown without a warning, with the same reason.
- **Fight guide**: counters that a source or the game panel contradicts are marked disputed instead of required.
- **Telemetry**: the horn selection line records which familiar covers each need, or why none does.

## v0.1.8.0 (2026-09-30)

- **Fight guide: incoming-cast warning.** While an enemy casts Atomic Ray (Second Master's Board, Durga Piece: 12.7 s castbar, 3,998 and 4,782 damage to a character with about 4,060 HP, even with the familiar holding enmity), the fight guide window shows the cast name, the seconds left and the damage, and opens on its own when the cast starts (when "Open the fight guide on the upcoming fight" is on). Read-only: nothing is pressed.
- **Fight guide: low-HP entry advice.** When the upcoming fight is First Master's Board battle 3 (Corpse Flower + Queen Hawk) or Second Master's Board battle 6 (Durga) and the character is under 70% HP, the guide says so. Battle 3 is a random-space outcome with no campsite before it; every recorded visit entered at 1-42% HP and ended in knock-outs.
- **Fight guide: text corrected from recorded fights.** On the Properties of Darkness (Strix Piece) is a single hit on whoever holds enmity, not a room-wide hit. Grim Fate is a five-hit cast of 645-1,030 per cast. Sweeping Evisceration, Obliterate and Salivous Snap are listed as hits that follow enmity. Rotten Stench hits the character and the familiar together. Atomic Ray's castbar and damage are the measured ones. Lines taken from recorded fights carry the new `LOG` source tag.
- Only First Master's Board battles 0, 1, 3, 5, 7 and 8 and Second Master's Board battles 1, 3, 5 and 6 have measured data; every other fight in the guide stays guide-derived and keeps its guide source tags.

## v0.1.7.0 (2026-09-30)

- **AutoDuty stand-down**: the plugin now leaves the Crucible screens alone for AutoDuty only while AutoDuty is actually stepping. AutoDuty can keep reporting "running" after its loop has stopped (seen after a run ends), and the plugin used to keep standing down for as long as that lasted, including on boards played by hand. It now also reads AutoDuty's looping and navigating state and where the character is: a loop that is not navigating the current board, is navigating a different board, or has made no progress in the lobby is treated as stalled, and the plugin works normally until AutoDuty starts a new run. The stand-down note in the log and the main window say which case was seen.
- **AutoDuty preset in BossMod Reborn**: while AutoDuty is judged stalled inside a board, the BossMod Reborn preset named "AutoDuty" that the stalled loop left active is cleared. That preset retargets to enemies of its own choosing and walks the character to them, and only AutoDuty stopping clears it. A preset with any other name is never touched.

## v0.1.6.0 (2026-09-29)

- **Run roster**: the entry-menu team fill now waits for a re-opened menu to settle before writing. A re-opened board menu briefly shows the previous session's team in one list while the roster read is still empty, and a fill planned from that mismatch toggled the live team off and aborted on the read-back, leaving the team empty. The fill now waits until the two lists agree, then writes normally.

## v0.1.5.0 (2026-09-26)

- **Battlehorns**: familiar read-back now verifies team membership rather than strict positional order against advisor priority rankings. Previously, when the active party slots held the chosen familiars in an order different from the advisor's score ranking, the read-back treated the permutation as a mismatch and aborted with an erroneous disarm.
- **Battlehorns**: selection restore after an abort now checks membership equality across active horn slots so restored selections leave clean state rather than disarming the screen.

## v0.1.4.0 (2026-09-26)

- **Run roster**: the Bentbranch Meadows entry menu now fills a team even on a board's first entry, when no team is saved yet. Previously the menu was skipped exactly then, which left the First Master's Board without familiars.
- **Run roster**: team size now follows the board (twelve familiars on the First Master's Board) instead of a fixed ten, which had been under-filling every board after the first.

## v0.1.3.0 (2026-09-26)

- **Beast Feed**: feeding no longer stalls while a knocked-out familiar is on the picker. The game marks a knocked-out familiar "cannot eat" whatever is offered, and the kin cross-check read that as the feed not fitting, so every feed was left for the player until the familiar was revived. Knocked-out familiars no longer take part in that check.

## v0.1.2.0 (2026-09-22)

- **Treasure**: takes the best choice instead of only suggesting it. Live button clicks confirmed choice *k* is event param `2+k`, so the pick path that was already built can fire.

## v0.1.1.0 (2026-09-21)

- **Beast Feed**: picks the familiar each feed helps most in the fights ahead and confirms it (kin, satiety, no repeats, knocked-out familiars honoured).
- **Shop**: buys the heals, resistances, gear and feed the upcoming fights call for; never sells and never leaves the shop.
- **Spoils**: takes everything when it all fits; otherwise lists the best items first.
- **Campsite**: selects which familiars rest; Rest stays with the player.
- **Treasure**: marks the best choice and explains why.
- **Fight guide** (`/lazycrucible guide`): all five boards, with horn picks and their reasons, dangerous hits, mechanics and what to bring; opens on the next fight.
- **Hands back**: any input made by hand on one of these screens, or AutoDuty running, hands that screen back to the player. Each screen has its own switch, on by default.
- **Error reporting** covers the new screens: a screen automation that keeps failing drops the input in flight, pauses with one chat notice and retries on its own.

## v0.1.0.0 (2026-09-21)

- **First release**, split out of GluttonyCombo: the Beastmaster familiar selection for Crucible of the Unbroken now lives here, and GluttonyCombo keeps the Beastmaster rotation. Both automations are on by default and each has its own switch.
- **Run roster**: on the Bentbranch Meadows entry menu, sets the ten familiars that cover the board's battles best, once per visit.
- **Battlehorns**: on the formation screen before every fight, puts the three familiars that answer that fight's mechanics on the horns (elemental weakness, interrupts, dispels, cleanses, crowd control the enemies are vulnerable to). Knocked-out familiars are never picked; badly hurt ones lose to a healthy familiar that fits nearly as well. The fight itself is never started.
- **Picks in chat**: one line per fight naming each familiar and why it was chosen (`"Announce picks in chat"`). The window shows the latest selection.
- **Manual edits win**: a roster or horn change made by hand (or by another tool) stops the automation for that screen, and a roster edited that way is kept for the rest of that visit.
- **Stands down for AutoDuty**: while AutoDuty is running a board (it picks its own familiar team), the familiar screens are left alone (`"Stand down while AutoDuty is running"`, on by default).
- **Fixed** (carried over from GluttonyCombo testing builds): the item shop's Beast Feed screen was treated as the Battlehorn screen, so feeding a familiar after the elite fight could fail or move the feed target. The feeding and campsite screens are now never touched.
- **Fixed** (carried over): a run roster cleared and rebuilt on the entry menu (by hand or by AutoDuty) is no longer overwritten mid-edit.
- **Beast-pick advisor**: picks for every battle on every board, the board roster and familiars worth capturing, under "Beast picks by battle".
- **Screen recorder** (`"Record Crucible screens to the log"`, read-only): writes each Crucible screen and every button pressed on it to the Dalamud log, groundwork for automating the path, spoils, treasure, shop, feeding, campsite and beast gear screens.
- Stands down with a chat notice while a GluttonyCombo version that still fills familiars itself is loaded.
- **Problem reports**: `/lazycrucible report <what happened>` or the "Report a problem" button writes a report to the plugin log with the zone, job, recent familiar-selection and screen lines, and the full contents of the Crucible screens that are open.
- **Error reporting**: an error is written as one line carrying the plugin version, build, zone, job and the full stack with file and line numbers. A part that keeps failing (familiar selection, the screen recorder, or its event and click logs) pauses with one chat notice and retries on its own; manual edits are still detected while the event log is paused.
- `/lazycrucible` opens the window; `/lazycrucible changelog` shows this list.
