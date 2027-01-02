## v1.0.4.354 (2027-01-02) [testing]
### Fixed
- **Party mitigation tally no longer floods the plugin log every 500 ms.** `FightBrainParty` keyed its tracked-status map by party slot index while pruning against `GameObjectId`, which cleared the tracked set on every half-second tick and re-logged every active party mitigation for its entire duration. Tracking now keys consistently by `GameObjectId` so each mitigation logs once on gain and again only after it drops and is reapplied.
- **BossModReborn builds without legacy `AIConfig.MaxDistanceToTarget` no longer warn on every job switch.** When BossModReborn refuses `Configuration.SetTransient` because `MaxDistanceToTarget` does not exist (replaced by native per-role `DistanceThresholds`), the refusal is now latched once per BossModReborn load instead of warning on every job or duty transition.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.353 (2027-01-01) [testing]
### Changed
- **Added BossModReborn IPCV2 (7.5.8.40+) support while preserving compatibility with earlier BossModReborn builds and original BossMod.** Crucible incoming-hit readings, Fight Brain timeline and danger-zone forecasts, dash safety checks, and conflict detection now resolve `BossModReborn.*` endpoints first and fall back to `BossMod.*` when present. Conflict checks on BossModReborn 7.5.8.40+ read automovement, custom queueing, smart targeting, and cooldown-plan execution state through the new configuration, AI, and plan endpoints instead of the removed preset surface.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.352 (2026-12-29)
### Fixed
- **The raidwide regen locks' own cast is no longer rewritten into a plain AoE heal.** While the lock's timed gate was owned, the AoE-heal combo path replaced the lock's Helios Conjunction press with Helios; the lock never saw its regen land and pressed again on every free GCD until the gate's fifteen-second window ran out, so one raidwide could produce three plain AoE heals on a full party and the regen itself landed ten to fourteen seconds late. The lock's press now bypasses combo replacement.

## v1.0.4.351 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v1.0.4.350 (2026-12-03) [testing]
### Changed
- **Blocked and parried hits now count toward tracked health** (merged from upstream WrathCombo). The network effect reader only treated plain damage and heal entries as health changes, so a hit that was blocked or parried was skipped by the party health estimate and by the in-flight damage estimate the auto-rotation uses to skip nearly-dead enemies. Those entries carry the reduced damage the target actually took and are now counted.
- **Server opcode names are looked up through a cached table** instead of a linear search wrapped in a try/catch on every network packet (merged from upstream WrathCombo). No behavior change.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
- Upstream's own pending-health rework in the same release (batched effect-result parsing, a pending-entry timeout, packet-decoded health written back to the enemy tracker) was not taken: the fork's 1.0.4.347 and 1.0.4.348 pending-health design already expires pending entries after 1.5 seconds and keeps packet-decoded health out of the tracker, and is unchanged.

## v1.0.4.349 (2026-12-01) [testing]
### Fixed
- **The White Mage and Astrologian raidwide regen locks no longer re-press their cast-time regen while the player is moving.** The movement stand-down only applied until the lock's first press: once latched, the lock re-queued the roughly two-second Medica III / Helios Conjunction cast on every tick while the player moved, until its four-second expiry let go. In a recorded fight the lock started Medica III ten times across six seconds around one raidwide, with eight of those casts cancelled a fraction of a second in. A moving player now gets no regen press at all, latched or not; the lock presses again on the first tick standing still before the expiry, or hands the movement to the Orbwalker when that integration is on.
- **Raidwide regen presses and completions now write one diagnostic log line each** (rate-limited to one per 250 milliseconds), so a second, unexplained re-press after a landed cast can be attributed to its cause from play data.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.348 (2026-12-01) [testing]
### Changed
- **Enemy health checks no longer read HP values decoded from network packets.** A network message table that can fall out of step with a game update could make a received packet be misread and a wrong health value written onto the tracker the auto-rotation reads. The tracker's health now comes only from the game object itself plus damage still in flight, recomputed every frame, so a misread packet can no longer put a wrong health in front of the rotation. Damage still in flight is still counted, so overkill avoidance is unchanged.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.347 (2026-12-01) [testing]
### Fixed
- **The auto-rotation no longer stops attacking an enemy once it falls to about half health.** Every hit seen on the network is held as pending damage until the game confirms it, and the rotation skips enemies whose health minus pending damage is zero. The confirmation was only recognised through a network message table that can fall out of step with a game update; when it did, no pending hit was ever cleared, the whole fight's damage stayed counted twice, and every enemy looked dead at about half health. Bosses and trash alike stopped being attacked from that point while manual presses kept working. A pending hit now stops counting 1.5 seconds after it was seen, whether or not the confirmation is recognised, so only damage still in flight is counted.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.346 (2026-11-30) [testing]
### Changed
- **The debug log's running-combo line reads the filtered combo list directly instead of copying it into an array first** (merged from upstream WrathCombo). The logged count and combo names are unchanged.
- **The loaded-plugin list in the debug file is now sorted by plugin name.**
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.345 (2026-11-30) [testing]
### Changed
- **Combo caches now refresh at the top of every cache-update pass, without the fixed one-second delay** (merged from upstream WrathCombo). After a job or zone change the filtered action list is rebuilt before the retargeting and opener work that follows it, instead of only on the job-change step a second later.
- **Action replacement no longer falls back to the raw button while the game is still loading a player.** The per-button replacement hook dropped its player-available, screen-ready and logged-in bails, so buttons keep resolving their combos during loading screens; the filtered combo list is also built once as a materialized list instead of being re-evaluated on each enumeration.
- **PvP checks now follow the game client's own PvP state flag instead of looking the current duty up in a content table.**
- Custom action click handling resolves a button's adjusted action id once, ahead of the custom-action check, instead of computing it twice.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.344 (2026-11-27) [testing]
### Changed
- **The BossMod compatibility checks now read the interface BossMod publishes for other plugins instead of reaching into its internals** (merged from upstream WrathCombo 1.0.4.28). Every conflict check against the original BossMod - auto-targeting, autorotation, custom queueing, smart targeting and AI targeting - now calls that published interface, so the checks keep working when BossMod reorganizes its internals. The BossMod Reborn checks already worked that way and are unchanged.
- **The plugin conflict list now also flags the original BossMod's smart targeting.** Only BossMod Reborn's smart targeting was flagged before; the original BossMod's setting is now checked the same way. The checks ask for a BossMod build that provides the new interface (version floor 7.5.7.16, up from 0.3.1.0) and read as no-conflict on builds older than that.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.343 (2026-11-25) [testing]
### Fixed
- **NIN: Fuma Shuriken is no longer suggested while Ten is not ready.** The mudra helper could offer Fuma Shuriken when the Ten action itself was still on cooldown, spending the mudra window on a suggestion that would not fire; the placement now checks the action is ready first (upstream WrathCombo fix).
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.342 (2026-11-24) [testing]
### Added
- **The Beastmaster Crucible rules now treat the first master board's ice dragon fight as a knockback fight.** The dive's push (about thirty yalms) resolves on a one-second cast with a half-second fallback bar, and both bars are now in the knockback table, so Vileskin is held for the push there instead of being spent on ordinary target picks - the same policy the other sixteen knockback fights already follow, from the same upstream fight-module source. The fight has not been played on this install, so the timing comes from those modules rather than recorded runs.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.341 (2026-11-17) [testing]
### Fixed
- **The Fight Brain countdown strip no longer keeps past forecasts on screen.** A clock mix-up inside the forecast tick compared the entries' Unix timestamps against the machine's uptime clock, so the rule that drops a forecast three seconds after its moment passed could never fire: old entries piled up, filled the forecast list, and the strip showed a fixed set of entries whose countdowns grew ever more negative for the rest of the session. The tick now prunes on the same clock the entries carry, and the strip itself shows only entries still ahead (with one second of grace), so a fight's leftovers disappear instead of counting up in the negative.
- **The Fight Brain countdown strip only draws during combat now.** Outside a fight it draws nothing, even while the forecast source is still answering, so the strip no longer sits on the screen between fights.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.340 (2026-11-15) [testing]
- The settings window has been rebuilt in the same custom window style as the other plugins and polished for the real in-game font and scale, with every preset, option and saved setting unchanged.
- The window uses a two-level layout: Combos, Automation and System tabs, a row of destinations for the open tab, a page header and a status footer that stays in view. Long pages fade out above the footer instead of being cut off.
- Preset cards have even padding, a larger title and toggles that sit inside the card, and a whole toggle row, label included, can be clicked. Search keeps one width on every page, shows a dimmed hint, has a clear button and reports a result count.
- The problem report button sits in the footer so it is reachable on every page and window size, and the status pill shows a running rotation in green and a blocked one in amber.
- This build also picks up the restyled shared What's new window and Report a problem popup.

## v1.0.4.339 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v1.0.4.338 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

## v1.0.4.337 (2026-11-09) [testing]
### Removed
- **The AI decision layer is gone.** The Fight Brain's question side - the raidwide mitigation ask, the pre-pull plan reader (party finder text and the `/gluttony plan` note command), and the party-callout reader - has been removed from the plugin, together with its relay address setting and the two "Plan Reader"/"Callout Reader" switches. GluttonyCombo no longer asks any decision model anything, sends no snapshot anywhere, and keeps no relay URL: the only network path it still uses is the movement tap's `/move/ingest` upload, which records the movement profiles and never carried a decision.
- What stays is pure code and unchanged: the rotation and every combo, the Fight Brain forecast reads and `FB|forecast` lines, the countdown strip, the shadow cast-gate lines, the party-data shadow rules (`FB|party-mit`, `FB|pos-zone`), and the movement recorder and shadow move planner. The move planner's `MP|` decision lines keep their exact format and now always carry the code pick only.
- The shadow move planner no longer has its ask-side toggle; `/gluttony movelog` now switches the recorder and the planner together, and its status line reads two switches instead of three.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.336 (2026-11-09) [testing]
### Fixed
- **Saving a custom action to a hotbar while in PvP now writes the PvP layout.** The custom-action editor's hotbar save told the game the write was a normal-slot write regardless of the current content, so a save made while in PvP updated the regular hotbar set instead of the PvP one; the call now passes the content check (upstream's fix), so the PvP variant of the slot is the one written.
- **The action-replacing hook answers in the game's own yes/no shape.** The IsActionIdReplaceable detour and its delegate declared an unsigned 64-bit return where the game's callback uses a boolean, so the replace decision relied on 0/1 marshalling to land correctly; both signatures now match the native BOOL return (upstream's fix), and the early-return values read true/false instead of 1/0. No behavior change is intended - this removes a latent hook-contract mismatch.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.335 (2026-11-07) [testing]
### Fixed
- **AoE heals no longer fire back to back on a party that is at or near full HP.** Follow-up to 1.0.4.334: on a party whose bars all read full or nearly full, the auto-rotation kept pressing AoE heals - a bar just under 100% never counted as full (regen-tick oscillation and display rounding), and a heal that had just gone out did not stand the press path down while it landed. Two changes, shared by Astrologian, White Mage, Scholar and Sage. First, a member only counts as needing an AoE heal on a real deficit: a bar at or above 98% reads as full for both the one-button average and the auto-rotation's member count, so no threshold setting (including the 100 "disable this check" setting, and a target count of 0, which is now floored at 1) can make a full party eligible. Second, the auto-rotation presses one AoE heal at a time: after a press goes out, the next waits out that cast's flight plus a second for the heal to land and party HP to propagate, so a movement-cancelled cast is no longer re-issued every tick. Real damage is never starved - a party still under the threshold after the window heals again immediately. Single-target heals, raidwide pre-casts and the 1.0.4.334 out-of-range fix are unchanged; the manual one-button still heals when pressed.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.334 (2026-11-07) [testing]
### Fixed
- **Healer one-button AoE heals no longer trigger off party members the heal cannot reach.** The Astrologian, White Mage, Scholar and Sage one-button AoE heal rotations averaged the whole party's HP: a member standing outside the heal's radius kept the average under the threshold, so the rotation kept choosing AoE heals (Helios, Medica, Succor, Prognosis and their oGCD neighbours) that could never heal that member. The trigger now averages only the members inside the heal's own effect radius (15y for the Helios family), alive and targetable, so the rotation returns to damaging while nobody reachable needs healing, and heals again the moment the far member comes back into range. Single-target healing is untouched: a member returning to range is picked up by the single-target path exactly as before. Raidwide pre-casts and the auto-rotation's own cast gate are unchanged.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.333 (2026-11-06) [testing]
### Fixed
- **The movement recorder and the shadow move planner actually start now.** Every load of 1.0.4.328-1.0.4.332 killed them at startup: the tap installed itself before the settings existed and died on an error the moment the plugin loaded, so no movement was recorded at all in any session and nothing reached the movement database. The tap now installs after the settings load, the settings read can no longer fail that way, and if an install ever fails again it retries on the framework tick and on every zone change (a login is one) instead of staying dead for the whole session.
- **The movement relay address can no longer be lost to a blank setting.** A blank relay address now falls back to the shared LAN Jev relay, so recorded movement reaches the database without anyone typing /gluttony movelog relay first; the command still overrides the address. Before this build a blank address silently switched the uploads off.
### Notes
- Testing channel only; the production channel is unchanged. Log only: nothing moves the character, nothing presses a button, never in PvP, off under AutoDuty. 1.0.4.328-1.0.4.332 collected no movement samples; this is the first build that can.
## v1.0.4.332 (2026-11-05) [testing]
### Added
- **A party-callout reader that joins chat words to the live fight state, log only (Jev Fight Brain).** While in combat inside a duty, short party and alliance chat lines from party members are read and joined to the exact state the plugin already sees: the head-marker signs each member carries, who is tethered, where the members stand relative to the player, the Fight Brain forecast's next mechanic with its countdown, how long ago the last mechanic resolved, and who said the line. The code builds a few candidate responses from that state first (one marker means that player; two markers mean the player's own light party's marker under the role-split arrangement; no marker with a stack forecast within six seconds means pre-position; no marker and nothing soon means the line is stale and nothing moves; a telegraph under the player outranks every callout) and computes the code's own answer. The LAN Jev relay is then asked one choice question in its own "callout" mode with its own daily cap: which candidate the words mean - "stack on me", "middle", "with H2", "LB now", "rez" and "go left" all land in the same candidate space, and lines no rule can name are not asked at all. One `FB|callout` line records the text, the state and the code answer; one `FB|callout-pick` line records Jev's pick beside it; one `FB|callout-outcome` line about eight seconds later records party deaths and HP drops since the ask, with both picks repeated. The conflict order is printed in every line: safety rules first, then the live callout, then the pre-pull plan. Nothing here presses an action, moves anyone or changes a target: the rotation is untouched, and the reader stays off under AutoDuty or any other external rotation driver, never in PvP, never in a Crucible board. The placed waymark signs on the map are not read; the state comes from the head markers, tethers, positions and forecast.
- **A "Callout Reader (Jev)" switch in the Fight Brain (log-only) section of the Auto-Rotation tab**, beside "Plan Reader (Jev)" and "Party Shadow", default on, sharing the same relay URL which still switches all shadow questions off when cleared. It gates log lines and shadow asks only.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.331 (2026-11-05) [testing]
### Fixed
- **The movement relay URL's command is named correctly now.** 1.0.4.330's note and two in-game help texts said the movement relay URL is set with "/gluttony moverelay"; no such command exists - the real form is "/gluttony movelog relay <url>" (and "/gluttony movelog" alone still toggles the recorder, the planner and the Jev questions together). The note and both help texts name the real command now. Text-only fix: nothing the plugin reads, logs, presses or moves changes.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.330 (2026-11-05) [testing]
### Fixed
- **The Fight Brain switches promised in 1.0.4.329 are real now.** That release's notes advertised "Plan Reader (Jev)" and "Party Shadow" switches, but the build shipped without them: the two toggles existed only as config fields the code read. They are checkboxes in the settings window now, in the Fight Brain (log-only) section of the Auto-Rotation tab, beside the countdown-strip switch. "Plan Reader (Jev)" switches the pre-pull plan reader on and off; "Party Shadow" switches the party-data shadow lines on and off - the FB|party-mit mitigation tally and the FB|pos-zone position lines, which until now ran whenever the Fight Brain itself ran; the switch now governs both, as its description always said. Both default on and share the existing Fight Brain relay URL, which still switches all shadow questions off when cleared. The switches gate log lines and shadow asks only - nothing about what the rotation presses or how anything moves changes.
- **The movement switches show their real names.** 1.0.4.328's notes promised "Movement Recorder", "Movement Planner (shadow)" and "Movement Jev Questions" switches in the settings window's Rotation Behavior section; the switches have been rendered there since, but under their raw internal field names (MovementRecorderOn_Name and friends), because their labels were never localized. The labels exist now, so the three switches show under the promised names, each with its own help text; all default on. One part of the 1.0.4.328 note stays a command: the movement relay URL has no settings-window input (the settings tab renders toggles and numbers only), so it remains /gluttony movelog relay <url>, and /gluttony movelog remains the quick switch for all three.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.329 (2026-11-05) [testing]
### Added
- **A pre-pull plan reader that reads the party finder text, log only (Jev Fight Brain).** At each pull start the plugin gathers the human text the scripts cannot parse - the description and strat name of the party finder listing of the group you are in (with `/gluttony plan <note>` as an optional one-line note of your own for the next pull) - and builds a few candidate cooldown plans for the duty from the live Fight Brain forecast (the plain default, a hold-the-strong-cooldowns variant, an early-safe variant). The LAN Jev relay is asked once per pull, in its own "plan" mode with its own daily cap, one choice question: which candidate fits the text. One `FB|plan` line records Jev's pick beside the plain code default and the text it saw, so a later read can tell whether the group's written strat would change the plan. Nothing here presses an action, moves anyone or changes a target: the rotation is untouched, and the reader stays off under AutoDuty or any other external rotation driver, never in PvP.
- **Party-data code rules beside the Fight Brain, log only.** Party mitigations are tallied as they happen (which job-slot used which damage-reduction status and when), and one `FB|party-mit` line per hit records the tally next to the plain rule's own mitigation answer, so an overlap judgement can be graded against what the party actually did. A `FB|pos-zone` line records the party's spread and how many members stand in unsafe ground under BossMod Reborn's own position check, with what a spread rule would have done. Member labels are job and slot index only - no player names reach the log or the relay.
- `/gluttony plan <note>` sets your one-line note for the next pull (logged with the ask); the settings window's Rotation Behavior section gains "Plan Reader (Jev)" and "Party Shadow" switches (both default on, sharing the existing Fight Brain relay URL, which still switches all shadow questions off when cleared).
- New offline harness cases pin the candidate-plan sets, the text sanitize and the log cap, so the plan reader's pure logic cannot drift from what the relay sees.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.328 (2026-11-05) [testing]
### Added
- **A 10 Hz movement recorder, log only (Jev Fight Brain, decision B).** While a PvE pull is on, the plugin samples your position, facing and whether a movement key is held, every party member's position and facing, every casting hostile (the telegraph signal, with the cast clock and the caster's own position), head markers, and whether BossMod Reborn has actions queued, ten times a second, and sends the samples to the LAN Jev relay's new /move/ingest, which stores them in ffxivdb with 365-day retention - today's 2 s player samples and per-event ability lines are too coarse to learn "how a human moves" from. The forecast's next mechanic from Fight Brain rides along as its own change-gated line. PvP territories are a hard stop, re-checked every tick. The recorder only reads: nothing here can move the character, press a button or touch a BossMod preset.
- **A shadow move planner beside it.** For each nearby cast it builds a few checked options a few seconds ahead (candidate spots checked against stock BossMod Reborn's own IsDashSafe endpoint, each carrying its consequence: arrival time, GCDs lost, distance from the party centre), picks one by a plain code rule, and asks Jev the same question in shadow through the relay's new "move" mode (at most one call a second, the relay's own daily cap, stop cleanly at the cap). One MP| line per decision records the options, the code rule's pick and Jev's pick. Nothing is executed in this build: BMR still does all dodging, no preset or transient setting is touched, and the code never walks the character.
- `/gluttony movelog <on|off|toggle|status|relay <url>>` - the movement tap's switch and status (samples, pulls, pending and dropped batches). The settings window's Rotation Behavior section gains "Movement Recorder", "Movement Planner (shadow)" and "Movement Jev Questions" (all default on) plus the relay URL; an empty relay URL switches the uploads off.
- New offline harness `GluttonyCombo.MovementTelemetryHarness` (27 checks) pins the exact M|/H|/F|/MP| line shapes the relay parser and the ffxivdb tables depend on, so the two ends cannot drift apart silently.
### Notes
- On the relay side (a separate private repo, not this one): /move/ingest spools and flushes the lines into the ffxivdb database's new movement_samples / movement_hazards / movement_decisions / movement_forecast tables, kept 365 days on purpose - the reference for "human-like" must outlive the 7-day log purge. The shadow grade (how often Jev and the code rule agree, who arrived on time) is computed by a movement_grade.py script there.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.327 (2026-11-05) [testing]
### Added
- **Fight Brain Stage 1a: a fight forecast that only logs.** While a boss fight is on, the plugin builds a forecast of the next 3-30 s from BossMod Reborn's own public timeline and hints plus a plain scan of the enemies' visible casts, outside the Crucible boards. It writes `FB|` lines to the game log (forecast entries appearing and expiring, a shadow cast-gate line when a hard cast would still be running at the moment a drawn danger zone under the character demands a move, and the healer's raidwide mitigation question with both answers in one line: the plain code rule's pick and the relay's shadow pick beside it), and a small click-through countdown strip lists the forecast (code forecasts only; no shadow pick is shown until it passes its grade). The shadow questions go to the LAN Jev relay (PvE mode, its own daily cap) and can be switched off by clearing the relay URL in the auto-rotation settings. Nothing here presses an action: the rotation's behavior is unchanged, and the mitigation and cast-gate answers are recorded for grading only.
### Fixed
- **Removed the dead "Use boss-mod targeting when active" option.** It needed a priority-target endpoint that stock BossMod Reborn does not provide, so it could never change a target and only wrote a log line on every load. The setting, its greyed-out UI state and its offline cases are gone; the DPS targeting mode dropdown behaves exactly as before.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.326 (2026-11-03) [testing]
### Fixed
- **Action replacement follows the game's own hook plumbing again.** Upstream WrathCombo replaced its hand-written hook delegate with the game's GetAdjustedActionId delegate type and reads the action manager through the game's accessor at call time instead of a pointer cached at startup, so action replacement keeps working when the game moves or re-creates the action manager; that upstream change (1e64c866) is merged. The fork's replacement behavior, throttle, mandragora hold and error reporting are unchanged.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.325 (2026-11-02) [testing]
### Added
- **Treasure dungeons: no AoE while the mandragora pack is alive.** The five mandragoras (onion, egg, garlic, tomato, queen) in the treasure dungeons have to die one at a time, in order, for the full reward, and an AoE on the clumped pack breaks the order. While any of them is alive, the auto-rotation runs its single-target rotation only, and any action that can hit more than one enemy is held: cleaves, circles, cones, lines and ground areas (Circle of Scorn, Glare IV, Flare Star, Salted Earth and the like, including damage-and-heal actions such as Assize), plus actions whose follow-up is an AoE (Standard Step and Technical Step, the primal summons and Enkindles, Living Shadow). A held weave is skipped; a held GCD is replaced by the button's current single-target action (Glare IV becomes Glare III, Standard Step becomes Cascade), and readiness checks report held actions as not ready so rotations move on to their next priority. The same applies to single-target buttons pressed by hand. Heals, mitigation (Reprisal included) and party buffs are not held, and an AoE button pressed by hand still does what it says. Normal rotation resumes as soon as the last mandragora is dead. Covers the Hidden and Lost Canals of Uznair, the Shifting Altars of Uznair, both Lyhe Ghiah dungeons, the Excitatron 6000, the Shifting Gymnasion Agonon, Cenote Ja Ja Gural and the Vault Oneiron.
- A dance already in progress when the pack appears cannot finish until the pack is dead, because its finish is an AoE.
- A held GCD with no single-target action on its button waits instead: Red Mage holds Grand Impact, and while Grand Impact is ready the game shows it in place of Jolt III, so that GCD waits until the pack is dead or the buff ends (instant casts, Verstone, Verfire and the melee combo still go; a hand press of that button does nothing meanwhile).
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.324 (2026-11-02) [testing]
### Fixed
- **A pull started by another plugin no longer stalls on the opener's first self-buff.** While a plugin such as Henchman, AutoDuty or Lazy Fate Automation drives the rotation, the out-of-combat restriction already lifted for attacks, but a self-only action with a long cooldown from a damage preset still waited for combat. When the opener's first step was one of those (Machinist's Reassemble or Flamethrower before the first shot), the rotation targeted the enemy and then waited for an action it was never allowed to press, so the character stood at the target until it was pressed by hand. Now, while another plugin is in control and the chosen target is an enemy within 25 yalms, any self-usable action the damage rotation picks fires out of combat as part of the pull: the opener's buffs, and also a heal dump or shield the rotation chooses at that moment. An enemy further away is one the plugin is still travelling to, so buffs are not spent on it early. With no plugin in control, with no enemy targeted, or with the enemy out of reach, the out-of-combat rule is unchanged: heal dumps, shields and other self-only actions from a damage preset still wait for combat.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.323 (2026-11-01) [testing]
### Fixed
- **A cancelled heal cast is no longer counted as a completed one.** The healer raidwide locks (White Mage Medica II/Medica III, Astrologian Aspected Helios/Helios Conjunction, Scholar Succor/Concitation) treated "the cast bar was up and then went away" as a finished cast: a cast cancelled a moment in marked the timed regen as owning that raidwide for its whole duration and started the raidwide-shield cooldown, so the heal was never re-cast for the hit. Completion is now the action actually registering as used, so a cancelled cast is claimed and re-cast, and a finished cast still releases the lock exactly as before.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.322 (2026-10-28) [testing]
### Fixed
- **BossMod status checks survive a missing or half-loaded BossMod.** Upstream WrathCombo reorganized its BossMod IPC into shared helpers with null-safe fallbacks; that rework (d9c63e468) is merged, so the active-preset module walk, autorotation, custom-queueing, smart-target and AI-targeting checks answer false cleanly when BossMod's rotation window or action queue is absent, instead of erroring partway through the walk.
- BossMod Reborn keeps being read through its own IPC (active preset verdict, AI targeting, manual-queue setting); those reads are unchanged.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.
## v1.0.4.321 (2026-10-27) [testing]
### Fixed
- **BossMod conflict detection works with current BossMod builds again.** BossMod moved its rotation manager and action-module queue underneath a new window object, so the checks that read the original BossMod's active preset, AI targeting and manual-queue setting found nothing and the preset, AI-targeting and manual-queue verdicts silently came back empty. Those reflection reads now follow the new location, and upstream WrathCombo's matching fix (54e36f2f) is merged; BossMod Reborn keeps being read through its own IPC and is unchanged.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.320 (2026-10-24) [testing]
### Fixed
- **The v1.0.4.318 automatic-cleanse change is back, now fenced so the cleanse scan can never hang or spin a frame.** Same cleanse behaviour as before the withdrawal: dispellable debuffs are graded by worth (movement- and action-locking debuffs cleanse first, damage-over-time debuffs cleanse while the healer can spare the cast, damage-taken amplifiers and resist downs never take one, doom always, the dead never), hostile objects can no longer resolve as cleanse candidates anywhere, and one debuff can never consume two casts. New in this build, the cleanse scan runs behind a frame guard: it pauses right after a plugin reload and right after any territory change (the two windows the withdrawn build ran into trouble in), can never re-enter itself, and if a single scan ever costs more than a frame the plugin logs the managed call stack at the slow point and stands the scan down for two seconds instead of repeating next tick.
### Notes
- Testing channel only; the production channel is unchanged. Supersedes the v1.0.4.319 withdrawal build. Not verified in play yet.

## v1.0.4.319 (2026-10-24) [testing]
### Removed
- **The v1.0.4.318 automatic-cleanse change is withdrawn; cleanse behaviour is again exactly the v1.0.4.317 behaviour.** The change graded dispellable debuffs by worth, required friendly targets along the Esuna retargeting chain and held a second cleanse back while a first was still resolving, but a full game freeze was reported with the build present, the main thread spinning inside the plugin's own managed code, and the exact looping path could not be established from the captured evidence. The whole change comes out rather than leave a suspected hazard on the heal path: the retargeting chain, the worth checks and the double-cast window of v1.0.4.317 are restored as they were.
### Notes
- Testing channel only; the production channel is unchanged. Supersedes the v1.0.4.318 testing build, which is withdrawn. Not verified in play yet.

## v1.0.4.318 (2026-10-24) [testing]
### Fixed
- **Automatic cleanses (Esuna and Exuviation) now fire only when the debuff is worth the cast, and never twice for the same debuff.** Three defects fixed at one shared verdict. First, the Esuna retargeting chain could resolve a hostile target: a mob carrying its own dispel-flagged damage-over-time effect (for example Combust III on the mob the DoT was cast on) outranked the real party member, so grinding a FATE could spend global cooldowns casting Esuna at a mob. The chain now requires a friendly target at every step, and hostile objects can no longer resolve as cleanse candidates anywhere. Second, the heal-combo cleanse branch and the auto-rotation's party cleanse were two independent casters for the same debuff while the status list still showed a debuff that a cast already in flight was removing, so one debuff could consume two casts seconds apart. Every cleanse send now goes through one shared verdict that remembers a cleanse sent in the last few seconds and stands down until it resolves. Third, every dispellable status was treated as equally worth a cast. The verdict now grades them: movement- and action-locking debuffs cleanse first, because cleansing them is the dodge; damage-over-time debuffs cleanse while the healer is healthy enough to spare the cast; damage-taken amplifiers and resist downs that fall off on their own never take one. Under low health only a cleansing doom is still worth the cast, and a dead candidate is never targeted.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.317 (2026-10-21) [testing]
### Removed
- **The Cast-Start Stillness setting is removed, together with the v1.0.4.316 testing build it shipped in.** That build held a fresh cast bar for a moment after movement stopped to keep the bar from being glued onto a dodge, but casting into a stop is normal cast mechanics, not a stuck slide-cast, so the hold answered a problem the game does not have. Cast-start movement behaviour is again exactly the v1.0.4.315 behaviour: moving always blocks a new cast start, instant casts and orbwalker-driven movement never block, and a stopped player casts immediately. The v1.0.4.315 FATE-grind spike skip is untouched. A settings file that still carries the old key loads unchanged; the key is ignored and disappears at the next save.
### Notes
- Testing channel only; the production channel is unchanged. Supersedes the v1.0.4.316 testing build, which is withdrawn. Not verified in play yet.

## v1.0.4.315 (2026-10-20) [testing]
### Fixed
- **The FATE-grind spike skip now stays on.** The first testing build of the part-of-pack spike skip (v1.0.4.314) checked for spiked mobs through its own skip list: with a skip armed, the next check saw the spiked mobs already hidden, believed none were left and switched the skip off, so the spiked mob could be targeted again on alternating ticks. The check now reads the full pack every tick, the skip stays armed while a spiked mob lives, and a pack that decays to only spiked mobs takes the full stop as before.
### Notes
- Testing channel only; the production channel is unchanged. Supersedes the v1.0.4.314 testing build. Not verified in play yet.

## v1.0.4.314 (2026-10-20) [testing]
### Fixed
- **The enemy-reflect stop no longer freezes a FATE grind over spikes on part of the pack.** While another plugin drives the rotation with FATE priority inside a FATE, a mob carrying a reflect or counter-stance status (Ice Spikes, Shock Spikes, Blaze Spikes, the Counter stances) no longer stops every press for the status's full duration: the rotation attacks the rest of the pack first and leaves the carrier alone. The full stop keeps everything it covered before - manual play, foray territories (Eureka's charged spikes kill), and a pack where every target reflects - and still targets the player and cancels casts there. Every job the grind drives had the same stall, not only Summoner.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.313 (2026-10-20) [testing]
### Changed
- **Ninja: merged the upstream ninjutsu rework (WrathCombo 95211afb8).** The mudra casts (Fuma Shuriken, Raiton, Katon, Suiton, Huton, Doton, Hyosho Ranryu, Goka Mekkyaku) now track the mudra already pressed as flags and finish the jutsu from that record, replacing the last-action switch; the standalone Fuma Shuriken readiness check is removed, so Fuma is offered whenever the higher jutsu is not yet learned; Hyosho Ranryu and Goka Mekkyaku no longer require Ten to be ready on top of Kassatsu.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.312 (2026-10-19) [testing]
### Fixed
- **White Mage and Astrologian: the timed raidwide AoE regen (Medica II/Medica III, Aspected Helios/Helios Conjunction) now casts once per raidwide.** The scheduled cast that follows the raidwide's damage burst is the only one: while that cast is timed up, the earlier auto-detection no longer fires the same heal as well, and a cast that landed before the burst is not followed by the same regen again while its heal-over-time is still active. After the regen expires, the heal is available as before. Scholar and Sage raidwide shields are unchanged.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.311 (2026-10-18) [testing]
### Changed
- **Deep Dungeon (Palace of the Dead): the sustaining potion is spent inside a behemoth's Ecliptic Meteor window whatever the health slider says.** The floor-180 meteor takes roughly 80% of maximum health, so a potion held back for after the hit is wasted. The gate now treats the meteor window itself as a heal window and rolls the potion in it; the preset toggle, item readiness and the no-Rehabilitation check all still apply, and the health slider keeps ruling everywhere else. A behemoth tracker recognises the two floor-180 behemoths by name and watches the boss's cast and health for the meteor threshold, exposing a hold band (while the cast nears the threshold) and the window (the cast itself) to the job modules below.
- **Ninja: Shade Shift is banked for the Ecliptic Meteor and pressed in the window.** While the behemoth nears its meteor threshold the shield is no longer spent on its own health or incoming-damage triggers; in the window itself it presses even at full health.
- **Summoner: Radiant Aegis banks and presses around the Ecliptic Meteor.** The overcap rule holds the second charge while the behemoth nears the threshold instead of burning it early; the maintain rule keeps a shield up through the window even above its health slider.
- **Black Mage: Manaward is banked for the Ecliptic Meteor in solo play.** The own-health trigger is held while the behemoth nears the threshold; the incoming-damage trigger still presses the ward for the cast itself, so the window stays covered.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.310 (2026-10-17)

- NIN: fixed a Kassatsu sync issue.
- DTR bar entry: right-click now opens the UI; the auto-rotation toggle moved to left-click.
- PvP: fixed hotbar saving writing to the wrong slot.
- SAM: fixed the FRU opener.
- MCH: removed an unused target setting; job config cleanups across many jobs.

## v1.0.4.308 (2026-10-15) [testing]
### Changed
- Telemetry only, no behaviour change: the Crucible decision log line (CR|) now carries the inputs the offline replay could not rebuild from the rest of the line - the target's invulnerability flag, the readiness of the Beastmaster's long cooldowns (the three horns, Shield Charge, Rally, Cheer, Beast Mode and the rest) as a bitmap, the health potion count, the player's current and maximum health, GCD and weave readiness, the in-combat and casting state, and whether Morphos or other enemies are still up. The offline replay tool reads these fields and replays the Crucible hold rules from them, so more of a recorded fight can be replayed faithfully.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.307 (2026-10-15) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken, King Ahriman Piece: the Final Hourglass is no longer broken at the moment that points the Death cone at the character.** Breaking the hourglass makes the needle fire Death, a 23-yard cone along the needle's heading at its next tick, and Death puts Doom on whatever stands in it: a 6-second countdown that ends in certain death and that no cleanse, dispel or item removes. The needle ticks every 1.56 seconds and turns a quarter turn after each tick, and the character stands bound beside the hourglass, so a break lands in the cone about one time in four. The recorded runs show it: Death hit the character in 6 of 12 roulettes and every Doom ended in death. The rotation used to break the hourglass as fast as possible whatever the needle did. Now, once the hourglass is low enough for a single hit to break it (75% of its health or less), the weaponskill is held whenever a needle tick that the break could precede points at the character, and goes out the moment none does; the needle points at the character a quarter of the time, so the wait is at most one turn of the needle (about 6 seconds). The hold gives up 12 seconds after the hourglass appears, and does nothing at all when the needle cannot be read, which leaves the previous behaviour.
### Added
- **The log records every turn of the needle (`NE|` lines: the needle's heading, the hourglass's health, the hourglass's age, and the character's bearing and distance from the needle).**
### Notes
- Doom itself cannot be removed. The game marks the Crucible's Doom as not cleansable ("Certain death when counter reaches zero"): no beast action (Ultrasonics, Scouring Ash, Quelling Wave) and no Crucible item removes it, so the cleanse path correctly stays idle. Its Crucible sources are Mortal Ray and the Ahriman gaze (Taurus Piece; the lit floor tiles clear it), the Dirty Eye's Mortal Gaze (looking away avoids it) and the King Ahriman Piece's Death (fixed here); Soulreaper's Armor is the only item that resists Doom.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.306 (2026-10-15) [testing]
### Changed
- **White Mage: Temperance and Divine Caress are now handled as the two separate actions they are.** Since the pair was split, the heal combos watched for the Divine Grace buff and pressed whatever Temperance had turned into. Now Temperance itself is used when it is ready - in the single-target, area and simple heal modes and in the raidwide features alike - and Divine Caress is pressed on its own when it is ready. The area-of-effect simple heal mode gains a Divine Caress step it did not have, and the Asylum replacement mode now tries Asylum first, then Temperance, then Divine Caress, instead of preferring Temperance while Asylum was on cooldown.
### Fixed
- **A ground-placed action is no longer fired before it is ready.** The action watcher could send a ground-target placement for a replacement action that was still on cooldown; it now checks readiness first.
### Notes
- Merges upstream WrathCombo changes through 2026-10-14 (9 commits). The automatic regen and shield checks on the focus target now use the plugin's own status lookup, ending an ambiguity with the shared library's lookup of the same name.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.305 (2026-10-15) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken, Abaddon Piece: the rotation no longer stands idle while a Morpho is alive.** The Abaddon was held back from the start of the fight until every Morpho was gone, and the Morphos themselves are never attacked, so for as long as a Morpho lived (over a minute in a recorded fight) the Abaddon was the only enemy and nothing was left that the rotation was allowed to hit: no damage and no aggro while the Morphos confused the character. Intended behaviour in this piece: the Drake and the Barbmoles are killed first, as before; once the Abaddon is the only enemy left it is attacked and chipped down to 35% of its health, and held there while any Morpho is alive, so it is never killed ahead of the Morphos it feeds on; once the last Morpho is gone it is attacked to the end. Eggs and Morphos as targets are still never attacked, and the Gigantis gel rule is unchanged.
### Notes
- The Abaddon's Regen (Rehabilitation, one minute, renewed each time it eats a Morpho) is deliberately not dispelled: Quelling Wave never removed it in the recorded casts (15 casts on the Abaddon, the buff always ran its full minute), so the rotation does not spend casts on it. The Drake's Blaze Spikes are still dispelled.
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.304 (2026-10-14) [testing]
### Fixed
- **While another plugin controls the rotation, a training dummy that is the chosen target is left alone too.** The Manual mode, the manual area-of-effect aim and the Tank Target mode take their target from a selected target - the character's own, or in Tank Target mode the tank's - instead of from the enemy filter that 1.0.4.303 added, so a Striking Dummy that was already selected could still be struck while a lease was held. The same dummy check now covers that path: while another plugin is in control or still holds a lease, the dummy is not attacked even as the chosen target; without a lease the player's own choice stands.
### Changed
- The external-control check reads the lease table directly on every tick instead of building a list for each read (the rotation consults it several times a tick).
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.303 (2026-10-14) [testing]
### Fixed
- **Another plugin driving the rotation (AutoDuty and the like) no longer attacks a training dummy, and no longer keeps control after it has stopped.** A training dummy never dies, so a first hit pulled out of combat held the character in combat with it, and the rotation then went on hitting it even after external control had ended. Now, while another plugin controls the rotation or still holds a lease on it, the Striking Dummy is not picked as an enemy at all. External control also does not apply in cities, inns and housing districts or their interiors, so a plugin that walks through one cannot start a fight there. AutoDuty re-asserts the rotation every 5 seconds during a run and goes silent between runs without releasing it, so it now counts as in control for one minute after its last call instead of ten; other plugins keep the ten-minute window. Every job is covered: the checks sit in the shared auto-rotation gate, not in any job's combo.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.302 (2026-10-14) [testing]
### Fixed
- **Beastmaster, Crucible: Shield Charge, and the Hawkish Talons finisher that dashes, no longer fire into a boss mechanic that is about to go off or has only just gone off.** The dash asked BossMod Reborn one question: is the landing point inside a danger zone. BossMod Reborn drops a cast's zone and its predicted hit on the tick the cast completes, while the effect is still landing, so the answer turned to "safe" and the dash went on the next tick (11 and 25 milliseconds after it in the replayed logs); for some casts (the Spinner-rook Pieces) it has no zone at all and answered "safe" throughout. The dash now also waits while BossMod Reborn predicts a hit on the character within 3.5 seconds, while the target's cast or a known knockback cast from any caster has 3 seconds or less left, and for 1.5 seconds after any of those, or a danger landing, has cleared. Every automatic dash path is covered: the gap-close, the spend at full charges, the overcap-only spend and the Hawkish Talons finisher. The damage chain is never held and the dash only waits, it is not switched off. Outside the Crucible nothing changes.
### Added
- Telemetry: the `dh=` field of an `SG|` line can read `hit-imminent`, `cast-ending`, `knockback` or `settling`, and the decision line's decline list names the same hold (for example `shieldcharge:cast-ending`).
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.301 (2026-10-13) [testing]
### Fixed
- **Damage-dealer targeting: the target no longer hops between look-alike enemies about once a second.** In a FATE grind on the Nearest mode, the nearest enemy changes from one press to the next among mobs at almost the same distance, and the one-pick-per-second limit only spaced those hops one second apart. The held enemy is now kept while any press still picks it, and replaced once it has gone 1.5 seconds without being the pick. A dead or untargetable held enemy, the first pick, and boss-mod and Crucible mechanic targets still switch at once, and the one-second limit is unchanged. The enemy an out-of-range press is redirected to follows the same rule.
### Added
- Telemetry: the `TS|` line carries the object ids of both enemies (`fid`, `tid`), so a swap between mobs of one species shows as a swap.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.299 (2026-10-11) [testing]
### Added
- **Upstream merge: WrathCombo's PvP custom-action series (parts 1-5).** The one-button PvP custom actions and their per-job config options are updated/completed across the PvP jobs (AST, BLM, BRD, DNC, DRG, DRK, GNB, MCH, MNK, NIN, PCT, PLD, RDM, RPR, SAM, SCH, SGE, SMN, VPR, WAR, WHM) - for example Scholar gains a Diabrosis target-HP% slider, and the Scholar Adloquium retarget option keeps its lalalazy heal-stack note.
- **Toggling, holding or resuming a burst custom action now prints a line to the chat log** (upstream PR #1283).
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.300 (2026-10-13) [testing]
### Added
- **Beastmaster, Crucible: BossMod Reborn's hit predictions are used.** With BossMod Reborn installed, a hit it predicts on the character that no known cast covers (raidwides, baits, the Progenitrix's Meltdown, which has no castbar) gets a held Scaleskin or Beastskin shortly before it lands (Vileskin only for a predicted tankbuster, and never in a fight where it is kept for a knockback), or a heal at low HP. Snarl is never used on a prediction alone. A familiar save on a predicted hit is only logged for now.
- **Beastmaster, Crucible: poison leaves with the familiar.** A familiar poisoned by Deadly Thrust, Cold Caress or Borgny's Toxic Vomit is sent away with Parting Blow once the attack is over and another horn is ready, so the poison leaves with it. Poison from any other source does not trigger it.
- **Beastmaster, Crucible: Vileskin is saved for the knockbacks.** In a fight with a known knockback (19 casts across 16 battles, among them Tsunami, Landslip, Aero III and Obliterate), Vileskin waits for the cast and goes in with 3 seconds or less left on it, whoever the enemy is targeting. Other fights keep the old rule.
- **Beastmaster, Crucible: Crucible Ash is used as a heal** after the Beast Potions run out.
- Telemetry: the Crucible line records BossMod Reborn's predicted hits; a `DS|` line records BossMod Reborn's two dash-safety answers for Shield Charge when they change.
### Changed
- **Beastmaster: Trick is no longer sent to a familiar that is busy or leaving.** While a Tempered Release is being carried out, or Parting Blow is sending the familiar away, Trick and any Trick-and-axe pair wait. A Trick pressed into such an order lands its Heart only about one time in five, against more than four in five otherwise. An axe that spends capped TP still goes.
- **Beastmaster: the L50 finishers check where the dash lands.** Hawkish Talons rushes to the target, so it passes the same landing check as Shield Charge; where it may not land, Calamity completes Universality instead. Outside the Crucible, Hawkish Talons dashes from beyond melee only with Shield Charge gap-closing on and a landing known to be safe; the other finishers fire up to their real range (25 yalms, Calamity 10). In the Crucible they stay melee-only and are held when an egg or a morpho is within reach of the target.
- **Beastmaster: Shield Charge waits for a window long enough for its 1.1-second lock**, so the dash no longer pushes the next GCD back.
- **Beastmaster, Crucible: kill orders and protected enemies.** Administrator: Bugs and Cobras first, the Administrator last. Progenitrix adds: Grenade, then Pyrobolus, then Bomb. The Abaddon is not attacked while any Morpho lives. Gigantis: the large gel of the other element than the club is left for Smashing Stamp. A familiar's area release is held when its own reach (from the familiar or the target, by release) would touch an egg, instead of a fixed 10 yalms.
- The Crucible tankbuster option now reads "Snarl a familiar into known tankbusters it can survive"; its saved value is kept.
- **"Use boss-mod targeting when active" is shown disabled, with a note, when the installed BossMod Reborn has no priority target** (stock builds have none). The stored setting is kept, and the rotation stops asking after the first try until BossMod Reborn reloads or updates.
- BossMod Reborn conflict warnings name the active preset, and name a Beastmaster rotation or Crucible AI module in it, since it would press job actions beside the rotation. The AI-targeting warning appears only when BossMod Reborn's AI would really pick targets.
### Removed
- **The Snarl then Parting Blow tankbuster dodge** and its lead-time setting. The September 17 hotfix ended it: the hit goes back to the character. The cover Snarl, where a familiar takes a known tankbuster it can survive, is unchanged.
### Fixed
- **The BossMod Reborn conflict check no longer fails every 8 seconds while a BossMod Reborn preset is active** (AutoDuty, FATE automation). It reads the active preset through BossMod Reborn's public interface, works on stock builds, and a failing check can no longer stop the combo-conflict check. The "Periodic check failed" line names the check.
- **A job change no longer overwrites BossMod Reborn's saved "Max distance to target".** The role distance is applied as a temporary override that BossMod Reborn never saves (BossMod Reborn 7.5.6.34 or newer; older builds are left untouched).
- **Shield Charge is no longer held because the enemy's own centre stands in a danger zone.** Only the landing point counts, as in BossMod Reborn's check of its own gap-closers. With Shield Charge set to overcap-only, the check runs only at full charges, and range stalls are no longer reported as BossMod Reborn danger.
- Crucible: no heal is spent before a physical tankbuster while Blink is up, and a poison is not cleansed while poison resistance is up.
- Crucible telemetry: an ordinary GCD sent without a weave no longer logs as a stall; the stall clock starts when the GCD comes ready.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.298 (2026-10-10)
### Fixed
- **The `FZ|` freeze-telemetry lines from 1.0.4.297 no longer repeat every frame.** Their engage/release check kept one shared "last reported" record for both freezes, but the rotation consults both freezes on the same tick, so the record never matched for long: every tick re-emitted a "released" line for each freeze - roughly a hundred lines per second in live play. That filled the game's log file to its size cap in about ninety minutes, after which the game wrote no further plugin log for the rest of the session - including these lines themselves. Each freeze now keeps its own record, and a line is written only when that freeze engages or releases: one line per change, a real freeze appears as a `frozen=1` line, and steady play writes nothing.
### Notes
- Now the production-channel build.

## v1.0.4.297 (2026-10-10) [testing]
### Fixed
- **The auto-rotation's preset list no longer goes stale when a job is changed inside a PvP territory.** The list of what the autorotation will run is rebuilt only on a job change, a lease change from another plugin, or a settings change - never on a zone change - and the rebuild bakes in whether the current zone is PvP. Changing job while standing in a PvP map therefore left the list without the job's PvE rotations for everything that came after: the zone changes out of the PvP map never rebuilt it, the autorotation ran nothing for that job, and toggling the auto-rotation off and on did not recover it, because the toggle wrote its setting without refreshing the list. A zone change now rebuilds the list, and the auto-rotation toggle refreshes it too, so the list can no longer cross the PvP boundary stale. This applied to every job, not Samurai alone; jobs whose last rebuild happened outside PvP were never affected.
### Added
- **The two autorotation freezes now write one line starting `FZ|` to the plugin log when they engage and when they release** (behind the existing combo-decision telemetry switch). The Pyretic/Acceleration-Bomb penalty scanner and the enemy reflect/counter-stance scanner both stop the rotation outright - target dropped or set to self, zero presses - and until now did so with nothing in the log, so a run that died under either looked identical to the autorotation doing nothing at all. The line names which scanner froze and when it let go.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.296 (2026-10-10) [testing]
### Added
- **Ninja combo-decision lines now name the number of mudra (Ten) charges held at the moment of the decision.** The new field sits between the target-health field and the consulted-status list on `CT|` lines: the live charge count on Ninja lines, `-` on every other job. This is the number that tells apart why a Raiton was thrown - charges about to cap versus the uptime clause - so Ninja's charge-pooling settings can be graded from real logs afterwards. No rotation behavior changes; the consulted-status list remains the only part of the line that can be cut short.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.295 (2026-10-08) [testing]
### Fixed
- **Swiftcast, Triplecast and the other "do not buy an instant cast" decisions now see the Dualcast that the Phantom Red Mage trait grants on every job.** Every one of those decisions asked for the older Occult Dualcast status. In the current Occult Crescent content the Phantom Red Mage trait grants the ordinary Dualcast status instead (the same status Red Mage has, 15 seconds, on whatever job is being played), so on every job except Red Mage the decisions read "no Dualcast" for the whole proc and went ahead: the auto-rez Swiftcast press, the Healer and Caster raise buttons, the Black Mage, Pictomancer and White Mage Swiftcast and Triplecast presses, the Summoner egi Swiftcast option, the Astrologian Lightspeed presses, and the substituted-Swiftcast refusal in the combo layer all spent a cooldown on a cast that was already free. The movement fillers that stand down under a held Dualcast (Black Mage, Pictomancer, Sage, Scholar, Summoner, White Mage, Astrologian) now actually do, and the Summoner Slipstream and Ifrit gemshine picks that cast on the move under an instant-cast effect now count it too. Both Dualcast statuses count; Occult Quick handling is unchanged.
- **The prediction of a Dualcast that is about to land now works.** It arms only after the proc has been seen once under the Phantom Red Mage support job, and it looked for the older status only, so it never armed; a Swiftcast or Triplecast chosen while the casting spell that grants the Dualcast was still running was therefore not held back.
- **Blue Mage no longer presses Swiftcast under a held Dualcast or Occult Quick in the Final Sting, Ultravibration and New Moon Flute opener sequences.** The sequence takes the free instant instead.
### Added
- **Every Swiftcast, Triplecast, Acceleration, Lightspeed and Occult Quick press now writes one line starting `IC|` to the plugin log**, at most one per action every 400 milliseconds. The line names the source (the auto-rez branch, the combo preset that put the action on the button, or "unattributed" for a hotbar press, a queued input or another plugin) and the state at that moment: Dualcast (both statuses), Occult Quick, Swiftcast, Triplecast, whether a Dualcast is incoming, and whether the character is moving.
### Notes
- Testing channel only; the production channel is unchanged. Not verified in play yet.

## v1.0.4.294 (2026-10-08) [testing]
### Fixed
- **A crash is fixed in the target-hostility check shared by every job's retarget feature (the Dark Knight Shadowstride retarget among them).** When a target's object wrapper carried no valid in-game address, the check passed that empty address straight into a native game function and the game crashed. An object without an address is now treated as not hostile, and the native function is not called for it; targets with a live address keep their exact previous verdicts.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.293 (2026-10-08) [testing]
### Changed
- **The Paladin one-button rotation now holds the Atonement chain (Atonement, Supplication, Sepulchre) outside Fight or Flight instead of spending it mid-combo, so Sepulchre is ready to use when the window opens.** Stacks about to expire (under six seconds) are still used so nothing is wasted, and every decision inside the Fight or Flight window is unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.292 (2026-10-07) [testing]
### Changed
- **The Auto-Rotation now runs the Black Mage area rotation when exactly two enemies are in range of the best area target, instead of staying on the single-target rotation until the configured enemy count (three by default).** Black Mage's area rotation already picks Blizzard IV over Freeze at exactly two targets; that pick was unreachable through the Auto-Rotation because the enemy-count gate sent every job back to the single-target rotation below the configured count. Every other job and every other enemy count behave exactly as before, and a disabled area rotation still disables the behavior.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.291 (2026-10-07) [testing]
### Added
- **A new Auto-Rotation setting, "Attack out of combat while another plugin controls Gluttony" (on by default).** While another plugin holds a lease on the auto-rotation (AutoDuty, Henchman, Lazy Fate Automation and the other plugins that drive the character), the rotation now engages hostile targets even when the character and the target are both out of combat. The out-of-combat restriction saved in the older options ("Restrict to Combat Only", "Prioritise Targets Not in Combat") is read, never changed: the moment the lease ends - released by the plugin, revoked, the plugin unloading, or ten minutes passing with no control call - the saved restriction applies again exactly as it stands. The lease interface can neither read nor set the new option; only the user controls it.
- **The Auto-Rotation tab shows a status line ("External control active: <plugin> - attacking out of combat") while a lease is fresh, and the log records each engagement and its end, at most one line per minute.**
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.290 (2026-10-06) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken: no horn is blown for a new familiar while the Curtains for Rank 5 cast is running or its knockout has not landed yet.** The previous release recalls the familiar from the moment the knockout cast starts, which empties the familiar's slot several seconds before the cast resolves; the summon rules then filled that empty slot on the next weave, and the knockout took the newly summoned familiar anyway â€” a wasted horn and a familiar lost for nothing. The rotation now waits out the cast and the second or so it takes the knockout to land, and brings the new familiar in right after, so the horn is spent on a familiar that stays.

## v1.0.4.289 (2026-10-06) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken: the recall that saves a familiar from Curtains for Rank 5 now fires from the moment the cast starts, whatever the GCD is doing.** The recall used to wait for the cast's final 2.5 seconds and a weave window; with the GCD idle or in its second half it never fired at all and the familiar was left to a knockout that ignores its health. The cast gives about 6 seconds of warning and the retreat takes a little over 2, so recalling from the cast start keeps every GCD state well inside the retreat the familiar needs (the recorded recalls went out with 1.2 to 1.5 seconds to spare and the familiar survived each one).
- **Beastmaster in the Crucible of the Unbroken: no Snarl is pressed onto a familiar that Parting Blow is already sending away.** The familiar stays selectable for a few seconds after the recall starts, and a Snarl pressed onto the leaving familiar did nothing while the enemy stayed on the character; for three seconds after any recall the aggro rules hold off.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.288 (2026-10-06) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken: the cover Snarl before a known tankbuster now knows which difficulty degree the board is on.** Hits on a First Degree board land about 1.5 to 2 times as hard as the Standard hits every recorded number comes from, so the previous release held back from covering any cast a familiar could not survive twice over, which also gave up covers that worked at Standard. With the degree known, the familiar's recorded hit is scaled to that degree and the margin is 25%: at Standard Sweeping Evisceration is covered again for a familiar with ordinary HP, at First Degree it is not (the same cast knocked a 3,492 HP familiar out in 11 of 15 casts), and Obliterate, Grim Fate, Salivous Snap and Toxic Vomit are covered wherever the familiar holds enough HP for that degree's hit. Second and Third Degree keep the previous, more cautious margin until their hits are measured. A character already below the scaled hit is still covered whatever the familiar's HP.
- **Beastmaster in the Crucible of the Unbroken: the guard against a heavy cast that hits the character now fires at the HP those hits actually take on a First, Second or Third Degree board.** The raid-wide Rotten Stench and Atomic Ray lines were recorded at Standard, so at First Degree the potion or Beastskin came too late; they are now scaled up by 1.75 on those degrees.
- **Beastmaster in the Crucible of the Unbroken: a familiar that holds the enemy is no longer recalled into a tankbuster it can take.** A Parting Blow takes the familiar's attention with it, so the hit lands on the character: in 47 recalls made while a familiar held the enemy and a tankbuster landed within 6 seconds, 36 landed on the character, where a familiar left alone took 76 of 94 casts. The cycle exit and the add-pack Parting Blow now wait until the hit has landed. Recalls that save a low familiar, the Self-destruct burst and recalls where the logs show the familiar would not survive the hit are not held.
### Added
- **The Crucible log line names the board's degree (`dg=`: 0 Standard, 1 First, 2 Second, 3 Third, x when not yet seen).** The degree is read from LazyCrucible 0.1.9.13 or newer; without it, or before the degree has been set since the plugin loaded, the plugin behaves as 1.0.4.287.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.287 (2026-10-06) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken: the Snarl, then Parting Blow, tankbuster dodge no longer hands the hit back to the character.** Parting Blow removed the familiar that had taken the enemy's attention just before the hit, the enemy picked the character again about 1.25 seconds later, and the hit landed on the character in roughly nine casts out of ten (about 150 casts across every board, at every timing from half a second to six seconds before the hit). A Snarl on its own left the hit on the familiar in four casts out of five. The Parting Blow step is now off, so the recalls it caused and the 90-second horn locks that followed them are gone as well; Sweeping Evisceration alone had been taking more than half of the character's health in a Gargoyle fight.
- **A Snarl ahead of a known tankbuster now covers only the casts a familiar survives.** The familiar must hold at least twice the largest hit recorded on a familiar for that cast (Obliterate, Salivous Snap, Toxic Vomit and Grim Fate qualify). On the harder First Degree board Sweeping Evisceration hits a familiar for 3,300 to 3,900 and knocked a 3,492 HP familiar out in 11 of 15 casts, so it stays with the character, as does every cast with no recorded hit on a familiar. A character whose health is already below the cast's recorded hit is still covered whatever the familiar's health.
### Added
- **Lease telemetry (`LS|` log lines).** When another plugin takes control of Gluttony Combo through the lease interface (AutoDuty through the Wrath Combo bridge, Questionable and others), one line records the lease being taken, Auto-Rotation being switched, each option it overrides (the leased value next to the saved one and whether they differ) and the lease ending. A repeated value is not logged again. Overrides last only as long as the lease and are never written to the saved settings; until now nothing recorded which values a run actually used.
### Changed
- The Crucible option "Dodge known tankbusters with Snarl then Parting Blow" is now "Cover known tankbusters with Snarl" and its Parting Blow timing slider is gone. The stored value is unchanged.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.286 (2026-10-06) [testing]
### Added
- **Ninja single-target mode: the ninjutsu block can start Doton when exactly two enemies are in range of the target.** A new toggle under the single-target ninjutsu options, with an HP-percentage slider (default 40), casts Doton while the current target sits above the threshold and the target is standing still; at one enemy or at three or more the single-target nuke (Raiton) is unchanged, so the area mode keeps owning three-plus targets. Before, single-target mode never offered Doton at any enemy count and kept pressing Raiton through two-enemy pulls.

## v1.0.4.285 (2026-10-05) [testing]
### Fixed
- **Beastmaster in the Crucible of the Unbroken: the Forward Guard recall no longer leaves the character with no familiar and no way to turn the Bone Knight.** The familiar is recalled with Parting Blow before the Knight's guard lands only when a horn is ready to bring a familiar back. With every horn locked it stays out, because only a familiar's Snarl turns the Knight so it can be hit from behind; the declined recall is logged as `crucible:petsave-guard-no-resummon-horn`. Before, the recall fired regardless: a healthy familiar was sent away with all three horns locked, and the guard then stood until the board's Bleeding penalty ended the run (reproduced from a Second Degree run of the First Board; the same sequence happened on an earlier run).
- **Beastmaster in the Crucible of the Unbroken: a hold no longer starves the summon, the Snarl or the cleanse.** While the rotation deliberately sends no weaponskill (a directional parry facing the character, a counter stance, an invulnerable or do-not-attack target) the idle global cooldown now counts as a window for abilities. Before, in melee a horn that came back during a hold was never pressed (the decision log read `summon:waiting-weave` until the end of the fight), and the Snarl that turns a guarded enemy and the cleanse waited behind the same window. Nothing changes outside a hold or outside the Crucible.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.284 (2026-10-05) [testing]
### Added
- **Diagnostics only: calls to Boss Mod Reborn now name their slow ones in the log.** Every call
  the plugin makes over Boss Mod Reborn's plugin interface is timed; any call that takes longer
  than 100 milliseconds writes one `BMT|` line naming the endpoint, the duration, the thread and
  the tick, and a game frame that stalls for over a second while such a call was in flight writes
  one matching hitch line. Targeting, dash safety and the rotations themselves are untouched:
  fast calls produce no output at all. This instrumentation names the cause of the next
  intermittent freeze instead of leaving it a mystery.
### Notes
- Testing channel only; production stays on 1.0.4.282.

## v1.0.4.283 (2026-10-05) [testing]
### Fixed
- **Auto-rotation no longer cycles through enemies several times a second when the chosen enemy is out of reach.** The out-of-range fallback (an in-range enemy takes the press when the chosen one cannot be reached) left that enemy as the current target after the press and re-picked it from scratch on every press, so the current target alternated between the chosen enemy and the fallback enemy, most visibly in the Crucible's add waves. The fallback now redirects only that one press: the current target stays on the chosen enemy, and the enemy a press is redirected to is kept for as long as it stays reachable.
### Changed
- **A DPS target pick now changes at most once per second.** Targeting modes, the Crucible kill order and the boss-mod target are re-evaluated every frame from distance, health and line of sight, so near-ties could flip the target between frames. The first pick, a pick whose enemy has died or become untargetable, and the Crucible's interrupt, kill-the-caster, dispel-carrier and boss-mod targets still take effect immediately.
- A new log line (`TS|`) records every change of the DPS pick with the reason, so target behavior can be graded from play logs.
### Notes
- Testing channel only; production stays on 1.0.4.282.

## v1.0.4.282 (2026-10-04) [testing]
### Fixed
- **Beastmaster, Crucible: the enemy-reflect safety stop no longer freezes the whole rotation on the spikes the rotation itself can dispel.** The stop that halts everything for lethal reflects elsewhere (Eureka's Ice Spikes and Shock Spikes) matched the Crucible's counter stances by name too, so the moment a drake or a snoll put its spikes up, the rotation stopped entirely - no attacks, no dispel, nothing pressed - until the stance expired on its own. The stance hold already keeps the attacks off a spiked enemy and the dispel removes those spikes in one cast, so inside the Crucible they no longer trigger the stop; every reflect outside the Crucible keeps the full stop.
### Notes
- Testing channel only; production stays on 1.0.4.281.
- Corrected the v1.0.4.270 entry below: the futile Quelling Waves at the Regen were fifteen, not twelve.

## v1.0.4.281 (2026-10-04) [testing]
### Fixed
- **The out-of-combat gate now follows your own out-of-combat settings.** With "Prioritise Targets
  Not in Combat" on and "Restrict to Combat Only" off, auto-rotation attacks an enemy out of combat
  again (and, with Always Hard Target on, targets it), instead of waiting for combat to start by
  itself. With the defaults, or with "Restrict to Combat Only" on, nothing changes: out of combat
  the rotation still does not pick a fight, change your target, or press overcap-protection dumps,
  shields or raidwide answers.
### Notes
- Testing channel only; production stays on 1.0.4.278.

## v1.0.4.280 (2026-10-04) [testing]
### Notes
- No rotation changes; corrects the release notes that shipped with 1.0.4.279. Testing channel
  only; production stays on 1.0.4.278.

## v1.0.4.279 (2026-10-04) [testing]
### Changed
- **Out of combat, White Mage and Scholar area damage modes no longer weave.** The AoE damage
  presets' weave blocks (Assize and Presence of Mind on White Mage; Aetherflow, Baneful Impaction,
  Chain Strategem, Energy Drain and Lucid Dreaming on Scholar) now wait for combat, closing the
  last ungated healer damage paths - the single-target damage modes and Astrologian already stood
  down. Pre-pull utility (fairy summons, sanctioned self-buffs) is unchanged.
### Notes
- Testing channel only; production stays on 1.0.4.278.

## v1.0.4.278 (2026-10-04) [testing]
### Changed
- **Out of combat, damage rotations no longer react when there is nothing to do.** A friendly-only
  action resolved from a damage preset (Addersgall overcap dumps such as Kerachole and Druochole,
  Eukrasian shields, regens like Physis, and unsanctioned Swiftcast) now waits for combat: gauges
  do not overcap out of combat, so the protection has nothing to protect. Sage's damage presets
  (simple and advanced, single-target and AoE) now require combat before weaving Addersgall
  protection, Psyche, Lucid Dreaming, Rhizomata, Soteria or Eukrasia chains. Heal presets are unchanged: when a party member is actually hurt, dead or
  cleansable out of combat they still act.
- **Raidwide detection is now combat-only.** Wide-area casts by field mobs (for example FATE
  enemies) no longer count as incoming raidwide damage while the party is out of combat, so the
  raidwide-shield chains (Eukrasian Prognosis, Medica, timed regen locks) no longer fire at a
  full-health party between pulls.
- Out of combat, pre-pull self-buffs that the Bypass Buffs option already sanctions (self-usable
  actions with a short recast, such as tank stances) still fire; mudras toward a target the player
  chose still fire; ground-targeted actions still fire.
### Notes
- Testing channel only; the production channel is unchanged.
## v1.0.4.277 (2026-10-04) [testing]
### Changed
- **Out of combat, the auto-rotation no longer fires combat-only actions.** An action that can only
  be aimed at an enemy (attacks, gap-closers, charge and gauge dumps) now waits for combat even
  with the quest and FATE bypass toggles on, so the rotation can no longer start a fight on its own
  while the party is out of combat. Out-of-combat behavior that targets only the player or allies
  is unchanged: pre-pull buffs, Beastmaster pre-pull horns toward a target the player chose, heals,
  raises, cleanses and ground-targeted actions still fire, and a pull still starts from the
  player's own target or button press.
- **Out of combat, the auto-rotation no longer changes the player's target** in DPS or healer
  hard-target modes, and the enemy-reflect and action-penalty guards no longer select or clear the
  target or cancel casts while out of combat, so a lingering penalty can no longer cancel a
  Teleport or Return. In combat, all of these behave as before.
### Notes
- Testing channel only; the production channel is unchanged.
## v1.0.4.276 (2026-10-04) [testing]
### Added
- **Sage: a new option, off by default, holds Phlegma charges for the party's burst windows instead
  of spending them as they come up; charges at the cap are still spent immediately.** A second new
  option, also off by default, refreshes Eukrasian Dosis early (from 20 seconds remaining) while the
  party's raid buffs are up, so the damage-over-time covers the whole buff window instead of falling
  off mid-burst.
- **White Mage: a new option, off by default, widens the Dia refresh window to 10 seconds while the
  party is bursting, so Dia is refreshed inside raid buffs instead of ticking down outside them.**
- **Scholar: a new option, off by default, refreshes Biolysis early (from 10 seconds remaining)
  while the party's raid buffs are up, so the damage-over-time covers the whole buff window.**
- **Astrologian: a new option, off by default, refreshes Combust early (from 20 seconds remaining)
  while the party's raid buffs are up, so the damage-over-time covers the whole buff window.**
- **Red Mage: a new option, off by default, on the single-target and AoE Manafication features:
  use Manafication on cooldown instead of holding it for Embolden.**
### Changed
- **Samurai: at exactly two enemies in Guren's range, the single-target rotation now spends the
  shared cooldown on Hissatsu: Guren instead of Hissatsu: Senei.**
- **Paladin: inside Fight or Flight, the Sepulchre proc is now spent before a Divine Might Holy
  Spirit.** With no proc up, the window is unchanged.
- **Machinist: the Automaton Queen is now also summoned between burst windows at 50-60 Battery
  while Wildfire is more than fifteen GCDs from ready, instead of only at high Battery.** A
  full 100-Battery Queen is still summoned whenever Battery is full.
- **Dancer: the AoE Advanced Saber Dance check now follows the AoE Esprit threshold instead of the
  single-target one, no longer fires during Technical Finish when the option is off, and is held
  while Technical Step is nearly ready.**
- **Machinist, correction to 1.0.4.275: in AoE Advanced Hypercharge windows with the Gauss
  Round/Ricochet option on, Auto Crossbow is used from six targets onward; with that option off,
  before Checkmate is learned, or on the dedicated Auto Crossbow feature, it is still used at any
  number of targets.**
### Notes
- Testing channel only; the production channel is unchanged.
## v1.0.4.275 (2026-10-04) [testing]
### Changed
- **Beastmaster: the rotation log now records how each Trick ended (the pet's follow-up seen, timed
  out, or still pending), so missing follow-ups can be traced to a cause.** The AoE preset also has a
  new option, off by default, to hold Parting Blow until a chosen number of enemies stand in its area.
- **Summoner: Aethercharge is no longer delayed by an extra Ruin when Searing Light is a few seconds
  from ready, and Searing Light is cast when ready instead of waiting for a demi summon.** The Searing
  Light Burst options no longer change anything and their descriptions now say so.
- **Ninja: at two enemies in range the single-target Advanced rotation spends Ninki on Hellfrog
  Medium instead of Bhavacakra.**
- **Monk: in the AoE basic combo Twin Snakes replaces Four-Point Fury in Raptor form below four
  enemies in range.** The Perfect Balance sequence is unchanged.
- **Reaper: in the AoE mode an Enhanced Gibbet or Gallows is used over Guillotine at three enemies in
  range.** Four or more still use Guillotine.
- **Astrologian: held damage cards and Lord of Crowns are played when Divination cannot fire, instead
  of waiting for it.** With the opener preset off, the first Divination waits until three GCDs have
  been used.
- **Dragoon: Life Surge is no longer offered right after Heavens' Thrust.** It is kept for Heavens'
  Thrust or Drakesbane.
- **Machinist: AoE Advanced Hypercharge windows use Auto Crossbow only from six targets onward.**
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.274 (2026-10-04) [testing]
### Fixed
- **Beastmaster, Crucible: the idle log now says why the beast tamer stood around.** Two of the biggest
  causes of standing-still time had no name in the stall lines: a held target the game refuses to let you
  attack (it goes invulnerable or untargetable mid-fight) was logged as "unknown", and standing out of
  reach was logged "range" without saying why the charge-in was not used. Stall lines now name an
  unselectable target as `unselectable`, and range lines carry `dh=` naming what held the gap-closer back
  (charges spent, recast, disabled, landing unsafe, and so on). Nothing about the rotation's choices
  changed - only what the log says about them.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.273 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: heal potions are now actually drunk.** The survival policy decided to heal dozens of times and almost none of it happened: it pressed the potion's action like a skill, which the game accepts on the client and the server ignores, so health sat at the low mark while the same press repeated every two seconds. The Crucible's potions are drunk through the item panel, so the rotation now does exactly that: it opens the item menu on the slot holding the chosen potion and takes the menu's first entry (the same two steps the dungeon automation takes), then moves on with the normal rotation. It never opens the menu while another menu is up or the item shop is open.
- **Beastmaster, Crucible: a heal that did not happen is now noticed.** The press tracker counted the game's own acceptance of a press as proof it worked, so a dead press was never refused and the same grade was retried for as long as health stayed low. A request now counts as landed only when the potion's recast starts or health rises; otherwise that grade is skipped for a while and the next held grade is tried. Each step logs one `HU|` line (open, choose, give-up, landed, dead) so the next run shows what the menu did.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.272 (2026-10-03) [testing]
### Fixed
- **A rare game crash when the plugin updates or reloads while the game is running.** The visual-effect, object-creation and action hooks could still be mid-call on the game's thread at the moment the plugin was unloaded, and the game then closed on an unhandled error. Every hook now counts the calls inside it, the unload waits (up to one second) for them to finish before the hooks are released, and a call that arrives after release returns harmlessly instead of failing.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.271 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: the stalled-attack telemetry no longer fires while attacks are flowing.** The stall line's clock mixed two time bases (UTC minus a local-time stamp), so its "nothing sent" reading always came out as the local UTC offset and every line claimed a 999-second stall - including moments of perfectly healthy attacking, which buried the real stalls the line was built to name. The clock now reads a single time base: the line appears only when the rotation chose an attack, the global cooldown is ready, and over a second has really passed with nothing sent, and its length field carries the true stall duration.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.270 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: a dispel is no longer repeated on a buff the game will not take off.** The research counts Regen (Rehabilitation) on the Abaddon as a dispel target, but the game does not dispel it: fifteen Quelling Waves in a row did nothing while the Regen stood the whole fight, and every one of them cost the damage global it replaced. Regen is no longer treated as dispellable. The cap that should have stopped any unproven buff after two tries never did, because the count treated a dispel decided every global as one continuous burst; every Quelling Wave or Caw that goes out now counts as one try, so Growing, Impassion and Might get two tries per enemy and then are left alone.
- **Beastmaster, Crucible: buffs the game is known to dispel come first.** With a spiked enemy (Blaze Spikes) and an enemy carrying an unproven buff both up, the dispel now goes to the spiked one; before, the spikes waited several seconds behind the unproven buff.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.269 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: the heal potion now follows the stock.** The survival policy's potion choice read only the action recast, which says nothing about what is actually held: with no Grade 4 Beast Potion in the slots it kept pressing the dead Grade 4 action while a lower grade sat in the bag, and no heal ever landed. The choice now reads the Crucible item HUD slots directly (the same stock display the game shows), offers the strongest grade actually held, and when a press does not land it steps down to the next held grade instead of re-pressing the dead one. The wait between presses now starts only after a real press, so a sudden need is never put on hold by an idle offer.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.268 (2026-10-03) [testing]
### Added
- **Beastmaster, Crucible: a survival policy - heal potions between battles, a guard for measured aimed hits, and a panic heal.** Health carries between board battles and nothing topped the character up between campsites, so fights were entered at low health (entering below 40% died close to nine times as often as entering above 80%). Inside a fight, a measured heavy cast that hits the character whatever the familiar does (Durga's Atomic Ray) could land for more than the character's remaining health with nothing pressed. Between battles the best held Beast Potion is now drunk below 80% health; inside a fight, when such a cast is live and its largest measured hit exceeds remaining health, the held skin (Scaleskin / Beastskin / Vileskin) is used close to the hit and the potion otherwise; a known tankbuster with no Snarl -> Parting cover armed gets the potion at 35% health or below; and at 25% health or below a potion is drunk with no cast to react to. Potions are pressed as actions straight from the Crucible item slots; with none held the press fails silently and the decision log names why nothing fired.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.267 (2026-10-03) [testing]
### Added
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.266 (2026-10-03) [testing]
### Changed
- **Beastmaster (Crucible): the bat's and the vulture's answers are no longer spent before the fight asks for them.** Each summon buys one release of the familiar's own ability - the bat's Ultrasonics cleanses, the vulture's Bloodcurdling Caw dispels - and a discretionary Tempered Release or borrow used to spend that One with Nature long before the debuff or buff it answers was up (on a logged cleanse fight the bat's release went to a borrow 1.4 seconds after its summon, and the Paralysis 49 seconds later ran until the character died behind it). On a fight the panel calls for a cleanse or a dispel, the answering familiar's One with Nature is now held until the debuff or buff is actually up, and the release fires then. A discretionary borrow no longer replaces a held Scouring Ash or Quelling Wave either - the same guard Soul Crush already had.
- **Beastmaster (Crucible): an impossible cleanse or dispel is now named in the decision log** (`answer-cleanse-cannot-rearm`, `answer-dispel-cannot-rearm`) instead of passing silently: the debuff or buff is live, the answering familiar is out with its One with Nature spent, the kinship is not held, and no other ready horn carries an answerer. Nothing can answer that one; the log now says so.

### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.265 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: King Ahriman's Curtains for Rank 5 is recognised under both of its cast ids.** The game starts it as two simultaneous casts and the castbar reads the one the rule did not know, so the Parting Blow that recalls the familiar just before the cast resolves never went out and the familiars were lost to it.
- **Beastmaster, Crucible: the Final Hourglass that the Roulette spawns is a priority target, ahead of Hapalit and Dirty Eye.** The target list narrows to the priority adds whenever one is up, and the hourglass was not one, so with Hapalit or Dirty Eye alive it was never attacked and the Death it carries landed.
### Changed
- **Beastmaster, Crucible: Snarl -> Parting Blow is on by default.** Before a known tankbuster lands the familiar takes the aggro and is sent away just before the hit; the decision window had been logged and never pressed while the option was off, and tankbusters were the largest single share of the damage taken in the board fights. Settings that still carry the old Off value are switched on once by this update (the plugin log names the change); turning the option off again in the Beastmaster options stays off.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.264 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: the vulture's dispel no longer waits for a weave window while the rotation is holding on a buff carrier in a counter stance.** Holding sends no attack, so the global cooldown sits idle and the window the Caw needs never opens; the rotation could stand still on the carrier until the stance ended. With the global cooldown ready the Caw now goes out against a carrier in a counter stance; against a calm carrier nothing changes (the attacks keep rolling and the Caw weaves in the next window). While the cooldown is still rolling the rotation holds that one tick and the Caw goes out on the next.
### Notes
- Testing channel only; the production channel is unchanged.

## v1.0.4.263 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible: the vulture's dispel no longer pins the aim on an enemy the Caw cannot be cast at.** With the vulture out and Tempered Release up, auto-targeting aimed at a buff carrier even when the Caw would be refused there (a do-not-attack enemy such as a Morpho standing within its area, or the carrier beyond 25 y); on a carrier in a counter stance that held the rotation every tick. The aim now follows a carrier only where the Caw can actually go out. With Quelling Wave held the aim is unchanged: it is single-target and needs no clear area.
### Notes
- When the vulture is the only dispeller and every carrier has a protected enemy beside it, the buff stays up and the rotation fights on with its normal target choice; bringing out the Wavekin instead is not done for a buff the vulture can already answer.
- Testing channel only; the production channel is unchanged.

## v1.0.4.262 (2026-10-03) [testing]
### Fixed
- **Beastmaster, Crucible of the Unbroken: Regen on an enemy is now dispelled.** Regen (the Abaddon Piece's buff from eaten Morphos, status Rehabilitation) was not on the list of buffs the rotation treats as dispellable, so the dispel step was never reached even with Quelling Wave held and ready. The same gap stood for Growing (Sapling Piece) and Impassion (Medusa Piece). Every dispel counter in the fight research now has a status id, and a test fails if a new one is added without one.
- **Beastmaster, Crucible: the dispel goes to the enemy that carries the buff, not only to the hard target.** With Quelling Wave held and ready (or the vulture out with Tempered Release up) and a fight that calls for a dispel, auto-targeting aims at an enemy within 30 y that carries a dispellable buff, ahead of the kill order and including an enemy in a counter stance (the spikes are what the dispel removes); an interruptible cast still comes first. A buff on an enemy that is not the target also brings out the Wavekin or the vulture on a ready horn, as a buff on the target already did.
### Added
- **A dispel that leaves the buff standing is not repeated.** Regen, Growing, Impassion and Might are not flagged dispellable by the game's enemy panel, so the game may refuse them: each is dispelled at most twice per enemy while it keeps standing, then left alone; the count starts over when the buff comes off. The panel's own dispellable buffs are never given up on. Each dispel writes one `DS|` log line (enemy id, the dispellable status ids on it, and the ones given up on).
### Notes
- Regen, Growing, Impassion and Might remain unproven until a dispel is seen taking them off; the `DS|` lines and the buff leaving settle it. The Wavekin is brought out for a dispel only where the research marks the counter as required (the panel's buffs and Regen); for Might, Growing and Impassion the dispel is sent when Quelling Wave is already held.
- Testing channel only; the production channel is unchanged.

## v1.0.4.261 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers the Auto-Rotation switch and its common settings ("Only in combat", "FATE priority", "Quest priority", the DPS targeting mode, boss-mod targeting, the AoE target count, the maximum target distance, "Block spells while moving" and hiding the Auto-Rotation chat message) to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
- **Hotbar buttons for the Custom Actions.** Lazy Hub can pick up Single Target DPS, AoE DPS, Single Target Heals, AoE Heals and Auto-Rotation On, Off and Toggle and place one on a hotbar slot while Gluttony Combo's own window is closed: click the button, then click a hotbar slot; Escape or a click elsewhere cancels. The Custom Actions tab and its drag are unchanged.
- A setting that another plugin holds through the lease system shows as locked in Lazy Hub and refuses changes, as in the settings window. Lazy Hub never takes or releases a lease.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v1.0.4.260 (2026-10-03) [testing]
### Fixed
- **Auto-rotation: the out-of-range fallback also covers an enemy the action cannot be used on, not only one that is too far.** An enemy that is out of range, out of line of sight, or not a valid target for the action about to be used no longer leaves the GCD idle while another enemy is within reach; that tick's action goes to the best reachable enemy and the chosen enemy stays preferred.
### Added
- **The `RF|` log line also records the ticks where the chosen enemy was unreachable and nothing else was in reach (`to=none`),** with the chosen enemy's id and distance, so an idle stretch can be explained from the log.
### Notes
- Same code as 1.0.4.259 with corrected release notes. Production channel unchanged.

## v1.0.4.259 (2026-10-03) [testing]
### Fixed
- **Auto-rotation: the out-of-range fallback also covers an enemy the action cannot be used on, not only one that is too far.** The check that decides whether the chosen enemy is reachable is the one the rotation already applied before pressing an action: in range with line of sight, and usable on that enemy. Before, an enemy that failed it for any of those reasons left the GCD idle.
### Added
- **The `RF|` log line now also records the ticks where the chosen enemy was unreachable and nothing else was in reach (`to=none`),** with the chosen enemy's id and distance, so an idle stretch can be explained from the log.
### Notes
- Production channel unchanged.

## v1.0.4.258 (2026-10-03) [testing]
### Fixed
- **Auto-rotation: a valid enemy within reach no longer goes unattacked because the chosen target is out of range.** The rotation picks one enemy first (the hard target in Manual mode, the mode's pick, the Crucible kill-order head, or the boss-mod target) and used to check the action's range against that enemy alone, so with the chosen enemy 30 y away and another enemy 3 y away the damage uptime was lost. Now, when the action about to be used cannot reach the chosen enemy, that tick's action goes to the enemy that can be reached: members of the targeting mode's or kill order's list first, then the nearest. The chosen enemy stays preferred and the hard target is never changed, so the rotation returns to it the moment it is back in range. Self, ground-targeted and friendly actions, and healing presets, are never redirected. In the Crucible the same exclusions apply as for normal targeting (never eggs, morphos or damage-immune enemies; counter stances only when nothing else is up), without the kill-order narrowing. Each switch is logged as one `RF|` line.
- **Beastmaster: Shield Charge no longer dashes into an enemy outside the arena or standing in a danger zone.** Every automatic dash (the gap-close, the spend at maximum charges, and the overcap spend that fires while moving) now asks BossMod Reborn whether the landing is safe: inside the arena bounds, outside forbidden zones such as puddles and telegraphs and temporary obstacles, and not forbidden by the active module. The enemy's position and the landing point at its edge are both checked, and an enemy without line of sight is never dashed to. A held dash is recorded in the decision log (`shieldcharge:landing-danger`, `landing-unreachable`, `landing-unknown`) and the GCD chain carries on. On a Crucible board a dash is also held when BossMod Reborn cannot answer; elsewhere an unanswered check allows the dash as before.
### Added
- **New option "Attack an in-range enemy when the chosen target is out of range"** (Auto-Rotation tab, on by default). Unticked, the rotation waits for the chosen target as before.
### Notes
- BossMod Reborn reports one answer for "unsafe landing", so an enemy outside the arena and an enemy in a puddle both read as `landing-danger`. Other jobs' own gap-closers inside the upstream combos are unchanged. Production channel unchanged.

## v1.0.4.257 (2026-10-03) [testing]
### Changed
- **Beastmaster (Crucible): Soul Crush's 30-second window is no longer wasted.** The interrupt comes from a kinship that lasts 30 seconds, and the very borrow that arms it spends the Soulkin's once-per-summon One with Nature â€” so each summon buys one window. The rotation used to spend that One with Nature on a release or another kinship long before any interruptible cast was up, and on the healer fight most finished heals started with the interrupt not armed. Now, on a fight that calls for an interrupt, the Soulkin's One with Nature is held until an interruptible cast is actually running, and the borrow that arms Soul Crush fires then. A discretionary borrow (Tempered Release on recast, a blocked release) no longer replaces a held Soul Crush mid-window either.
- **Beastmaster (Crucible): the swap-in answer also works when the out familiar is the answerer but has nothing left.** The familiar that is already out now only counts as the answer to a live dispel/interrupt/cleanse while it can still give it â€” its One with Nature is up or its Kinship is already held. With it spent, the horn of another familiar that answers (a second Soulkin, the vulture behind an exhausted Wavekin) is blown in instead, like any other answer swap. When nothing can answer â€” the Soulkin is out, its One with Nature is spent, no other Soulkin horn is ready â€” the limit is named in the decision log (`answer-interrupt-cannot-rearm`) instead of passing silently.

## v1.0.4.256 (2026-10-02) [testing]
### Added
- **Beastmaster (Crucible of the Unbroken): the Golem Piece's Self-destruct is now met with a burst.** While the 20-second arena-wide cast is running, the familiar's Tempered Release goes first, then a Parting Blow brings the next horn's familiar and its release when the cast has at least 7 seconds left and the boss would not die first. The fight ends at that cast, so the 90-second horn lock costs nothing. Before, the rotation carried on as usual and the cast ended with the Golem still standing.
- **Beastmaster: new option "Hold Tempered Release for the add pack or the Ymir's shell break, then Parting Blow the pack" (off by default).** In the fights where the guide answers an add pack with an AoE release (Bone Bishops, zombies, wisps, Ahriman, the siren wave) or a stun at the Ymir once its shell breaks, the release waits up to 30 seconds for the pack (3 or more enemies) or the broken shell, and Parting Blow follows once the pack is out and horns are spare. While the option is off, the window it would have used is only logged in the shadow field, so a run can show whether it pays.
### Notes
- The other deferred rows of the fight research are settled in the research table as built (the option above), manual, or unknown, each with the recorded run that decides it. Production channel unchanged.

## v1.0.4.255 (2026-10-02) [testing]
### Fixed
- **Beastmaster (Crucible of the Unbroken): a fight that needs an interrupt now opens with the Soulkin.** Its horn is blown first and Soul Crush is borrowed before the cast. Before, the Soulkin usually stayed on its horn, so Soul Crush was rarely held when an interruptible cast started.
- **Beastmaster: while Soul Crush is held and ready, auto-targeting aims at the enemy that is casting something interruptible**, even when the kill order or the pair rule would pick another target (the Progenitrix's Massive Explosion while grenades live, the Younger Tablitaur's Rallying Cheer). The kill order resumes when the cast ends.
- **Beastmaster: the casters of Soul Douse (Bone Bishop) and Oogle (Deepeye) are targeted first** while they cast, as the fight guide says.
- **Beastmaster: auto-targeting kill orders follow the fight guide.** Succubus Mage before the Knights, small wisps before the great wisp, pullet before cockerel, flowertender before guardia, the boogyman's bomb then Deepeye then light sprite, the Atomos summons by tier, and the moogle finale's Mogmugger then Melomogs then the kinged healer and caster then the Kinged Swordsmog (the Melomogs were last before).
- **Beastmaster: the rotation reads the same ability needs as the fight guide and the familiar picker.** An interrupt or cleanse the guide names is answered when the game flags it; a dispel only the guides name (the Golem's Might) never brings a familiar out because the game's sheet disagrees.
### Notes
- Snarl -> Parting Blow stays off by default (each Parting Blow locks a horn for 90 s); while it is off the open window of a known tankbuster cast is logged in the shadow field so it can be graded from a run. Production channel unchanged.

## v1.0.4.254 (2026-10-02) [testing]
### Fixed
- **Beastmaster (Crucible of the Unbroken, First Master's Board, Strix Piece): auto-targeting now goes after the Plume add as soon as it appears.** The add casts a 12-second Aero III knockback that the game never marks interruptible, so killing it is the only counter. Before, the add stood at full health beside the boss for the whole cast because it was not among the priority targets, and the knockback went off.
### Notes
- The boss is targeted again once the add is dead. A kill inside the 12 seconds depends on how much damage lands; the rotation only guarantees the add is the target. Production channel unchanged.

## v1.0.4.253 (2026-10-02) [testing]
### Fixed
- **Beastmaster (Crucible of the Unbroken): the rotation now brings out the familiar that answers what the fight is doing, instead of leaving it on its horn.** When the fight calls for a dispel and the enemy has a dispellable buff, the vulture's horn (or a Wavekin's, when there is no vulture) is blown over the familiar that is out, and Bloodcurdling Caw or Quelling Wave follows. The same goes for a cleanse while the character has a cleansable debuff (bat, else Ashkin) and for an interrupt while the target is casting something interruptible (Soulkin). Before, the familiars were chosen for the fight but the rotation only ever cycled them by health, so the one that could dispel could sit on its horn for the whole fight while the buff did its damage.
- **Beastmaster (Crucible of the Unbroken): with no familiar out, the first summon prefers the horn whose familiar answers what is happening right now.**
### Notes
- The swap waits while moving or casting, between GCDs, and never calls a familiar below the critical line; a locked horn is logged as `crucible:answer-<need>-horn-not-ready`. Each swap is logged as `crucible:answer-<need>-slot<n>`. Production channel unchanged.

## v1.0.4.252 (2026-10-02) [testing]
### Fixed
- **Beastmaster (Crucible of the Unbroken): the "no Battlehorn familiars assigned" chat warning now names the familiars the fight needs.** The suggested familiars cover what the enemy panel calls for first (interrupt, dispel, cleanse), then rank by weakness, crowd control and stats. Before, the suggestion ranked by a point score alone, so a fight that needs an interrupt could be told to bring no Soulkin.
### Notes
- Same need-first rule LazyCrucible 0.1.9.0 uses for its horn picks. Production channel unchanged.

## v1.0.4.251 (2026-10-01) [testing]
### Fixed
- **Scholar: DoT retargeting in the single-target DPS rotation (upstream "Fix SCH dots").** The DoT is now retargeted directly onto the chosen enemy (`Retarget(actionID, target)`) instead of through the Broil retarget list, so it lands on the target the rotation actually picked.
- **Dragoon (PvP): the Chaotic Spring sustain HP threshold is now a 1-100 slider and fires at or below the set percentage** (was a 0-101 slider firing strictly below).
### Changed
- **Dancer: the Technical 7s+ opener now also requires Last Dance Ready and Finishing Move at 13s or less cooldown remaining before it will start.** Opener option descriptions corrected ("cooldown" -> "countdown"), and the alternative 7s+ Technical opener is relabelled with its real requirements (Standard Step performed beforehand, countdown about 3s under the Finishing Move cooldown).
- **Conjurer: the level 15 class quest heal is covered** - Cure now retargets onto the quest NPC.
### Notes
- Merges upstream WrathCombo commits 55d55a3..5d76520 (3 commits, 5 files). Production channel unchanged.

## v1.0.4.250 (2026-09-30) [testing]
### Added
- **Beastmaster: new option "Overcap protection for Shield Charge", available only while Shield Charge is switched off.** It sits right under the Shield Charge setting in Advanced Mode and is greyed out while Shield Charge is on; switch Shield Charge off to tick it. With Shield Charge off and this ticked, the rotation never uses the dash to close a gap, but spends one charge at the next weave window whenever every charge is available, whether moving or not, so recharge time is not wasted. It is off by default, and with Shield Charge on nothing changes from 1.0.4.246. The 20 y range and the Crucible rule that holds the dash while a do-not-attack enemy is near the target still apply; when one blocks a full pool the decision log records why.
### Notes
- Replaces the withdrawn 1.0.4.247 and 1.0.4.248 designs. Production channel unchanged.

## v1.0.4.249 (2026-09-30) [testing]
### Changed
- **Beastmaster: the Shield Charge overcap change from 1.0.4.247 and 1.0.4.248 is withdrawn.** Shield Charge behaves exactly as in 1.0.4.246 again: a gap-closing dash from range, and a full pool spent only while standing still. The Overcap protection for Shield Charge option is removed. The feature is being redesigned.
### Notes
- Production channel unchanged.

## v1.0.4.248 (2026-09-30) [testing]
### Changed
- **Beastmaster: Shield Charge overcap protection is now an option, "Overcap protection for Shield Charge".** It sits under the Shield Charge setting in Advanced Mode and is on by default. On: with every charge available, one is spent at the next weave window even while moving, so recharge time is not wasted. Off: a full pool is spent only while standing still, as before 1.0.4.247, and moving never spends a charge at full. The 20 y range, the Crucible rule that holds the dash while a do-not-attack enemy is near the target, and gap-closing dashes from range apply either way. Simple Mode uses the default (on).
### Notes
- Production channel unchanged.

## v1.0.4.247 (2026-09-30) [testing]
### Fixed
- **Beastmaster: Shield Charge no longer sits at a full pool while the character is moving.** With all charges available the rotation now spends one at the next weave window whether or not the character is moving, so recharge time is not wasted. The charge count, the 20 y range and the Crucible rule that holds the dash while a do-not-attack enemy is near the target are unchanged; when one of those blocks a full pool the decision log records why (`shieldcharge:overcap-out-of-range`, `crucible:shieldcharge-protected-near`). Gap-closing dashes from range are unchanged, and below level 36 the single charge is handled the same way.
### Notes
- Production channel unchanged.

## v1.0.4.246 (2026-09-30) [testing]
### Fixed
- **Crucible: a damage-cycling Parting Blow exit now keeps a ready horn in reserve.** With "cycle for damage" on, the familiar is only cycled out when one healthy horn is ready to summon and another stays ready for a real save. Before this, a cycle exit could spend the last ready horns, and the next low-HP familiar had nothing to swap to and died (First Master's Board, Corpse Flower + Queen Hawk fight: every recorded familiar death followed one). The recall is also no longer used to swap a healthy familiar for a wounded one. New decline reason in the decision log: `crucible:exit-keep-reserve-horn`.
- **Crucible: Snarl -> Parting Blow timing now matches when the Master's Board hits actually land.** Toxic Vomit lands about 1.2 s before its castbar reaches zero (the old table assumed 1.5 s after it), so the dodge could not fire in time; Erratic Blaster lands 0.3 s after its castbar, not 1.0 s; Sweeping Evisceration and Grim Fate land 1.3 s after.
- **Crucible: the Master's Board tankbuster list is corrected from recorded fights.** Sweeping Evisceration (Gargoyle Piece), Obliterate (Golem Piece) and On the Properties of Darkness (Strix Piece) are now treated as single-target hits that follow whoever holds enmity, so the optional Snarl -> Parting Blow dodge covers them. Grim Fate stays: it is a five-hit string of 645-1,030 per cast, not a light hit. Area hits that only catch whoever stands in them (Sea of Pitch, Rippling Evisceration, Touchdown, Grounding Jolt) and the party-wide Rotten Stench are recorded but are not Snarl rules, and Atomic Ray (Second Master's Board, Durga Piece) hits the character even while the familiar holds enmity.
### Notes
- Only First Master's Board battles 0, 1, 3, 5, 7 and 8 and Second Master's Board battles 1, 3, 5 and 6 have measured data. Every other Master's Board fight, including the Second Master's Thunderbolt and Void Thunder III tankbusters that no recorded fight ever cast, stays guide-derived.
- No option default changed: cycling for damage and the Snarl -> Parting Blow dodge keep their settings.
- Production channel unchanged.

## v1.0.4.245 (2026-09-28) [testing]
### Fixed
- **Crucible: Forward Guard auto-recall now triggers deterministically across the full cast window without weave restrictions.** Auto-recall no longer gates on a narrow cast-remaining threshold (<= 2.5s) or weave availability (`CanWeave`), ensuring Parting Blow executes reliably even when weaponskills are ready or GCD is mid-roll, providing sufficient time for the familiar retreat animation before Directional Parry resolves.
### Notes
- Production channel unchanged.

## v1.0.4.244 (2026-09-28) [testing]
### Fixed
- **Crucible: Forward Guard now triggers an auto-recall before the guard lands, and attacks hold while facing Directional Parry.** When an enemy casts Forward Guard, Parting Blow recalls the active familiar safely before the cast resolves so pets are not locked or lost to the parry window. If the enemy enters Directional Parry while targeting the player without a familiar to reposition it, weaponskill execution pauses until the shield drops or aggro turns the enemy, preventing attacks from deflecting for zero damage.
### Notes
- Production channel unchanged.

## v1.0.4.243 (2026-09-27) [testing]
### Fixed
- **IPC lease suspension no longer logs spurious warnings on job change and plugin teardown.** Routine lease revocation is treated as normal lifecycle cleanup and logs at Debug level only when active leases exist, eliminating false-positive warning spam when changing jobs.
### Notes
- Production channel unchanged.

## v1.0.4.242 (2026-09-27) [testing]
### Fixed
- **Crucible auto-targeting now skips enemies protected by damage-immunity statuses.** Boss-mod overrides and normal targeting-mode selections reject status-based immunity (including Ymir's Vulnerability Down) and choose an attackable enemy instead of holding the rotation on an invulnerable target.
### Notes
- Native invincibility and targetability checks remain in place; the added status guard applies only inside the Crucible, so targeting elsewhere is unchanged.
- Production channel unchanged.

## v1.0.4.241 (2026-09-27) [testing]
### Added
- **New option: "Use boss-mod targeting when active" (Auto-Rotation â†’ Damage settings).** When ticked and a BossMod Reborn fight module is active, auto-targeting follows the boss mod's priority target â€” the module's forced target when it demands one, otherwise the head of its own priority list â€” instead of the targeting-mode dropdown. Requires the fleet BossMod Reborn build 7.5.6.24 or newer.
### Notes
- With no boss mod active, no target opinion from the module, or the box unticked, the targeting mode above applies exactly as before; the setting defaults to off and changes nothing until ticked.
- A boss-mod suggestion that points at a dead, untargetable or out-of-range enemy is ignored rather than followed, so the rotation never stalls on an unusable target.
- Production channel unchanged.

## v1.0.4.240 (2026-09-27) [testing]
### Fixed
- **Crucible: add waves now clear in the guides' kill order instead of nearest-first.** When several priority adds are up at once, auto-targeting locks onto the most dangerous documented one until it is dead: the siren's crawling piece (its touch is Bind plus Damage Down) goes before the shamblings, the treant fight clears biloko, then sapling, then diremite before any slug, and the woken Thanatos, the progenitrix's grenade, the boogyman's self-destructing bomb and the moogle finale's coin-stealing Mogmugger each take precedence inside their own wave.
- **Crucible: the treant fight's sapling and diremite pieces are now priority adds.** Both were missing from the priority list, so the rotation ground through slugs while the biloko kept healing the wave and the sapling kept buffing it; the whole wave is now prioritized in order (biloko first) ahead of slugs and the treant itself.
### Notes
- Wave order is scoped to a single fight's documented add wave, so unrelated priority adds never shadow each other, and a wave with no documented order (or a single kind of add, like three shamblings) behaves exactly as before.
- Production channel unchanged.

## v1.0.4.239 (2026-09-26) [testing]
### Fixed
- **Crucible: a familiar is no longer recalled when no horn is ready to resummon it.** Parting Blow and Final Sting recall exits now require another ready horn whose familiar is above the critical line, so the last familiar stays out covering and fighting instead of leaving the character weaponless through the horn lockout â€” the horn-exhaustion spiral that lost low-HP Third Board fights with the boss nearly dead. When the round is ending anyway the familiar is still recalled and saved for the next battle.
- **Crucible: last-resort coverage no longer requires a healthy familiar.** When the character is at 25% or lower and holding the enemy, the familiar is snarled in whatever its HP is â€” a wounded familiar tanking still beats the character tanking near death.
### Notes
- Damage-cycling exits follow the same horn-conservation rule: no exit without a resummon actually available.
- Production channel unchanged.

## v1.0.4.238 (2026-09-26) [testing]
### Fixed
- **Crucible: the drake fight's Spinemoles are now killed on sight.** The Spinemole pieces that burrow up around the Second Master's Board drake were missing from the priority list, so auto-targeting stayed on the drake while the moles fired their near-lethal needle volleys; they are now prioritized until defeated.
### Added
- **Crucible: the remaining add waves join the priority list.** The siren's shambling adds, both Cyclops waves (the medusa and gigantis fights), and all seven Atomos summon-wave adds are now auto-prioritized, so every summon is cleared before returning to the main enemy â€” the Atomos notably takes damage each time a summon is defeated.
### Notes
- Every priority-add identity is now pinned against the decoded game data, and the test suite asserts the exact 51-entry set, so an add can no longer be covered under the wrong name.
- Production channel unchanged.

## v1.0.4.237 (2026-09-26) [testing]
### Added
- **Crucible: full fight-data accounting across all five boards.** Target-priority handling is now active for every multi-target encounter in the Crucible corpus across all boards (First, Second, Third, First Master's, and Second Master's Boards): dangerous add spawns, healers, gaze casters, exploding bombs, and invulnerability-granting pieces are automatically prioritized by auto-targeting before returning to primary targets.
- **Crucible: instant-KO familiar rescue against Curtains for Rank 5.** When King Ahriman casts Curtains for Rank 5, Parting Blow automatically recalls the familiar before the cast resolves regardless of familiar HP, preventing the fatal familiar knockout and allowing safe resummoning afterwards.
### Notes
- Production channel unchanged.

## v1.0.4.236 (2026-09-26) [testing]
### Fixed
- **Crucible: Guard/Challenge now actually presses for existing installs.** A stored "Log only" setting from before the Guard/Challenge default was turned ON is migrated to ON once: in board fights the rotation now presses Snarl and Challenge instead of only logging what it would have pressed. "Off" stays off; the mode can be set back to "Log only" in the Beastmaster options at any time.
### Added
- **Crucible: bosses with cleaving auto-attacks no longer grind the familiar down.** Against enemies whose auto-attacks are a frontal cone that also hits the familiar (the Third Board elite and boss among them), the rotation now takes the enemy off the familiar with Challenge whenever the player is healthy, and Snarls the familiar in to cover only the known single-target hard casts, taking the enemy back once the cast resolves.
- **Crucible: Third Board kill priorities.** The bone bishops a cavalier summons, the golem that appears alongside a lakhamu, the crawling piece (its touch applies Damage Down) and the flowertender (it heals its allies) are now targeted first whenever they are up.
- **Crucible: a counter-stance hold no longer freezes the rotation with no familiar out.** When the only enemy left is in a counter stance, every familiar is gone and the player is below half health, the rotation fights instead of holding â€” the counter damage is better than standing weaponless.
### Notes
- Production channel unchanged.

## v1.0.4.235 (2026-09-25) [testing]
### Changed
- **Merged upstream WrathCombo (55d55a3e): opener potion check reworked.** An opener step whose action is an item that is not ready (e.g. the potion) is now skipped by returning immediately instead of advancing to the next action mid-check, so the opener no longer offers the following action early when the potion is not up.
- **Debug tab: opener display shows action IDs.** The current opener action and each opener step now show the action ID next to the action name.
### Notes
- Production channel unchanged.

## v1.0.4.234 (2026-09-25) [testing]
### Fixed
- **Beastmaster: Level 50 finisher combo (Universality) now reliably executes.** The finisher action (Risen Fall or Hawkish Talons) is now offered continuously while the Sunstrider or Moonstalker window is active and TP is available, rather than reverting to the basic GCD chain during GCD rolling, preventing the basic combo from queueing and consuming the finisher buff window.
- **Beastmaster: Level 50 Rally gating.** At level 50, Rally is now held until Sunstrider or Moonstalker is active rather than firing out of combo and dumping 250 TP on non-combo axes, ensuring maximum TP is available to execute the level 50 finisher.
### Notes
- Production channel unchanged.

## v1.0.4.233 (2026-09-23) [testing]
### Fixed
- **Conflicting-plugin scan no longer stalls on a single bad probe.** A missing BossMod rotation (reloads, zone changes) aborted the whole periodic check with a repeated warning; each plugin is now probed independently and repeat warnings are throttled to one line per 15 minutes with a count of the lines held back.
### Notes
- Production channel unchanged.

## v1.0.4.232 (2026-09-23) [testing]
### Added
- **Crucible: Borgny Salivous Snap is treated as a hard hit.** The First Master's Board boss's 7-second single-target cast now triggers the same Snarl / Challenge shadow and live aggro rules as the other logged tankbusters.
### Notes
- Production channel unchanged.

## v1.0.4.231 (2026-09-22) [testing]
### Fixed
- **Action check no longer throws with no local player.** The Pyretic / Acceleration Bomb input block read the player status list without a null guard, so using an action during login, character select or a territory transition raised an error instead of passing the action through. A missing status list now counts as no penalty, and the penalty decision is covered by an offline harness.
### Notes
- Production channel unchanged.

## v1.0.4.230 (2026-09-21) [testing]
### Added
- **Problem reports.** `/gluttony report <what happened>` or the "Report a problem" button in the settings window writes a report to the plugin log: zone, job, target, auto-rotation and opener state, the presets enabled for the current job, the recent combo decisions and the windows that are open.
### Changed
- **Structured error lines.** An error is written as one line carrying the plugin version, build, zone, job and the full stack with file and line numbers, instead of two lines on every frame.
- **A failing per-frame update pauses instead of repeating every frame.** After repeated errors it stops with one chat notice and retries on its own (after 30 seconds, doubling up to 5 minutes). A failure in the Beastmaster collectors or the server info bar text no longer stops auto-rotation.
- **Crucible familiar selection moved to the new LazyCrucible plugin.** The run roster fill at Bentbranch Meadows, the Battlehorn auto-fill and the beast-pick advisor live there now. The "Auto-fill Battlehorn slots" option is removed; the Beastmaster options point to LazyCrucible instead. The Beastmaster rotation, Crucible targeting, Guard/Challenge and the empty-Battlehorn warning are unchanged.
### Fixed
- The Beast Feed picker in the Crucible item shop is no longer mistaken for a Battlehorn screen, and the run roster pass stands down when another plugin or a manual edit changes the roster. Both fixes moved with the familiar selection into LazyCrucible.
### Notes
- Production channel unchanged.

## v1.0.4.229 (2026-09-20) [testing]
### Added
- **Custom burst toggling.** Burst options in the UI now show whether they are included in the burst toggle, and `/gluttony burst custom` toggles just the burst options you picked for the current job (`hold`/`disable` and `resume`/`enable` work the same way).
- **Summoner's opener moved onto the shared opener framework**, gaining a pre-pull Cease step and honouring the block-pre-pull-openers option (the settings UI already exposed it, but the old opener ignored it).
### Changed
- Role combos no longer assign themselves a job role on classes, and Roles & Combat entries are sorted back to the bottom of the main menu.
- Warrior's opener accounts for a Heavy Swing opener start.
- Blue Mage's Moon Flute opener skip conditions now also check that the spell is actually ready, and its cooldown check was simplified to the flute itself.
### Fixed
- Gunbreaker: Burst Strike handling corrected.
- Dancer: an opener step corrected.
- Option icon flicker in the settings UI.
- Rotation helper fixes from upstream for Dark Knight, Gunbreaker, Pictomancer, Red Mage, Sage, Samurai and Warrior.
### Notes
- Upstream catch-up: 18 WrathCombo commits (1.0.4.26) across 25 files. Beastmaster and Crucible remain fork-owned and untouched by this merge. Production channel unchanged.

## v1.0.4.228 (2026-09-20) [testing]
### Added
- **Upcoming positional hints are published over IPC.** Dragoon, Monk, Ninja, Reaper, Samurai and Viper now report which side the next positional weapon skill wants, so an overlay plugin can show it before the skill comes up.
- **Blue Mage gains a second Moon Flute opener and a one-button primal combo.** The opener has an optional damage-over-time variant for 2.20 or faster spell speed. The primal button carries per-spell toggles for Feather Rain, Eruption, Shock Strike, Rose of Destruction and Glass Dance, with separate options for pooling, J Kick, Nightbloom, Matra Magic, Surpanakha, Winged Reprobation, Sea Shanty and Phantom Flurry. Song of Torment can also be held until Bristle is up.
- **Occult Crescent: Libra can refresh itself**, as a sub-option of the existing Libra feature.
- **Openers can be blocked from firing pre-pull**, and J Kick can be left to you to press so it stays available as a gap closer.
### Changed
- **Openers were rebuilt on one shared framework.** Countdown and territory checks behave the same way across jobs, an opener that gets skipped now resets after a bounded wait instead of staying skipped for the fight, and an opener for Futures Rewritten was added.
- Job helper code across the roster moved to the current status-checking calls. Behaviour is unchanged; the older helpers are now marked obsolete.
- Dark Knight, Dragoon, Machinist, Monk, Reaper, Red Mage, Sage and Samurai picked up upstream rotation fixes from this range.
- The two Occult Crescent Aero sub-options are now hidden in the list; a value already saved for them is still honoured.
### Fixed
- Item-use messages from other players no longer show up in your chat.
- Astrologian's advanced AoE custom action retargets correctly again.
- Dark Knight handles The Blackest Night below level 70.
- Queueing Cease no longer breaks the disable path.
- A settings-conflict row was added for the Redirect plugin.
### Notes
- Large upstream catch-up: 118 upstream commits across 155 files. Beastmaster remains fork-owned â€” upstream's own Beastmaster rotation, its presets and its debug gauge overlay are deliberately not imported, and the fork's Beastmaster and Crucible files are untouched by this merge. One newly added upstream feature claimed an option id this plugin had already used for a different Occult Crescent option; the new one was renumbered before release, so no saved setting changes meaning. Production channel unchanged.

## v1.0.4.227 (2026-09-20) [testing]
### Fixed
- **Conflict scanner no longer aborts when BossMod Reborn reports an AI auto-target conflict and classic BossMod is not installed.** The Reborn AI-targeting conflict row was labelled with the classic BossMod internal name, so building that row threw and the whole settings-conflict pass failed every tick.
### Notes
- Latent copy-paste error in the Reborn settings block; production channel unchanged.

## v1.0.4.226 (2026-09-20) [testing]
### Fixed
- **Battlehorn Auto-fill no longer deselects a familiar that is already in the horn when rewriting overlapping picks.** Toggles flip membership; a slot-ordered rewrite that re-toggled an already-selected familiar turned it off and the read-back aborted, which could leave the horn empty after restore. Removals and additions are now a membership delta against the live selection; Apply still runs when order alone is wrong.
- **When the upcoming fight is not yet identified and the horn already has familiars, Auto-fill leaves those picks alone** instead of replacing them with coverage. Focus on the stage list often settles a moment later and re-arms an opponent-fitted pass; replacing first was the path that emptied late-run horns.
### Notes
- Offline harness adds the overlapping late-run rewrite shapes and the leave-standing re-arm contrast. Production channel unchanged.

## v1.0.4.225 (2026-09-20) [testing]
### Added
- **Crucible Auto-fill now writes the ten-familiar run roster at the Bentbranch Meadows entry menu.** When opening the roster menu at Bentbranch Meadows, Auto-fill evaluates candidate familiars unlocked in the monster notebook, selects ten picks maximizing elemental and status coverage across the board's encounters, and synchronizes the run roster via notebook toggles.
- **Roster synchronization verifies selection changes before committing.** Desired additions and removals are applied sequentially with snapshot and restore guards. The pass disarms upon confirming the updated roster count.
### Notes
- Battlehorn three-slot auto-fill inside Crucible duties remains unchanged. Offline harness verifies ten-slot coverage selection and roster delta planning. Production channel unchanged.

## v1.0.4.224 (2026-09-20) [testing]
### Fixed
- **Battlehorn Auto-fill no longer treats a brief three-slot read on the Bentbranch roster menu as a Battlehorn screen.** Opening that menu can briefly show a short list that looks like horn positions; the previous testing build followed that read and tried a horn toggle, which the roster surface ignored and the read-back aborted without changing anything. The pass now recognizes the Bentbranch roster surface first (familiar party open without the three-slot ActivePet UI) and waits for the ten-familiar list to settle instead of writing.
### Notes
- Offline harness reproduces the transient three-value read on the roster surface and requires the roster basis. The ten-familiar roster is still never rewritten â€” the add click path remains uncaptured. Production channel unchanged.

## v1.0.4.223 (2026-09-20) [testing]
### Added
- **The read-only `PSP|` click probe now also watches the monster-notebook agent.** Adding a familiar to the ten-familiar run roster happens on the monster notebook screen, and those clicks never pass through the familiar-party agent the probe already covered, so a manual roster add was invisible to the log. Both agents' interface-event entries are now hooked, and every probe line names the agent it came from (`ag=pp` familiar party, `ag=nb` monster notebook).
### Changed
- Probe lines are emitted only for events actually delivered to one of the two watched agents, so shared interface plumbing can never be misattributed to a familiar screen.
### Notes
- The Auto-fill write path, abort/restore guard and defaults are unchanged from the previous testing build. The ten-familiar roster menu is still never written.

## v1.0.4.222 (2026-09-20) [testing]
### Fixed
- **Battlehorn Auto-fill now sends the list position the screen expects, not the familiar's id.** Manual clicks on that screen toggle by index into the run roster; the previous testing build sent the familiar row and never landed. Decision lines record both the familiar and the index sent for it. Read-back compares the same horn-index field the write targeted.
- **A failed pass no longer leaves the Battlehorn worse than it found it.** The pass snapshots the horn selection before the first toggle and restores it (or stops arming for the rest of that screen) when read-back aborts.
- **Battle identity prefers the focused stage entry** when the board graph lists more than one fight, so ranking can name the opponent instead of always falling back to coverage. Coverage picks still label themselves as battle-unidentified when no focus is readable.
### Changed
- Option description names both surfaces (Bentbranch Meadows NPC roster menu and in-run battlehorn) and states that the ten-familiar Bentbranch roster is not rewritten by this pass â€” only horn-index screens are written.
### Notes
- Auto-fill remains off by default and never starts the fight. Offline harness adds horn-index basis, party-index resolve, and abort-restore equality checks.

## v1.0.4.221 (2026-09-20) [testing]
### Fixed
- **Crucible Auto-fill Battlehorn slots now runs at Bentbranch Meadows as well as inside a board.** The pass no longer requires a Crucible territory. It arms when a familiar-selection screen is open (`XBMActivePet` or `XBMPetParty`) and the run roster is readable; territory is logged and never decisive.
- **Observers follow the addons, not the territory.** The `XB|` screen collector and the read-only pet-party click probe record outside board territories too, so a pre-entry visit is visible in the log instead of silent.
### Changed
- **Each pick states the opponent reason it was taken for.** Decision lines carry the weakness, unanswered interrupt / dispel / cleanse, crowd control, or combat recommendation behind the familiar; the option description matches. HP is only a tie-breaker that demotes a hurt familiar.
- When the upcoming battle cannot be identified (typical at Bentbranch), ranking uses coverage across that board's battles and labels every pick as coverage so it is never presented as a targeted fight pick.
### Notes
- Auto-fill remains off by default and never starts the fight. Offline harness adds pre-entry / surface re-arm cases and coverage ranking checks.

## v1.0.4.220 (2026-09-19) [testing]
### Fixed
- **Crucible Auto-fill Battlehorn slots now runs while the familiar party screen is open.** The pass no longer waits on a stage-mode value that never appears during assignment. It keys off Crucible territory, a non-empty run roster, and the `XBMActivePet` screen being visible; stage mode stays in the log only.
- **Every decision path emits a line.** Option-off, battle unidentified, no assign route, already-correct, read-back mismatch, and success each log once per formation phase. A phase line records stage mode, both screen-open candidates, roster and horn counts, option state, and whether the pass is armed, so a quiet run still says which condition refused.
### Changed
- **Horn assignment tries the observed pet-party event toggle first**, and keeps the signature-scanned TogglePet / ApplyPetSelection route as a fallback. Telemetry records which route made the calls and whether signatures resolved. Apply runs only when toggles alone leave the horns mismatched. Still never starts the fight.
### Notes
- Offline harness adds formation re-arm cases (screen open, same-battle latch, battle change, reopen, abort-until-close). Auto-fill remains off by default.

## v1.0.4.219 (2026-09-19) [testing]
### Fixed
- **The read-only `PSP|` pet-party log now records what it was built to record.** It was attached to the wrong function on the familiar party screen's agent â€” the teardown entry rather than the interface-event entry â€” so no event from that screen could ever reach it. The entry is now looked up by name from the client structure definitions instead of by a fixed slot number, and both interface-event entries are covered, so a manual Battlehorn assignment is logged again.
### Changed
- **Crucible pet-selection telemetry records the familiar party screen's stage value.** One line per change of that value, carrying the run-roster and Battlehorn slot counts read at that moment, so a screen the Auto-fill pass never opened on is visible in the log rather than silent.
### Notes
- Auto-fill Battlehorn slots is unchanged: still off by default, still one assignment pass per formation phase, still never starts the fight. Offline harness unchanged at 871 checks.

## v1.0.4.218 (2026-09-19) [testing]
### Added
- **Crucible pet-selection Auto-fill Battlehorn slots** (off by default). On the familiar party screen, once at run start and again before each fight, fills empty or mismatched Battlehorn slots with the best-fit familiars from the run roster (HP-aware ranking). Never starts the fight; if an assignment write cannot be confirmed, the pass stops and leaves the screen alone.
- Read-only `PSP|` probe logs pet-party UI events while in a Crucible territory so a manual click still pins the assign call even with Auto-fill off.
### Changed
- **Crucible Guard/Challenge default is On** (was Shadow). A config that already stored a value keeps it; only a never-set config picks up the new default.
### Notes
- Offline harness: 867 baseline PickSlots checks plus PlanHornChanges / HpPercentByRow cases. Residual assumption: horn writes use the unmerged ClientStructs pet-party TogglePet / ApplyPetSelection route with SelectedPetIds read-back abort.

## v1.0.4.217 (2026-09-18) [testing]
### Fixed
- **Crucible familiar HP memory no longer forgets a hurt familiar after Parting Blow or a horn-swap.** The familiar party screen briefly reports full HP for a familiar that just left combat while it is still hurt. That lag used to overwrite the live HP the plugin had just recorded, so the remembered value jumped to 100 until the party screen caught up. Party readings that raise a remembered low familiar all the way to full are ignored for 90 seconds after that leave; lower readings, partial heals, and camp restores after the grace window still apply.
### Notes
- Offline harness: 858 checks (+4 for the party-HP lag filter). TelemetryHarness OK. Graded from the first First Board run's `CR|` / `XP|` lines.

## v1.0.4.216 (2026-09-17) [testing]
### Removed
- **Smart Movement, Auto Positionals and the movement ability safety gate are removed.** The whole in-plugin movement system is gone: the telegraph-dodging mover and its planner, the melee auto-positional mover, the gap-closer landing gate, the "Gluttony Smart Movement" server-bar icon, the `/gluttony mvtel` command, the movement telemetry, and the vnavmesh and BossMod Reborn hint subscriptions that only they used. The corresponding settings are gone from the Auto-Rotation tab; saved values are ignored. Gap-closers (Shield Charge, Intervene, Onslaught, Corps-a-corps, Phantom Kick) fire on their previous conditions alone, and a cast simply waits until the character stops moving, as before the movement work. Movement is left to the player or to a dedicated movement plugin.

## v1.0.4.215 (2026-09-17) [testing]
### Fixed
- **Updating the plugin no longer requires a game restart.** When an update loaded while a character was logged in, the auto-rotation controller's static raidwide-mitigation list registered its retargets before the retarget registry existed, threw once, and that single failure was cached by the runtime: every auto-rotation tick from then on failed ("Pls no crash game ty" in the log, more than 30,000 lines in three minutes) until the game was restarted. A fresh game start never hit it because the list was first touched after login. The list is now built on first use, the retarget registry is created before anything else in the plugin, and a retarget requested before the registry exists returns the action unchanged instead of throwing.

## v1.0.4.214 (2026-09-17) [testing]
### Fixed
- **Room-wide telegraphs no longer send the character to the arena edge.** A rectangle at least 30 yalms long and 30 wide (Abductor's Buffet: 60 by 60 from the edge of the ring, hitting everyone with a knockback) and a cone of 360 degrees are treated as raidwides, like circles of 30 yalms or more already were. Nothing can be dodged by position there; planning around them ran the character up to 28 yalms toward the ring's edge, twice per cast.
- **A resolved telegraph is gone at once.** The one-second linger after a ground telegraph resolved re-ran the escape after the hit had already landed; that is what sent the character to the edge a second time.
- **Short casts keep a usable window.** The "leave this early" cushion is capped at 40% of the remaining cast, so a 0.7 s telegraph is still answered with a real move instead of being treated as already resolved.
- **Unreachable exits are not run.** When the character stands in a telegraph whose nearest exit is farther than it can run before the telegraph resolves (plus 3 yalms), the mover holds, logs `stuck`, and lets the rotation keep casting instead of sprinting toward the edge for nothing. Eight-spoke stars from their own centre and 0.7 s circles at 2 yalms are hits either way.
### Notes
- From the first graded session of 1.0.4.213 (Abductor critical engagement): the 180-degree Wind Blade, the 5..60 Cyclonic Ring, the four Splinter circles and the 15-yalm Skydive were all dodged; Buffet and Hurricane hit all 19 players (undodgeable), and Tendon Ripper's eight spokes leave no gap within 13 yalms of their centre in 0.7 s.
- Offline harness: 114 cases, adding Abductor replays (Wind Blade, Cyclonic Ring, Splinter, Tendon Ripper from a gap and from the centre, Buffet filtered), the capped cushion and the room-wide filters.

## v1.0.4.213 (2026-09-17) [testing]
### Changed
- **Smart Movement rebuilt as a time-aware planner with direct steering.** Every enemy telegraph is now placed on a half-yalm grid together with the moment it resolves, and a path is planned in seconds (Theta* over "time until this cell is lethal", ported from BossMod, BSD-3 attribution. The character can cross a zone that resolves after it has passed, wait out a long cast in place, and always leaves a telegraph a configurable second before its cast bar ends (NPC casts resolve about 0.3 s after the bar; that offset is included).
- **Dodges no longer go through the navigation mesh.** The movement input is steered directly each frame, the way BossMod does it, so a dodge runs at full run speed from the first frame. Re-issuing navmesh moves every quarter second was the cause of the earlier stop-start crawl and of dodges that never moved at all. vnavmesh is only asked to path when the target is more than 24 yalms away, once, and never re-issued while that path runs.
- **The rotation and the mover coordinate casts.** The planner reports how long its path can wait; the rotation will not start a cast longer than that, and an in-flight cast is only cut when finishing it would mean standing in the telegraph past the slidecast window.
- **Escapes prefer where the target can still be attacked.** The attack band and the wanted positional are goals on the same grid, so a frontal cone is answered with a step to the side or rear when one is safe; safety always outranks uptime.
- **Actor-targeted circles land on the actor.** A telegraph cast at a character is anchored to that character's live position instead of the location recorded at cast start.
- Telegraphs resolved on the ground linger one second instead of three.
- Smart Movement stands down while mounted, flying, diving, in a cutscene, while another vnavmesh path or BossMod Reborn's AI is steering, and whenever the player presses a movement key; an optional held modifier key (new setting) suspends it as well.
- New settings under Smart Movement: "Leave telegraphs this early" (seconds before the cast bar ends, default 1.0) and "Suspend steering while holding" (Ctrl/Alt/Shift). "Danger zone buffer" is renamed "Danger zone margin".
- The omen-telegraph layer for cast-bar-less attacks is removed. It had never classified a telegraph, no plugin reads live omens, and across six graded sessions only 32 of 1582 cast-bar-less enemy uses were area attacks. Custom-shape casts (CastType 6) remain undodgeable until measured; a per-action override table now exists for them. The two omen settings are no longer shown.
- Movement telemetry: `MV|` lines now carry the character position, assumed speed, path leeway, seconds the current cell stays safe and planner steps; new `MZ|` lines record every telegraph as it appears and disappears (actor, action, shape, centre, size, resolve time); one `MVH|` header per load lists the decision codes. While any telegraph is live the state re-logs at least once a second.
### Notes
- Offline harness rebuilt for the planner: 102 cases including shape distances, time-aware crossing of two sequential telegraphs, cast coupling, floor-mask walls, and replays of the logged failures (a wall of six 8-yalm circles at melee, a 4..40 donut at 4.16 yalms, four inward 60-degree cones, an actor-anchored circle, a radial exit from a 10-yalm circle, four repeating 5-yalm circles that never touch the character, a 0.7 s cast that cannot be dodged). Every replay ends with the character outside the telegraph at resolution.
- Planning costs under two milliseconds per tick (10 Hz) with sixteen live telegraphs on the build machine; with none live, about half a millisecond.

## v1.0.4.212 (2026-09-17) [testing]
### Fixed
- **A dodge now steps somewhere the target can still be attacked.** Escape points were sampled on rings around the character and the first safe one was taken. Every point on a ring is the same distance away, so the direction was effectively decided by sample order, and nothing asked whether the target was still in reach from there - a frontal cone or line was answered by walking out of range instead of stepping to the flank or the rear. Escape points that keep the target inside the standing band are now preferred, ordered by how close they are to the spot the mover wants to stand on (the current angle around the target, or the wanted positional), and the sweep reaches up to three yalms further to find one. When no such point exists the nearest safe point is still the answer - a telegraph that covers the whole melee band is still left.
- **Standing inside a telegraph is no longer an answer the navigation-mesh check can force.** A candidate escape point rejected only by the mesh probe used to be discarded, and when the probe rejected the whole neighbourhood the character held position inside the live telegraph until it resolved. A donut telegraph whose safe centre was two yalms away was ridden out that way for a full six-second cast. The probe is a preference now: a sweep that finds nothing is retried without it, and the pathfinder - which resolves ground height itself - decides whether a route exists. It never walks off the mesh, so the worst case is the same standstill as before. The probe still wins whenever part of the neighbourhood answers, danger still vetoes every candidate, and the distance ceiling around the target still applies.
### Changed
- Movement telemetry: the no-command holds no longer share one name. `stuck` is the character standing inside a live telegraph with no escape sampled (the one that costs health), `ring` is a standing ring wholly covered by danger, `path` is a direct approach whose corridor crosses a telegraph, and `hold` keeps its meaning of a settled character waiting one out. Each carries its own emit key, so a transition between them is always logged.
### Notes
- Grading rule this buys: an `MV|..|stuck` line is a defect by itself - it names a character standing in danger with nowhere sampled to go - and it can no longer be confused with a safe wait.
- Offline harness runs 244 cases, including a 60-degree frontal cone answered with a flank step that stays in range (with the old sample order replayed alongside it, landing out of range), the bounded extra reach and its limit, the donut telegraph replayed with the mesh probe rejecting everything, and the unchanged dodge, settle-hold, corridor-hold, approach, persistence and arrival coverage.
- Unchanged: instant AoEs that never show a cast bar still depend on the omen-telegraph layer, which has not yet been seen to classify one.

## v1.0.4.211 (2026-09-17) [testing]
### Fixed
- **Smart Movement approaches the target again instead of standing still.** Testing 1.0.4.210 logged 24 approach decisions answered as a hold against 15 that moved, with the target 1 to 17 yalms past the standing band and **no telegraph live on any of them**. The standing point next to the target is checked against the navigation mesh before the approach starts, and that check is made on the character's own ground height; on sloped ground the point beside the target - and every one of the 24 alternatives swept around it - reads as "off the mesh", and a movement engine that treats that as a reason to wait never starts walking. The mesh check is now advisory for an approach: a standing point rejected only by the mesh probe is walked to anyway, and the pathfinder (which resolves ground height itself) decides whether a route exists. The probe is also retried on the target's own ground height before a point is called off-mesh, so the sweep keeps working on slopes.
- Danger is untouched by this: a standing ring covered by a live telegraph still holds position, the dodge still runs first while the character is unsafe, and the corridor hold still refuses to walk a direct line through a live telegraph.
### Notes
- Grading rule this buys: with Movement Telemetry on, a `MV|..|hold` line whose live-zone count is `0` is now a defect by itself - with no telegraph live the mover can only move, settle or stand down.
- Offline harness runs 220 cases: the approach-versus-mesh set (off-mesh ring still moves, the two logged hold distances replayed, a walkable ring variant still preferred, a danger-covered ring still holding, and a sweep proving no no-command hold exists at any approach distance with no zones live) alongside the unchanged dodge, settle-hold, corridor-hold, persistence and arrival coverage.
- The 1.0.4.209 telegraph-geometry work (cast snapshots, omen-derived cone widths and donut holes, helper casters, dodging during a hardcast) has not yet been graded in content with real telegraphs - the graded session had none.

## v1.0.4.210 (2026-09-17) [testing]
### Changed
- **Beastmaster in the Crucible of the Unbroken: familiars are kept alive the way graded runs showed works.** Below 55% HP (setting) a healthier familiar is blown in over the hurt one (1 s horn cast, HP kept, never while moving, not within 8 s of its summon); at half that line Parting Blow (wespe: Final Sting) is the fallback when no horn can land. A Parting Blow at low HP was not enough: the familiar keeps taking hits while it performs the blow.
- **Familiar HP is remembered across the whole run**, since it carries from node to node and only a campsite rest restores it; the familiar party screen's values are used once they match a summoned familiar's live HP. Low familiars are not brought back while Parting Blow is recasting.
- **No Battlehorn out of combat on a board by default** (linked to client crashes; summons are blocked on the board), and **no Parting Blow cycling for damage by default**: a familiar leaves when its HP calls for it. Both have options. The fight's Kinship (interrupt, dispel, cleanse) is borrowed in combat from the familiar that has it.
- **Directional Parry is status 680**; the unnamed 2552 counts only on the First Board bone knight, since later bosses carry it too.
- **Snarl no longer covers hard hits** (the familiar lost about three times what the character saved). Snarl is for a character at 40% or lower when the familiar can carry 15 s of the recent damage and is not a wespe about to Final Sting (at 25% only the familiar's HP matters); Challenge takes the aggro back at 30% familiar HP. Still "Log only" by default.
- **Final Sting**: at 30% target HP (15% with two or more enemies) or in the last 10 s of Physical Vulnerability Up; skipped when the target dies within 3 s anyway or while the wespe is covering; a wespe on a spare horn is blown in over a familiar that has spent its One with Nature when the execute is due.
### Added
- **Beast picks** in the Beastmaster options: per board and battle, the best three captured familiars for the enemies' weakness, star ratings, crowd-control openings and interrupt / dispel / cleanse needs, a board roster, and familiars worth capturing. Usable before reaching a board.
- **Crucible auto-targeting** with Auto-Rotation targeting on: never zu eggs or morphos, enemies in a counter stance or an invulnerable phase last, the adds guides kill on sight first (succubi, wisps, ahriman, zombies, a woken Thanatos, the guardia, the bone bishop before the knight), and pairs that must die together kept within 10% HP.
- **Invulnerable phases are held**: Burning Ward, Invincibility, the ymir and sphinx shells, an enemy covered by the guardia, and the general invulnerability check.
- **Score mode** (the character tanks with Challenge so familiars finish at full HP) and an opt-in **Snarl then Parting Blow tankbuster dodge** keyed to 22 tankbuster casts, timed to when each hit lands.
- The bat's Ultrasonics cleanses the character; the empty-horn warning names the suggested familiars for that battle.
### Notes
- The `CR|` collector line adds `ttd=` (target seconds to death), `in=` (character HP loss per second), `vul=` (vulnerability window left) and `xp=` (familiar party HP verified). With the collector on, the Crucible screens' values are also written once per change as `XB|` / `XP|` lines, to map the board and familiar party screens.
- Offline: the BST harness runs 854 checks, including the rewritten Crucible rule cases and a Crucible simulator (boards 1-3, familiar HP drain, cycling off and on) with no missed familiar save, no horn out of combat, and no familiar knocked out. Not yet verified in game.

## v1.0.4.209 (2026-09-17) [testing]
### Fixed
- **Smart Movement draws danger zones where the game draws the telegraphs.** Zones are now built the way BossMod's auto-hints build them, from the cast's own snapshot:
 - Cones and lines aim along the cast's own rotation. A cone or line the caster targets on itself (most boss and critical-engagement mechanics) used to point due east whatever way the caster faced.
 - Ground circles, donuts, crosses and location rects sit at the cast's recorded target location. A helper casting at a ground point used to have the circle drawn on the helper, often 10-30 yalms from the real puddle, and a telegraph placed under the character no longer follows the character around.
 - Cone width comes from the action's omen (a 60-degree fan is 60 degrees). Every cone used to be modelled 45 degrees wide.
 - Donut holes come from the omen, so standing in the safe centre is no longer treated as danger.
 - Casts by the invisible helper actors that place most boss and critical-engagement telegraphs now count. Only casters with a hostile nameplate counted before, and helpers have no nameplate.
- **A cast no longer keeps the character standing in an AoE.** While the character is inside a live telegraph, or still moving to a dodge destination, the dodge runs even during a hardcast; movement cancels the cast. A cast that starts while the character is safe is left alone.
- **Ranged jobs dodge from their own range.** Dodge destinations were capped at 15 yalms from the target, so a ranged job standing at 20 yalms either could not find an escape or was pulled in toward the target. The cap now covers the job's own range band.
- **Game updates no longer need a game restart.** The Smart Movement server info bar entry was left registered when the plugin unloaded, so the updated version failed to load ("An entry with the same title already exists") until the game was restarted. Every entry is now removed on unload, and an entry that is still held can no longer fail the plugin load.
### Changed
- Movement telemetry: a stand-down with nothing to stop keeps its reason (`cast`, `man`, `bmr`, `ooc`, `nav`) instead of logging as `hold`, and a change in the live zone count re-emits the line (still at most once per second).
### Notes
- The update from 1.0.4.208 or earlier, taken while logged in, still leaves the older version's Smart Movement icon in the server info bar until the next game restart (the older version is the one that fails to remove it). The plugin itself loads. That leftover icon belongs to the unloaded version, so leave it unclicked; toggle Smart Movement from the plugin window until the restart.

## v1.0.4.208 (2026-09-17) [testing]
### Fixed
- **Smart Movement now dodges ground telegraphs targeted at the character.** Testing 1.0.4.206 logged engage and hold decisions beside a live zone count without ever issuing a dodge: enemy ground circles, donuts, crosses and location rects aimed at the character were discarded before their shape was considered, on the theory that a marker tracking the character cannot be outrun. Zones are re-derived every tick from live positions, so each tick escapes the current placement, and moving away before the snapshot is how these telegraphs are avoided. Target-anchored casts aimed at the character now build zones like any other, and the resolved ground field keeps lingering as danger after the cast ends.
### Notes
- Offline harness coverage for the own-targeted shapes (zone builds at the character's feet, dodge fires with a safe destination, a re-anchored follow tick dodges again, standing clear stays quiet) alongside the unchanged settle-hold, corridor-hold, persistence, and arrival coverage.
- In-game grading with Smart Movement ON + Movement Telemetry ON: the same content. Expect `ddg` when standing in a telegraph, including one aimed at the character, and `hold` (never `stl`) while the zone count stays above zero.

## v1.0.4.207 (2026-09-17) [testing]
### Added
- **Beastmaster: Crucible of the Unbroken rules.** On a Crucible board (detected from the territory; the enemies of all five boards are matched by id from the game's own enemy-panel data), the rotation:
 - sends a familiar away with Parting Blow (wespe with Final Sting) at 15% HP or lower, before it is knocked out, and does not bring a familiar last seen that low back out while Parting Blow is recasting;
 - skips the normal Parting Blow exit once every enemy is below 10%, because a Parting Blow as a round ends can block summoning in the next round;
 - borrows the Kinship the fight's enemy panel calls for before the pull (Soul Crush for an interruptible cast, Quelling Wave for a dispellable buff unless a vulture is on a horn, Scouring Ash for a cleansable debuff), then swaps to another horn;
 - dispels enemy buffs with the vulture's Bloodcurdling Caw or Quelling Wave, and cleanses debuffs with Scouring Ash;
 - stops attacking an enemy in Paralyzing Spikes or Needles Out (Ice Spikes and Blaze Spikes are dispelled when a dispel is available), never attacks zu eggs or morphos, and keeps Parting Blow, area Tempered Releases, Trick, Seedsower and Shield Charge away from them;
 - holds wespe's Final Sting as an execute (target at 40% or lower, 20% with two or more enemies) and brings wespe out after the other horns;
 - allows knockback and draw-in Tempered Releases.
- **Snarl and Challenge decisions, logged only by default.** Snarl on Directional Parry, on single-target hits listed on the enemy panel, or when the character is low; Challenge when the parry drops or the familiar is low. "Log only" records the choice in the Beastmaster collector without pressing it; "Use" presses it.
- **Crucible options for the Simple and Advanced Beastmaster presets:** Crucible rules on/off, pet-save HP, Final Sting HP, Snarl / Challenge (Off / Log only / Use), knockback and draw-in releases, and a warning when a battle's enemies are present with no beasts assigned to the Battlehorns. A status line names the board, the battle, and what its enemy panel calls for.
### Notes
- With the Beastmaster collector on, a `CR|` line is written while on a Crucible board: board, battle, panel needs, enemy count and HP, target cast, observed statuses, character and familiar HP, the decision, and the logged-only Snarl / Challenge.
- Outside the Crucible every decision is unchanged. The offline BST harness now runs 761 checks: the existing 661, Crucible data integrity, every Crucible rule including the logged-only modes, and a Crucible simulator on boards 1-3 with familiar HP drain (no missed pet-save, no Parting Blow as a round ends, no familiar knocked out below the stress drain rate).
- Not yet verified in game: the first real run is the First Board of the Unbroken.

## v1.0.4.206 (2026-09-17) [testing]
### Fixed
- **Smart Movement no longer walks through live telegraphs to reach the target.** Grading 1.0.4.205 logged an engage Move committed while 8 zones were live: the engage destination was zone-checked, but the path was not, so the character walked the straight corridor through live danger. While any zone is live and the straight corridor of a direct approach crosses one, the mover now holds position (no command, dodge memory kept) until the zones resolve; the dodge still fires first whenever the character is unsafe, a ring-swept sidestep around a covered destination still moves, and engaging with no zones live is unchanged.
- **Movement telemetry now tells holds apart from stops.** The no-command hold logged as `stl`, identical to a stand-down Stop, so a hold while zones stayed live was indistinguishable from the defect in the log. Holds now log as `MV|..|hold`, with their own emit-gate key so hold/stop transitions always print.
- **A commanded move that never reaches navigation is now visible.** When a `ddg`/`eng` decision is skipped (pathfinding still busy) or the nav call throws, the decision still logged as if the character were moving. Those skips now log a throttled `MVX|skip=busy|...` / `MVX|skip=throw|...` marker while Movement Telemetry is on.
### Notes
- Offline harness now runs 177 cases: engage corridor hold (direct-path holds with memory kept, ring sidestep still moves, off-corridor moves, no-zones moves, unsafe-dodges-first, hold-key distinctness) alongside the unchanged settle-hold, persistence, and arrival coverage.
- In-game grading with Smart Movement ON + Movement Telemetry ON: the same heavy-AoE content. Expect `ddg` to a held dest, `hold` (never `stl`) while the zone count stays above zero, and no `eng` toward the target through live zones.

## v1.0.4.205 (2026-09-17) [testing]
### Fixed
- **Smart Movement no longer stops mid-dodge while telegraphs are still live.** Grading 1.0.4.204 showed a repeating `ddg` -> `stl` -> `ddg` -> `stl` cycle with a new destination on almost every dodge while up to a dozen zones stayed live: a one-tick safe flicker (zone churn in a saturated arena) fell through to engage/settle, whose stand-down cleared the dodge memory and cancelled pathing, so the character stuttered instead of escaping. While any zone is live, the settle answer is now a hold (no command, dodge memory kept) instead of a stop; the stand-down returns once no zones are live. Move-to-target is unchanged: engaging toward the target while zones burn elsewhere still issues the move.
### Notes
- Offline harness now runs 169 cases: settle-holds-while-live (hold keeps dodge memory, empty-zones stop negative control, no-target hold, engage-still-moves, incident replay) alongside the unchanged flicker-persistence and arrival coverage.
- In-game grading with Smart Movement ON + Movement Telemetry ON: the same heavy-AoE content. Expect one `ddg` holding to the same dest until arrival, then quiet - never `ddg` followed by `stl` while the zone count stays above zero.

## v1.0.4.204 (2026-09-16) [testing]
### Fixed
- **Beastmaster no longer sacrifices a familiar right after summoning it, and always brings the next one out.** Two root causes were proven from play logs. Wespe's Tempered Release is Final Sting, which makes the familiar retreat, and the rotation fired Tempered Release the moment any familiar arrived. The next Battlehorn was then picked from the Borrow-latched gauge slot (always slot 1 below level 22) while slot 1 sat in its roughly 90-second in-combat lockout, so no familiar came back.
### Changed
- **Beastmaster rotation rebuilt from game data and live logs, correct at every level from 1 to 50 and under level sync.** One with Nature is spent once per summon: Tempered Release, or Borrow from level 22 for familiars whose release sleeps or displaces enemies. A familiar stays out at least 10 seconds and only retreats (Parting Blow, or wespe's Final Sting) when another assigned Battlehorn is ready, so a familiar is always out. Trick and the axes pair into intentional combos, the axe waits for the familiar's Heart, and Wavering Heart is respected. Rally fires at 3 Mastered Instinct and Rallying Cheer with banked Natural Instinct; at level 50 the finisher lands as Universality. Lingering Vantage is never waited for below level 44. Axes are offered only when the GCD is ready, so auto-rotation sends them.
- **Every familiar is known by name and effect.** A 50-beast table from the 7.56 game sheets (Trick affinity, Tempered Release effect) plus the per-horn assignment the game exposes; empty or locked horns are skipped.
- **New Beastmaster Advanced options:** minimum familiar stay, cycling into no familiar (off), wespe's Final Sting as its exit, knockback / draw-in and sleep releases (off), Borrow while Tempered Release recasts (levels 22-29), summon when a hostile target is selected, refresh One with Nature between pulls, per-Beast Mode toggles, Shield Charge, and Rally / Rallying Cheer. The AoE presets now replace Axeblade Bite, and an AoE Advanced preset was added.
### Notes
- Retired options: hold Parting Blow for Lingering Vantage (stalled below level 44), fixed Battlehorn slot (stalled during the slot's lockout), and the old familiar mitigation toggle (replaced by the per-Beast Mode toggles).
- BT| telemetry adds `sl=` (beasts assigned to horns 1.2.3) and `lv=` (synced level), and `fd=` lists every declined step.
- The offline BST harness was rewritten as unit cases plus a familiar-lifecycle simulator running 300-second fights at every level with six loadouts: 661 checks, zero violations (never petless, no release before the minimum stay, no unlearned action, no double summon, no stall).

## v1.0.4.203 (2026-09-16) [testing]
### Fixed
- **Smart Movement no longer moves to a target while the player is out of combat.** Live-test grading of 1.0.4.202: out-of-combat automovement toward the target is not acceptable. The v1.0.4.200 pre-combat hostile-engage rule is reverted - approaching a target now requires combat again. The out-of-combat stand-down keeps its own visible `ooc` telemetry reason (not filtered as toggle-off), so approach attempts stay gradeable from the log. Dodge stays combat-gated; nothing else changed.
- In-game grading with Smart Movement ON: stand idle targeting a hostile out of combat vs. entering combat. Expect NO movement (`MV|..|ooc` stand-down lines only) before combat, and normal engage/dodge behavior as soon as combat starts.

## v1.0.4.202 (2026-09-16) [testing]
### Fixed
- **Smart Movement dodges are no longer abandoned after one tick.** Telemetry from grading 1.0.4.201 (RDM in Occult Crescent) showed exactly one `ddg` decision followed one tick later by a settle stand-down (`stl`) while a zone was still live: a brief zone blip (cast end / VFX flicker) dropped the player out of the "unsafe" set mid-dodge, ENGAGE/SETTLE answered, its hysteresis reset killed vnav pathing, and the character never escaped. A dodge is now persistent: while in flight its held destination is kept (still safe and on-mesh) until the player arrives within the settle deadband or the destination itself becomes unsafe. Combat end still stands down immediately, and a destination freshly covered by a new zone resamples.
### Notes
- Offline harness now runs 160 cases: the flicker-to-settle regression (`ddg` then `stl` with zones live), persistence across the blip, arrival ending the dodge, combat-end stand-down, and covered-destination resampling.
- In-game grading with Smart Movement ON + Movement Telemetry ON: the Occult Crescent dodge grading (melee move-to-target already confirmed in game on 1.0.4.201). Expect a `ddg` that keeps streaming to the same dest until arrival, then `stl`/`eng`.
## v1.0.4.201 (2026-09-15) [testing]
### Fixed
- **Smart Movement on melee now walks all the way into striking distance instead of stopping short.** Testing 1.0.4.200 got melee moving (pre-combat hostile engage) but live testing still graded it broken: motion starts, then stops outside melee range (Shirogane NIN on the dummy). Three short-band numbers each exceeded the 3-yalm band: the settle tolerance (2.0, or 1.0 with a positional wanted) declared "in range" up to 5 yalms edge-to-edge, the ideal standing point sat half a yalm outside the band edge, and the 1.0-yalm Commit deadband cancelled the final approach and stranded the character there. Short bands (melee/tank 3, SGE 5) now settle within half a yalm of the edge, stand ON the edge, and close in to half a yalm; ranged bands are byte-identical.
### Notes
- Offline harness now runs 154 cases: melee still engages from 4 yalms edge (positional or not), settles at 3.4, closes in on a sub-yalm final approach, and the ranged settle/min-move negative controls proving the old behavior is unchanged there.
- In-game grading with Smart Movement ON: melee move-to-target first (walk into striking distance on the Shirogane dummy, `MV|..|eng` settling to `stl` near zero edge-past), then the Occult Crescent dodge grading.

## v1.0.4.200 (2026-09-15) [testing]
### Fixed
- **Smart Movement on melee now walks into range before combat instead of standing down invisibly.** The whole mover, engage included, was gated on the in-combat flag with the toggle-off reason, which telemetry filters: targeting a hostile out of combat produced zero motion and zero log lines, which graded as "Automove does not move me to the target" (Shirogane NIN report on 1.0.4.198). The mover now engages hostile targets out of combat so melee can walk into range to pull; anything else out of combat (no target, friendly target) stands down with its own visible `ooc` reason instead of hiding behind toggle-off, and dodging stays combat-gated.
### Notes
- Offline harness now runs 149 cases: pre-combat hostile engage, friendly and no-target ooc standdown with the reason mapping, no out-of-combat dodge, and the ooc telemetry code.
- In-game grading with Smart Movement ON: target a hostile out of combat and expect the character to walk into attack range (melee first), `MV|..|ooc` lines when holding with no hostile target, then the Occult Crescent dodge grading.


## v1.0.4.199 (2026-09-15) [testing]
### Fixed
- **Beastmaster familiar loop no longer sacrifices the pet before it acts.** Below 100 familiar TP with the hold-for-Vantage toggle off, Parting Blow was offered even when Trick had never fired this summon: a fresh familiar (0 TP, still building through auto-attacks) was retreated instantly, spending Borrow and Tempered Release for nothing while burning the Battlehorn slot into its recast, which read in game as an instant sacrifice followed by no resummon (Sept-14 in-game report). Parting Blow is now held until Trick has fired once per summon, at every level bracket and under either toggle; the hold reports `partingblow:waiting-pet-action` on the BT| decline tap. The normal Trick-then-retreat cycle is unchanged.
### Notes
- Offline BST rotation harness extended from 114 to 121 cases: the premature-sacrifice regression (pre-act hold at any level and toggle, decline taxonomy, pet-acts-then-retreat cycle) plus the candidate sweep widened to 1280 input combinations.


## v1.0.4.198 (2026-09-15) [testing]
### Fixed
- **Smart Movement with the toggle ON no longer goes silently blind when the navigation layer is not ready.** A dead nav layer (vnavmesh not ready for the zone, or a failing nav call killing the mover tick before it could report) used to look exactly like the toggle being OFF: no dodge attempts and no telemetry at all. A nav-not-ready standdown now logs its own visible `MV|..|nav` line instead of being filtered as toggle-off, so the mover state can actually be graded from the log.
- **The omen and danger-awareness instruments now reach the log.** Every `MVD|`/`MVU|` omen tap, the `MVS|omen` silence marker and mover tick failures were written with a debug call that never reaches the log file in normal builds, so the whole danger-detection layer was unobservable by construction. They now log at information level behind the existing "Movement Telemetry" setting with the same throttles (once per telegraph, 30-second silence marker, 60-second tick-failure cap).
- **A failing navigation call no longer kills the mover tick silently.** The move command is now guarded so a nav failure is absorbed and re-evaluated on the next tick instead of aborting the tick before the mover could emit its decision.
### Notes
- No dodge behavior change by itself: same zones, same sampler, same gates. What changes is observability plus the fail-open guard. In-game grading with Smart Movement ON in the same content: expect `MVD|`/`MVU|` lines settling the omen feed, `MV|..|nav` lines if the nav layer is dead, and dodge attempts on telegraphs.
- Offline harness now runs 143 cases, including nav-not-ready reason mapping and the toggle-off negative control proving toggle-off still emits nothing.

## v1.0.4.197 (2026-09-12) [testing]
### Fixed
- **Fixed the hard game crash introduced by v1.0.4.196** (the game closing outright with no error window). The mover was re-issuing the vnavmesh move command every 250 ms tick even while vnavmesh was still computing the previous path, and the mesh walkability checks added in v1.0.4.196 could hit the navigation mesh at the same moment vnavmesh's own background path search was using it - two native mesh readers racing, which kills the process without any plugin error. The mover now issues no nav commands and no mesh probes while a path search is running, does not re-prime a move that is already running toward essentially the same spot, and answers each walkability probe at most once per ground cell per tick instead of hundreds of times.
- **Smart Movement no longer twitches when several overlapping AoEs force repeated dodging.** While a dodge is already committed, its destination is kept as long as it stays outside every live danger zone and on walkable ground; the sampler's "nearest safe point" wobbles a yalm or two between ticks when zones overlap, and every wobble used to re-aim the dodge and hand the pathfinder a fresh destination. A fresh dodge - the moment danger is first detected, or when the held destination stops being safe - still commits immediately.
### Added
- **Smart Movement has its own one-click server-bar toggle, independent of auto-rotation.** A new "Gluttony Smart Movement" entry appears next to the existing auto-rotation icon in the server info bar (and in Umbra, which shows these entries natively): one click turns Smart Movement off when it acts up, another click turns it back on. The auto-rotation sword icon and the opener icon are unchanged. The entry can be hidden per-plugin in Umbra or under `/xlsettings` -> Server Info Bar.
### Changed
- Telemetry (testing): the `MVD|`/`MVU|` omen debug lines now follow the existing "Movement Telemetry" setting instead of a separate hidden debug flag, so the diagnostic taps run whenever movement telemetry is on. A new `MVS|omen` marker line prints at most every 30 seconds while in combat with the omen layer enabled but zero hostile ground effects seen - separating "the instant-AoE detection layer is dead" from "no instant AoEs this fight", which live telemetry could not (the ovz field read 0 on every movement line ever logged).
### Notes
- Offline harness extended from 137 to 140 cases: dodge-destination continuity (a held dodge destination is kept while still safe, released the moment a new zone covers it).

## v1.0.4.196 (2026-09-12) [testing]
### Added
- **Smart Movement dodge and engage destinations are now filtered through the real navmesh, not just distance from the target.** The old arena-bounds check was a straight-line "within 15 yalms of the target" heuristic (v1.0.4.193), which accepts a point that is the right distance away but sits off the walkable floor - a doorway, a wall corner, a pit. Every sampled dodge ring and the melee/ranged positional ring now also asks vnavmesh whether the candidate point is actually on the mesh; a point that fails is skipped the same way a point inside a danger zone already is. The distance clamp stays as an independent backstop (a walkable corridor can still lead well outside the intended encounter). With vnavmesh absent or not ready the check is skipped entirely and behavior is byte-identical to v1.0.4.195 - Smart Movement remains fully independent of any third-party plugin.
### Notes
- Offline harness extended from 129 to 137 cases: dodge and engage destinations respecting a simulated mesh boundary, a negative control proving the same scene is unconstrained by that boundary when no mesh predicate is supplied, `FindSafePoint`/`FindSafeRingPoint` unit cases for a fully-blocked mesh (hold, never fabricate a landing spot) and a partially-blocked one (still finds a point), and a case proving the pre-existing distance clamp still applies even when the mesh predicate allows everything.
- Gap 1 of the 5-gap BMR feature-parity program: true arena-geometry bounds via vnavmesh mesh walkability, corroboration-only design (no BMR dependency). Gaps 2-5 (gaze/facing, donut inner radius from telemetry, BMR oracle corroboration) remain.
## v1.0.4.195 (2026-09-12) [testing]
### Added
- **Smart Movement: instant enemy AoEs with no cast bar are now dodged too - omen ground telegraphs become danger zones.** Cast-bar reading misses every instant attack; the ground omen graphic the game spawns for them is their only telegraph. Every live omen VFX cast by a hostile enemy is now decoded from its omen path fragment the same way BossMod does ("fan" fragments carry their full cone angle) and becomes a conservative danger zone - unknown sizes degrade to generous circles and donuts, so the failure direction is over-dodging. A zone lives exactly as long as its telegraph graphic: the danger ends when the game destroys the VFX. No new game hooks - ECommons' VfxManager already tracks every live VFX since plugin start; detection only reads that list.
- **Movement telemetry (MV|) lines gain a ninth field: the count of live omen-derived zones** (ovz), so dodge decisions can be graded against what the omen layer actually saw.
- New "Omen debug log" setting (off by default): MVD| lines record every decoded omen telegraph (path, shape, caster, age, aim) and MVU| lines record hostile VFX that did not classify as omens - the live check on detection coverage.
### Notes
- Offline harness extended from 96 to 129 cases: omen path classification (fan/donut/line/sircle fragments and the three-digit cone-angle parse), conservative zone building per shape, the caster-facing convention for cone aim, the symmetric rect anchor that survives a 180-degree rotation error, quaternion near-identity rejection, the omen age window, and end-to-end dodges from omen zones with a far-zone negative control.
## v1.0.4.194 (2026-09-12) [testing]
### Added
- **Movement-ability safety gate (Auto-Rotation, on by default): auto-fired gap-closers and dashes now pass one shared safety check before they may fire** - never during Smart Movement's dodge (the dodge destination is safety-chosen and a dash would override it), never while another dash is executing, and never with the ability's landing point inside a live danger zone plus the configured buffer. Covers Beastmaster Shield Charge (both the gap-closer and the overcharge arms, previously unguarded), Warrior Onslaught, Paladin Intervene, Red Mage Corps-a-corps (both the melee-combo gap-closer and the in-range damage weave), and Occult Crescent Phantom Kick. The landing point is computed as the target's melee ring, not the target's centre, since gap-closers stop at melee range. The dodge and zone checks read Smart Movement's state and apply when it is enabled; the mid-dash check always applies. The gate abstains only - it never stands the rotation down. Toggle: "Movement ability safety gate" in the Auto-Rotation tab.
- **Timed casts are no longer held during the slidecast window.** The global cast gate (a timed cast may start only while standing still) predates Smart Movement and idled the rotation through the last 0.5 s of every cast - exactly when the character is supposed to be moving. While the cast already in progress has 0.5 s or less remaining, movement no longer blocks the queue. The client still refuses a cast start on ground that is physically moving when the action executes, the same failure mode as any cast pressed while running.
### Fixed
- Beastmaster trait table: Enhanced Shield Charge is learned at level 36, not 30. Comment-only correction; no rotation behavior change.
### Notes
- Offline harness extended from 89 to 96 cases: the movement-gate contract (all-clear, dodge-hold, mid-dash hold, landing-inside-zone refusal with real derived-zone geometry, buffer margin, and the gate-disabled pass-through that proves stock behavior is identical when the gate is off).

## v1.0.4.193 (2026-09-12) [testing]
### Fixed
- **Smart Movement: a ranged caster standing inside attack range could be walked backwards out of melee range in the middle of the melee combo.** The "in range" test demanded the character stand at least half the ring radius away from the target, so a 20-yalm-range caster at melee distance failed it and the mover backed the character away to widen the gap. The range check now only cares about being too far; being closer than the band is always acceptable and the mover never steps away on its own.
- **Smart Movement: a dodge could send the character far outside the boss arena.** The escape sampler searched a 24-yalm ring in every direction for safety and took the first safe point, however far from the fight that was. Candidate destinations are now rejected when they would land farther than 15 yalms from the engaged target, so escapes stay in the arena neighbourhood, and when no in-bounds safe point exists the mover holds position instead of wandering off.
- **Smart Movement: ground danger stopped mattering the instant the enemy cast bar ended.** Telegraphs anchored to the ground (circles, donuts, crosses and ground lines) leave a damaging field after the cast resolves; the mover used to forget them at resolution and could stand the character in the field. Resolved ground zones now linger as danger for 3 seconds, tracked per caster, so the character keeps avoiding them while they persist.
### Notes
- Offline harness extended from 82 to 89 cases: never-back-away band regressions (ranged job at melee distance and melee job inside the band both settle), the arena-clamp rejection with an unclamped negative control, and the lingering-zone lifecycle (active/remaining, sweep, clear).

## v1.0.4.192 (2026-09-12) [testing]
### Fixed
- **Smart Movement: danger avoidance never triggered while playing solo, because every enemy cast aimed at the character was discarded as "undodgeable" before its shape was ever considered.** That rule genuinely applies to attacks anchored to the target's own feet - a ground circle drawn under the character follows the character and cannot be outrun - but it was being applied to every cast shape, including point-blank circles, cones, lines and charges anchored to the caster, which can always be walked out of no matter who they are aimed at. Solo, nearly every enemy telegraph targets the character, so the live danger-zone list stayed empty and the mover never had anything to dodge. The skip now applies only to the four genuinely target-anchored shapes; caster-anchored telegraphs aimed at the character are dodged like any other.
- **Smart Movement: changing auto-rotation targets quickly could leave the character steering toward the previous target for up to a second.** The destination-hold check compared each new destination against the held one and then discarded the result - both outcomes returned the held destination, so a materially different destination (a new target across the battlefield) waited out the hold. A new destination more than a yalm from the held one is now adopted immediately; small fluctuations are still smoothed away.
### Notes
- Offline harness extended from 70 to 82 cases: solo regression cases for every caster-anchored cast shape aimed at the character (each failed on the previous build), a solo end-to-end dodge case, and a quick-retarget hysteresis case.


## v1.0.4.191 (2026-09-12) [testing]
### Added
- **Smart Movement: an optional in-house movement AI** (Auto-Rotation settings, off by default). When enabled, Gluttony Combo moves the character to attack range of the current auto-rotation target - even when that target differs from the hard target, which stays fully under the player's control - walks out of telegraphed enemy danger zones derived live from enemy cast data, and handles melee positionals (rear/flank) as part of the same mover. Movement pauses instantly on manual input (keyboard or gamepad), holds while casting except during the final slidecast window, and pauses while BossMod Reborn's AI is actively steering; it does not stand down merely because BossMod is installed, and works with BossMod entirely absent. Requires vnavmesh; non-tank roles only.
- **Danger zone buffer slider (0-3 yalms)** under Smart Movement: movement decisions keep the configured margin from live danger zones.
- **Movement telemetry, off by default**: one `MV|` decision line per movement-decision change in the plugin log, for offline grading; toggled with `/gluttony mvtel` or the checkbox under Smart Movement.
### Notes
- Smart Movement intentionally replaces Auto Positionals while enabled (the checkbox stands down to avoid double-steering); positional handling is skipped while True North is active or when the target is facing the player. Verified by a new offline harness, (70 cases: engage/dodge/positional/coexistence/anti-jitter/telemetry).


## v1.0.4.190 (2026-09-11) [testing]

### Fixed

- **Beastmaster's familiar loop could stall for the rest of a summon: with the familiar's TP sitting at maximum, one offered-but-unusable step silently killed every familiar decision until the familiar despawned without spending it.** The loop derives "already used this summon" from how long ago Battlehorn, Borrow and Tempered Release were last pressed. Those timestamps age out of the game's action history roughly half a minute into a summon while the familiar stays out, so the loop forgot it had already cast Tempered Release and offered it again; the game refuses Tempered Release without the One with Nature buff (which vanishes seconds after casting it), and one refused step used to end the whole familiar decision for that tick - every tick, until the familiar despawned with a full TP bar. Two fixes, working together: the loop now works down an ordered candidate list (Battlehorn, Borrow, Tempered Release, Trick, Parting Blow) and falls through to the next step whenever the game refuses one, and Borrow/Tempered Release are only offered while One with Nature is actually up, read from the player's status list rather than inferred from recast timers. The loop can now no longer be pinned by an uncastable step regardless of why the game refuses it.
- **Beastmaster's familiar loop could keep treating a dead or despawned familiar as still summoned, and a summon still being cast as not happening.** "Is a familiar out" was read purely from the Battlehorn slot byte in the job gauge; that byte can stay non-zero after the familiar dies, pinning the loop to steps only a live familiar can take. It now also requires an actual pet buddy object (the same check Summoner and Scholar use), and the gap where the summon cast is in flight - pet object already spawned, slot byte not yet set - is reported as its own waiting state instead of re-issuing Battlehorn on top of the cast in progress.

### Added

- **The debug collector's BT| lines now carry a familiar-decline field (`fd=`), stating why the familiar loop declined to act on any tick where it declined at all.** The main decision field already says what the rotation chose each tick, but a familiar-loop refusal never had a home: the loop declines while the rest of the rotation still fires the GCD chain, so recording the refusal in the decision field would be overwritten before the collector ever read it. `fd=` names the blocker directly - `battlehorn:declined-recast-slot1` or `battlehorn:declined-beastvoice-slot1` when no resummon happens (Beast Voice is Battlehorn's own resource, and in combat the recast only starts once the familiar has retreated), `borrow:declined-onewithnature` / `temperedrelease:declined-onewithnature` when the cost gate is down, `battlehorn:summon-in-flight` while a summon cast is underway, and `familiarloop:refused-...` naming any step the game itself refused. A change in `fd=` is part of the collector's change key, so suppression states are visible even while every gauge byte is static.

### Notes

- Harness: extended with case (l) - fresh-summon candidate ordering, the exact D6 regression (expired per-summon timestamps with One with Nature down must reach Trick at capped familiar TP), the gate re-offering Borrow when the status returns, the hold-for-Vantage None carrying its decline, and an adversarial sweep over all 640 input combinations proving no ineligible step is ever offered. Extended for the `fd=` field (line shape, sanitisation, 13-field truncation budget, change-gate coverage). BST rotation harness: 114/114 PASS. Telemetry harness: 62/62 PASS. Full solution build: 0 errors.
- Not yet graded in-game - grade the next live `BT|` session at L20+ the same way D5 was graded: familiar-loop decisions should no longer go silent while the familiar TP byte sits capped, `fd=` should name the blocker whenever resummons stall, and a stalled summon should now be attributable to a specific declined step rather than silence.

## v1.0.4.189 (2026-09-11) [testing]

### Changed

- Beastmaster's Rally and Rallying Cheer now read the real instinct-stack counts instead of a TP-only guess. The two abilities refund TP by spending ALL banked Mastered / Natural Instinct stacks (+40/+30 base, +70 per stack), but the stack counters had no discoverable Status id in the datamine, so the rotation previously fired them purely on "TP is low" - a proxy that never fired once across 1,771 sampled decision lines, because it ignored whether any stacks were actually banked to spend. An independent upstream implementation of the same Beastmaster gauge (WrathCombo's in-progress Beastmaster work) maps gauge byte 0x10 as the two stack counters: bits 2-3 = Mastered Instinct (player side, spent by Rally), bits 0-1 = Natural Instinct (familiar side, spent by Rallying Cheer). That mapping, cross-checked against this fork's own byte-for-byte-identical read of bytes 0x08-0x0F, is now wired in: Rally fires when Mastered stacks are banked and player TP has headroom for the refund (at most 140 of 250), Rallying Cheer when Natural stacks are banked, a familiar is out, and familiar TP has headroom (at most 150 of 250). Neither fires with zero stacks - a bare 30/40-point floor cast is not worth a 90-120 second cooldown. The debug collector's gauge-hex field now carries the stack byte too (9 bytes instead of 8), so the new gating can be graded against real play; if live samples show the byte never moving, the mapping gets revisited.

## v1.0.4.188 (2026-09-11) [testing]

### Fixed

- **Beastmaster's Battlehorn slot rotation could offer a familiar slot the player had not unlocked yet, silently losing that tick of the familiar loop.** `BST_RotationLogic.NextBattlehornSlot` rotated 1 -> 2 -> 3 -> 1 with no level check at all - Second Battlehorn unlocks at level 10 and Third at level 20, so a player below level 20 whose rotation state landed on slot 3 would be handed an action they had not learned. `ActionReady` correctly blocked the actual cast, but the caller never retried a legal slot, so `TryFamiliarStep` returned no decision for that tick and the rotation fell through to the manual GCD chain instead of summoning a familiar it legally could have. `NextBattlehornSlot` now takes the number of Battlehorn slots actually unlocked at the player's current level and rotates modulo that count instead of unconditionally modulo 3; a configured "always use slot N" preference above what is learned falls back to rotation rather than stalling. Behaviour at level 20 and above (all three slots learned) is unchanged.

### Changed

- **Beastmaster's Advanced Mode config panel labels and descriptions now route through the same resx + `FormatAndCache` localization plumbing every other job's config panel uses**, instead of hand-written literal strings. "Include familiar mitigation Beast Mode", "Hold Parting Blow for Lingering Vantage" and the Battlehorn slot-order radio options are unchanged in wording - the fix is plumbing, not phrasing - but they are now backed by `Resources.Localization.JobConfigs.BST_Config` (new resx/Designer pair) with the action/status names interpolated live via `ActionName`/`StatusName`, so the labels stay correct if an action or status is ever renamed and the strings are now translatable like every other job. The top-level preset names ("Simple Mode - Single Target" etc.) already matched the shared convention and are untouched.

### Notes

- Harness: extended with case (h), an adversarial sweep across levels 1-25 and every (lastSlot, preferredSlot) combination proving `NextBattlehornSlot` never returns a slot above what is learned at that level. Full harness: 76/76 PASS. Full solution build: 0 errors.
- Not yet verified in-game against live `BT|` telemetry - the pre-fix bug only shows up as an occasional missed tick (the loop still self-corrects on the next call), so it needs a longer live sample than the level-22 stall D2 fixed. Grade the next `battlehorn:slot{N}` decisions against a player's actual level before trusting this un-reviewed.


## v1.0.4.187 (2026-09-11) [testing]

### Fixed

- **Beastmaster's Quelling Wave (the Beast Mode variant granted by Wave Kinship) was effectively unreachable through autorotation: it is the sole Beast Mode variant that rolls the player's own shared GCD (CooldownGroup 58, the same group Smash Axe/Axeblade Bite/Shieldsplitter share) rather than being an independent oGCD like the other seven Kinship variants, but `TryBeastMode` gated all eight identically behind a bare `CanWeave` wrapper in `ChooseAction`.** `CanWeave` is true only while there is still slack left before the GCD is next due - roughly the opposite moment from "the GCD is actually up," which is what a GCD-rolling action needs to fire on. Quelling Wave now resolves through its own helper (`TryQuellingWave`), checked outside the `CanWeave` gate and instead requiring `ActionReady` on the GCD itself; a new pure classifier (`BST_RotationLogic.IsGcdRollingBeastMode`) identifies the resolved action id so the live half and the offline harness share the same decision. The other seven Beast Mode variants (Beastskin, Vileskin, Cloud Skim, Seedsower, Scaleskin, Soul Crush, Scouring Ash) are unaffected - they remain correctly gated on `CanWeave` inside `TryBeastMode`.

### Notes

- Rally/Rallying Cheer's TP-low proxy gate (in place of the real Mastered/Natural Instinct stack count, which has no discoverable Status id in the datamine) is a known, previously-shipped, intentionally-accepted gap - not changed by this release. Documented more thoroughly in-code ( `ChooseAction` step 5) so a future audit does not mistake the proxy for settled or re-open the question without reading the existing note.
- Shield Charge's lack of movement-awareness (`IsMoving`) is confirmed as an accepted gap shared by the rotation spec itself, not a defect - no code change needed or made.
- Harness coverage added ( case i): all eight resolved Beast Mode action ids are checked against `IsGcdRollingBeastMode`, confirming only Quelling Wave classifies as GCD-rolling. Clean Release build, 0 errors; full solution build also 0 errors.
## v1.0.4.186 (2026-09-11) [testing]

### Fixed

- **Beastmaster's compass could dead-end below level 16: a player with an open TP bar and no active compass window would sometimes do nothing but the manual GCD chain, skipping an instinctual weaponskill they had actually learned.** `BST_RotationLogic.ChooseInstinctual`'s "open fresh" fallback (when no compass window is open) unconditionally returned Gale Axe (Volant), which does not unlock until level 16 - below that level `ActionReady` correctly refused the unlearned action and the whole instinctual step silently failed for that tick, even though the player had Avalanche Axe (Rampant, level 4), Mistral Axe (Durant, level 8) or Spinning Axe (Eldritch, level 14) available and ready. Confirmed live: a level 15 sample in the decision log showed TP at 196 (well above the 100 minimum) with no compass window open, and the engine fell through to the ordinary GCD chain instead of firing Rampant. The fallback now opens at the highest-level axe the player has actually learned (Volant if unlocked, else Eldritch, else Durant, else Rampant - Rampant itself never needs a level check, since the trait that turns on TP accumulation at all is also granted at level 4). Continuing an already-open compass chain is unaffected - this only changes what happens when no chain is open yet.

### Notes

- The familiar-loop TP-hold behavior (never holding TP past 100 for a multi-step chain below level 50, holding for the 250-TP finisher chain at level 50) and the Wavering Heart lockout (`comboState == 7`) were independently re-verified against the shipped `if (tp < 100) return 0;` gate and lockout check this pass - both already match the spec exactly and needed no change.
- Harness coverage added ( case h): byte-identical-stock cases for a sub-16 player (Rampant/Durant/Eldritch learned, Volant not) prove the open-fresh fallback resolves to the highest learned axe; an adversarial sweep over all 8 learned-flag combinations confirms the fallback never selects an unlearned axe at any bracket. Clean Release build, 0 errors.

## v1.0.4.184 (2026-09-10) [testing]

### Fixed

- **Phantom RDM Occult Libra ignored whatever internal cooldown was set and kept re-suggesting/re-firing every weave window for the whole pull, instead of respecting the 30s cooldown configured previously (the related support thread: "Phantom RDM Libra 15 or 30 second cooldown or whatever we set is not being respected").** The 30s internal cooldown from the earlier support thread (`LibraInternalCooldownMs` / `LibraSuppressedUntil`) was only ever added to the pre-7.55 RDM path (`TryGetRedMageAction`. A separate, 7.55-fork copy of the same handler (`TryGetRedMageAction755` implements Occult Libra independently and never received that gate - it only ever checked the live elemental-weakness debuff (`TargetHasAnyWeaknessDebuff`), which on any target where the debuff was never applied or clears mid-fight (immune adds, a boss with no elemental weakness, a resisted application) stays false indefinitely, so the 5s-recast oGCD re-suggested and re-fired itself on every single weave window regardless of the cooldown setting. `TryGetRedMageAction755` now arms the same `WasLastAction`-gated 30s suppression window (`Libra755InternalCooldownMs` / `Libra755SuppressedUntil`) used by the pre-7.55 copy, armed by the actual cast rather than by merely evaluating the gate (since `TryGetPhantomAction` runs every frame for icon replacement).

### Notes

- Root-caused from source review, not from BT| telemetry: the 7.55-fork dispatch only reaches this path when the pre-7.55 sixteen-job pass in `TryGetPhantomAction` does not already answer (see the dispatch-order correction at the top of ) - Phantom Red Mage is one of the sixteen pre-7.55 jobs, so in the common case the pre-7.55 copy (which already had the cooldown) answers first and this fork copy never runs. It is reachable whenever the pre-7.55 RDM handler itself declines (its own Libra branch returns false without falling through to any other pre-7.55 job), which routes control into the 7.55 pass and can hit the un-gated fork copy. Not yet verified in-game with a full play session; the fix mirrors an already-shipped, already-verified pattern (the earlier support thread) applied to the one code path it was never applied to.
- Clean Release build, 0 errors (1934 pre-existing CS0618/CS0649 obsolete-API warnings elsewhere in the file tree, unrelated to this change).
# Changelog
## v1.0.4.185 (2026-09-11) [testing]

### Fixed

- **Beastmaster's familiar loop stalled forever below level 22 in Simple Mode: the pet's TP gauge would cap at 100% and stay there, Trick would fire once and then never again.** computed `holdForVantage = !advanced || BST_HoldPartingBlowForVantage` - in Simple Mode, `!advanced` is always true, forcing the hold regardless of the "Hold Parting Blow for Lingering Vantage" setting's actual value. Lingering Vantage cannot exist before level 22 (Borrow's own unlock is the floor for any Vantage grant), so a Simple Mode player below 22 could never satisfy the hold condition and Parting Blow never fired once Trick spent the familiar's TP - the familiar loop dead-ended every summon cycle and only resumed after an unrelated Battlehorn re-summon. Below level 22, Parting Blow now fires the instant Trick spends the familiar's TP, in both Simple and Advanced Mode, regardless of the toggle; at level 22 and above, the toggle is respected in both modes exactly as before.

### Notes

- Confirmed from live telemetry, not just source review: across 374 samples where the familiar's TP gauge was capped and a pet was summoned, the engine never chose Trick or Parting Blow - it fell through to the manual GCD chain instead, exactly matching a stuck `ChooseFamiliarStep` returning no decision. Parting Blow itself never appeared in the decision log at all during that window.
- Harness coverage added ( case g): below level 22 the hold-for-Vantage config is ignored in both modes and Parting Blow always resolves; at level 22 and above the config is honored in both modes exactly as before. Clean Release build, 0 errors.

## v1.0.4.183 (2026-09-10) [testing]

### Fixed

- **Beastmaster's autorotation did nothing: enabling the AutoRotation tab checkbox for any of the three BST presets fired only the manual 3-part GCD combo (Smash Axe, Axeblade Bite, Shieldsplitter) and never Beast Mode, the familiar loop, the instinctual weaponskills, or Shield Charge.** `AutoRotationController.ProcessAutoActions` only fires a preset that carries an `[AutoAction]` attribute (it filters on `AutoAction: not null, ReplaceSkill: not null`). The three BST presets were left over from the original plumbing skeleton, which shipped deliberately WITHOUT `[AutoAction]` because there was no rotation logic yet - the skeleton's own comment said the attribute would be added once the rotation existed. The full rotation shipped in v1.0.4.180, but the `[AutoAction]` attribute was never added to the presets, so every decision inside `BST.ChooseAction` (Beast Mode, the familiar loop, instinctual weaponskills, Shield Charge, the GCD chain) only ever ran when the player manually pressed Smash Axe fast enough to land in a weave window themselves - autorotation could not drive any of it. `[AutoAction(false, false)]` (single target), `[AutoAction(true, false)]` (AoE) are now on `BST_ST_SimpleMode`, `BST_AoE_SimpleMode` and `BST_ST_AdvancedMode`, matching every other DPS job's presets.
- **Beastmaster's preset labels in the Custom Combos / AutoRotation UI showed the raw enum name instead of readable text (e.g. "BST_ST_SimpleMode" rather than "Simple Mode - Single Target").** `PresetLocalization.GetName`/`GetDescription` read a `<PresetName>_Name`/`<PresetName>_Desc` resource key from for every preset, and no such entries existed yet for the three BST presets, so the resource lookup fell back to the raw key string. Added `Name`/`Desc` resource pairs for `BST_ST_SimpleMode`, `BST_AoE_SimpleMode` and `BST_ST_AdvancedMode`, following the exact wording pattern every other job's Simple/Advanced Mode presets already use (VPR's equivalent presets were used as the template).

### Notes

- "Flesh out the abilities" (the third part of the reported bug) needed no code change: the rotation itself already drives Beast Mode, the full Battlehorn->Borrow->Tempered Release->Trick->Parting Blow familiar loop, all four instinctual weaponskills and Shield Charge (shipped in v1.0.4.180, ordering fixed in v1.0.4.181/.182) - it simply could never fire under autorotation because of the missing `[AutoAction]` attribute above. With that attribute now present, autorotation drives the same decision tree a manually-pressed Smash Axe already exercised.
- Verified: clean Release build, 0 errors, 0 warnings. re-run: 50/50 PASS (pure rotation-logic harness; unaffected by this change, included as a regression check since it shares source with ). Not yet verified in game - `[AutoAction]` wiring cannot be exercised by an offline harness, only by enabling the checkbox live.
## v1.0.4.182 (2026-09-10) [testing]

### Fixed

- Beastmaster's familiar loop (Battlehorn, Borrow, Tempered Release, Trick, Parting Blow) hardcoded the order Borrow before Tempered Release before Trick regardless of the player's level. Borrow unlocks at level 22 and Tempered Release at level 18, both well after Trick (level 8), so a Beastmaster below level 22 had the loop permanently stuck asking for Borrow and never reaching Trick at all. `ChooseFamiliarStep` now takes whether Borrow and Tempered Release are actually learned at the player's current level and skips straight past whichever step is not yet unlocked, so Trick fires as soon as the familiar's TP allows it regardless of level. Behaviour at level 22 and above (both learned) is unchanged.

## v1.0.4.181 (2026-09-10) [testing]

### Fixed

- Beastmaster's instinctual weaponskills, familiar-loop steps (Battlehorn, Borrow, Tempered Release, Trick, Parting Blow), Beast Mode and Shield Charge were all gated on a raw cooldown-remaining check instead of the actual level/unlock check, so a low-level Beastmaster could be told to press an ability several levels above their current level: the rotation would try to use a level 22 ability (Borrow/Beast Mode) at level 17. `GetCooldownRemainingTime` reads 0 for an action that has never been used, including one the player has not unlocked yet, so every one of those gates read "ready" regardless of level. All seven gates now call `ActionReady`, which additionally checks the action's real unlock/level status, matching the pattern already used elsewhere in the file for Rally and Rallying Cheer.

## v1.0.4.180 (2026-09-10) [testing]

### Added

- Beastmaster now has a full rotation instead of the previous plumbing skeleton: the single-target Simple and Advanced modes, and the AoE Simple mode, all replace Smash Axe with a live decision.
- The core GCD chain follows Smash Axe, Axeblade Bite, then Shieldsplitter, restarting from Smash Axe whenever the combo timer has lapsed, so a broken chain never silently skips a step.
- The four instinctual weaponskills (Avalanche Axe, Mistral Axe, Spinning Axe, Gale Axe) fire once TP reaches 100, following the compass clockwise from Volant through Rampant, Durant and Eldritch back to Volant, continuing a chain already in progress rather than restarting one, and never firing while Wavering Heart (gauge state 7) locks the compass.
- At level 50 the plugin reads the actual resolved action id off `GetAdjustedActionId` rather than hardcoding the Sunstrider/Moonstalker swap, so Brutal Rage, Hawkish Talons, Risen Fall and Calamity are recognised and labelled correctly however the client resolves them.
- The familiar loop follows Battlehorn, then Borrow, then Tempered Release, then Trick, then Parting Blow once the familiar's TP is spent, before summoning the next Battlehorn slot; Borrow and Tempered Release are tracked as reset the moment a fresh familiar is summoned, matching how the game itself resets them.
- A new "Hold Parting Blow for Lingering Vantage" option, on by default, waits for the 1500-potency Lingering Vantage window from Borrow before retreating the familiar instead of always taking the 1000-potency immediate retreat.
- A new "Auto Battlehorn slot order" option lets the rotation always summon a single preferred familiar slot instead of rotating 1, 2, 3 to re-arm Borrow and Tempered Release on every summon.
- A new "Include familiar mitigation Beast Mode" option, off by default, lets Beastskin, Vileskin and Scaleskin fire automatically once the player's HP drops to 80% or below; it is off unless explicitly enabled, matching how other jobs' mitigation defaults to manual.
- Beast Mode itself now resolves and fires Quelling Wave, Soul Crush and Seedsower on cooldown: Soul Crush only interrupts an actually-casting target, and Seedsower is prioritised over Quelling Wave in the AoE preset. Cloud Skim is left untouched, since it is a movement tool the plugin should never press automatically.
- Shield Charge fires as a gap closer past 3 yalms of the target, or as filler once all three charges are banked, so charges are neither wasted nor left capped.
- The BT| debug collector line gained a `dec=<actionId>:<reason>` field recording exactly what the rotation decided and why on every emitted line, so future plays can be graded from `plugin_log_lines` directly.

### Notes

- The compass selection, the Wavering Heart lockout, the level 50 finisher swap and the full familiar loop ordering are all proven offline in against the exact shipping source, including an adversarial sweep of every TP/gauge-state/affinity combination and a full walk of one familiar summon cycle - 50 assertions, all passing.
- Only 61 telemetry lines from real Beastmaster play exist as of this release, covering gauge movement, battlehorn slot tracking and pet identity resolution, but no full compass chain or familiar loop cycle. The compass, lockout and familiar-loop logic are therefore proven against the documented game rules and the offline harness, not yet against a real combat sample; the new `dec=` field exists specifically so the next play session can confirm them.


## v1.0.4.179 (2026-09-10) [testing]

### Added

- Beastmaster is recognised as a melee job and appears in the job list. There is no rotation yet: the three Beastmaster entries are placeholders that leave every button exactly as it is, so enabling one changes nothing in combat.
- The Debug tab can show the Beastmaster gauge. The game's shared gauge layout for Beastmaster is not published yet, so the plugin reads it through its own copy of the layout from FFXIVClientStructs pull request 1947, vendored on and to be replaced once that lands.
- A debug telemetry line for Beastmaster is emitted only when Combo Decision Telemetry is enabled, and only while playing Beastmaster. It records the gauge, the summoned familiar and the current Beast Mode and Avalanche Axe replacements, so a real rotation can be built from real play; it is off by default, writes only to the plugin log, and nothing leaves the machine.

### Notes

- The Beastmaster telemetry line is rate limited to at most four lines per second and is written only when the recorded state changes. Replaying 190 minutes of recorded Beastmaster play through the limiter produced 8,314 lines, about 44 per minute, against 1.1 million game frames.

## v1.0.4.178 (2026-09-07) [testing]

### Changed

- Phantom Black Mage Occult Toad is now gated to non-boss battle targets that are not already afflicted with Occult Toad: the pre-7.55 gate requires a live battle target, excludes boss-grade targets, and skips re-casting while the debuff is present, instead of firing on anything while in combat.

## v1.0.4.177 (2026-09-07) [testing]

### Added

- Vercure gained a second, separate "emergency override" slider under both the single-target and AoE Vercure options, defaulting to 30% health. At or below that percentage the plugin casts Vercure immediately instead of continuing the melee combo, no matter what state the combo is in - until now, a ready melee combo starved the cure at any health, however low. The original health threshold slider keeps its exact old behaviour: same place behind the melee blocks, same "no healer in the party" condition, same 40% default.
- The emergency override deliberately fires even with a healer in the party: at that health percentage the player's own survival outranks both the melee combo and the healer's job. Because it hangs off the Vercure option itself, turning Vercure off closes both doors.
- Setting the emergency slider to 0 disables the override entirely and leaves only the normal cure check.

### Changed

- Auto-rotation raises no longer interrupt the Red Mage melee combo: while the full combo is due - chain underway, combo-entry mana banked, or Magicked Swordplay active - the Swiftcast press, the instant Verraise and the hard-cast arm all wait for the combo to finish before raising. The raise check re-evaluates every tick, so the delay is one combo, not a stall; Swiftcast mid-chain used to break the combo outright and a hard-cast Verraise locked the player into a 10-second cast.
- Occult Raise, Chemist Revive and Variant Raise keep their own timing and are untouched by the combo wait: those arms are instant and remain preferred regardless of combo state.
- The movement guard from v1.0.4.174 still applies - a hard-cast Verraise is only started while standing still, and the combo wait composes with it rather than replacing it.

## v1.0.4.176 (2026-09-07) [testing]

### Fixed

- Geomancer's Aetherial Gain (+10% party damage, 20s, 60s cooldown) is no longer blocked by the "Restrict damage actions to burst windows" setting. The buff sat below the same gate the damage actions do, so the plugin could not apply it until some OTHER damage buff was already active - which is backwards, and with a solo phantom setup it never applied at all. It now sits above the gate like the other window-opening buffs (Offensive Aria, Hero's Rime, Mesmerize) already do; the plugin still only applies it while it is not already up, so it stays a maintenance buff rather than a repeat cast.
- No other Geomancer behaviour changes: Sunbath, Cloudy Caress, Blessed Rain, Misty Mirage, Hasty Mirage, Battle Bell and the damage actions are untouched, and the "Restrict damage actions to burst windows" setting continues to govern everything it did before.
## v1.0.4.175 (2026-09-06) [testing]

### Fixed
- The tankbuster TTS line and on-screen toast now follow "Also shield tankbusters outside your party" like the shield already did. Since v1.0.4.171 the auto-rotation would shield the victim of a tankbuster outside the party while the alert stayed completely silent, because the shield honoured the setting and the alert was hardcoded to party members only - the plugin acted on an event it did not announce. One setting now governs both the action and its announcement.
- Tankbuster detection outside the party now actually reaches trusted and Occult Crescent NPCs, which is half of what v1.0.4.171 promised and did not deliver. That version filtered every candidate through a role check that reads the target's job off the object table, and an NPC's job is simply not there - this fork already works around the same hole for NPCs in the party by reading the job out of the party info proxy instead. An out-of-party NPC is in neither place, so it resolved as "no combat role" and was silently dropped before the shield ever saw it. Alliance players were unaffected and always worked.

### Changed
- The shield and the alert now share a single scope test instead of carrying a copy each, which is what let them drift apart in the first place. has one `InTankbusterScope` predicate and both callers use it.

### Notes
- Party-member behaviour is unchanged in every case, whether the setting is on or off. With the setting off the plugin behaves exactly as before for everyone. An alliance healer or DPS carrying a tankbuster marker is still correctly ignored - roles that do resolve are still respected, and only a target whose role cannot be determined at all now gets the benefit of the doubt.
- The out-of-party arm is gated on the target being friendly, which the plugin tests by checking whether it could actually land a heal on it. An enemy or an unhealable object is never in scope no matter what marker it carries.
- The decision itself lives in, deliberately free of every game type so it can be proven offline. compiles that exact shipping file with no Dalamud and asserts all 24 combinations of in-party, friendly, role and setting - 26 cases including two negative controls, one proving the table is not a constant and one proving the setting actually changes an outcome. All passing.
- Fork-only file, kept out of the upstream-owned classes, so nightly WrathCombo merges are unaffected.

## v1.0.4.174 (2026-09-05) [testing]

### Added
- Auto-rotation (healer) "Require Swiftcast/Dualcast" for auto-resurrect is now one checkbox per raising job instead of a single global toggle: WHM/CNJ, SCH, AST, SGE, SMN, BLU and RDM each get their own row under Settings -> Auto Rotation -> Auto-Resurrect. The existing setting is carried onto the six jobs it used to govern by a one-time migration, so nothing changes on update.
- RDM can now hard-cast Verraise under auto-rotation, which was previously impossible. The new RDM row is ticked by default and that is the old behaviour - RDM only raises instantly, off Dualcast or Swiftcast. Untick it and auto-rotation will start a 10-second hard-cast Verraise when no instant is available; it only begins the cast while standing still, and an instant is still always preferred. Before this version RDM's requirement was hardcoded on and the old global tick could not reach it at all.

### Changed
- The per-job setting is resolved from the job being played, never from the raise spell. SCH and SMN both raise with Resurrection, so a spell-keyed lookup would have silently fused those two jobs into one setting that could never be separated again; CNJ and WHM deliberately do share one row, being the same job either side of level 30.
- The RDM raise path gained the same movement guard the other jobs already had. It never needed one before, because it could only ever fire an instant; without it, unticking the new RDM row would have started and instantly cancelled a 10s Verraise on loop while running.
- `AutoRezRequireSwift` on the IPC surface is kept alive and now answers for the job currently being played, so any third-party consumer still compiles and still gets a meaningful answer. It returns false rather than throwing when there is no player.
- All seven checkboxes are drawn with no IPC "controlled by another plugin" indicator, like Handle Raidwides and Handle Detected Tankbusters. These are fork-only settings that no plugin can lease, and asking the indicator about a name it cannot parse is exactly what broke the Auto-Rotation tab in v1.0.4.171.

### Notes
- Config schema v8. The migration reads the old saved value through a legacy JSON shadow, copies it onto the six jobs once, then stops writing the dead key - so it can never run twice, and unticking a job afterwards sticks. RDM is asserted ON by the migration rather than inherited from a default, so a future refactor cannot silently start hard-casting Verraise for everyone.
- now compiles the real `HealerSettings` and the real migration ladder against the real Newtonsoft serializer and asserts both: 73 cases, including the negative control that an existing user with the tick OFF still gets RDM ON, and a truth table proving SCH and SMN resolve to different fields. It caught a real defect in this release before it shipped.
- No combo or rotation behaviour changes beyond the auto-rez paths described above.

## v1.0.4.173 (2026-09-05) [testing]

### Fixed
- The Auto-Rotation settings tab no longer dies part-way through drawing. `TankbustersBeyondParty` - the fork-only healer setting added in v1.0.4.171 - was asked "are you being controlled by another plugin?", but only the ~two dozen upstream Auto-Rotation options can be, so the lookup threw an exception straight out of the tab's draw. Everything below that point silently stopped rendering: the "Also shield tankbusters outside your party" checkbox itself, the Advanced throttle delay, the Orbwalker section, and the tab's own save call - so changes made in the Healing Settings section were not being written to disk. The setting is now drawn like its neighbours Handle Raidwides and Handle Detected Tankbusters, with no control indicator.
- The same lookup no longer throws for any unrecognised option name anywhere. It now degrades to "not controlled by anything" and draws the normal, editable widget, which is the correct answer for an option no plugin can lease; an unknown name is reported once as a warning rather than once per frame. Previously it was a hard parse that threw on every single rendered frame.
- "Include Shields in HP Percent Sliders" (healer) stopped logging an error on every frame the Auto-Rotation tab was open. It reached this fork in an upstream merge on, but our bundled copy of the IPC options list had not been re-synced with upstream and did not contain it, so the option genuinely did not exist as far as the lookup was concerned - 4,257 error lines in a 26-minute session, peaking at 3,461 in a single minute. The options list is now back in sync with upstream and carries both `UnTargetAndDisableForPenalty` and `IncludeShields`.
- Reading an Auto-Rotation option over IPC no longer fails for `IgnoreRangeInBoss`, `UnTargetAndDisableForPenalty` or `IncludeShields`; all three were missing from the read switch and returned nothing.

### Added
- "Also shield tankbusters outside your party" is now turned ON for existing installs by a one-time settings migration. It shipped OFF in v1.0.4.171, but a changed default only ever reaches brand-new installs - an existing config saves every setting and loads its own saved value back over the new default - so nobody who already had the plugin would have seen it. It is a one-time nudge, not a policy: once unticked, it stays unticked.
- Both `IncludeShields` and `UnTargetAndDisableForPenalty` can now actually be driven by another plugin over IPC, matching upstream: the rotation reads the leased value when one is set instead of always reading the local checkbox.
- The IPC log channel is rate-limited: at most 3 identical lines per 5 minutes, with the number of dropped duplicates reported on the next line that gets through. Log levels are deliberately unchanged - the lines are wanted, the volume was the bug - and the stack trace attached to an error line is now only built for lines actually written, instead of on every suppressed call. Replaying the real frame stream through it turns 4,257 lines into 18.

### Notes
- No rotation or combat behaviour changes in this release; it is a UI, IPC and logging fix only. If the Auto-Rotation tab was open on v1.0.4.171 or v1.0.4.172 and a healer setting did not stick, set it again on this version - it will save now.
- Two new offline test projects, both compiling the real shipping code with no Dalamud: replays the measured incident (26 minutes at 58 fps) and asserts both that the volume collapses and that genuinely different errors still each get their own budget (22 cases); replays the settings migration and asserts it runs once and never overrides a user who turns the setting back off (19 cases). All 41 passing.

## v1.0.4.172 (2026-09-05) [testing]

### Fixed
- Occult Quick is now genuinely held when the full RDM melee combo is ready to go. v1.0.4.170 only closed one of the two doors it can come out of: the damage-buff press was moved onto the new `RDM.MeleeComboImminent` lookahead, but the Occult Crescent Comet block - which presses Occult Quick itself, to make its 8s cast instant - was left gated on the older `RDM.InMeleeChain`, which is only true once the chain has already started. At combo-entry mana the buff press was correctly held, execution fell through to the Comet speed-prep, and that fired Occult Quick anyway - so from the outside the v1.0.4.170 hold looked applied and changed nothing.
- Occult Slowga, the filler directly beneath Comet in the same handler, moved onto the same lookahead for the same reason: gating Comet alone would have handed Slowga the GCD one step later. Both gates now move together, which is the invariant that was broken.

### Notes
- No new options and no behaviour change below combo-entry mana: the Quick window still opens there and is spent on instant Verthunder III / Veraero III as before. Occult Dispel stays deliberately ungated - this file's rule is that utility sits ahead of the gate and only filler sits below it.

## v1.0.4.171 (2026-09-05) [testing]

### Added
- Auto-rotation (healer) "Also shield tankbusters outside your party", OFF by default: when Handle Detected Tankbusters is on, SGE tankbuster shields (Taurochole, Eukrasian Diagnosis and friends) now also target the victim of a detected tankbuster outside the party - alliance members and trusted NPCs in the Occult Crescent - instead of silently doing nothing because the target is not a party member. Turn it on under Settings -> Auto Rotation -> healer section.

## v1.0.4.170 (2026-09-05) [testing]

### Changed
- Occult Quick (phantom Time Mage) is now held while the full RDM melee damage combo is executable, not only while it is already running: at combo-entry mana, the window would otherwise open on the GCD before Enchanted Riposte and spend its whole 20s of spell-instants on the six-odd instant weaponskills of Riposte -> Redoublement -> Verholy/Verflare -> Scorch/Resolution.
- The "combo is imminent" check reuses the rotation's own entry conditions - mana at `RDM.HasEnoughManaToStart` (which carries Embolden-phase pooling via `ManaLevel`), an existing chain (`RDM.InMeleeChain`), or Magicked Swordplay up - so it tracks whatever the melee-entry thresholds do; AoE Moulinet entry is covered by the same mana gate. Behaviour below combo-entry mana is unchanged: the window still opens there and is spent on instant Verthunder III / Veraero III.

### Notes
- Extends the v1.0.4.150 hold by one GCD of lookahead; nothing is removed. Manafication stays held under a live Quick window (v1.0.4.154) unchanged, so Quick-hold and combo-hold compose instead of fighting.

## v1.0.4.169 (2026-09-05)

- Added the in-game "What's new" popup. After Gluttony Combo updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/gluttony changelog` any time to reopen it.
- No change to combos, autorotation or any preset: the seen-version is kept in its own small file next to the settings, so nightly WrathCombo merges are unaffected.

## v1.0.4.168 (2026-09-05) [testing]

### Added
- Combo Decision Telemetry (debug), OFF by default: Settings â†’ Rotation Behavior â†’ "Combo Decision Telemetry (debug)", or `/gluttony telemetry on|off|toggle|status`. When on, every time a combo changes which action it will use for a button, one `CT|unixms|job|combo|originalActionId|chosenActionId|gcdRemaining|weaveSlot|targetHpPct|keyBuffs` line goes to the plugin log at Information level, so the ffxivdb harvest can join "what the combo decided" against "what the game actually did" (`action_events`).
- The tap sits at the single settle point in `CustomCombo.TryInvoke` (after the Occult Quick/Dualcast gates and the unchanged-action check), so it records the action that will actually go out, for manual presses and autorotation alike; it only writes when the chosen action for that (combo, button) pair changes, never every frame.
- `keyBuffs` lists the statuses the combos consulted this frame (`id:remaining`, `t<id>:remaining` for a status on the target, `id:-` when consulted but absent), read from the per-frame status cache.
- The line format and the "only emit on change" gate live in a Dalamud-free, asserted offline by (exact line shape, invariant decimals under de-DE, the 200-character budget with whole-entry truncation, and the de-duplication gate) so the wire format the database join depends on is proven before shipping.

### Notes
- With the toggle off (the default) the only new work per combo evaluation is one bool read; no combo behaviour changes either way - the tap observes the decision, it never alters it.
- Lines are Information level, so the harvest keeps them for 7 days. Turn the tap off when collection is done; it is chatty in combat.

## v1.0.4.167 (2026-09-03) [testing]

### Fixed
- Action-penalty pause timings: the Acceleration Bomb / misc pausing-status checks in
 `PlayerHasActionPenalty` now read the remaining time off the status already being
 enumerated (`s.RemainingTimeOrZero(false)`) instead of doing a second, owner-filtered
 lookup via `Player.Object!.Status(s.StatusId)`. The re-lookup applied a source filter the
 enumeration did not, so a pausing status that isn't player-sourced resolved to `null` and
 `RemainingTimeOrZero` returned `0` â€” which always satisfies `<= userSetting` and tripped
 the penalty (targets dropped, cast cancelled) the whole time the status was up, not just
 inside the configured window. (upstream WrathCombo 736597dee, file:
, function: `PlayerHasActionPenalty`)

## v1.0.4.166 (2026-09-01) [testing]

### Fixed
- BLU ST tank ranged filler fallback no longer returns short-reach cones when the target is
 beyond their reach. `ResolveFiller(FillerSlot.StTank, rangedOnly: true)` now checks
 `InActionRange(filler.ActionId)` against the current target instead of the flat
 `FillerInfo.IsMelee` melee flag, so a manually pinned 6â€“8 y cone (the Look, Kaltstrahl,
 Northerlies, Flame Thrower) is skipped when the target is too far and only used when the
 target is actually inside its reach.
 `ResolveFiller`)

### Notes
- `FillerInfo.Range` in the catalogue still stores reach-to-target (not raw XIVAPI `Range`),
 so cones retain their effect radius (6â€“8 y). Only the ranged-only resolution decision now
 uses the live range check.

## v1.0.4.165 (2026-08-31) [testing]

### Added
- **The BLU one-button rotations no longer hard-code their filler spell â€” any filler can now be picked
 or the plugin detects the one actually carried.** A Blue Mage only gets
 24 active spell slots and there are ~45 viable fillers, so upstream's four fixed choices
 (Sonic Boom for ST DPS, Electrogenesis for AoE DPS, Goblin Punch for ST tank, Right Round
 for AoE tank) silently did nothing for anyone who slotted a different one: the combo's
 `IsSpellActive` fall-through returned the un-replaced action and the button stayed inert.
- **Filler catalogue** ( `Fillers`): 45 spells, each carrying its shape
 (single-target / targeted-AoE / point-blank / ground), range, potency, and whether it is
 safe to select automatically. Every action ID was verified against XIVAPI v2 (exdschema
 rev 83e965d0) and cross-checked on Garland Tools; none were taken from memory. Deliberately
 excluded as traps rather than fillers: 1000 Needles (damage is split between targets),
 Final Sting / Self-destruct (incapacitate the caster), Wild Rage (costs half of max HP),
 Missile / Tail Screw / Launcher / Doom / Dimensional Shift (chance-based), and the 30s-recast
 spells that are cooldowns the Primals option already handles.
- **Per-rotation "Filler Spell" dropdown** in the Features pane for `BLU_ST_DPS`,
 `BLU_AoE_DPS`, `BLU_ST_Tank` and `BLU_AoE_Tank`
 `DrawFillerPicker`). Defaults to Automatic. Spells not currently slotted are
 listed but greyed and labelled, tooltips carry potency/range plus any caveat, and the pane
 warns when an explicit pick is not slotted (naming the substitute) or when no filler is
 available at all.

### Changed
- `BLU_ST_DPS`, `BLU_AoE_DPS`, `BLU_ST_Tank`, `BLU_AoE_Tank` now pass a runtime-computed
 action set to `CustomActionHelper.OneButtonRotationChecker` via `HookedActions(FillerSlot)`
 instead of a bare constant, so the hooked hotbar button follows the selection
 ). This mirrors the established upstream idiom used by WHM
 (`WHM_ST_MainCombo_Actions`), AST (`AST_ST_DPS_AltMode`), SCH, SGE and SMN. The stock
 button stays hooked alongside the new one, so nothing regresses for existing users.
- `DoDPS` and `DoTank` resolve their filler through `ResolveFiller` / `FillerOr` rather than
 testing `IsSpellActive(SonicBoom)` etc. directly.
 Fall-through behaviour is preserved exactly: with a stock loadout every path returns the
 same action it did in v1.0.4.164, and with no filler slotted at all the original action is
 returned untouched.
- `DoTank`'s out-of-melee branch now falls back to the best *ranged* filler slotted
 instead of specifically Sonic Boom.

### Fixed
- **Auto-Mode would have refused to run for anyone using a non-stock filler.**
 `ProcessAutoActions` gates on `attributes.ReplaceSkill!.ActionIDs.First` for its
 `ActionLearned` / `GetActionStatus` check, and `[ReplaceSkill]` is frozen at static-init
 (`PresetStorage.AllPresets` is a `FrozenDictionary` built once) so it still names the stock
 spell. Left alone, a user without Sonic Boom slotted would hit `!ActionLearned` and the
 preset would be skipped every tick with no visible error. The gate now consults
 `BLU.AutoActionOverride(preset)` first
 line ~1400).
- **The "you are missing spells" warning would have falsely fired** on a deliberately
 replaced filler, because `[BlueInactive]` is likewise compile-time. `GetActions` now treats
 an unslotted stock filler as satisfied when a replacement is resolved
, function `GetActions` / `SatisfiedByConfig`).

### Notes
- **Auto-detect is deliberately conservative, and only ever picks a slotted spell.**
 It prefers the stock filler when carried (so an existing setup never changes
 behaviour), then the highest-potency pure single-target spell for ST slots. It will not
 pick, on its own, anything that knocks back, draws in, applies a status, has conditional
 potency, or splashes an ST slot â€” those pull extra mobs or step on party mechanics, so they
 remain one dropdown click away rather than a surprise. The sole exception is a slot's own
 stock filler (Right Round knocks back, but it IS what upstream picks).
- A manual pick that is no longer slotted degrades to auto-detect rather than jamming the
 rotation, so swapping the spellbook cannot leave a dead button.
- The `[ReplaceSkill]` / `[BlueInactive]` attributes were intentionally left naming only the
 stock spell. They are frozen at startup and drive just the Features-pane icon row; widening
 them would have reordered `ActionIDs.First` and changed which spell the Auto-Mode gate
 tests. Runtime narrowing is the upstream-sanctioned pattern.
- Logic verified before shipping with a standalone harness replicating `ResolveFiller` /
 `HookedActions` against synthetic spell loadouts â€” 27 checks over stock parity, the
 reported bug, override precedence, stale config, melee/ranged split, shape rules and empty
 loadouts. It caught two real bugs pre-flight: auto-detect preferring a splashy AoE over a
 pure ST filler, and an over-eager hook set that would have made Sonic Boom trigger the tank
 combo for stock users.

## v1.0.4.164 (2026-08-30) [testing]

### Changed
- **Fleet-wide phantom Red Mage Dualcast audit (Occult Crescent), prompted by a test report
 that SGE kept casting instants on the move with Dualcast in hand instead of hard-casting
 something stronger.** The Occult Dualcast proc makes the next spell of any kind instant,
 and an instant filler both underperforms the hard cast and destroys the proc (established
 in v1.0.4.150). Every job that can hard-cast was reviewed, not just SGE. Two gate forms,
 per the OccultInstantCast design notes: movement fillers stand down on
 `HasOrExpectsOccultDualcast` (proc consumption; incoming counts, for slide-casting), and
 instant-window purchases suppress on `HasOrExpectsOccultInstantCast` (Occult Quick too).
- **SGE** (the report): `UseMovement` stands down under Dualcast in both simple and advanced
 ST modes - Toxikon / Dyskrasia / Eukrasia give way to a Dosis that comes out instant.
- **SCH**: both Ruin II movement fillers (simple + advanced ST) stand down - Broil is
 instant under the proc and stronger.
- **SMN**: the Ruin IV movement filler stands down (keep the charge for proc-less movement);
 Garuda Slipstream and the Ifrit-phase Ruby Rite/Ruby Catastrophe gates now treat an Occult
 instant-cast window like Swiftcast and affirmatively cast on the move (strict
 `HasOccultInstantCast`, the RDM_Helper precedent for affirmative picks).
- **WHM**: both DoT-on-move paths (the simple-mode 30s early-refresh loosening and the
 advanced `Move_DoT` option) stand down under Dualcast - the proc IS a mobile Glare, and a
 Dia clipped up to 30s early was the worse trade.
- **AST**: both Combust-on-move paths (simple loosening + advanced `Move_DoT`) stand down
 under Dualcast, mirroring their existing Lightspeed-buff checks; all four Lightspeed
 movement presses (simple/advanced, ST/AoE) no longer buy an instant window Occult is
 already providing (`!HasOrExpectsOccultInstantCast`, the BLM Triplecast precedent).
- **Reviewed and already covered, no change**: BLM (v1.0.4.150 movement stand-down +
 Swiftcast/Triplecast gates), PCT (movement stand-down + Swiftcast gate), RDM (native
 Dualcast interplay, v1.0.4.151), WHM AoE SwiftHoly, and every job pressing Swiftcast via
 `Role.CanSwiftcast` (gated in RoleActions since v1.0.4.146). **Reviewed and deliberately
 untouched**: healer heal-cast `!IsMoving` gates (enabling heals on the move via the proc
 is a feature decision, not a waste fix); melee/tank/phys-ranged instants (no stronger
 hard cast exists to trade up to); BLU (cannot enter Occult Crescent).

## v1.0.4.163 (2026-08-30) [testing]

### Fixed
- **Phantom Red Mage stopped casting Occult Cure II on full-health targets.** Reported and
 bisected in-game during testing: with "Retarget Occult Cure II" on, the cure went out constantly
 while the party was at full HP. Root cause is a v1.0.4.161 upstream-merge landmine
 with three parts: (1) upstream added a second `IfMissingHP(float)` overload on
 `IBattleChara?` that compares ECommons' `Health` â€” a **0â€“1
 ratio** â€” against the caller's **0â€“100 percent** threshold, so any living target passes at
 any HP; (2) the same merge retyped `SimpleTarget.LowestHPAlly` / `LowestHPAllyOutOfParty`
 from `IGameObject?` to `IBattleChara?`; (3) that retype silently rebound the Cure II
 retarget call sites in `TryRetargetPhantomCure` from the old, correct percent-based
 `IGameObject?` overload to the new broken one. The ally filter therefore always passed and
 the "lowest HP ally" (usually just the smallest HP pool, at 100%) got cured on cooldown.
- **The same rebind broke more than the phantom cure** â€” every `IfMissingHP` call on an
 `IBattleChara`-typed expression: the SoftTarget/FocusTarget heal-stack checks
, the four `LowestHP*AllyIfMissingHP` convenience targets, and SMN's
 heal targeting. All were treating full-HP targets as "missing
 HP" since v1.0.4.161.
- **Fix is at the root, not the call sites:** the `IBattleChara?` overload now runs the same
 percent comparison as the `IGameObject?` original (`GetTargetHPPercent(chara) <=
 missingHpp`, which also respects the pending-HP prediction setting). Every rebound call
 site is repaired by the one change. Upstream WrathCombo still carries this bug live.

## v1.0.4.162 (2026-08-30) [testing]

### Changed
- **SGE gets its own BossMod/BossModReborn AI distance on job change: 5 yalms** (was
 inheriting the healer default of 15). Keeps the AI navigation parked inside Phlegma
 range so charges actually get used instead of sitting at max healer distance. Every
 other job is unchanged: Tank/Melee 3, other Healers 15, Ranged/Caster 20. Same
 job-change hook in `UpdateCaches`; still a silent no-op when
 neither BossMod nor BossModReborn is loaded.

## v1.0.4.161 (2026-08-30) [testing]

Upstream WrathCombo merge: `7b4501585..05044558a`, 67 commits, 81 files. This is the
merge that was held on for a decision about Blue Mage, and the decision was
made: **upstream's Blue Mage implementation replaces this fork's.**

### Changed
- **The fork's ALPHA BLU auto-rotation engine is gone, replaced by upstream's full Blue
 Mage suite.** Upstream now ships single-target and AoE DPS, Tank and Heal modes,
 two openers, and an 803-line - 37 presets where the fork had two.
 The fork's engine ( its 124 per-ability toggles and its tuning
 sliders) is deleted, and is now upstream's.
- **If the fork's BLU auto-rotation was switched on, upstream's BLU DPS is
 switched on instead - check it before pulling.** Presets persist by number, not by
 name. The fork's `BLU_AutoRotation_DPS` and `_Heal` held 70026 and 70027; upstream's
 `BLU_ST_DPS` and `BLU_AoE_DPS` now hold those same two numbers, so an existing "on"
 setting carries straight over to the upstream preset. Nothing else changed hands, and
 no other preset moved. Turn them off in the preset window if they are unwanted.
- **BLM AoE movement Triplecast follows upstream's new shape, with the fork's Occult
 Crescent gate reapplied on top.** Upstream turned `TryAoEMovementTriplecast(ref uint,
 bool)` into the predicate `UseAoETriplecastMovement`; the v1.0.4.148 rule that
 Triplecast is never bought while an Occult instant cast is up or inbound
 (`!HasOrExpectsOccultInstantCast`) is inside the new predicate.
- **Single-target heal targeting takes upstream's `SimpleTarget.HardTarget` refactor,
 with Doom handling kept.** A Doomed ally is still a heal candidate at any HP
 (`NeedsDoomTopUp`), which is the whole point of that divergence - Doom kills outright
 and a 95% HP Doomed ally is not healthy.
- **Occult Crescent handlers now call `CanWeave`, `HasBattleTarget`, `InCombat` and
 `IsMoving` directly.** Upstream deleted the four `...Now` alias properties and
 inlined its own call sites; the fork's Occult Crescent handlers are converged to match
 rather than keeping the aliases alive. Same behaviour, 25 call sites.

### Notes
- **Forked Tower: Magic head check - kept ours, again.** Upstream added its own
 `case 1346`, keyed on head NameIds 14490/14491. This fork keeps the status-keyed
 Epic/Fated/Vaunted Villain check with `anyOwner: true`, which also covers later FT:M
 bosses reusing the duel system.
- **Doom and Status kept alongside upstream's edits, not instead of them.** The Doom
 status set and `NeedsDoomTopUp` survive; upstream's `[Obsolete]` marker on
 `ImmuneToStatus` and its `private` -> `internal` change on `DamageUpStatuses` are both
 taken. Both sides were additive.
- **`BattleData.LoadCombatData` still has its two hits (declaration + call).** The
 standing check after any merge that touches the entry file.
- **No config migration ships with this, and none is needed for the retirement itself.**
 The fork's two BLU preset numbers are not renumbered - they are released to upstream,
 which is what "retire the fork engine" means. The alternative (keep both, renumber the
 fork's presets above 70076) was the option that would have required one.
- **The fork's BLU engine was labelled "CURRENTLY BROKEN - DO NOT USE" in its own preset
 description**, so the practical blast radius of the swap is small: what replaces it is
 a working implementation.
- 9 conflicts were resolved in this merge, 3 of them the BLU decision itself. Build is
 clean, 0 errors.

## v1.0.4.160 (2026-08-28) [testing]

Upstream WrathCombo merge: `2732defbe..7b4501585`, 2 commits, 2 files upstream -
one file here. The other upstream commit rewrites a `case` block this fork
deliberately replaced, so it is a no-op for us (see Notes).

### Changed
- **Meikyo Shisui, single target: Gekko and Kasha are now selected by upstream's
 simplified test.** Both conditions collapsed to one clause each:
 `useGekko && ActionLearned(Gekko) && !HasGetsu || !HasStatusEffect(Fugetsu)`
 and the same shape for Kasha/Ka/Fuka. So Gekko is used when no Getsu is held
 sen is held and Kasha when no Ka sen is; the previous positional-aware conditions
 (`OnTargetsRear`, `OnTargetsFlank && HasKa`, the cross-checks against the
 other action's toggle) are gone. Positional handling itself is untouched -
 `WithTrueNorth` still wraps both returns.
- **Yukikaze comes up sooner as a result.** Its guard requires
 `(!useGekko || !ActionLearned(Gekko) || HasGetsu)` and the Ka equivalent, which
 the old conditions kept fighting; now that Gekko/Kasha stand down once their sen
 is held, Yukikaze fills the remaining Meikyo charge. That is the "Yukikaze usage"
 half of upstream's commit title.

### Notes
- **Precedence, so it is not a surprise in-game:** `&&` binds tighter than `||`,
 so each new condition reads `(useGekko && ActionLearned(Gekko) && !HasGetsu) ||
 !HasStatusEffect(Fugetsu)`. A missing Fugetsu therefore returns Gekko even when
 Gekko is switched off in the preset, and a missing Fuka returns Kasha the same
 way. Since Gekko applies Fugetsu and Kasha applies Fuka, the buff-refresh
 override is the plausible intent; it is upstream's code as written and the fork
 has no divergence in this file, so it was taken verbatim. The unlearned-action
 edge of that precedence is unreachable: `DoMeikyoCombo` only runs under the
 Meikyo Shisui buff (level 50), above both Gekko (30) and Kasha (40).
- **Forked Tower: Magic head check - kept ours.** Upstream's `5b8cf4a3f` fixes its
 own `case 1346` to compare `tar?.NameId` instead of the lambda's `targetID`
 argument against head ids 14490/14491. This fork removed that block in
 v1.0.4.133 and replaced it with a status-keyed check (Epic/Fated/Vaunted Villain
 on the target vs the matching Hero dub on the player, `anyOwner: true`), which
 never reads head ids at all. Per RUNBOOK 3.3 the fork version stands; upstream's
 fix targets code we do not carry, so is unchanged here.
- The merge ran as a per-file 3-way. was byte-identical to the
 forward-renamed base, so it was a clean take-theirs with no fork divergence to
 preserve. `BattleData.LoadCombatData` still has its two hits (declaration +
 call); was not in this range.

## v1.0.4.159 (2026-08-26) [testing]

Upstream WrathCombo merge: `13b821ec7..2732defbe`, 2 commits, 2 files. Small,
mechanical range - both hunks landed by 3-way with no conflicts, and nothing else
in the fork moved.

### Changed
- **Actions fired from a macro no longer have their queued target overwritten by
 retargeting.** Upstream added `mode is not ActionManager.UseActionMode.Macro`
 to the `willQueue` test in `ActionWatching.UseActionDetour`. That flag guards
 exactly one block: the one that writes `actionManager->QueuedTargetId =
 changedTargetId` after a retarget. So a macro line that queues during the GCD
 now keeps the target the game gave it instead of the target GluttonyCombo
 picked. Nothing else reads `willQueue`.

### Added
- **Debug tab shows `Queued Target ID`** next to `Queued Action`, from
 `ActionManager.Instance->QueuedTargetId.Id` - the value the change above is
 about, so it can be watched live.

### Notes
- Upstream's first commit in this range (`cc1a9c9de`, "Fix weird queue id stuck
 issue") added `&& actionManager->QueuedActionId > 0` to the queued-target
 guard, and its own follow-up 22 minutes later took it back out. The net range
 therefore contains only the two lines above - that revert is upstream's, not a
 merge loss.
- Every standing fork divergence in the two touched files was preserved: the
 `UseActionRaw` hook-original entry point, the `PlayerHasActionPenalty` hard
 block, and the `GluttonyCombo.P` qualifications in the Debug window. Checked by
 diffing ours against the forward-renamed base before merging.
- `BattleData.LoadCombatData` still has its two hits (declaration + call), per the
 standing check. was not in this range.

## v1.0.4.158 (2026-08-25) [testing]

Upstream WrathCombo merge: `c35a28de3..13b821ec7`, 14 commits, 72 files.

### Added
- **Deep Dungeon support from upstream** - Palace of the Dead, Heaven on High,
 Eureka Orthos and Pilgrim's Traverse. Four new files (
, 275 lines) and four new
 one-button potion presets: Sustaining, Empyrean, Orthos and Pilgrim's. Untested
 in a deep dungeon by us - this is upstream's feature arriving intact, not
 something the fork has exercised.

 **There are no pomander settings, and there is no pomander behaviour.** Upstream
 shipped the scaffolding only: `DeepDungeon.UsePomander` sets `pomanderId = 0`
 and returns `false` unconditionally, with its whole body left as commented-out
 example code (`// Fill this in with pomander features`). The dispatch hook calls
 it, so the branch exists but is dead. What IS real underneath, and usable by
 whoever implements it: the full `Pomanders` enum (37 entries, Safety through
 Purification), a working `PomanderReady` = `PomanderCount(p) > 0 &&
 GetDDItemInfo(p).IsUsable`, and an action-id base at `3_000_000` for
 dynamically-created pomander ids. Zero pomander entries exist in the presets
 resx, which is why nothing appears in the config window.

 *Correction note:* the v1.0.4.158 build that shipped to the testing channel says
 "plus pomander handling" here, which overstates it - the four upstream commits
 are named "Pomander support" / "Add pomander ready" / "Refine pomander ready" /
 "Update example", and that was read as shipped behaviour rather than intent.
 Corrected in this file; the already-published.158 manifest still
 carries the old wording, and will until the next build regenerates it.
- Upstream reworked openers so opener actions are functions rather than fixed
 action ids, which lets an opener adjust an item slot dynamically.

### Changed
- **`LevelChecked(id)` is gone upstream; it is now `ActionLearned(id)` - and this
 is NOT a pure rename.** The two ask the same question by different means:

 old LevelChecked -> LocalPlayer.Level >= GetActionLevel(id) && IsActionUnlocked(id)
 new ActionLearned -> ActionManager.GetActionStatus(...) is not 573 // 573 = not yet learned

 Upstream swapped the mechanism across 49 files in one commit (`3826913ec`) and
 migrated every one of its own call sites. Twelve fork-local call sites were left
 behind by that (they live in files upstream never touches) and are migrated here:
 x8, x2,
 x1, x1.

 **Worth watching in-game:** anywhere the two answers could differ - level-synced
 content most obviously, where an action can be learned but currently unusable.
 Following upstream was chosen over keeping a fork-local `LevelChecked`, because
 two different answers to "do I have this action" inside one plugin is worse than
 either answer. `uint.LevelChecked` still exists as an upstream extension method
 and now forwards to `ActionLearned`, so that spelling is unaffected.
- Upstream: preset window rework ( +151 lines), custom-action replace
 attribute update, a config-window tip, nullability and failed-decode logging fixes.

### Notes
- **Every fork divergence was preserved and checked, not assumed.** The merge ran as
 a per-file 3-way in the upstream namespace with a transform proven lossless by
 round-trip assertion (`forward(reverse(ours)) == ours`) on all 67 pre-existing
 files before a single byte was written. 64 files merged clean, 3 conflicted:
 - our Occult Quick holds (`!HasFreeInstantCasts` from.151,
 `HasOccultInstantCast` from.150) vs their rename. Kept ours, applied their rename.
 - our `!HasOrExpectsOccultInstantCast` Swiftcast spacing (.146) vs their
 rename. Same resolution.
 - additive only; kept both sides. `<data>` count went
 3866 -> 3874, exactly the eight new upstream entries and nothing lost.
- `BattleData.LoadCombatData` still has its two hits (declaration + call). This is the
 regression RUNBOOK 3.3 warns about specifically, because a renamed entry file makes a
 3-way merge read the call's absence as deliberate and silently re-drop it.
- `case 1346` (North Horn / Forked Tower: Magic head-buff, `anyOwner: true`), the WHM
 Divine Caress targeting, the SMN Aegis Uptime preset and the BLU autorotation engine
 are all intact.
- The fork's `GluttonyCombo.csproj` was not merged - upstream's only change to its own
 was commenting out a `NoWarn`, and packaging files stay ours per RUNBOOK 3.5.

## v1.0.4.157 (2026-08-24)

### Fixed
- **Alignment released the hold on OTHER PEOPLE'S buffs, so abilities fired just before the player's
 own.** Reported on.156: "it'll fire the abilities prior to the buff even when both off
 cooldown." That is exactly what the code did - a logic bug in this fork, not a tuning problem.

 The release test used `PhantomWindowOpen`, which is party-wide and built on
 `anyOwner: true` - it answers "is a damage buff on me", not "is MY window open". In an
 eight-man Occult party every other member's raid buff lands on the player on its own cadence, so
 that predicate reads true for a large part of any fight and the hold released on somebody
 else's Searing Light instead of waiting for the player's own.

 Worse, it counted phantom-side buffs **the plugin applies itself**. Aetherial Gain is a 40s
 cooldown with a 20s duration, so a Geomancer setup opened its own "window" roughly half the
 time and released every hold straight into it. The feature was, in effect, racing itself.

 The question alignment actually needs is narrower and self-referential: **is my own anchor
 buff up?** That is the new `MyBurstActive`, which tests with `anyOwner: false` so only the
 copy the player applied counts, and checks the specific status their anchor grants -
 Fight or Flight, No Mercy, Riddle of Fire, Lance Charge, Kunai's Bane (on the target),
 Arcane Circle, Raging Strikes, Technical Finish, Searing Light, Embolden, Starry Muse,
 Divination. All twelve status IDs were verified against the live game Status sheet before
 shipping, not read off memory.

 `PhantomWindowOpen` keeps its original job feeding `PhantomDamageBuffed` for Restrict to
 Buff, where party-wide genuinely is the right scope. The two questions were being answered
 by one predicate; they are now separate.

### Added
- **`[PhantomAlign]` diagnostic line in /xllog**, throttled to 5s and only while the option is
 enabled. Prints job, anchor count, seconds until burst, whether the player's own burst is active,
 whether a party window is open, and how many actions are being held.

 This exists because.156 was wrong on a static read and only in-zone behaviour caught it -
 the same trap `LogPhantomHealDiag` was written for. Whichever column reads unexpectedly is
 the answer: `anchors=0` means the job has no percentage damage buff and nothing will ever
 be held; a large `untilBurst` means the buff is genuinely too far away; `myBurstActive=True`
 while the buff is visibly down would mean an anchor status id is wrong.

### Notes
- **If a job has no percentage damage buff, nothing is held and that is intended.** Samurai,
 Machinist, Black Mage, Viper, White Mage, Scholar and Sage have none; Warrior and Dark Knight
 have only Surging Tempest and Darkside, which are permanent rather than windows. The
 diagnostic reports `anchors=0` in that case.
- The stall guard is unchanged: any hold releases after the configured delay plus three seconds, so an
 anchor that is off cooldown but never actually pressed cannot freeze a phantom action for the
 fight.

## v1.0.4.156 (2026-08-24) [testing]

### Added
- **New option: "Align Phantom Cooldowns to Your Burst Window"** (Occult Crescent, top level,
 alongside Restrict to Buff). Lets a big phantom cooldown wait a bounded number of seconds -
 default 6, slider 0-15 - so it lands inside the player's own damage buff window instead of just
 outside it. Off by default.

 Why it is nearly free: every recast in the aligned set is 40s, 60s, 90s or 120s. 40, 60 and
 120 all divide the two-minute raid-buff cycle, so once an action lands inside a window it
 stays inside every later window at no further cost. The alignment is paid for once, and only
 up to the configured delay. Holding a phantom GCD also does not idle the GCD - the handler
 declines and the player's own job rotation takes that slot - so the cost of a hold is the delay and
 nothing else.

 Aligned: Phantom Aim, Hero's Rime, Aetherial Gain, Zeninage, Iainuki, Bladeblitz, Long Reach,
 Finisher, Doomsday, Megaflare, Occult Comet, Occult Holy, Occult Flare, Occult Jump, Hellfire,
 Judgment Bolt, Thunderstorm, Occult Aqua Breath, Fuma Shuriken, Flame Scroll, Lightning
 Scroll, Occult Fire/Blizzard/Thunder III, Deep Freeze, Hell Wind, Chaos Drive.

 Never aligned: heals, mitigation, raises, interrupts, stuns, dispels, movement, debuff
 application, everything on a 30s or shorter recast, the Berserker Rage/Deadly Blow pair, the
 Oracle deck and the Dancer dance. The last two are chains on expiry timers and an expired
 Oracle prediction inflicts False Prediction - 50,000 potency of damage-over-time on the character.
 Shaving seconds off a nuke is not worth a failure mode that kills the player.

 A stall guard releases any hold after the configured delay plus three seconds. Without it, a Gunbreaker
 who has No Mercy switched off in their own job settings reads "burst 0s away" forever and
 every aligned phantom action would stop firing for the whole fight.

### Fixed
- **The buff gate was reading buffs phantom actions cannot use.** Per the FFXIV wiki's Phantom
 Job page: "Phantom job actions cannot deal critical or direct hit damage and are unaffected by
 critical or direct hit rate-increasing buffs such as Battle Litany." Restrict to Buff ran on
 `Bursting.PlayerIsDamageBuffed`, a general "is anyone bursting" predicate that counts Battle
 Litany, Battle Voice, Chain Stratagem, Devilment, Wanderer's Minuet, Army's Paeon and Ley
 Lines. None of those does anything for a phantom action; the gate was opening on nothing.
 It now runs on a phantom-specific predicate counting only percentage damage increases and
 target damage-taken increases.

 Surging Tempest, Darkside and Mage's Ballad are deliberately still counted there even though
 they are effectively permanent, because for that question it is the right answer: a Warrior's
 phantom damage really is boosted all fight long, so there is never a moment when holding it
 would gain anything. Alignment uses a second, narrower predicate that drops them - a test
 that is true all fight long cannot signal that a window has opened.

- **Offensive Aria is no longer held behind the buff gate.** It is +4% party damage for 70s on
 a 5s cooldown - maintenance, and one of the things that MAKES a damage window. Sitting below
 the gate meant it could only be applied once somebody else had already opened one, and solo
 it meant never. It still yields to Hero's Rime, which is strictly better and cannot stack
 with it.
- **Pilfer Weapon is no longer held behind the buff gate.** It deals no damage - it is a 60s
 -10% physical attack debuff, i.e. mitigation. It now matches Occult Mage Masher, which is the
 same action for magic damage and has always sat above the gate.
- **Occult Libra is no longer held behind the buff gate.** It deals no damage either. It reveals
 elemental weakness for 120s, which is what makes every Occult Fire/Blizzard/Thunder II
 afterwards hit for 390 instead of 300 - gating the enabler behind the thing it enables. It is
 a 5s oGCD, so it costs a weave slot, not a GCD.
- **`Phantom_Dragoon_StepForth` and `Phantom_RedMage_OccultCureII_Retarget` were the same enum
 value (110139), i.e. aliases.** `PresetStorage.AllPresets` is keyed by `Preset`, so one of the
 pair was silently dropped from the UI and `IsEnabled` could not tell them apart - ticking
 the Red Mage cure retarget also switched on Dragoon Step Forth. Step Forth moves to 110142,
 which resets that one checkbox for existing users; the Red Mage retarget keeps its ID and its
 saved state.

### Notes
- **Phantom Aim is in the aligned set even though it is not a phantom damage buff.** It grants
 +50% critical hit rate and +50% direct hit rate - exactly the two things phantom actions
 cannot do. Its entire value is to the player's own job's actions, which makes it a 120s personal raid
 buff that happens to live on the phantom bar. It belongs in the two-minute window for that
 reason, not because phantom damage cares about it.
- **Jobs with no percentage damage buff of their own are never held.** Samurai, Machinist, Black
 Mage, Viper, White Mage, Scholar and Sage have none at all; Warrior and Dark Knight have only
 Surging Tempest and Darkside, which are baseline uptime rather than a window. Their party may
 well be bursting, but nothing readable from the local client says WHEN - other players'
 cooldowns are not visible - so those jobs keep exactly today's behaviour rather than guessing.
- **Debuff appliers are deliberately excluded from alignment.** Silver Cannon, Mesmerize,
 Blazing Spellblade, Occult Libra, Pilfer Weapon and Occult Mage Masher want to go out EARLY so
 the window opens on top of them. Battle Bell is excluded for the same reason: its stacks build
 from damage taken over 60s, so it needs lead time, not timing.
- **A stale comment in is corrected, not acted on.** It claimed
 `TryGet755Action` "still runs FIRST in TryGetPhantomAction, so fork behaviour is unchanged".
 It runs last. Both sets bind the same presets, so for every action upstream also implements,
 upstream answers first and the fork copy is unreachable - which means the fork's Necromancer
 HP floor, already-Doomed check and `HoldingInstantCastProc` are not in effect on those paths.
 Reordering the dispatch is a behaviour change of its own and belongs in its own release.
- Interaction rules in this release are taken from the FFXIV wiki Phantom Job page and phantom
 action recast/potency figures from the live Action sheet via XIVAPI v2, not from memory.

## v1.0.4.155 (2026-08-23) [testing]

### Fixed
- **Occult Comet is held through RDM's melee chain, because casting it RESETS the combo.** A.154 test note: hold Comet during the DPS combo - it resets the combo. This is a
 stronger hold than the.153/.154 ones and worth saying why: those trade a cooldown's timing,
 this one destroys work already done. Comet is a spell, and any GCD that is not the combo's next
 step breaks the chain - so firing it mid-combo does not delay the melee combo, it forfeits the
 mana already spent getting that far.
- **Occult Slowga is held too, and that is what makes the fix real rather than apparent.** Slowga
 sits directly beneath Comet in the same handler, in the same GCD slot. Gating Comet alone would
 have handed the slot straight to Slowga, which resets the combo exactly the same way - the fix
 would have looked applied and changed nothing.
- **A second door on the v1.0.4.150 mid-combo Occult Quick hold is now shut.** The Comet block
 has its own Occult Quick press, for the speed prep, which `ShouldHoldOccultQuick` never
 covered - it gates the damage-buff press further up the handler. Holding the whole Comet block
 closes it.

### Changed
- `RDM.InInstantWeaponskillChain` renamed to `RDM.InMeleeChain`. It now answers two unrelated
 questions - "is a 20s spell-instant window wasted here" (v1.0.4.150) and "would a spell here
 break the chain" (this release) - so it is named for the state rather than for either reason.
 Same test: `InCombo || HasManaStacks`, job-guarded.

### Notes
- **Occult Dispel is deliberately NOT held.** This file's standing rule is that utility sits ahead
 of the gate and only filler sits below it - the 7.55 set puts Occult Raise and threshold cures
 ahead of `HoldingInstantCastProc` for exactly this reason. A dispel is utility. Slowga is
 filler: a slow that can wait three GCDs.
- The weave section at the top of the handler is untouched. Occult Mage Masher is an ability, and
 abilities do not affect combo state.
- **Not addressed, and it is an open design decision:** the same reset applies to any job with a running
 weaponskill combo, not just RDM - a melee holding a combo would have it broken by Comet in
 exactly this way. The generic form of this guard is `ComboTimer > 0`, which the codebase
 already has. It is not used here because a melee job's combo timer is effectively always
 running, so that guard would stop Comet firing for melee jobs at all - a much larger change
 than the one asked for.
- The.153 mana-overcap and.154 burst-split watch items both still stand.

## v1.0.4.154 (2026-08-23) [testing]

### Changed
- **RDM holds Manafication through an Occult Quick window too.** A.153 test note: the melee hold works, but Manafication is still cast during Occult Quick and needs holding too. Correct, and it is the same waste one step back - Manafication's entire payout is the
 melee combo, and since v1.0.4.153 that combo is held for the length of a Quick window, so a
 110s cooldown spent into one buys Magicked Swordplay stacks with nowhere to go.
- Four sites, all of them the rotation choosing Manafication for itself: `RDM_ST_SimpleMode`,
 `RDM_AoE_SimpleMode`, `RDM_ST_AdvancedMode` (`RDM_ST_Manafication`) and `RDM_AoE_AdvancedMode`
 (`RDM_AoE_Manafication`).
- **Occult Quick only, not Occult Dualcast** - unlike the.153 melee gate, and the difference is
 real rather than a scoping choice. Manafication is an ability, so it does not consume a
 Dualcast at all, and the melee hold a Dualcast causes lasts exactly one GCD, far too short to
 strand the stacks. A Quick window is up to twenty seconds, which is not.

### Notes
- **`RDM_EmboldenProtection` is deliberately untouched.** Its `RDM_EmboldenManafication` option
 swaps Manafication onto the Embolden *button* when Embolden is on cooldown - that is the player
 pressing a key, not the rotation picking a moment. Gating it would leave the button doing
 nothing at all, since the fall-through is an Embolden that is on cooldown. The test report is about the rotation casting it; this stays a manual override.
- **Watch for the burst splitting.** All four sites carry `(EmboldenCD <= 5 || HasEmbolden)`,
 which exists to pair Manafication with Embolden. Embolden is not held here - it buffs the
 party's magic damage, so a Quick window spent casting is exactly where it belongs - which means
 a Quick window landing over that pairing can now push Manafication out behind Embolden by up to
 twenty seconds. Holding both would keep the pair together at the cost of delaying a party buff;
 that is a bigger call than this one and it stays an open decision, not a guess to slip in here.
- The mana-overcap watch item from v1.0.4.153 still stands, and this makes it slightly more
 likely: Magicked Swordplay is one of the two ways into the melee combo, so holding Manafication
 removes a route that would have drained mana.

## v1.0.4.153 (2026-08-23) [testing]

### Changed
- **RDM holds the melee combo while Occult Quick is up.** The decision on the second question v1.0.4.150 left open: v1.0.4.150 stopped RDM *pressing* Occult Quick mid-combo, but if the
 window was already running when mana came good, RDM would open the combo anyway and spend most
 of a 20s spell-instant window on weaponskills it cannot help.
- **This is the rule that was already in that line, finally complete.** Every melee entry in the
 job already carried `!HasDualcast && !HasAccelerate && !HasSwiftcast` - do not start the combo
 while holding an instant-cast effect, spend it on a cast first. Occult Quick and Occult Dualcast
 simply were not in the list. Occult Dualcast is included deliberately, not as scope creep:
 the line already refuses to start on a Dualcast, and the Occult one is the same object with a
 different status id, so leaving it out would have been the arbitrary choice.
- Six entry points, all of them starters: `RDM_ST_SimpleMode` Riposte, `RDM_AoE_SimpleMode`
 Moulinet and its sub-Moulinet Riposte, `RDM_ST_AdvancedMode` Riposte
 (`RDM_ST_MeleeCombo_IncludeRiposte`), `RDM_AoE_AdvancedMode` Moulinet and its sub-Moulinet
 Riposte.

### Notes
- **A combo already underway still finishes.** In single target that is free - the continuation
 steps (`ComboAction is Riposte` -> Zwerchhau, `ComboAction is Zwerchhau` -> Redoublement) are
 separate branches with no instant-cast gate on them at all. The AoE entry is one condition
 covering start and continuation together, so it gets an explicit `|| InMoulinetChain` exemption;
 without it a Moulinet chain would stall mid-way for up to twenty seconds and waste the mana
 already spent on it.
- Strict `HasOccultInstantCast`, not the HasOrExpects form. Matches how the same line already
 treats RDM's own Dualcast - status only, and live testing confirms that behaviour is good - and avoids
 holding the combo on a proc that has not landed.
- **Worth watching in the zone: mana overcap.** This was flagged before the call and the call was
 made anyway, so it ships as asked - but the failure mode is real. A 20s hold is roughly eight
 GCDs, and if black/white were already near 100 going into the window, that is mana gain with
 nowhere to go. What to look for is capped mana during a Quick window, not merely a delayed
 melee combo. If it shows up, the fix is an escape on the cap rather than backing the hold out.

## v1.0.4.152 (2026-08-23) [testing]

### Fixed
- **Swiftcast fired out of combat for no reason: the Occult Comet block never checked whether
 there was anything to cast at.** A.151 test note. The Phantom Time Mage handler substitutes
 Occult Quick or **Swiftcast** onto the DPS button to make Comet's 8s cast instant, and its only
 entry condition was `IsEnabledAndUsable(Preset, OccultComet)` - preset enabled and Comet off
 cooldown. No target, no range, no combat. So standing about in the zone with Time Mage equipped
 and the Comet option on, holding or auto-running the DPS button, it spends a 60s Swiftcast
 prepping a Comet there is nothing to cast at, then does it again when Swiftcast comes back.
 Guarded now on `HasTargetNow && InActionRange(OccultComet) && InCombat`.
- Every sibling handler in that file already gates on `HasTargetNow` - Occult Mage Masher, Steal,
 the whole 7.55 Red Mage block. This one was the exception, not a new pattern.

### Notes
- **This is not a regression from v1.0.4.148-.151, and the mechanism is checkable rather than
 asserted.** Every gate those four versions touched is a *negated* instant-cast test that got
 strictly wider - `!HasFreeInstantCasts` became `!HasOrExpectsOccultInstantCast`, and
 `HasOrExpects` is a superset. A wider negated gate can only suppress more presses, never
 produce one. The two places where a test got *more* permissive (`RDM.CanInstantCast`, and the
 raise blocks' "an instant is available, cast the rez now" branch) return a damage GCD and a
 rez respectively, and both sit after the Swiftcast press in their own flow. So the bug predates
 this week's work;.151 is simply when it got noticed.
- Side effect worth knowing: Comet is no longer offered before a pull, so it cannot open a fight.
 The block is guarded as a whole rather than only at the speed prep - prepping an instant for a
 cast that never comes is the reported bug, but offering an 8s hard cast at nothing is no better.
- Best explanation, not a confirmed repro - this was found by reading the handler, not by
 reproducing the reported case. It requires Phantom Time Mage equipped with
 `Phantom_TimeMage_OccultComet` enabled. If Swiftcast still fires out of combat with Time Mage
 unequipped, the cause is somewhere else and this fix will not have touched it.
- Still untested in the zone.

## v1.0.4.151 (2026-08-23) [testing]

### Changed
- **RDM holds Acceleration through an Occult Quick window.** The decision on the open question v1.0.4.150 left: Occult Quick does not last long, so Acceleration stays held until it is over. `!HasFreeInstantCasts` is back in `RDM_Helper.CanInstantCD`, which is the single gate
 all four Acceleration and Swiftcast press sites run through.
- **This reverses v1.0.4.146, and the reason it was reversed then no longer applies.**.144 added
 the gate;.146 removed it because Acceleration is not purely a cast-time cooldown - it also
 feeds Grand Impact and the Verfire/Verstone procs - so suppressing it "cost procs for no gain".
 That weighed proc generation against nothing. Since.150 RDM holds its procs through a Quick
 window and spends the whole of it on Verthunder III / Veraero III, so a charge spent during one
 buys Grand Impact plus procs the rotation has already decided not to cast yet. The window is
 short and bounded; the charge keeps.
- **Occult Quick only, not Occult Dualcast.** Different objects: Quick is a window during which
 Acceleration's instant-cast half cannot be worth anything for its whole duration, so the cost
 of holding is bounded by the window. A Dualcast is a single charge the next spell consumes
 either way. The call was scoped to Quick and it stays there rather than being extended on a
 guess about how the two stack.

### Notes
- Gated at the press site, not at the `TryInvoke` choke point. Deliberate, and the v1.0.4.149
 lesson: refusing a substitution discards the combo's whole choice and falls back to the
 preset's base action, while a press-site gate lets RDM fall through to its next option -
 Swiftcast, then Addle/Magick Barrier, then the GCD casts. The choke point still does not touch
 Acceleration.
- Worth watching in the zone: two charges at ~55s each means a full 20s window held could waste
 up to a charge's worth of recharge if both were nearly capped going in. The `HasCharges` and
 per-preset charge-reserve options still apply on the way out, so this should show up as
 Acceleration firing immediately after the window rather than as a lost charge - if it looks
 like a lost charge instead, that is worth knowing.
- Still untested in the zone.

## v1.0.4.150 (2026-08-23) [testing]

### Fixed
- **Retraction: Occult Dualcast's proc is not permanent, and v1.0.4.148 said it was.** Reported:
 the proc is not permanent; the trait is what causes it, the buff acts exactly like
 swiftcast and has a similar duration, and expires if unused..148 reasoned from
 status 5438 carrying `IsPermanent` while RDM's Dualcast (1249), Swiftcast (167), Triplecast
 (1211) and Occult Quick (4260) do not, and concluded the proc had no clock. Wrong inference
 from a real flag. What is permanent is the **trait**. And the flag is not a duration signal at
 all: statuses **1378, 1798 and 5438** all carry `IsPermanent` with the identical description
 "The next spell will be cast immediately" - three untimed Dualcasts is not a thing. Duration
 lives on whatever applies a status, not on the row.
- **The gates.148 and.149 shipped still stand; their stated reason does not, and it is
 corrected in place.** Nothing about "spend it, do not buy another one, do not feed it to a
 spell that was instant anyway" depended on the proc being untimed - if anything an expiring
 proc makes spending it promptly more urgent. What is retracted is the claim that standing down
 "cannot strand a cooldown *because* it never expires". It does not strand one, but the reason
 is that the fallback cast spends the proc on the very next GCD.
- **Slide-casting: a Dualcast that is coming now counts as one in hand.** Reported: casting and
 moving at the last moment still grants that dualcast proc,
 but the buff is not detectable until after the next input is queued. Exactly the failure
 shape of v1.0.4.145/.146, reached from the other end - there the plugin raced its own Occult
 Quick press, here it races the player's movement. New `OccultDualcastIncoming`: while Phantom
 Red Mage is the equipped support job and a cast bar is running, a Dualcast is inbound and every
 "should I buy an instant cast" gate treats it as held, through the cast and for 1.5s after it
 to cover the server applying the status.
 - The tell is the cast bar itself, not the spell id. An instant-cast effect never shows one,
 and a spell cast under such an effect does not grant a Dualcast either - so while the trait
 is live, "a cast is running" and "a Dualcast is coming" are the same statement. It therefore
 covers casts the player started by hand as well as ones the plugin chose.
 - Tracked from a framework tick (`TimerSetup`), not from a combo evaluation, so it sees casts
 whether or not a combo happens to be running alongside them.
 - Armed only after status 5438 has actually been seen once under this support job, rather than
 on a trait level this code would have to guess at. Costs the first proc of a session its
 prediction and nothing after.
- **RDM does not do well with Occult Quick, and the cause was one missing term.** Live testing: Dualcast handling is good, but Occult Quick is not - Jolt or Verfire go out instant when a long-cast spell should be cast instead, even with a proc available, since it is still the more powerful spell. `RDM_Helper.CanInstantCast` was
 `HasDualcast || HasAccelerate || HasSwiftcast` - and the rotation already does the right thing
 when it is true, handing the GCD to `UseInstantCastST` for Verthunder III / Veraero III and
 falling through to Grand Impact / Verstone / Verfire / Jolt only when it is false. Occult Quick
 and Occult Dualcast were simply not in the test, so a 20s free-instant window read as "no
 instant effect" and RDM spent it on spells that were already instant. `HasOccultInstantCast`
 added. `UseVerStone`/`UseVerFire` gained the same term as a backstop.
- **RDM no longer opens Occult Quick in the middle of the melee combo.** Live testing: Occult Quick should not be used in the middle of the DPS combo. `ShouldHoldOccultQuick` already held for
 Manafication, Embolden, Magicked Swordplay and Grand Impact Ready; it now also holds for
 `RDM.InCombo` and `RDM.HasManaStacks`. Riposte through Redoublement plus the Verholy/Verflare
 and Scorch/Resolution finishers is roughly twelve seconds of instant weaponskills - most of a
 20s window, and Quick does nothing for any of them. Job-guarded, since the handler is
 job-agnostic and `ComboActionsList` holds RDM actions.

### Changed
- Two gates now, and the distinction is deliberate. `HasOccultInstantCast` (strict, status only)
 is for sites that AFFIRMATIVELY pick a long cast because it will come out instant -
 `RDM.CanInstantCast` is the one. `HasOrExpectsOccultInstantCast` adds the inbound Dualcast and
 is for every site that SUPPRESSES a press. Wrong-in-the-cheap-direction: a suppressed press
 that turns out to be unnecessary costs a cooldown briefly held; a press that turns out to be
 redundant costs the cooldown outright.
- the shared helper every job's Swiftcast press runs
 through - now reads the wider gate, so this reaches jobs with no Occult Crescent code of
 their own.

### Notes
- The Dualcast proc's exact duration is not encoded anywhere here, deliberately. Live testing shows it behaves like Swiftcast with a comparable duration; nothing in the plugin needs the number, and
 inventing one is how.148 went wrong.
- An interrupted cast drops the prediction instead of riding out the 1.5s grace. Movement is
 usually what interrupts a cast, and the movement blocks are what read this, so a dead
 prediction would suppress the movement Triplecast at the exact moment it is wanted. A cast that
 stops within 500ms of its due time still counts as finished - the same tolerance
 `CheckInterruptedCasts` already uses.
- Not addressed: Acceleration is still not gated on Occult Quick (v1.0.4.146 backed that out
 because it also feeds Grand Impact and the Ver procs). With RDM now holding its procs through
 a Quick window, Acceleration generating more of them during one is arguably waste - but that is
 a rotation call on top of a rotation call, and it wants review in live play rather than another guess.
- Still untested in the zone.

## v1.0.4.149 (2026-08-23) [testing]

### Fixed
- **v1.0.4.148 taught the choke point about Occult Dualcast and left the per-site gates behind,
 which turns a refused Swiftcast into a dropped Astral Fire.** Found by reading the refusal
 path rather than in the zone, so it is a defect in.148 before it is a report. When
 `CustomCombo.TryInvoke` refuses a substitution it returns false, and
 `AutoRotationHelper.InvokeCombo` then falls back to `attributes.ReplaceSkill.ActionIDs.First`
 - for BLM that is `Blizzard`. The combo does not get a second chance to pick something else;
 the branch it already chose is simply discarded.
- **That was safe for Occult Quick only because the per-site gates stopped the branch being
 chosen at all.** v1.0.4.146 kept them for exactly this reason ("more surgical than the choke
 point... not wrong, only incomplete")..148 widened the choke point to Occult Dualcast without
 widening those gates, so in the end-of-fire and ice-phase weaves BLM would still pick
 Swiftcast or Triplecast under a Dualcast, have it refused, and cast Blizzard I in Astral Fire.
- **The per-site gates now read `HasOccultInstantCast`** - both Occult Crescent routes - so the
 branch is skipped and the combo falls through to its own next option, which is the phase GCD
 it should have cast. `TryEndOfFireWeave` (Swiftcast + Triplecast), `TryIceWeave` (Swiftcast +
 Triplecast), PCT's movement Swiftcast, WHM's `WHM_AoE_DPS_SwiftHoly` opener.
- **The AoE fire-phase Triplecast had no instant-cast gate at all** - another v1.0.4.144 miss,
 alongside `TryAoEMovementTriplecast` in.148. Gated now, which fixes it for Occult Quick too.

### Notes
- Sites still relying on the choke point alone rather than a gate of their own: BLU, RDM, SMN and
 the pre-7.55 Occult Comet handler. Unchanged from how they behaved under Occult Quick since
 v1.0.4.146, and their fallback is a real filler spell rather than a stance-dropping one, so
 they are left as they are rather than swept up here.

## v1.0.4.148 (2026-08-23) [testing]

### Fixed
- **Occult Dualcast was worth nothing to the rotation, and the rotation kept destroying it.**
 Live testing: BLM uses Triplecast or Swiftcast when moving even though Dualcast is available, then casts several instants and sometimes loses the buff before it can be used. Both
 halves, and they are the same bug seen from two ends. v1.0.4.144 saw Occult Dualcast, decided
 it was a timed proc too risky to gate a damage rotation on, and wired it into the raise paths
 only. That reading was wrong.
- **The status sheet is what settles it.** Status 5438 is flagged `IsPermanent`. RDM's Dualcast
 (1249), Swiftcast (167), Triplecast (1211) and Occult Quick (4260) are every one of them
 flagged timed; this one is not. It has no clock, so it cannot run out - it can only be spent,
 and FFXIV spends a Dualcast on the execution of any action that is not an ability,
 already-instant spells included. So "lost the buff before it could be used" was never an
 expiry. A movement-filler Xenoglossy ate it.
- **BLM movement stands down while it is held** (`TryStMovementGcd`, single-target, both the
 fixed order and the configured-priority list). Every branch in that block is now waste while
 a Dualcast is up: Triplecast and Swiftcast buy an instant already in hand, and Paradox,
 Xenoglossy, Firestarter Fire III and Scathe are instants that destroy the proc for no gain.
 Bailing hands the GCD back to the rotation, which casts Fire IV / Blizzard III / whatever is
 actually due - and the Dualcast makes *that* instant.
- **The same block for AoE** (`TryAoEMovementTriplecast`), which v1.0.4.144 missed entirely - it
 had no Occult Quick check either, so the AoE rotation chose Triplecast under Quick and only
 the TryInvoke choke point stopped it going out.
- **The same block for Picto** (`TryMovementOption`). Rainbow Drip under Rainbow Bright, Hammer
 Stamp, Star Prism, Comet in Black and Holy in White are all instants, and a weaponskill spends
 a Dualcast exactly like a spell does.
- **The `TryInvoke` choke point refuses a substituted Swiftcast or Triplecast under Occult
 Dualcast too,** not just under Occult Quick - so any preset that presses one, not only the
 ones edited above, is covered.

### Changed
- **v1.0.4.144's "keep it out of the damage rotations" call is reversed, and the reason it was
 made no longer holds.** That note argued a proc up half the time would push a tightly-timed
 cooldown - BLM's post-Despair Swiftcast especially - clean out of its window. A timed proc
 could do that. This one cannot: standing down cannot strand a cooldown, because whatever the
 rotation casts instead is what spends the Dualcast, so the gate is open again on the very next
 GCD. The delay is one GCD, and that GCD was free.
- New `HasOccultInstantCast` (`HasFreeInstantCasts || HasOccultDualcast`) for the sites that
 mean "something in this zone is already making the next spell instant". `HasOccultDualcast`
 stays separate for the sites that need the one-charge semantics specifically.

### Notes
- Triplecast is deferred, never cancelled. Under a long movement the sequence is: instant cast
 on the Dualcast, proc spent, gate open, Triplecast on the next GCD, three more instants. The
 old behaviour spent the Triplecast charge first and then fed the Dualcast to a Xenoglossy.
- Not changed, and deliberately: Phantom Red Mage's own Occult Fire/Blizzard/Thunder II are
 still allowed to consume the Dualcast (`HoldingInstantCastProc` in the 7.55 set is untouched).
 They are 1.5s casts, so that is a legitimate spend rather than a waste - but whether the
 player's own 2.8s Fire IV is the better home for the proc is a tuning question, not a defect,
 and it is an open tuning question rather than one to slip in here.
- Still inert outside Occult Crescent: status 5438 cannot be present anywhere else, so every
 gate added here resolves to false and the movement blocks behave exactly as before.
- Untested against the live proc: the mechanics above come from the status sheet and from
 FFXIV's Dualcast rule, not from a parse of this build in the zone.

## v1.0.4.147 (2026-08-20) [testing]

### Fixed
- **The spacing gate was reading a timestamp that does not exist yet.** `ActionWatching` does
 not stamp `ActionTimestamps` when an action is used - it schedules the stamp with
 `Svc.Framework.RunOnTick(..., castTime - 480ms)`. Occult Quick is a 1500ms cast, so its record
 is not written for the first **1020ms**, and the one immediate stamp path in that file is
 gated on ground-targeted actions and items, which Occult Quick is neither. So during the exact
 window where the next action is chosen and queued, `JustUsed(41625)` is false *and* the status
 has not landed - both halves of `HasFreeInstantCasts` read false and the gate stands open.
 v1.0.4.145 added the `JustUsed` half and.146 moved it to the substitution choke point;
 neither could ever have worked, because the data they read is written a second too late.
- **The plugin now records the press itself.** `MarkOccultQuickOffered` stamps
 `Environment.TickCount64` in `CustomCombo.TryInvoke` the moment Occult Quick is the resulting
 action, and `HasFreeInstantCasts` reads that. Immediate, and independent of ActionWatching's
 scheduling. The status check stays as the long-tail cover once the buff does land.

### Notes
- The stamp is taken when the plugin *offers* Occult Quick, which is fractionally earlier than
 it landing: a cast that then fails on range, MP or an interrupt still suppresses a substituted
 Swiftcast for the 3s window. Deliberate - a brief over-suppression is cheaper than burning the
 cooldown.

## v1.0.4.146 (2026-08-20) [testing]

### Fixed
- **Space Swiftcast away from Occult Quick, at the one place every combo passes through.**
 Reported after.144 and.145 both failed to stop it: there is a queueing system; the gate was
 based on a buff, and the buff is not up before the spell finishes casting. Exactly right. Occult
 Quick is a 1.5s cast that Gluttony fires itself, and what goes out next is decided while that
 cast is still in flight - before the status exists - so a `HasStatusEffect` gate reads false
 and Swiftcast gets queued in behind it. `HasFreeInstantCasts` covers the cast as well as the
 buff (`JustUsed(41625)`, 3s from cast start: the 1.5s cast plus buff application), and that
 window is the spacing.
- **The gate now sits in `CustomCombo.TryInvoke`, not in each individual press site.** The
 per-site gates in.144/.145 were bypassed by whatever path was actually emitting the press,
 and three attempts to identify that path by inspection were all wrong. `TryInvoke` is the
 single substitution point: every combo reaches it, manual presses through
 `ActionReplacer.GetAdjustedAction` and auto-rotation through
 `AutoRotationHelper.InvokeCombo`. A substituted Swiftcast or Triplecast is refused while a
 free instant is available, whichever preset produced it. A Swiftcast the player presses
 themselves arrives as `actionID == resultingActionID` and is never touched.

### Changed
- **Acceleration is no longer gated.** v1.0.4.144 folded it into `RDM_Helper.CanInstantCD`
 alongside Swiftcast, treating it as a cast-time cooldown. It is not just one - it feeds Grand
 Impact and the Verfire/Verstone procs - so suppressing it under Occult Quick cost procs for no
 gain. Swiftcast and Triplecast stay gated; both are purely cast-time.

### Notes
- The per-site gates from.144/.145 are left in place. They are more surgical than the choke
 point and they are not wrong, only incomplete. `RezParty` in particular still needs its own -
 it calls `UseAction` directly rather than going through a combo.

## v1.0.4.145 (2026-08-20) [testing]

### Fixed
- **v1.0.4.144's Occult Quick gates did not stop the thing they were written to stop.** Live testing: Swiftcast is cast immediately right after Occult Quick. The gates tested
 `HasStatusEffect(OccultQuick)` and nothing else - but Gluttony presses Occult Quick *itself*,
 and the status does not exist until the server applies it. For the ticks in between, the gate
 reads false and the rotation spends Swiftcast, which is precisely the window the complaint
 describes. `HasFreeInstantCasts` now also reads `JustUsed(41625)` (3s default variance), so
 the cast covers the gap until the buff does. The pre-7.55 Occult Comet handler has always
 paired the two checks (`!HasStatusEffect(Buffs.OccultQuick) && !JustUsed(OccultQuick)`) for
 exactly this reason - v1.0.4.144 copied the status half and left the timing half behind.

### Notes
- Occult Dualcast needs no equivalent: it arrives from the Phantom Red Mage trait rather than
 from a button this plugin presses, so there is no press to race.
- **Tooling, so this class of release defect stops recurring.** now
 (1) writes `Changelog` into the manifest that ships *inside the zip*, parsed from CHANGELOG.md
 before the payload is staged rather than after - previously only `pluginmaster.json` got it and
 the in-game changelog carried whatever the in-repo template last said, which is how v1.0.4.130
 shipped a production build reading "[testing]" and how v1.0.4.144 first packaged with
 v1.0.4.143's notes; and (2) no longer silently bumps `<Version>` when the csproj version is
 already registered for the target channel. It throws and names the two real options instead;
 `-AutoBump` restores the old automatic-edit behaviour and `-Republish` re-cuts the same version.
 The silent bump had already produced a 1.0.4.145 build with no CHANGELOG section.

## v1.0.4.144 (2026-08-20) [testing]

### Fixed
- **Occult Quick made every cast-time cooldown in the plugin redundant, and nothing knew it
 existed.** Occult Quick (Phantom Time Mage) is not a Swiftcast equivalent - its tooltip reads
 "reduces cast times for spells by 10 seconds. Duration: 20s", so for twenty seconds every spell
 in the game is instant, it is a window rather than a one-shot proc, and casting does not consume
 it. Exactly one code path accounted for it: the pre-7.55 Occult Comet handler. Everywhere else
 the plugin would happily spend a 60s Swiftcast, a Triplecast charge or an Acceleration charge to
 buy an instant cast it already had for free. Gated at every press site: `ALL_Healer_Raise` and
 `ALL_Caster_Raise`, all three Swiftcast presses in `AutoRotationController.RezParty`, WHM's
 SwiftHoly opener, BLM's fire/ice/movement Swiftcast and Triplecast, PCT's swiftcast-a-motif,
 and - via `RoleActions.Magic.CanSwiftcast` and `RDM_Helper.CanInstantCD` - RDM's Swiftcast and
 Acceleration and SMN's swiftcast-egi.
- **Occult Dualcast (status 5438) wasted a Swiftcast on the raise paths, and delayed the raise
 doing it.** Occult Crescent has its own Dualcast, granted by Phantom Red Mage, and it is a
 different status from Red Mage's (1249). Unlike RDM's job-restricted variant (1393) it carries
 no job restriction, so it makes any next spell instant - including a raise. `ALL_Caster_Raise`
 and `RezParty` both tested 1249 only, so with 5438 up they pressed Swiftcast anyway *and* then
 sat waiting on a Swiftcast the raise never needed. Both, plus `ALL_Healer_Raise` and
 `RDM_Helper.CanInstantCD`, now read it.
- **Two wrong status ids in the Occult Crescent buff table.** `OccultSprint` was 4261 and
 `OccultSwift` was 4262; live sheets have Occult Swift at 4261 and Occult Sprint at 4276 (4262 is
 Resurrection Restricted). Both constants are unreferenced, so this was dead data rather than a
 live defect - corrected before something starts reading them.

### Notes
- **Occult Dualcast is deliberately NOT treated like Occult Quick.** Quick is a 20s blanket
 window, so it hard-gates everything. Dualcast is a recurring one-spell proc that returns on its
 own, so it gates only the raise paths, where the raise is demonstrably the next spell. Putting
 it on the damage rotations would push tightly-timed cooldowns - BLM's post-Despair Swiftcast in
 particular - clean out of their windows, losing more than the proc is worth.
- **Occult Dualcast was also left out of `HoldingInstantCastProc`,** which still lists Swiftcast /
 RDM Dualcast / Triplecast / Requiescat. That gate protects scarce hand-held resources; a proc
 that regenerates on its own is not one, and a 1.5s phantom nuke is a perfectly good use of it.
 Adding it would impose the same phantom-uptime halving recorded for Red Mage in v1.0.4.105 on
 everyone running Phantom Red Mage. Occult Quick is likewise correctly absent - under it the
 phantom spells are free, so there is nothing to stand down for.
- **The whole change is inert outside Occult Crescent.** Both gates resolve to
 `HasStatusEffect(...)` on statuses that can only exist in the zone, so behaviour anywhere else
 is byte-for-byte what it was. Blue Mage is untouched: it is a limited job and cannot enter the
 Crescent.
- New fork-local file holds both gates as a partial
 of `CustomComboFunctions`, so the nightly upstream merge never has to resolve it.

## v1.0.4.143 (2026-08-20) [testing]

Upstream WrathCombo merge 9a491ae5c -> c35a28de3 (4 commits; upstream csproj stays 1.0.4.21).

- **IPC auto-rotation interop reworked - typed keys, not strings.** Combo categories over IPC now
 use typed `ComboTargetTypeKeys` (SingleTargetDPS / AoEDPS / SingleTargetHeals / AoEHeals) and the
 combo-type attributes split into Simple/Advanced x DPS/Healing. Vendored WrathCombo.API updated
 0.5.4 -> 0.5.7 to match (enum member renames only). Fork-only `BLU_AutoRotation_DPS` preset
 migrated `[SimpleCombo]` -> `[SimpleDPSCombo]`.
- **Non-healers no longer report healer combo categories over IPC.** Configured/auto-mode queries
 return the DPS categories for non-healers and the full set only for healers (upstream "Fix for
 non-healers").
- **AST's advanced healing combo included in the new categorization** (upstream "Forgot AST advanced").
- Merge notes: per-file 3-way per RUNBOOK 3.3 - 1 pure take, 8 clean 3-ways, 1 hand-resolved conflict
 (: upstream's compacted `TryGetValue` form kept, with the fork's
 `GluttonyCombo.P` qualifier). Divergence tokens intact (WrathComboCallback 4, ###WrathCombo 2,
 "WrathCombo.json" 2); `LoadCombatData` 2 hits; the fork's v1.0.4.142 Leasing IPC fix is outside the
 merged range and untouched.

## v1.0.4.142 (2026-08-17) [testing]

- **IPC: lessees can now actually turn Auto-Rotation on/off.** `Leasing.AddRegistrationForAutoRotation`
 guarded its duplicate check with `AutoRotationConfigsControlled.Count > 0` (a typo for
 `AutoRotationControlled`) and then indexed `AutoRotationControlled[0]` unguarded. Any plugin that
 registered configs *before* its first `SetAutoRotationState` - LazyFateAutomation does - hit
 `KeyNotFoundException` on every call, forever, so the lease never controlled the ON/OFF state and
 the caller saw `Exception has been thrown by the target of an invocation` on every frame. Now uses
 `TryGetValue`. Bug is present in upstream WrathCombo too (identical code at 9a491ae5c).
- **Diagnostics demoted to Debug.** `[AllyHealDiag]`, `[PhantomDiag]` and `[FriendlyDiag]` were
 logging at Information (9.7k lines in one session's dalamud.log, most of them
 `BAILED before selection: autorotation disabled` outside Occult Crescent). They still fire, but only
 when Dalamud's log level is raised to Debug.

## v1.0.4.141 (2026-08-16) [testing]

Upstream WrathCombo merge e36d39214 -> 9a491ae5c (76 commits; upstream 1.0.4.20 -> 1.0.4.21).

- **Samurai: full upstream rework.** Stripped-to-basic rebuild of iaijutsu/meikyo combo
 handling, kenki with a proper overcap cap, pre-burst logic and burst alignment,
 action-range checks on Tsubame and Iaijutsu, True North changes, level 100 pass. The
 fork has no local SAM divergence (converged upstream at v1.0.4.48), so this is taken
 wholesale. NOTE: 19 of 34 SAM user-config storage keys were renamed upstream, so SAM
 sliders (kenki overcap, execute HP thresholds, Second Wind / Bloodbath) revert to
 their defaults. This affects upstream's users identically and is not recoverable by
 a version bump - re-set them in the SAM config tab.
- **Sage: full upstream rework**, with the fork's raidwide gate re-applied on top.
 Upstream collapsed the three standalone raidwide checks into a single
 `UseRaidwide(ref actionID)` helper called from four sites. The fork's structure is
 retired in favour of upstream's, but its behaviour is preserved: the 15s
 raidwide-mitigation gate still wraps Kerachole and Holos, and the AoE shield still
 uses its own separate gate with `MarkRaidwideShieldUsed` firing only once the
 actual Prognosis goes out, so the Eukrasia -> Prognosis two-step is never cut off
 mid-sequence. `CanWeave` moved out of the two mit predicates because upstream's
 `UseRaidwide` now performs that check at the call site. Without this reconciliation
 SGE would have become the only one of the four healers with no gate, and its combo
 path would neither respect nor mark the cooldown the autorotation still reads.
- **Occult Crescent: elemental weakness caching.** Weaknesses are now learned passively
 from combat and persisted per mob BaseId in the plugin config, so the phantom nukes
 pick the correct element even when the weakness is not currently revealed on the
 target. Twelve call sites move from live-status checks to cache-or-live.
- **Phantom Red Mage: adopted upstream's weakness guard.** A pre-nuke check now returns
 early when the target has no known weakness, or a known-but-not-currently-revealed
 one. This is a deliberate behaviour change: phantom RDM no longer falls through to an
 unconditional Occult Fire II on a mob nobody has Libra'd, where it previously always
 cast something. The fork's v1.0.4.137 Occult Cure II retarget is unaffected and still
 resolves first.
- **IPC / preset lookup rework.** `PresetData.InternalName` is cached in the
 constructor, a `PresetsByName` dictionary replaces the old string scan, and Leasing's
 four combo/option resolution points move off `Enum.Parse`. An unknown preset name
 passed over IPC now returns `SetResult.InvalidConfiguration` with a logged warning
 instead of throwing across the IPC boundary. Three Occult Crescent IPC methods added
 (purely additive). Lease state now also invalidates the preset-state cache on write.
- **Dragoon: Battle Litany becomes visible to auto-rotation.** Upstream removed a
 preset filter that excluded any internal name ending in "any" - which was catching
 `DRG_ST_BattleLitany` and `DRG_AoE_BattleLitany` by accident on the substring
 "Lit-any". Those two presets now behave like every other option. To keep
 Battle Litany manual, untick it in the DRG config.

**Kept over upstream:**

- `case 1346` in. Upstream added its own
 Two-headed Aevis invincibility check keyed on BaseIds 14490/14491 with a
 `return Invincible.False` fallthrough. The fork's version is kept: it keys on the
 Epic/Fated/Vaunted Villain statuses (5400/4193, 5401/4195, 4197) with `anyOwner`, and
 falls through to `Invincible.CheckStatuses` so the master invincibility check still
 applies to the rest of the open zone. Taking upstream's would have blinded that check
 for every other target in the territory, and its BaseIds sit below every other 7.0-era
 id in the file. Keeping both was not an option - two `case 1346:` labels in one switch
 is CS0152.
- **Upstream's SAM/SGE `ResetFeatures` calls are deliberately NOT applied.** Upstream
 ships `ResetFeatures("1.0.4.21_SAMRework", 15000..15300)` and
 `ResetFeatures("1.0.4.21_SGERework", 14000..14099)` to force users to re-opt-in after
 the reworks. Every renamed preset kept its numeric id and saved state is stored by id,
 so nothing is mis-mapped by skipping them; applying them would instead have
 force-disabled 113 currently-enabled presets, including the fork-only
 `SGE_TankShield` (14088) and `SAM_AoE_Hagakure` (15113), neither of which has an
 upstream successor. Spot-check SAM and SGE in game rather than re-ticking 113 boxes.

Build: 0 errors. Fork invariants verified post-merge: `LoadCombatData` call intact,
single `case 1346`, SGE/AST/SCH/WHM raidwide gates all present, `All.Cease = 1_000_004`,
Amnesia/Pacification blocking intact, LazyFateAutomation untouched (its IPC surface and
the once-only lease workaround are unchanged - the upstream dedup bug it works around is
still present byte-for-byte).

## v1.0.4.140 (2026-08-15)

### Fixed (fork-local - upstream WrathCombo has the same behaviour)
- **Red Mage no longer lets black and white mana run away while it is healing.**
 `UseInstantCastST` chooses between Verthunder III and Veraero III, which are equal
 potency (440), so the pick is purely proc generation versus mana balance. Holding an
 off-colour proc made it cast deliberately *into* the higher mana, on the assumption
 that the banked proc would repay the gap. Procs can only go out on a hard-cast GCD, so
 anything else that owns that slot - Vercure, Grand Impact, an Occult Crescent phantom
 action - defers the repayment indefinitely while the instant slot keeps borrowing. The
 gap then walks past the 30-point imbalance threshold, where the game halves the gain of
 the *lower* mana and recovery takes twice as long. File:
- **New `CanWidenManaGap` guard (`ManaDifference < 18`) caps that loan.** It gates all
 three proc-versus-balance decisions - `UseInstantCastST`, `UseVerStone` and
 `UseVerFire`. Below the guard behaviour is byte-for-byte what it was; at or above it the
 balancing colour wins and the proc simply waits its turn. 18 keeps a +6 filler under 24,
 a full GCD of headroom, and mirrors the 18 already used by `CanFlare`/`CanHoly` for the
 +11 finishers.
- **Costs no potency.** A 400-GCD simulation of the filler decision path across 200 seeds:
 with no healing the two are identical (peak gap 11, same proc uptime). At a constant
 healing load the old logic peaked at an 85-point gap and spent 30% of GCDs past the
 imbalance threshold; the guarded logic peaks at 18 and never crosses it. Proc uptime is
 unchanged at every healing load tested, because the guard only ever swaps which of two
 equal-potency spells goes out on the Dualcast.

## v1.0.4.139 (2026-08-11) [testing]

### Changed (upstream WrathCombo 917937cb9 -> e36d39214, 2 commits, upstream 1.0.4.20)
- **Occult Slowga rewritten as a true AoE check**
. Was: only evaluated the
 current target, with a 1.5s ICD re-application window. Now: scans all enemies in
 range of OccultSlowga and fires if any of them can be debuffed - skipping enemies
 immune to Slow (new `ImmuneToStatus` helper against the status blacklist) and
 enemies already carrying Slow, with per-enemy ICD tracking (re-applies only when
 the enemy's immunity window has expired, or while under 3 applications when the
 Wait preset is off).
- **New `ImmuneToStatus(target, status)` helper**,
 backed by `Service.Configuration.StatusBlacklist`.
- **Out-of-party resolvers restricted to players**.
 `LowestHPAllyOutOfParty` / `LowestHPPAllyOutOfParty` (used by Phantom Red Mage's
 Cure II retarget, v1.0.4.137) now require `IsAPlayer`, so battle NPCs and
 companions are no longer rez/heal candidates.

## v1.0.4.138 (2026-08-10) [testing]

### Changed (upstream WrathCombo 6bee47e04 -> 917937cb9, 2 commits, upstream 1.0.4.20)
- **Auto-rotation weaving fix**. `CheckGCD` now
 early-returns while `RemainingGCD == GCDTotal` (GCD idle at full charge), so the
 GCD-roll event no longer fires spuriously and mistimes weave windows.
- **Fresh installs no longer see the major-changes pop-up**.
 `HideMajorChangesForVersion` now defaults to the running plugin version (was `0.0.0`).
- **Debug tab tidy**. SimpleTarget inspector block moved inside
 its parent section; structure/indentation only, no behaviour change. Fork branding
 (`Gluttony IPC` / `GluttonyCombo.P`) preserved.

## v1.0.4.137 (2026-08-09) [testing]

### Changed (upstream WrathCombo c65d22477 -> 6bee47e04, 11 commits, upstream 1.0.4.20)
- **Phantom Red Mage Cure II retargeting.** New preset
 `Phantom_RedMage_OccultCureII_Retarget` = 110139 with an out-of-party option
 (`Phantom_RedMage_Retarget_OutOfParty` config), backed by the new
 `SimpleTarget.LowestHPAllyOutOfParty` resolver
- **Occult Libra fixes.** No longer casts Libra on non-targetable enemies; Libra status
 tracking moved to uint status IDs.
- **Duty-action readiness simplified.** Upstream removed the `HasActionEquipped` helper
 entirely; every duty-action check - Bozja `CanUse`, `OccultQuick`, `Invulnerability`,
 `IsEnabledAndUsable` - now relies on `ActionReady` alone
 `Combos/PvE/Content/OccultCrescent/*`).
- **`All.Cease` excluded from the duty-action slot check** in the custom-action manager
- **Status helper API widened `ushort` -> `uint`** for status IDs across `GetStatusEffect` /
 `HasStatusEffect` / `GetStatusEffectRemainingTime` / `GetStatusEffectStacks` /
 `CanApplyStatus`.
- **Raise targeting simplified.** Dead-party-member resolver dropped the OC un-rezzable-status
 (4263) and party-membership conditions in favor of time-since-death > 2s; raise retargets
 now route through `CustomLogic` wrappers
- **New helpers:** `IfWithinActionRange(actionId)` chaining extension, `StatusName`/`TraitName`
 localization extensions
- **Debug tab: SimpleTarget inspector.** New "Simple Target Resolvers" stack-data trees and
 "SimpleTarget Core Targets" dump.
- Documentation/annotation pass across 22 job files (no behavior change).

### Fixed (upstream)
- **MissingHP check compared with integer division.** `battle.CurrentHp / battle.MaxHp * 100
 <= missingHpp` evaluated in integer math, now routes through `GetTargetHPPercent(battle)`
 (upstream `6bee47e04`, file: ).

### Notes
- **Fork follow-up to the `HasActionEquipped` removal:** the fork-only phantom-heal diagnostic
 row referenced the deleted helper; it now reports duty-slot membership directly
 (`Action1..Action5 == act`), and the design comment's `<see cref>` was converted to plain
 text.
- Fork divergences preserved and token-verified: `NeedsDoomTopUp` healer-targeting wrap,
 `Phantom755_RequireWeakness` preset 110140, OC `anyOwner` checks (3), WHM
 DivineCaress/raidwide handling (5/19), AutoRotation penalty gates (Pyretic 6 / Amnesia 3 /
 Pacification 2 / Silence 3 / PlayerHasActionPenalty 4), Debug BattleData block (6).
- Testing channel only; production remains 1.0.4.132. Not yet verified in game.

## v1.0.4.136 (2026-08-08) [testing]

### Fixed
- **The whole BattleData encounter system was dead code â€” `LoadCombatData` was never
 called.** `BattleData._invincibleCheck` never left its field initialiser
 (`(_, _, _) => Invincible.CheckStatuses`), so `IsInvincible` always fell through to the
 master invincibility status list and *every* per-encounter case in all six
 the BattleData encounter files never executed â€” Two-headed Aevis (1346), Jeuno Ark Angels (1248),
 Dancing Mad (1363), Cloud of Darkness Chaotic (1241), and the rest. Upstream WrathCombo
 calls `BattleData.LoadCombatData(Content.TerritoryID)` from the `onTerritoryChange ||
 firstRun` block of `UpdateCaches`; the fork's copy of that block is
 otherwise identical but lost the call, almost certainly in the ->
 rename. Restored at, with a comment marking it
 as merge-fragile, plus the `using GluttonyCombo.Data.BattleData;` the file was missing.
- **Consequently also restored:** `_pauseActions` (was pinned ` => false`, so
 `hasActionPenalty` in never tripped) and the `_tankbusterAIDs` /
 `_raidwideAIDs` / `_ignoreRaidwideAIDs` frozen sets (all empty, so `IsRaidwide` and
 `IsTankbuster` always returned false and `IgnoreRaidwide` never suppressed a gaze).
 Raidwide detection had been running on the generic `CastType is 2 or 5 && EffectRange >=
 30` heuristic in alone; the curated per-encounter lists and the gaze-exclusion
 list contributed nothing.

### Notes
- Diagnosed from a test session: `dalamud.log` confirmed territory
 1346 for the whole Forked Tower: Magic run with zero GluttonyCombo exceptions, which ruled
 out a wrong-territory case and a throwing `LoadDT` and left the call wiring as the only
 unverified link. The v1.0.4.133 Aevis case itself was correct all along and had simply
 never run.
- **Zero-cost verification, no fight required:** the Debug tab already prints `Battle Data
 Loaded`, `Pausing Actions`, `Tankbusters`, `Raidwides`, `Ignored Raidwides`
. Before this build they read `False / False / 0 / 0 / 0`
 in every zone. In any territory with a BattleData case they should now read `True` with
 non-zero counts where that encounter defines them.
- Not yet verified in game. Testing channel only; production remains 1.0.4.132.
- Added to the standing-divergences list in the nightly-merge runbook so a future rename or
 upstream refactor of `UpdateCaches` cannot silently drop the call again.

## v1.0.4.135 (2026-08-08) [testing]

### Fixed (upstream)
- **Custom actions no longer roll the GCD** (upstream WrathCombo `00823c75f` ->
 `c65d22477`, 2 commits; upstream also stamps its own csproj 1.0.4.20).
 `CustomActionManager` now sets `CooldownGroup = 0` (was 58) when registering a
 custom action, so firing one of the fork's custom actions (e.g. Cease!, the
 auto-rotation utility buttons) no longer shares a cooldown group with the global
 cooldown. Upstream's second commit is its own csproj version stamp (not taken -
 version fields stay ours). - pure-rename take:
 ours == upstream base at the hunk; no fork divergence and no standing divergence
 (WHM ground-heal, 15s raidwide gate, Pacification/Silence/Amnesia, BLU engine,
 SMN Aegis, BattleData cases 1346/1248/1363) is in this range.

## v1.0.4.134 (2026-08-07) [testing]

### Fixed (upstream)
- **Crash fix for the custom action tooltip** (upstream WrathCombo `215b38658` ->
 `00823c75f`, 2 commits, PR #1250). On plugin dispose, if the
 action-detail tooltip agent (`AgentActionDetail`) is showing one of the fork's custom
 actions (e.g. Cease!), the agent is now hidden and its ActionId / OriginalId /
 AdjustedId are reset to 0. Previously the tooltip could outlive the disposed custom
 action and crash the game. â€” upstream hunk applied
 verbatim; the touched regions carry no fork divergence and no standing divergence
 (WHM ground-heal, 15s raidwide gate, Pacification/Silence/Amnesia, BLU engine, SMN
 Aegis, case 1346/1248/1363 BattleData) is in this range.

## v1.0.4.133 (2026-08-06) [testing]

### Added
- **Forked Tower: Magic â€” Two-headed Aevis head-buff handling.** New BattleData case for
 territory 1346 (Occult Crescent: North Horn; the Normal run and the Extreme duty both
 use this territory). Heads carrying Epic Villain (5400, or Jeuno-era 4193) or Fated
 Villain (5401 / 4195) are treated as invincible unless the local player has the matching
 Epic Hero (4192) / Fated Hero (4194) status â€” per the status text, damage from anyone
 not dubbed the matching Hero is nullified. Auto-rotation now skips/retargets off the
 head the player's half of the raid cannot damage. Keyed on the villain status rather than head
 BaseIds (green head 19474/19476, blue head 19475/19477) so later FT:M bosses reusing
 the duel system are covered automatically; Vaunted pair (4197/4196) included for parity.
 IDs verified against the live 7.55 sqpack (Status, BNpcName, ContentFinderCondition)
 and BossModReborn's FTMN1TwoHeadedAevis enums..

### Notes
- Hero statuses are duty-applied, so they are checked with `anyOwner: true`. The
 upstream-synced Jeuno Ark Angels case (territory 1248) checks the same statuses
 owner-filtered, which may be a latent upstream bug â€” deliberately left untouched here.

## v1.0.4.132 (2026-08-05)

Upstream WrathCombo catch-up merge: **36 commits**, `e1a1fd681` -> `215b38658`
(.. ), 54 files, +3906/-989. The fork had been current only
through. Merged per-file 3-way against the last-merged upstream blobs
as the base, since fork and upstream histories are unrelated and the fork lives
under the plugin project folder with the namespace renamed.

### READ THIS FIRST - Phantom job preset toggles reset

Upstream inserted `Phantom_Dancer_SteadfastStance` at **110090** and shipped its own
implementation of the 7.55 phantom jobs, renumbering **45 Phantom_* presets by +1..+3**.
Preset state is persisted by enum value, so **every Phantom job toggle that was set is now
pointing at the wrong feature.** Re-check the Occult Crescent section of the config after
updating. Nothing outside the `Phantom_*` range is affected.

Two fork-only presets were re-homed above upstream's range to avoid collisions:
`Phantom_Dragoon_StepForth` 110110 -> **110139**, `Phantom755_RequireWeakness` 110136 -> **110140**.

### Added (upstream)
- **Status system rework.** `TargetHasRaiseStatus` / `TargetHasRaiseInvincibility` (SE now ships
 several rows with the same name), `TargetHasRaiseInvincibility` wired into
 `ShouldSkipAutorotation`, `DoNotHealStatuses` moved onto `HasStatusInCacheList` /
 `SafeStatusList`, and `HasAnyStatusEffect` + `HasAllStatusEffects` collapsed into
 `HasStatusEffects(..., matchAll)`.
- **AutoRotationController refactor.** `IGameObject` -> `IBattleChara` throughout (`GetBattleCharas`
 returns only `IBattleChara`), `RezQuery` delegate property -> `CheckRezTarget` method, DPS
 `BaseSelection` rewritten to one object search (a second only when there are no priority
 matches), `PreEmptiveHot` / `PreEmptiveShield` / `UpdateKardiaTarget` moved onto
 `GetBattleCharas`, magic number 418 -> `TranscendantBuff`.
- **Retargeting fixes.** Autorotation no longer locks when retargeting friendly actions on DPS;
 retargeting fixed for content actions.
- **DRK Early Buff Window opener** (+ prepot, countdown pre-pull timing, Hard Slash pull action),
 `MCH_ST_Opener_BlockEarly`, DRG placeholder update, SMN/BRD/BLM/MNK/RPR/VPR/WAR/DNC/SAM/SCH/SGE/WHM
 touch-ups, Searing Light option fix, Savage Blade fix, null-target fix.
- **BattleData:** Containment Bay Z1T9 prioritises Witts; Baelsar's Wall prioritises Restraint
 Collar and gains an Acceleration Bomb caution; Saint Mocianne's (Hard) gaze check.
- **Native 7.55 phantom jobs**, incl. `Phantom_Oracle_Recuperation` / `PhantomDoom` /
 `PhantomRejuvenation` / `Invulnerability`, `Phantom_Dancer_SteadfastStance`,
 `Phantom_BlueMage_OccultAeroII` / `OccultAeroIII`, and a config-driven Drain Touch
 (mode / health / emergency-health / spell-during-Drain-Touch).
- **Custom actions:** category changed to Special, no longer render as out of range.

### Changed (fork)
- **`OccultCrescent.CanPhantomRaise` adopted** in place of the fork's inline Chemist-Revive /
 WHM-Occult-Raise pair; it covers both and adds the `IsInOccult` guard.
- **Converged on upstream's `OccultCrescent.OccultRaise`.** It is the same action id (49070) as the
 fork's `P755.WHM_OccultRaise`, so the fork's now-duplicate `else if` branch in `RezParty` was
 dead code and is removed. The comment explaining why phantom raise leads is kept.
- **Phantom heal candidacy** now uses upstream's `StatusCache.HasStatusInCacheList` /
 `SafeStatusList` for the `DoNotHealStatuses` filter, and `CanAoEHeal` adopts upstream's
 `Count(...)` form - **with the fork's `NeedsDoomTopUp(...)` disjunction preserved in both**, so
 a Doomed ally is still a heal candidate at any HP (v1.0.4.125).
- **Occult Crescent config sliders merged rather than replaced.** The fork's BLU White Wind
 self-HP slider, the Necromancer HP-floor slider and its Doom warning text now sit alongside
 upstream's Drain Touch mode radios and thresholds in the same case.

### Notes - what was deliberately NOT taken
- **The fork's 7.55 phantom implementation stays in charge.** Upstream now defines
 `TryGet<Job>Action` methods with identical names on the same partial class; the fork's are
 suffixed `755` and `TryGet755Action` still runs first in `TryGetPhantomAction`, so **phantom
 behaviour is unchanged by this merge**. Upstream's implementation has **no HP floor, no
 already-Doomed check and no instant-cast-proc protection** - taking it wholesale would
 re-introduce exactly the Doom-at-95%-HP death that v1.0.4.125 fixed and would spend a
 Swiftcast held for a raise on a 1.5s phantom spell. The `P755` constants also feed the
 fork-only phantom-heal integration (16 references, so the file's own
 "RIP-OUT PROCEDURE" is no longer a straight delete. Retiring it means porting
 `NecromancerHpOk`, `NecromancerNotDoomed`, `DrainTouchCastHeadroom` and
 `HoldingInstantCastProc` onto upstream's methods and re-validating in game - a deliberate
 change, not merge collateral. **Left as a follow-up decision.**
- **Fork guards kept over upstream's removals:** the Amnesia / Pacification / Silence action
 blocking (incl. the Echo Drops fallback) and the player-side Transcendent (418) guard.
 Upstream's replacement `TargetHasRaiseInvincibility` is target-side and not equivalent.
- **v1.0.4.128 raise tick-end intact:** `RezParty` still returns `bool` and `Run` still ends
 the tick on a real fire, so the damage rotation cannot eat the raise Swiftcast.
- `All.Cease` remains `1_000_004`.

### Verification
- `dotnet build` Release: **0 errors**, 12 warnings.
- Automated re-check of every protected divergence after the merge: Cease id, RezParty bool +
 tick-end, 9 `NeedsDoomTopUp` sites, Pacification / Amnesia / Echo Drops blocking,
 `HoldingInstantCastProc`, Necromancer HP floor and not-already-Doomed gates, weakness gate,
 StepForth, phantom-heal rows, dispatcher order, DRK TBN, AutoDuty IPC - all present. All 8
 fork-only presets still defined.
- **Verified in game and promoted to production.** `AssemblyVersion`
 1.0.4.131 -> 1.0.4.132; both channels ship this build. Packaged with
 `-VersionOverride 1.0.4.132` so the promote could not auto-bump off the verified build.

## v1.0.4.131 (2026-08-05)

No source change. Version bump only, recorded per the repo rule that any move of
`<Version>` / `AssemblyVersion` carries a CHANGELOG entry explaining why.

- **Corrected the shipped changelog's channel marker.** The production build of
 v1.0.4.130 embedded a manifest whose changelog still led with
 `v1.0.4.130 [testing]`. The in-repo manifest template
 carries its own `Changelog`
 field, written by the nightly-merge tooling from the CHANGELOG.md headers of the
 day; parses CHANGELOG.md only for `pluginmaster.json`, not
 for the embedded manifest. Production users would have read "[testing]" on a
 stable release.
- **Why this is 1.0.4.131 and not a re-cut of 1.0.4.130.** v1.0.4.130 had already
 been pushed to `main`, so its zip was live at
. Republishing different bytes under a
 version Dalamud may already have cached is the stale-zip failure mode; the
 version moves forward instead.
- Both channels are pinned to 1.0.4.131 (`-VersionOverride`), so testing and
 production ship identical builds.

## v1.0.4.130 (2026-08-05)

**Promoted to the production channel.** Production had been pinned at v1.0.4.99
 while thirty testing builds accumulated; this release moves
`AssemblyVersion` 1.0.4.99 -> 1.0.4.130 in a single step, so stable-channel users
receive everything from v1.0.4.100 through v1.0.4.130 at once. The v1.0.4.100-.129
sections below are the full narrative for that span. Development on this line is
ongoing; subsequent builds continue to ship testing-first per the
channel rule.


Upstream WrathCombo merge (5 commits, /04): `27e361784` update autorot
pause, `a151e9aa4` add utility custom buttons, `f73d6549f` switch to 3 columns +
add name, `f9f805eae` fix divider, `e1a1fd681` update custom actions UI. Upstream
csproj stays 1.0.4.19.

- **New utility custom actions for auto-rotation.** Three drag-to-hotbar buttons -
 Auto-Rotation Enable, Auto-Rotation Disable, Auto-Rotation Toggle
 (`All.AutoOn` / `All.AutoOff` / `All.AutoToggle`, icons `Resources/WrathAuto*.png`) -
 registered in and driven by a new
 `AutoRotationButtons` custom combo under the new always-on `Preset.AlwaysOn`.
- **Auto-rotation pause is visible and self-clearing.** `ToggleAutoRotation` moved
 to `AutoRotationController` (now shared by the chat command, the DTR-bar click,
 and the new utility buttons) and clears the paused state on toggle. The DTR-bar
 text now shows `(Paused)` and `(Locked)` status.
- **Aetherial Interference pause only fires when auto-rotation is enabled**, and
 now logs a chat message noting it resumes on leaving combat or toggling.
- **Custom Actions settings tab reworked.** Split into Rotation Buttons and
 Utility Buttons sections, 3-column layout with action names, divider fix, and a
 smaller drag-preview offset.
- **Upstream adopted the fork's Cease fix.** Upstream corrected
 `Cease = 1_000_0004` to `1_000_004` (shipped in the fork as v1.0.4.129); the fork
 converges to upstream, keeping the constraint comment.

## v1.0.4.129 (2026-08-03) [testing]

Upstream WrathCombo merge (3 commits): `d84f7cdc0` add savage blade
replacement, `96739fe31` update savage blade descriptions, `2d2480b88` fix syntax
and remove the custom error message for Cease.

- **Input blocking no longer borrows Savage Blade.** Savage Blade (action 11) is a
 removed game action, and upstream had been returning its ID from every "block this
 input" combo. Blocked slots now return a dedicated plugin-side custom action,
 `All.Cease` ("Cease!"), registered in
. Affects every block site: the ALL role-action
 guards (Reprisal / Addle / Feint / True North), NIN mudra protection, DNC partner
 block, PLD, RDM, GNB, MCH, BRD, SAM, SCH, WAR, VPR, and the PvP combos.
- **No more spurious "This is a custom action, it does nothing on its own" toast**
 when an input is blocked.
- **Descriptions updated.** DNC partner-block now reads "Block Input"; NIN reads
 "Blocks input while in Mudra".
- **Fork fix - corrected the Cease action ID.** Upstream shipped
 `Cease = 1_000_0004`, which is 10,000,004, not the intended 1,000,004 - the
 underscore is one digit off. `All.Items` is 2,000,000 and three call sites treat
 `>= All.Items` as "this ID is an item":
 and. At 10,000,004 a blocked input would have
 been decoded as item RowId 8,000,004 inside the autorotation and opener paths.
 Set to `1_000_004` here, with a comment recording the constraint.

## v1.0.4.128 (2026-08-03) [testing]

Second attempt at the WHM raise bug, deliberately minimal after v1.0.4.126 stalled the rotation
and was reverted in v1.0.4.127.

### Fixed
- **The autorotation spent the raise's Swiftcast on Glare.** `RezParty` fired Swiftcast and
 returned `void`, so `Run` fell straight through to `ProcessAutoActions(...)` in the *same*
 tick and `AutomateDPS` consumed the buff on an instant Glare. `ShouldSkipAutorotation` only
 bails on `QueuedActionId > 0`, and Swiftcast is an instant oGCD that never queues, so nothing
 caught it. `RezParty` now returns `bool` and `Run` ends the tick when it reports that it
 fired something. Tick N uses Swiftcast and stops; tick N+1 casts the raise. No window for
 Glare in between.

### Notes
- **The invariant that makes this safe:** `RezParty` returns `true` on exactly the seven lines
 that immediately follow a real `ActionManager...UseAction(...)` call, and `false` everywhere
 else, including a new explicit `return false` at the end of the method. A tick in which it
 fires nothing therefore behaves precisely as it did before this change, so it cannot stall the
 rotation.
- **What v1.0.4.126 did wrong, for the record.** It returned `true` for *states* rather than
 actions: `Player.Object.IsCasting` held the entire tick whenever anyone raiseable was dead,
 and a `SwiftcastHeldForRaise` flag gated all DPS whenever a Swiftcast buff was up with a body
 down. With an unraiseable corpse (out of range or line of sight) the rotation locked up
 completely. Neither of those exists here - there is no new state anywhere in this change.
- Thin Air is deliberately **not** part of this. The WHM autorotation raise still does not use
 it (it lives only on the manual combo paths, `ALL_Healer_Raise` and `WHM_Raise`), which remains
 a real inconsistency, but it is a separate change and should not ride along with this one.

## v1.0.4.127 (2026-08-03) [testing]

### Removed
- **Reverted v1.0.4.126 in full.** Live testing reported the build was badly broken. The
 raise intention-lock, the `SwiftcastHeldForRaise` DPS gate, and the WHM Thin Air step in
 `RezParty` are all backed out; is byte-identical to
 v1.0.4.125 again (verified by diff against the pre-change commit `9607d1c47`).

### Notes
- Shipped as a version *bump* rather than a rollback because Dalamud will not downgrade an
 installed plugin â€” 1.0.4.127 carries 1.0.4.125's code so existing testing users move forward
 onto working behaviour instead of having to reinstall by hand.
- The underlying bug from v1.0.4.126's notes is still real and still unfixed: `RezParty` fires
 Swiftcast and returns `void`, `Run` falls through to `ProcessAutoActions` in the same tick,
 and the damage rotation spends the buff on an instant Glare. Do not re-apply the 126 patch as
 written. The likely culprits in it, in order of suspicion: the tick-lock returning `true` on
 paths that then starve the rest of the rotation (`Player.Object.IsCasting` holds the whole
 tick whenever anyone raiseable is dead), and `SwiftcastHeldForRaise` gating DPS on *any*
 Swiftcast while a body is down, which also catches Swiftcasts raised for other reasons.

## v1.0.4.125 (2026-08-02) [testing]

Doom was invisible to every healing decision in the plugin. Reported from live play: dying to
Doom while healing, with the healer never reacting.

### Fixed
- **A Doomed ally was never even a heal candidate.** `HealerTargeting.HealTargets` filters the
 party by `GetTargetHPPercent(...) <= SingleTargetHPP` *before* any heal logic runs, so a player
 carrying Doom at 95% HP was discarded as healthy and nothing downstream ever saw them. Doom
 then killed them outright at 95%. Doom is now checked alongside the HP threshold rather than
 behind it, and Doomed allies sort to the front of the candidate list ahead of the
 true-invuln de-prioritisation.
- **The same blind spot in three more places**, all fixed the same way:
 `HealerTargeting.ManualTarget` (manual healer rotation mode),
 `HealerTargeting.CanAoEHeal` (a Doomed ally now counts toward the AoE candidate threshold at
 any HP), and `OccultCrescent.TryGetPhantomHealAction` (the button-press phantom cure path,
 both the self and party-wide branches).
- **`SomeoneNeedsHealing` / `AnyHurtPartyMember`** now count a Doomed ally as hurt, so the
 bail diagnostics stop reporting "nobody needs healing" while somebody is about to die.

### Added
- **`StatusCache.DoomStatuses` + `HasDoom`** â€” every Doom row in the game, cleansable or not.
 All of them share icon `215503`, which is the only stable discriminator: the status name is
 localised and the rows are scattered across a dozen patches (210, 910, 1738, 1769, 1970, 2516,
 2519, 2976, 3364, 3482, 4558, 4594, 4683, 5184, 5185, 5187, 5473). Future patches adding new
 Doom rows are picked up automatically.
- **`NeedsDoomTopUp(target)`** in `CustomComboFunctions` â€” one definition, used by all five call
 sites: target carries Doom and is below 100% HP.

### Notes
- **Why the existing Doom handling did not cover this.** `StatusCache.CleansableDoomStatuses` is
 built as `Icon == 215503 && CanDispel`, i.e. the *dispellable* subset only, and feeds the
 Esuna/cleanse pass. But the two rows whose tooltip reads *"Effect dissipates once fully
 healed"* â€” **1769** and **5473** (Phantom Necromancer's self-Doom) â€” are both
 `CanDispel = false`. Esuna can never remove them. Healing to full is the only answer, and
 nothing in the plugin was doing it. Cleanse handling is unchanged; this is the other half.
- **Bounded deliberately.** `NeedsDoomTopUp` requires the target to be below 100%, so a scripted
 raid Doom that no amount of healing clears cannot pin the healer on a full-HP target for the
 whole duration. Shields are excluded from that HP read â€” a shield is not restored HP and will
 not shed the Doom.
- Pairs with v1.0.4.124: a healer running Phantom Necromancer now tops themselves back to full
 after their own line spell's self-Doom, closing the loop between the two fixes.

## v1.0.4.124 (2026-08-02) [testing]

Phantom Necromancer audit. The v1.0.4.102 affordability gate was directionally right but left
five live issues, three of which could each independently stop the job casting anything or get
the player killed. All action data below re-verified against the live game sheets (XIVAPI v2
Action/Status), not the wiki: Drain Touch `49097` is **ActionCategory 4 (Ability/oGCD)**,
cooldown group 83, 40s, instant, 30y; Deep Freeze `49098` / Hell Wind `49099` / Chaos Drive
`49100` are Spells sharing **cooldown group 84** at 40s with 1.5s casts; Doomsday `49101` is a
Spell on its own group 87 at 120s. Status `5326` Drain Touch is 6s and reads *"Most attacks
cannot reduce own HP to less than 1"* â€” it is the survival window, not merely a damage buff.

### Fixed
- **Drain Touch was fired on cooldown with no payoff spell ready, which desynced the job into
 doing nothing.** The weave branch cast it whenever it was off cooldown and the buff was down.
 Its buff is 6s; its recast is 40s â€” exactly the shared recast of the Deep Freeze / Hell Wind /
 Chaos Drive trio. Any time the two drifted apart (Doom still ticking, HP under the floor, trio
 still on recast) Drain Touch burned its whole 40s on a 150-potency poke, the window expired
 empty, and when a line spell finally came up Drain Touch had ~34s left, so
 `NecromancerCostIsAffordable` was false and nothing cast. Nothing pulled the timers back into
 phase. The weave is now gated on `BestNecromancerLineSpell != 0` plus the same HP/Doom/proc
 gates the line spell will face, so the window is only opened when it can be spent â€” which also
 makes the pairing self-correcting on the next weave tick.
 `AutoRotation`-adjacent:,
 `TryGetNecromancerAction`.
- **No remaining-duration check on the Drain Touch buff.** `HasStatusEffect(Buffs755.DrainTouch)`
 is still true at 0.1s remaining, but the line spells are 1.5s casts, so the cast could *start*
 inside the window and *resolve* outside it â€” paying 10% of maximum HP and a 10s Doom for an
 unbuffed 300 potency with no rider and no HP protection. With a 6s buff against a 2.5s GCD
 this was a routine window, not an edge case, and it is precisely the "all cost, no payload"
 outcome v1.0.4.102 was written to prevent. `NecromancerCostIsAffordable` now requires
 `GetStatusEffectRemainingTime(Buffs755.DrainTouch) >= DrainTouchCastHeadroom` (2.0s = 1.5s cast
 + latency).
- **`HoldingInstantCastProc` guarded the GCD branch but not the weave.** Holding Swiftcast,
 Dualcast, Triplecast or Requiescat stood the line spells down for the full 6s, but Drain Touch
 still fired and wasted its 40s. The proc check now also gates the weave.
- **Doomsday was picked ahead of a weakness-matched trio spell.** Under Drain Touch, Doomsday is
 500 potency unaspected while Deep Freeze / Hell Wind / Chaos Drive reach **520** against a
 matching elemental weakness. Because the self-Doom permits only one line spell per window,
 taking Doomsday forfeited the better option outright â€” and spent the phantom set's only
 enemy-buff dispel on whatever happened to be targeted. Spell selection moved into
 `BestNecromancerLineSpell`, which now tiers: weakness-matched trio â†’ Doomsday â†’ unweakened
 trio. Doomsday keeps its exemption from the "only when weak" toggle, being unaspected.

### Changed
- **`Phantom_Necromancer_HpFloor` (default 50%) replaced by `Phantom_Necromancer_HpFloorPct`
 (default 90%).** The floor gates *survival*, not damage: casting at 50% leaves the character at 40%
 needing a heal to **full** within 10s or the self-Doom kills, which solo does not happen.
 Drain Touch's "cannot reduce own HP to less than 1" does not cover it, because Doom is not an
 attack. The config key was deliberately renamed rather than re-defaulted so an existing saved
 50 does not silently persist a lethal setting; re-set the slider for anything lower.
- Necromancer config help text now states that Doom is unaffected by the Drain Touch HP floor
 effect, and that Drain Touch is held until a line spell is ready.

### Notes
- No behaviour change to any other phantom job. `IsEnabledAndUsable` is still safe for the
 Necromancer actions specifically â€” the line spells sit on their own cooldown groups (84/87),
 not the global cooldown, so the `HasActionEquipped`/`HasCharges` blind spot fixed for the
 cures in v1.0.4.123 does not apply to them.
- Levels are unchanged and worth knowing while levelling: Drain Touch 1, Deep Freeze 2, Hell
 Wind 3, Chaos Drive 4, Doomsday 5. At Necromancer 1 the job has no payoff spell at all, so the
 handler correctly stays silent rather than weaving Drain Touch for 150 potency every 40s.

## v1.0.4.123 (2026-08-02) [testing]

### Fixed
- **The real cause of intermittent healing: cures vanished from consideration for most of every
 GCD.** `EnumerateHealOptions` decided whether a cure *existed* using `IsEnabledAndUsable`,
 which calls `HasActionEquipped`, which requires `HasCharges`:

 public static bool HasCharges(uint actionID) => GetCooldown(actionID).RemainingCharges > 0;

 Occult Cure II and the other GCD cures share the global cooldown, so from the moment any
 rotation spell fires until that GCD ends they report zero charges and are treated as though
 they were not on the bar at all. The option set came back **empty**, the scheduler bailed
 before computing `warranted`, and the hold - whose entire job is to reserve the GCD - could
 never engage, because the cure was invisible during exactly the window it needed to hold
 through. Healing therefore landed only when a tick happened to fall in the narrow ready
 window, which is precisely the "sometimes it heals, sometimes it DPSes through you at 20%"
 behaviour.
 Availability and readiness are now separate questions. `IsSlotted` / `IsEnabledAndSlotted`
 answer "is this cure on the bar and enabled" without consulting cooldown, and the enumerator
 uses those. Readiness is checked at fire time in `TryFirePhantomHeal`, *after* intent is
 registered, so a cure waiting on the GCD now holds the slot instead of disappearing.

### Notes
- Ruled out along the way, both in live testing: `IsInOccult` (would fail 100% of the time, not
 intermittently) and MP (never a gate in the enumerator - only Knight's Occult Heal checks it).
- The combo/button path now filters on `ActionReady` itself, since the enumerator no longer
 does; returning an unready action there would only produce a dead hotbar button.
- The gate dump reports `slotted`, `ready` and `charges` separately now that they differ.

## v1.0.4.122 (2026-08-02) [testing]

### Added
- **Per-cure gate breakdown when no cure is available.** Seven consecutive
 "no cure is enabled, slotted AND off cooldown right now" bails were logged across 30 seconds
 with somebody needing healing, and the message could not say which gate failed.
 `OccultCrescent.DescribeHealGates` now dumps, for all twelve cures, the parent preset, child
 preset, `HasActionEquipped` and `ActionReady` individually - plus `inOccult`, HP, MP, weave
 state and the five duty-action slot ids. Note that MP is **not** a gate here (only Knight's
 Occult Heal checks it), so running dry cannot empty the list; that surfaces later as
 `CanUseActionOnTarget = false`. The prime suspect is `IsInOccult`, whose fallback clause
 depends on field-operation allow-lists that have historically excluded North Horn.
- **Bails now report `selfHp`,** and fire when *anyone* needs healing including the caster. The
 previous check only looked at other party members - backwards when the person going unhealed
 is the player.
- **The five-way compound bail is split** into autorotation disabled / player unavailable /
 player dead / mounted / paused, which were previously indistinguishable.

### Fixed
- `sinceLastCure` printed a nonsense value when no cure had fired yet; it now reads `never`.

## v1.0.4.121 (2026-08-02) [testing]

### Added
- **`[AllyHealDiag]` now reports early bails.** The ally diagnostic added in v1.0.4.119 sits
 after the four selection passes, so every early return above it was invisible - and that is
 where the misses were hiding. Across a full session it produced only three reports, none of
 them while stationary, despite healing being missed repeatedly.
 Each early return now reports its reason (throttled to 5s, and only when a party member is
 actually hurt): disabled / unavailable / dead / mounted / paused, `IsOccupied`, action penalty,
 casting a non-damage action (with the action named), the recast guard, or - the most
 interesting one - **no cure is enabled, slotted AND off cooldown right now**, which would
 explain both the silence and the missing heal at the same time.

### Notes
- `EnumerateHealOptions` requires preset enabled, action slotted and action off cooldown. The
 two logged reports showed only 1 and 2 total options available, so the set is thin; if it
 empties, the scheduler returns before doing anything and previously said nothing about it.

## v1.0.4.120 (2026-08-02) [testing]

### Fixed
- **Party members were never healed while the player was moving, and the damage rotation took
 the GCD the moment they stopped.** Diagnosed from `[AllyHealDiag]` rather than guessed:

 allyCures=Occult Cure II<=90 selfHp=83 warranted=False
 remainingGCD=0.00 animLock=0.00 timeMoving=214ms
 S'kalkaya Vanith hp=83% dist=14.2y -> ELIGIBLE

 The target was eligible and the GCD fully up; the cure was refused solely because the player
 had been moving for 214ms. Worse, `warranted` was suppressed in that case, so no hold was
 taken - and the instant the player stood still, the damage rotation claimed the GCD first.
 Movement now counts as a timing block like any other: the intent is registered, the hold is
 taken, and the first still moment goes to the cure instead of a damage cast. The cast is still
 not attempted while moving, since it could only fail. Holding through movement costs the
 damage instants that would otherwise fire while kiting - the right trade for a heal - and the
 hold remains capped at `PhantomHealHoldSeconds` with a `PhantomHealHoldCooldownSeconds`
 cooldown after release.
- **Instant cures were refused by an animation-lock gate that was too tight.** The check used
 `cfg.QueueWindow` (0.3s), but a weave window is roughly 0.6s; a 0.38s lock was observed
 refusing a valid instant self-heal. Now uses `PhantomHealWeaveWindow` (0.6).

### Notes
- Both defects came from the same second log line, which also showed `animLock=0.38` blocking
 the instant heals in the same moment the cast-time cure was blocked by movement.

## v1.0.4.119 (2026-08-02) [testing]

### Changed
- **Reverted the "single critical target triggers an AoE cure" behaviour from v1.0.4.118.** One
 person at 20% is a spot heal, not a reason to spend Occult Cure III. AoE cures once again
 require `PhantomHealAoECount` (2) party members at or below the threshold. The v1.0.4.118
 radius correction is kept - `CountHurtInRange` still measures with `GetActionEffectRange`
 rather than the targeting range, which is 0 for a cure centred on the caster.

### Added
- **`[AllyHealDiag]` - names the filter that rejected an ally heal.** Ally spot-healing fails
 intermittently and static reading cannot distinguish between the possible causes, so the
 plugin now reports it directly rather than leaving it to be guessed at. Throttled to one
 report every 5s, and only when a party member is actually hurt and nothing fired.
 The summary line gives the ally-castable cures currently available with their thresholds
 (or `NONE` if none is slotted or ready), the total option count, self HP, whether a heal was
 warranted, hold state, remaining GCD, animation lock, time moving, and time since the last
 cure. A following line per hurt party member gives their HP and distance and one of: no ally
 cure available; not targetable; carries a do-not-heal status; above threshold;
 `CanUseActionOnTarget = false`; out of range / no line of sight with the engine's code; or
 `ELIGIBLE`, meaning the target was fine and the block is in the timing on the summary line.

### Notes
- Logged at Information, so it appears in `/xllog` without enabling Verbose.

## v1.0.4.118 (2026-08-02) [testing]

### Fixed
- **AoE cures measured the wrong radius.** `CountHurtInRange` filtered party members with
 `GetTargetDistance(chara) > action.ActionRange`. For a cure centred on the caster the
 *targeting* range is 0 - the 15y area is the action's EFFECT range - so every party member was
 excluded and only the caster could ever be counted. Now uses `GetActionEffectRange`, and a
 zero radius is treated as unknown and left unfiltered rather than silently excluding everyone.

### Changed
- **One critically hurt party member now justifies an AoE cure on its own.** Previously an AoE
 needed `PhantomHealAoECount` (2) people at or below its threshold, so a single member at 20%
 fell through to the single-target cures - and if none was slotted, all were on cooldown, or
 the target was outside Occult Cure II's 30y range, nothing happened at all. An AoE cure now
 also fires when the worst party member inside its radius is at or below
 `PhantomHealCriticalHp` (40%).

### Notes
- Heal targeting remains **party members only**, deliberately. Rez continues to cover anyone.
- Remaining reasons a hurt party member can still be skipped, all genuine rather than bugs:
 Occult Cure II is on cooldown or not slotted, they are beyond its 30y range, they are outside
 the 15y radius of the AoE cures, they hold a do-not-heal status, or line of sight is broken.

## v1.0.4.117 (2026-08-02) [testing]

### Fixed
- **The phantom rez never fired.** Occult Raise (Phantom White Mage) existed only in the combo
 path, where it requires the dead player to be the CURRENT TARGET:

 if (IsEnabledAndUsable(Preset.Phantom_WhiteMage_OccultRaise, P755.WHM_OccultRaise) &&
 CurrentTarget.IfCanUseOn(P755.WHM_OccultRaise).IfDead is not null)

 Under DPS autorotation the current target is an enemy, so that condition can never hold. It
 was also absent from `RezParty`'s spell selection, which falls through a job switch ending
 in `_ => 0`; on any job without its own raise `resSpell` stayed 0 and `RezParty` returned
 immediately. And the surrounding gate only ran for healers, SMN/RDM, Chemist Revive or
 Variant - so on Black Mage the rez block was never entered in the first place.
 Occult Raise is now first in the rez-spell selection - instant with a 5s recast, it beats
 Chemist Revive and every job raise, none of which are instant - is cast directly on the dead
 party member like Revive rather than through the Swiftcast path, and is included in the gate
 so the rez block runs on any job that has it slotted.

### Notes
- Same shape as the healing bug: the capability existed but was reachable only through a path
 that assumes a healer or a friendly current target. Chemist Revive was already wired past that
 gate; Occult Raise was not.
- Unchanged: `AutoRez` must be on, rez sickness (status 418) still blocks, and
 `AutoRezDPSJobsHealersOnly` still filters who gets raised on RDM/SMN.

## v1.0.4.116 (2026-08-02) [testing]

### Fixed
- **Emergency healing interrupted a Teleport.** The scheduler cleared the queued action and
 fired immediately, which out of combat means stomping a 5s Teleport or Return cast - and any
 navigation plugin relying on that teleport then falls back to walking. The rule is now: only
 ever clip *our own damage*. A cast in progress is left alone unless its action is
 hostile-targetable, which also protects Limit Break, raises and deliberate manual casts in
 combat. Unknown action ids are treated as protected.
- **The hold's safety release did nothing.** On expiry the timer was cleared and false returned,
 so the very next tick re-took the hold - a permanent suppression with a one-tick stutter
 rather than a recovery. A release now blocks re-holding for
 `PhantomHealHoldCooldownSeconds` (3s).
- **Multiple cures burned on a single dip.** HP does not update until a cure lands, so the next
 tick still saw low HP and fired another. The oGCD self-heals are gated only by animation lock,
 so Occult Heal, Chakra and Unicorn could all go off within about two seconds - and Elixir,
 the largest cooldown in the set, with them. A cure is no longer issued within
 `PhantomHealRecastGuardSeconds` (1.5s) of the previous one.
- **AoE cures fired for people out of range.** `CountHurtBelow` counted the whole party, so
 Cure III / White Wind / Elixir could trigger with the two hurt members across the zone and
 outside the radius. Replaced with `CountHurtInRange`, which checks the action's own range and
 line of sight.
- **The caster was never checked for do-not-heal statuses**, although allies were. Both paths
 now use the same check.

- Out of combat the aggressive machinery is disabled entirely: no queue displacement, no GCD
 hold. There is no damage rotation to race there, so it only ever caused collateral damage.

### Notes
- Found by audit rather than in testing, after four of these shipped as regressions.
- Known, deliberate trade-offs: cast-time cures will not fire while moving (`MovementLeeway` is
 0, so any movement blocks a cast) - the oGCD cures still work; Silence blocks the spells and
 Amnesia the abilities; Elixir is ordered last among the party-wide cures; and in combat a cure
 will still clip the player's own damage cast, which is the trade that makes it reliable.

## v1.0.4.114 (2026-08-02) [testing]

### Fixed
- **v1.0.4.113 stopped phantom healing entirely.** Moving the self-HP check out of
 `OccultCrescent` into the scheduler meant `PlayerHP` was no longer reachable - it is private
 to that class - and it was replaced with
 `GetTargetHPPercent(Player.Object, cfg.HealerSettings.IncludeShields)` without checking the
 two were equivalent. They are not:

 private static float PlayerHP => PlayerHealthPercentageHp; // raw HP%
 GetTargetHPPercent(t, includeShield: true)
 => Math.Clamp(hpPercent + t.ShieldPercentage, 0f, 100f); // HP% + SHIELD%

 With `IncludeShields` enabled that silently redefined every self gate from "raw HP below the
 slider" to "HP plus shields below the slider". Any shield inflates the reading past the
 threshold, so in Occult Crescent - where shields are near-constant - no cure ever triggered.
 The caster now uses `PlayerHealthPercentageHp`, exactly what `PlayerHP` wraps, and allies
 are read with raw `GetTargetHPPercent`. One definition of HP backs every slider, and the
 numbers mean what they say again.

### Notes
- Self-inflicted regression: the substitution was made for convenience and never verified
 against the function it replaced.

## v1.0.4.113 (2026-08-02) [testing]

### Fixed
- **Phantom healing was unreliable: sometimes it healed, sometimes it kept DPSing with the
 party under 50%.** Four separate defects, all in how a cure was chosen and scheduled.
 - *One candidate, hard abort.* The heal pass returned the first matching cure by fixed job
 order. If that action then failed any gate, the whole attempt aborted - no fallback to
 another cure.
 - *Self starved allies.* Ally selection sat in an `else`. Once the caster was below their own
 threshold the ally branch never ran, so a self-cure blocked on timing meant nobody was
 healed - exactly the "me and multiple people below 50%" case.
 - *The race.* On a timing failure the scheduler returned false, `Run` fell through to the
 damage rotation, and the rotation queued over the very window the cure needed. The heal
 landed only when its evaluation happened to fall inside the ~0.3s window first.
 - *AoE never fired.* `Occult Cure III`, `Occult White Wind` and `Occult Elixir` were checked
 after the single-target cures and gated on `GetPartyAvgHPPercent`. Three hurt out of eight
 barely moves an average, so the party-wide cures were unreachable when most needed.

 `OccultCrescent.EnumerateHealOptions` now yields every cure that is enabled, slotted and off
 cooldown, each with its scope (self-only / any ally / party-wide) and slider. The scheduler
 evaluates them in urgency order - free oGCD self-heals, then party-wide AoE once at least two
 members are at or below the threshold (counting bodies, not averaging), then targeted cures on
 whoever is worst off with the caster included in that comparison, then remaining GCD
 self-heals - and fires the first that passes every gate, falling through on any that does not.
 When a cure is warranted but blocked purely on engine timing, the damage rotation is now
 suppressed and any queued damage action cleared until it goes out, rather than handing the GCD
 back. The hold is never taken for a cast-time cure while moving, and self-releases after 4s.

### Notes
- The button-press combo path keeps its own `TryGetPhantomHealAction`, rebuilt on the same
 candidate enumeration so the two paths cannot drift apart.
- `PhantomHealAoECount` (2) and `PhantomHealHoldSeconds` (4.0) are consts, not config.

## v1.0.4.112 (2026-08-02) [testing]

### Added
- **Phantom cures can now be cast on party members.** v1.0.4.111 got emergency healing firing
 in combat but hardcoded the caster as the target, and the heal pass only ever triggered on
 the caster's own HP - so a hurt ally selected no action at all. Occult Cure III and Occult
 White Wind were unaffected, being AoE centred on the caster; the gap was the two
 single-target cures.
 `TryEmergencyPhantomHeal` now resolves a target instead of assuming self: the caster's own
 HP gate is checked first, and only if it declines does `LowestAllyBelow` look for the
 lowest-HP party member under the same threshold. `OccultCrescent.TryGetAllyHealAction`
 supplies the ally-castable cure (Phantom WHM Occult Cure II, Phantom RDM Occult Cure II) and
 the slider governing it, so one number covers both self and ally.
 Ally selection excludes the caster, the dead, the untargetable, anyone carrying a
 `StatusCache.DoNotHealStatuses` entry, and anyone out of range or line of sight, and honours
 `HealerSettings.IncludeShields` when reading HP.

### Notes
- Self is deliberately prioritised over allies: the caster dying helps nobody, and the existing
 sliders were authored as self-preservation thresholds.
- Both self and ally use the same per-cure slider. If those want to diverge they need separate
 config entries; say so and they can be split.

## v1.0.4.111 (2026-08-02) [testing]

### Fixed
- **Phantom healing fired out of combat but never in it.** The cause was scheduling, not
 targeting - which is why the four preceding fixes, all of which addressed targeting, changed
 nothing.
 A phantom cure is emitted by a DPS combo, so it was scheduled as if it were a damage GCD and
 lost that race on a caster essentially every time: `Run` aborts the whole tick whenever
 `QueuedActionId > 0` and the rotation queues nearly every GCD; `ProcessAutoActions` resolves
 AoE presets before ST; `canUse` requires `RemainingGCD <= QueueWindow` for a Spell, a ~0.3s
 sliver per GCD; and the movement bail cancels every cast-time action the moment the player
 moves, with `MovementLeeway` commonly 0. Out of combat all four conditions vanish at once,
 and the cure additionally slipped through `InCombatOnly` via the `BypassBuffs` pre-pull
 branch - it was being allowed through as if it were a self-buff. That is the entire
 in-combat / out-of-combat difference.
 New `AutoRotationController.TryEmergencyPhantomHeal` runs at the top of `Run`, ahead of
 `ShouldSkipAutorotation` and the damage presets, in the same spirit as the existing
 `HealerRaidwideShieldLock` intention-lock. It self-targets, displaces a queued damage
 action, and skips the damage-pacing gates. Safety gates are preserved: action penalty
 (Pyretic / Acceleration Bomb), dead, occupied, mounted, paused, Silence for spells, Amnesia
 for abilities, plus the engine's own animation-lock / recast timing, since ignoring that
 would only make `UseAction` fail.
 `OccultCrescent.TryGetEmergencyHealAction` exposes the existing heal pass to the scheduler.
 The heal pass also no longer returns early out of a weave window, so GCD cures are considered
 whether or not an oGCD heal happened to apply.

### Notes
- Live testing diagnosed the shape of this twice: "RDM has healing logic built in, BLM doesn't"
 and "it casts out of combat, just not in it." Both were correct and both were argued past.
- `[PhantomDiag]` / `[FriendlyDiag]` from v1.0.4.110 are retained (throttled, only below 90% HP)
 and a `[PhantomHeal]` line now records each emergency cast.

## v1.0.4.110 (2026-08-02) [testing]

### Added
- **Diagnostics for phantom healing that fires out of combat but never in it.** Four fixes
 shipped today against this on static reading alone and none of them worked, so this build
 stops guessing and instruments the two layers instead.
 - `[PhantomDiag]` (`OccultCrescent.LogPhantomHealDiag`) - throttled to 10s, only while below
 90% HP. Prints the five duty-action slots the plugin can actually see, then every phantom
 heal candidate with each gating condition: parent preset, child preset, `HasActionEquipped`,
 `ActionReady`, and the HP threshold. Whichever column reads False is the answer.
 - `[FriendlyDiag]` (`AutoRotationController.ExecuteST`) - throttled to 5s, only for actions
 that resolve friendly-only. Prints every gate between resolution and `UseAction`: combat
 state, cast time, `TimeMoving` vs `MovementLeeway`, orbwalker state, the movement bail,
 `canUse`, `inRange`, the range/LoS code, attack type, animation lock, remaining GCD, queue
 window and the queued action id.
 Both log at Information so they appear in `/xllog` without enabling Verbose.

### Notes
- Reported: "it casts out of combat, just not in it." Out of combat the player is stationary with no hostile targeted; in combat the player is moving with one. Two gates key on exactly that difference -
 the `QueuedActionId != 0` early return at the top of `ExecuteST`, and
 `TimeMoving > 0 && castTime > 0` with `MovementLeeway` at 0.0, which kills every cast-time
 action the instant the player moves. Every phantom cure has a cast time. The logging above decides
 between them instead of shipping a fifth speculative fix.

## v1.0.4.109 (2026-08-02) [testing]

### Fixed
- **The v1.0.4.108 friendly-target fix only covered the single-target path.** `ExecuteAoE`
 has its own copy of the execution logic, and it was worse: no `IsHeal` check at all before

 if (cfg.DPSSettings.DPSAlwaysHardTarget && OverrideTarget is not null)
 Svc.Targets.Target = OverrideTarget;

 so a phantom cure resolved through the AoE path had the hard target forced onto the enemy
 unconditionally. `resolvedFriendlyOnly` (usable on self, not usable on hostiles, not
 ground-targeted) now guards that retarget and the `ActionChanging` bypass in `ExecuteAoE`
 exactly as it does in `ExecuteST`. Both execution paths now agree.

### Notes
- Supersedes v1.0.4.108, which was correct but incomplete. If phantom healing is still dead on
 1.0.4.109, the friendly-targeting theory is wrong and the next thing to instrument is whether
 the cure is ever returned by `InvokeCombo` at all - that is a plugin-side log line, not a
 question about the player's setup.

## v1.0.4.108 (2026-08-02) [testing]

### Fixed
- **Phantom healing never landed on jobs with no healing presets of their own.** In
 `AutoRotationController.ExecuteST`, `isHeal` was read from the *preset's* `AutoAction`
 attribute rather than from the action `InvokeCombo` actually returned. A phantom cure
 resolves out of a DPS combo, so it arrived flagged as damage and took the DPS branch:

 if (!isHeal && cfg.DPSSettings.DPSAlwaysHardTarget && mode is not DPSRotationMode.Manual)
 Svc.Targets.Target = target; // hard target forced onto the enemy

 The hard target was slammed onto the enemy immediately before the cast and the cure died on
 an invalid target. Jobs that carry their own healing presets (RDM, SMN, the healers) have a
 heal-flagged path that targets friendly correctly - which is precisely why phantom healing
 worked on Red Mage and never worked on Black Mage or any other pure-DPS job.
 `isHeal` is now derived from the resolved action as well as the preset: an action usable on
 the player but not on the current hostile target, and not ground-targeted, is treated as
 friendly no matter which preset emitted it. Such casts also bypass `ActionChanging`, which
 would otherwise re-derive the action from the pressed damage button and cannot reliably
 reproduce a content-specific replacement.

### Notes
- The first test report identified this - "RDM has healing logic built in, BLM doesn't".
 That was correct and it is the actual root cause. v1.0.4.106 (instant-cast-proc gate) and
 v1.0.4.107 (heal priority vs damage dispatch) are both real bugs found on the way here, but
 neither was what stopped the cure from going off.

## v1.0.4.107 (2026-08-02) [testing]

### Fixed
- **Phantom healing lost to phantom damage on every job, at any HP.** `TryGetPhantomAction`
 dispatches strictly by job - sixteen pre-7.55 handlers, then the eight 7.55 ones - and the
 first handler holding an enabled, slotted, ready action wins outright. Nothing below it is
 evaluated. Priority was therefore a function of job order, not urgency: Phantom Ninja's Fuma
 Shuriken outranked Phantom Red Mage's Occult Cure II regardless of HP, and all four 7.55
 cures sat behind all sixteen pre-7.55 handlers, so a single slotted pre-7.55 damage button
 suppressed 7.55 healing permanently. The HP sliders were always being honoured - the heal
 never got asked.
 New `TryGetPhantomHealAction` runs ahead of all damage dispatch, covering Occult Heal
 (Knight), Occult Chakra (Monk), Occult Unicorn (Ranger), Blessing (Oracle), Occult
 Resuscitation (Freelancer), Occult Potion + Occult Elixir (Chemist), Sunbath (Geomancer),
 Occult Cure II/III (Phantom WHM), Occult Cure II (Phantom RDM) and Occult White Wind
 (Phantom BLU). oGCD heals are checked in the weave window first, then GCD heals, self before
 party, with the party-wide elixir last.
 Every condition is a verbatim copy of the one in its owning job handler - same parent preset,
 same child preset, same slider, same weave gating - so this cannot fire anything that would
 not have fired before. It only lets a heal win a race it was previously losing. The originals
 are left in place and become unreachable once a heal wins here.

### Notes
- Reported in testing: damaged, sliders configured, phantom cure never used. Follow-up to the
 v1.0.4.106 instant-cast-proc fix, which was a real bug but not the one causing this.

## v1.0.4.106 (2026-08-02) [testing]

### Fixed
- **Phantom healing never fired on jobs that hold an instant-cast proc.** v1.0.4.103 added
 the `HoldingInstantCastProc` gate so 1.5s phantom fillers would stop eating a Swiftcast
 the player saved for a raise - but it left every phantom cure BELOW the gate. Occult Raise
 was deliberately placed above it; the cures were overlooked. Worst case is Black Mage,
 where the plugin manages Triplecast itself and so holds the gate shut almost continuously,
 meaning phantom healing never fired at all. Red Mage only looked healthy because Dualcast
 drops every other GCD and left windows.
 Moved above the gate in :
 Occult Cure III + Occult Cure II (`TryGetWhiteMageAction`), Occult White Wind
 (`TryGetBlueMageAction`), and Occult Cure II (`TryGetRedMageAction`). Filler damage stays
 below the gate, unchanged.

### Notes
- Reported in testing: phantom healing worked while playing Red Mage but not Black Mage. The
 phantom job in use was not the variable - the player's real job was, via the proc list in
 `HoldingInstantCastProc` (Swiftcast / Dualcast / Triplecast / Requiescat).

## v1.0.4.104 (2026-08-02) [testing]

### Changed
- Merged upstream Wrath Combo (2 commits): Machinist opener gains a third
 prepull step, and its opener cooldown check now only runs during an active countdown.

### Fixed
- **Monk openers failing when Form Shift was pressed early.** Step 2 is now skipped when
 Formless Fist is active or Form Shift was just used, instead of a flat 30-second
 JustUsed window.
- **Opener fail spam.** The opener-timeout failure check no longer fires while a step is
 being skipped.

## v1.0.4.103 (2026-08-02) [testing]

### Fixed
- **7.55 phantom spells could eat a Swiftcast, Dualcast, Triplecast or Requiescat the player
 was holding.** `TryGetPhantomAction` runs from `ContentSpecificActions`, i.e. on the
 player's own GCD press, so any cast-time phantom spell returned there consumes a held
 instant-cast proc - the one earmarked for a raise, or for Rainbow Drip, or for whatever the
 player's actual job was about to do. The pre-7.55 Time Mage handler has tracked all of these
 since it shipped; inherited none of it. New
 `HoldingInstantCastProc` gate stands the 7.55 jobs down while any of the four is active.
 Six insertion points: White Mage, Black Mage, Summoner, Blue Mage, Red Mage, Necromancer.

 **The gate guards cast-time actions only**, so every instant is untouched - most importantly
 Occult Raise, which sits deliberately *above* the White Mage gate. A held Swiftcast must
 never be the reason a raise does not go out.

 **Why stand down rather than spend, when Time Mage spends?** Cast times. Occult Comet is an
 8.0s cast and genuinely wants a proc, which is why that handler will even press Swiftcast
 itself. In the 7.55 set the longest cast is Megaflare at 6.0s - and Megaflare is Phantom
 Summoner, whose actions all state "Cast and recast timer cannot be affected by status
 effects or gear attributes", so no proc can touch it. Everything else tops out at 2.3s
 (Occult Holy, Occult Cure III, Occult Flare) and most is 1.5s. Nothing here is worth a
 Swiftcast, so the correct behaviour is the opposite of the Time Mage path.

 That Summoner carve-out is also the evidence the interaction is real: a line that specific
 only needs stating because the default is that procs *do* apply to phantom spells. Verified
 on the live Action sheet, present on all five Phantom Summoner actions and nowhere else in
 the set.

### Notes
- Phantom Ninja and Phantom Dragoon are unchanged - every action they have is instant, so
 they were never exposed.
- On Red Mage this does mean phantom damage only fires on the hardcast slot, since Dualcast is
 up every other GCD. That is the intended trade: a Dualcast held for Verraise is worth more
 than a 1.5s phantom nuke.

## v1.0.4.102 (2026-08-02) [testing]

### Fixed
- **Phantom Necromancer was paying the whole cost of its line spells and collecting none of
 the payoff, and could kill the character doing it.** Deep Freeze, Hell Wind, Chaos Drive and Doomsday
 each consume 10% of maximum HP and self-apply Doom for 10s - and those two tooltip lines
 carry *no* "when under the effect of Drain Touch" qualifier, unlike the riders. Only the
 reward is conditional: Drain Touch lifts 300 potency to 400 (350 to 500 on Doomsday) and
 unlocks the 4s time freeze, the petrify chance, the paralysis and Doomsday's enemy-buff
 dispel. `TryGetNecromancerAction` had no Drain Touch check and no HP floor, so it cast all
 four on cooldown: 10% of max HP per cast, a 10-second Doom re-armed each time, and Doom
 clears only on a heal to *full*. New `NecromancerCostIsAffordable` gate requires the Drain
 Touch buff, an HP floor (new `Phantom_Necromancer_HpFloor` slider, default 50%), and that
 Doom is not already active - recasting refreshes the counter but takes another 10%, moving
 full HP further away rather than closer. Doom status `5473` verified against the live sheet
 ("Certain death when counter reaches zero. Effect dissipates once fully healed."); legacy
 row `1769` checked defensively.
- **Phantom Blue Mage fired Occult White Wind exactly when it healed least.** White Wind
 restores an amount equal to the caster's *current* HP, so it is strongest at full and close
 to worthless when low. The gate was party average HP alone - but whatever hurt the party
 usually hurt the caster too, so it triggered at the bottom of its own scaling curve. Now
 also requires the caster's own HP to be at or above a new
 `Phantom_BlueMage_OccultWhiteWind_SelfHealth` slider (default 85%), making it the proactive
 top-up it is designed to be rather than an emergency button.
- **Phantom Red Mage skipped Occult Libra whenever the static nameId table already knew the
 weakness.** Libra's tooltip is "Discern the elemental affinity of enemies, *increasing the
 potency* of elemental attacks that exploit their weaknesses" - if that +30% is gated on the
 debuff actually being applied, then trusting table knowledge instead silently forfeited 30%
 for the entire party on every elemental cast. Libra is instant, 5s recast and weaveable, so
 the cast is nearly free and the forfeit is not. New `TargetHasAnyWeaknessDebuff` keys the
 decision to the live debuff; `TargetWeakTo` keeps using the table, which is still the
 right question when *choosing* a spell.

### Changed
- **Phantom Ninja: Fuma Shuriken now leads on a single target.** Fuma is 230 flat, the scrolls
 are 150 (195 against a matching weakness), so Fuma wins on one target even when the weakness
 lands and only loses once the scrolls' 5y splash catches a second mob. Ordering is now
 decided by `NumberOfEnemiesInRange`; the scrolls still lead at 2+.
- **Phantom Black Mage: the elemental trio now leads over Occult Flare.** A matched weakness is
 520 against Flare's 500. The trio (40s shared) and Flare (60s) are on separate recasts, so
 nothing is lost - Flare still fires, just a GCD later - and with no weakness known the trio
 self-skips through `WeaknessGate` and Flare leads exactly as before.

### Notes
- Reviewed against verbatim 7.55 tooltips and confirmed correct, no change needed: Summoner's
 Thunderstorm-is-wind gate, every shared-recast priority chain, Occult Toad sitting ahead of
 the damage buff gate, Occult Raise, and the Ninja/White Mage defensive set.
- Left deliberately as-is: Earthen Wall (10s), Occult Blink and Occult Jump (2s) are all
 pre-emptive tools used reactively on low HP. They are meant to be pre-planted into a known
 incoming hit, which an autorotation cannot see coming; reactive use is the honest compromise
 rather than a bug.

## v1.0.4.101 (2026-08-02) [testing]

### Changed
- **`/gluttony buff` now leads with Phantom Freelancer's Inquiring Mind, collapsing four
 job changes into one.** Inquiring Mind (Action `46606`, phantom slot 3 =
 `GeneralAction 33`, unlocks at Phantom Freelancer 15) grants every Knowledge Crystal
 party buff in a single cast. Coverage is gated per buff on the level of the *granting*
 job, not on Freelancer - Enduring Fortitude needs Phantom Knight 2+, Fleetfooted
 Phantom Monk 3+, Romeo's Ballad Phantom Bard 2+, Quicker Step Phantom Dancer 2+ - so
 `OccultCrystalBuffs.StartSequence` computes the covered set from live
 `State.SupportJobLevels` instead of assuming all four. Slot, action id and unlock level
 datamined from `MKDSupportJob` row 0, whose `Action` array is slot-ordered: Occult
 Resuscitation 41650 (unlock 5), Occult Treasuresight 41651 (10), Inquiring Mind 46606
 (15), Wisdom on the Winds 49102 (20).
- **The Knight/Monk/Bard/Dancer steps stay queued behind it as a verified fallback, not a
 duplicate pass.** Each skips itself through the existing `FreshSkipSeconds` (1500s)
 check once its buff is genuinely on the player, so the happy path costs one job change
 instead of four; anything Inquiring Mind did not land - an under-levelled job, or a
 cast the server quietly dropped - is still applied the long way. Nothing trusts the
 fast path having worked.
- Freelancer below 15, or no buffing job levelled enough for Inquiring Mind to grant
 anything, logs the reason and falls straight through to the old four-job cycle.

### Internal
- `OccultCrystalBuffs.BuffJob` generalised to `BuffStep`, carrying a `uint` of statuses
 rather than one, so a single step can own several buffs. Freshness-skip and
 cast-success now require *every* status on the step, which means a partial Inquiring
 Mind is correctly not counted as applied and the shortfall falls through. The per-job
 table moved to `CrystalBuff`, which also holds each buff's Inquiring Mind level gate.
- New `OccultCrescent.InquiringMind = 46606` in.

## v1.0.4.100 (2026-08-01) [testing]

### Added
- **Phantom Job support for all eight jobs added in patch 7.55** â€” Ninja, White Mage,
 Black Mage, Dragoon, Summoner, Blue Mage, Red Mage and Necromancer are now driven by
 autorotation inside Occult Crescent. New files
 (rotations, action IDs, status
 IDs) and (elemental weakness support). 47 new presets
 in the reserved range 110090-110136.
- **Elemental weakness gating.** Several 7.55 actions only pay off against a target
 carrying the matching weakness debuff. `TargetWeakTo` checks the live debuff first
 (as revealed by Phantom Red Mage's Occult Libra, action 49094) and falls back to a
 112-entry mob-nameId table. New `Phantom755_RequireWeakness` preset (default on) lets
 users disable the gate and fire elemental actions on cooldown instead.
 The weakness table is adapted from FFXIV-CombatReborn/RotationSolverReborn
 (`StatusHelper.OccultWeaknessByNameId`, commits `2ac940563`..`443f4e0be`).

### Fixed
- **`OccultCrescent.JobIDs` enum corrected for 7.55.** The pre-7.55 placeholder ordering
 was a guess and was wrong. Verified against the game's own `MKDSupportJob` sheet, where
 the row id *is* the `SupportJob` index: Ninja 16, White Mage 17, Black Mage 18,
 Dragoon 19, Summoner 20, Blue Mage 21, Red Mage 22, Necromancer 23. Previously the file
 claimed Summoner 17 / Black Mage 18 / Red Mage 19 / Blue Mage 20 / White Mage 21 /
 Dragoon 22. Removed `BeastMaster` and `Mime` entirely â€” the sheet has exactly 24 rows
 (0-23) and neither job exists. This affected `CurrentJobLevel`, which indexes
 `State.SupportJobLevels[State.CurrentSupportJob]` through this enum, and the job icons.

### Notes
- **This is a deliberate stopgap.** Upstream Wrath Combo had shipped no 7.55 phantom job
 support as of ( @ `96feb63e7`). When it does, this work
 should be dropped and we realign on upstream. Rip-out procedure is documented in the
 header of : delete two files, delete preset range 110090-110136,
 delete one dispatch call, delete the config sliders, revert the enum.
- All action and status IDs were datamined from the live 7.55 sqpack on, not
 copied from another plugin. Action block is contiguous at 49062-49101; Phantom Job
 statuses at 5328-5335; elemental weakness statuses at 5322-5325.
- **Action names are not unique.** `Occult Cure II` is action 49067 on White Mage and
 49093 on Red Mage. Everything here is keyed by explicit ID; do not refactor to
 name-based lookup.
- Phantom Summoner's Thunderstorm is gated on **Wind** weakness, not Lightning, despite
 the name. RotationSolverReborn shipped it as Lightning and hotfixed it in `731446871`.
- Necromancer's Deep Freeze is deliberately not wired to status 4150 ("Deep Freeze"),
 which predates 7.55 and is unrelated. Left unlinked pending in-game confirmation.
- Blue Mage's Occult Aero (49085) auto-upgrades to Aero II (49089) / Aero III (49091) by
 trait and is resolved through `OriginalHook`. Neither upgrade is separately equippable.

## v1.0.4.99 (2026-07-30)

### Changed
- **`/gluttony buff` promoted to production** : removed the per-attempt `[CrystalBuffs]` Dalamud-log diagnostics (GetActionStatus probes + UseAction return logging) that v1.0.4.98 carried for the cast-path investigation, now that the rework is confirmed working in-game. Behavior is otherwise unchanged: hook-bypassed dual cast path, verified buff application, strict phantom-status job confirm, skip-if-fresh, and the chat progress/summary messages all remain.

## v1.0.4.98 (2026-07-29)

### Fixed
- **`/gluttony buff` cast path fully reworked** â€” v1.0.4.86-96 could cycle all four Phantom Jobs and restore the original without a single buff landing. Root-cause hardening, in order of suspicion:
 - **Casts now bypass GluttonyCombo's own `UseAction` detour.** New `ActionWatching.UseActionRaw` invokes the game's `UseAction` via `UseActionHook.Original`, so the plugin's combat gating (`PlayerHasActionPenalty` hard-block, retargeting, queue handling in `UseActionDetour`) can never silently swallow the out-of-combat crystal casts. `ChangeSupportJob` is a native call that never passed through the hook â€” which is exactly why jobs kept switching while casts died.
 - **Dual cast path per buff.** Primary: `ActionType.GeneralAction` phantom slot (Knight/Pray 32, Monk/Counterstance 33, Bard/Romeo's Ballad 32, Dancer/Quickstep 32) â€” verified against BOCCHI's working Buff module and the live 7.5x GeneralAction sheet (rows 31-35 remain "Phantom Action I-V"). Fallback: `ActionType.Action` with the real Action-sheet ids (Pray 41589, Counterstance 41597, Romeo's Ballad 41609, Quickstep 46603), explicit self-target â€” how RotationSolverReborn and our own AutoRotation cast phantom actions. 3 attempts each, 800ms apart, 10s per-job cap.
 - **Success is verified, not assumed.** A cast counts only when the buff status appears/refreshes past the pre-cast snapshot (+60s), replacing the brittle ">=1780s fresh" check. Removed the `GetRecastTime - Elapsed <= 0` gate that could suppress every attempt; the client rejects unusable actions itself and the retry ladder handles it.
 - **Strict job-change confirm.** Phantom-job status first (PhantomKnight 4358 / Monk 4360 / Bard 4363 / Dancer 4805); the `CurrentSupportJob` state byte only counts after holding 1.5s (it can lead the server). 600ms post-confirm settle before casting.
 - **No more force-targeting the crystal** (BOCCHI parity; buffs are self/party casts and an EventObj hard target is at best useless). Jobs whose buff already has >=25min left are skipped without swapping. End-of-cycle summary reports N/M buffs applied.
 - **Full diagnostics.** Every attempt logs `GetActionStatus` + the `UseAction` return to the Dalamud log under `[CrystalBuffs]` â€” if a cast still fails, `/xllog` now states the client's exact rejection code instead of requiring another blind test cycle.

### Notes
- The v1.0.4.96 claim that `ActionType.Action` 41xxx phantom casts are "silently rejected by the client" did not survive source review â€” RotationSolverReborn and Wrath AutoRotation cast phantom actions that way in-game. Both mechanisms are retained; whichever lands first wins.

## v1.0.4.97 (2026-07-29)

### Changed
- **Merged upstream Wrath Combo through `1b984ff00` (upstream 1.0.4.19).** Net delta 35 files, +626/-753. Reconciled via per-file 3-way against base `2072ad38d` with the WrathCombo->GluttonyCombo rename transform: 19 pure-rename (took upstream), 14 clean 3-way, 1 new upstream file, 1 conflicted file.
- Upstream job-rotation updates across SAM, NIN, MNK, MCH, RPR, DRG, BLM, VPR, SGE, WHM (SAM_Helper/MNK_Helper largest reworks: Throwing Daggers, Fleeting Raiju melee-range gating, opener fixes; BattleData updates).

### Fixed
- **Action-history refactor absorbed** : upstream changed `CombatActions` to store `CombatAction` objects; item usage now attributes to the acting player and weave/`ActionCount`/`WasLastAction` read `.ActionID`. Our tree already carried the object form, so the 2 conflicts in resolved to ours for compile-consistency with the surrounding `action.ActionID` sites; upstream's new `ActionSheet.TryGetValue` null-guard merged in cleanly.

### Preserved (local divergences carried across the merge)
- Amnesia/Pacification/Silence gating (`AmnesiaStatusIds`/`HasAmnesia`), 15s raidwide-mitigation gate + `RaidwideTimeRemaining` cast-bar timer, WHM Divine Caress ground-heal targeting, SMN Aegis Uptime, BLU autorotation engine, OccultCrescent phantom-job buff automation.

### Notes
- Nightly upstream-merge run; build clean (0 errors). Safe forks (Dagobert, LazyWTMath, PvPSolver) were no-ops this run.

## v1.0.4.96 (2026-07-28)

### Fixed
- **`/gluttony buff` ran its waits but never cast anything** : buff actions were invoked via `ActionManager.UseAction(ActionType.Action, <41xxx Action-sheet ID>)`, which the client silently rejects for phantom job abilities â€” the state machine waited its delays and moved on with no cast ever firing. Phantom hotbar abilities must be cast via `ActionType.GeneralAction` with per-slot GeneralAction row IDs (31-34), exactly like pressing the phantom hotbar buttons. Slot map: Knight Pray = 32, Monk Counterstance = 33, Bard Romeo's Ballad = 32, Dancer Quickstep = 32. Mechanism verified against BOCCHI's Buff module (github.com/OhKannaDuh/BOCCHI v2.1.2), which performs this same cycle in-game.
- **Job-change confirmation** ( `WaitForJobChange`): now waits for the Phantom Job status (PhantomKnight 4358 / PhantomMonk 4360 / PhantomBard 4363 / PhantomDancer 4805) in addition to the `CurrentSupportJob` state byte, matching how the server signals a completed support-job change; 400ms post-change settle retained.
- **Buff confirmation** ( `CastBuff`): advancing now requires the buff status present AND freshly applied (`RemainingTime >= 1780` of 1800s). Casts retry every 500ms but only when the GeneralAction is off recast (`GetRecastTime - GetRecastTimeElapsed <= 0`), replacing the blind 400ms re-spam. Per-job DuoLog progress lines added so each applied buff is visible in chat.

### Changed
- Per-job timing retuned: 5s job-change timeout (was 3s), 10s per-job cast cap (was 2s blind window), 800ms inter-job settle (was 1800ms); overall sequence timeout raised 60s -> 120s to fit worst-case retries across 4 jobs.

### Notes
- Status IDs unchanged and re-verified against BOCCHI : EnduringFortitude 4233, Fleetfooted 4239, RomeosBallad 4244, QuickerStep 4799.
- Diagnosis source: Antigravity conversation `84b8c16b-8957-41bc-8137-1eacfa4a5ec1` (brain artifacts + 685-step trajectory) plus decompilation/source review of BOCCHI 2.1.2.

## v1.0.4.85 (2026-07-28)

### Changed
- **Synced upstream WrathCombo `b4e7f972f` -> `2072ad38d`** (1 commit, "Fix issue when using items with number of GCDs used"; upstream csproj stays 1.0.4.18). Fork lineage 1.0.4.84 -> 1.0.4.85.
- **Action tracking rework** : `CombatActions` changed from `List<uint>` to `List<(uint ActionID, ActionType ActionType)>`. `LastAction` now only updates for `ActionType.Action` (items no longer overwrite it); the use-counter and `NumberOfGcdsUsed` compare on the tuple so item usage no longer inflates the GCDs-since-combat count openers depend on; the Spell/Weaponskill/Ability category switch + timestamp/heal-throttle bookkeeping is gated under `ActionType.Action`. `OutputLog` is now argument-less and switches on the recorded `ActionType`.
- **Null-safe attack-type lookup** : `ActionAttackType(this uint)` now uses `ActionSheet.TryGetValue(...)`, returning `0` for unknown IDs instead of indexing (avoids a throw on unmapped action IDs).
- **Debug tab** : `DrawStatuses` is now `unsafe` and prints target status Count / NumValid / StatusCapped diagnostics (developer view only; no gameplay effect).

### Merge method
- Per-file 3-way (`git merge-file`, RUNBOOK 3.3) vs WrathCombo-namespace base/theirs blobs, LF-normalized, token-protected forward-rename. **3 files, 0 conflicts.** Diff vs current repo == upstream delta exactly.

### Preserved (fork divergences, token-count verified post-merge)
- PlayerHasActionPenalty 2 (Pyretic/Bomb hard-block), WouldLikeToGroundTarget 2 (WHM ground-heal tank-centering), GluttonyCombo.P 2, WrathOpener 3 - all unchanged; upstream tuple refactor landed with our divergences untouched (they sit clear of the changed regions).
- "Gluttony IPC" / "Gluttony Leased" branding + WrathIPCCallback intact.
- BLU engine, SMN Aegis Uptime, WHM raidwide/ground-heal, 15s raidwide gate, Amnesia/Pacification/Silence untouched this range.

### Notes
- BOM-less LF output (RUNBOOK 9). No touched. 0 residual bare-`WrathCombo` tokens in output. Verified `CustomComboFunctions.TargetIsStatusCapped` / `SafeStatusList` / `StatusManager.NumValidStatuses` already present in the fork before merging the new Debug references.

## v1.0.4.84 (2026-07-27)

### Changed
- **Synced upstream WrathCombo `aede233c6` -> `b4e7f972f`** (7 commits; upstream csproj stays 1.0.4.18). Fork lineage 1.0.4.83 -> 1.0.4.84. Commits: `92a7e0751` countdown check, `c1c8561b1` DNC prepull delays, `65b150d17` DNC opener updates (pot-on-cooldown fix), `3f68c0a6a` DNC refinements (delay -> float), `b455e8147` NIN adjusted-action update, `3621ebf27` back-to-back skip handling, `b4e7f972f` more skip safety.
- **DNC** : opener/prepull delay refinements; prepull delay type changed to float for tighter accuracy; fixed the opener consuming a step when the potion is on cooldown.
- **NIN** : mudra anti-rabbit replacement lookup switched from manual `LastActionInvokeFor` dictionary probing to `actionManager->GetAdjustedActionId(...)`.
- **Openers** : better handling of back-to-back skipped steps + additional skip safety.
- **MCH / RDM / SAM** helper refinements taken from upstream.
- **Items** : added a `Svc.Log.Debug` line when an item is used; minor trim; tweak.

### Merge method
- Per-file 3-way (`git merge-file --diff3`, RUNBOOK 3.3) vs WrathCombo-namespace base/theirs blobs, LF-normalized, token-protected forward-rename. **10 files, 0 conflicts.** Diffstat matches upstream delta exactly (+58/-55).

### Preserved (fork divergences, token-count verified post-merge)
- Pacif 2, Silence 2, Amnesia 2, Pyretic 5, Reflect 4, PlayerHasActionPenalty 3, Raidwide 70, DivineCaress 4, WouldLikeToGroundTarget 13 - all unchanged.
- Pyretic 2, PlayerHasActionPenalty 2, Raidwide 3, WouldLikeToGroundTarget 2, GluttonyCombo.P 2 - all unchanged.
- BLU engine, SMN Aegis Uptime, WHM raidwide/ground-heal, 15s raidwide gate untouched this range.

### Notes
- BOM-less LF output throughout (RUNBOOK 9). No touched this range. 0 residual `WrathCombo` tokens in output.

## v1.0.4.83 (2026-07-26)

### Changed
- **Synced upstream WrathCombo `8f3924ee5` -> `aede233c6`** (1 commit, "Make NIN anti-rabbit optional"; upstream csproj stays 1.0.4.18). Fork lineage 1.0.4.82 -> 1.0.4.83.
- **NIN "Anti-Rabbit" mudra protection is now opt-in.** New preset `NIN_Anti_Rabbit` (id 10056, "Anti-Rabbit Option"). The `InMudra` rabbit-guard in and the mudra queue-clear guard in are now gated behind `IsEnabled(Preset.NIN_Anti_Rabbit)` instead of firing unconditionally.
- Removed a dead commented-out mudra guard in `ActionWatching.CanQueueActionDetour`.

### Added
- Localization `NIN_Anti_Rabbit_Name` / `NIN_Anti_Rabbit_Desc` (resx + Designer accessors).

### Merge method
- Per-file 3-way (`git merge-file`, RUNBOOK 3.3) vs WrathCombo-namespace base/theirs blobs, LF-normalized, plain forward-rename (0 protected / `.API` / `.JobID` tokens in the 5 touched files). **5 files, 0 conflicts.** handled by additive `<data>` injection with XML validation (kept all fork entries).

### Preserved (fork divergences, verified post-merge)
- Pyretic hard-block + `PlayerHasActionPenalty` (2), ground-heal `WouldLikeToGroundTarget` (2), `GluttonyCombo.P` IPC qualifier (2). : BLU_AutoRotation (2), SGE_TankShield, SMN RadiantMaintain (2), WHM_Raidwide_Medica. : "In Gluttony Settings" branding (2) + all SMN / BLU / WHM / SGE entries. Untouched this range: Amnesia / Pacification / Silence / Reflect / Divine Caress / SMN Aegis / 15s raidwide gate / BLU engine.

### Notes
- BOM-less LF output throughout (RUNBOOK 9).

## v1.0.4.82 (2026-07-25)

### Changed
- **Synced upstream WrathCombo `cb50b6040` -> `8f3924ee5`** (12 commits, upstream csproj 1.0.4.16 -> 1.0.4.18). 11 code files merged, 0 added, 0 deleted. Fork lineage bumps 1.0.4.81 -> 1.0.4.82.
- **NIN:** Ten Chi Jin now bypasses simple-mudra remapping in both mudra paths (upstream "simple mudras fix" + "More NIN refinements and fix IPC").
- **VPR:** out-of-range handling - `CanVicewinderCombo` gains `preferRangedWhenOor`; Vicewinder ST combo prefers ranged uptime when Uncoiled Fury / Ranged Uptime enabled; Writhing Snap gated on melee-range only; opener + one-button-checker flow tidied ("VPR gonna VPR", "fix VPR OOR", "range checks").
- **MNK:** chakra usage in the opener fixed ("fix chakra in opener").
- Minor upstream cleanup to,.

### Merge method
- Per-file 3-way (`git merge-file`, RUNBOOK 3.3) against WrathCombo-namespace base/theirs blobs, LF-normalized, token-protected forward-rename. **7 passthrough, 4 clean 3-way, 0 conflicts.**
- Upstream `WrathCombo.csproj` (version/branding = ours) NOT pulled.

### Preserved (fork divergences, token-count verified vs pre-merge)
- Diverged touched files preserved every local token: Pyretic (2) + PlayerHasActionPenalty (2); SuspendLeases (1); BattleData (7) + SuspendLeases (1). `"WrathCombo.json"` config-path literal intact. Untouched this range: Amnesia / Pacification / Silence / Reflect / Divine Caress / SMN Aegis / 15s raidwide gate / SetMaxDistanceToTarget / BLU engine.

### Notes
- BOM-less LF output throughout (RUNBOOK 9). No touched this range.

## v1.0.4.81 (2026-07-23)

### Changed
- **Synced upstream WrathCombo `ad2493662` -> `cb50b6040`** (63 commits, upstream csproj 1.0.4.14 -> 1.0.4.16). 84 files merged, 1 added, 1 deleted. Fork lineage bumps 1.0.4.80 -> 1.0.4.81.
- **Upstream job-rotation tuning** across BRD (standard-opener delayed-weave/skip fix), DRK (opener fix + large `DRK_Config` expansion + `DRK_ActionLogic`), MCH, NIN (TCJ queue), RPR, DNC, PCT, VPR, SAM, PLD, AST (class->job for cards), MNK, SGE, SCH, SMN.
- **New item/potion system.** added; potion configs wired up; updated. "AoE manual ignore" option added to the AutoRotation UI.
- **Custom Action reliability.** Upstream retired (folded into `CustomActionManager`), added reload/hover crash guards, and fixed queueing the wrong action on overwrite. Pronoun service gutted upstream.

### Merge method
- Per-file 3-way (`git merge-file`, RUNBOOK 3.3) against WrathCombo-namespace base/theirs blobs, LF-normalized, token-protected forward-rename. 63 passthrough, 21 real 3-way, 1 add, 1 delete.
- **3 conflicts, all hand-resolved:**
 - (2): (a) `OnActionUsedProvider.SendMessage` -> took upstream's cast removal (`actionType` is already `ActionType`), dropping a spurious `GluttonyCombo.P`-vs-`P` qualifier; (b) preserved our Pyretic / `PlayerHasActionPenalty(true)` hard-block at the top of the send detour while adopting upstream's restructured `ActionType.Action` CustomActions handling (`GetAdjustedActionId` + return-false-on-click), dropping our stale pre-restructure copy.
 - (1): kept our in-place `UnTargetAndDisableForPenalty` checkbox and literal "Pause when no target" label; dropped upstream's relocated IPC-controlled duplicate.
- `docs/`, upstream `WrathCombo.csproj` (version/branding = ours) and `*.DotSettings.user` intentionally NOT pulled.

### Preserved (fork divergences, token-count verified vs pre-merge main)
- Amnesia (15), Pacification (4), Silence (11), Pyretic (18), Reflect (56), Divine Caress ground-heal (14), SMN "Aegis Uptime" (3), SetMaxDistanceToTarget (6), SuspendLeases (5), EnteringInstancedContent (3), RaidwideCasting (5), IsRaidwide (2), BattleData (36), PlayerHasActionPenalty (7). IPC-contract tokens intact (`WrathComboCallback` x4, `###WrathCombo` x2, `"WrathCombo.json"`). `GluttonyCombo.P` 133 -> 132 by design (one spurious qualifier resolved to bare `P`). BLU engine untouched (no upstream counterpart).

### Notes
- 8 merged files validated as well-formed XML post-merge (RUNBOOK 3.3 split-`<data>` hazard). BOM-less LF output throughout.
- Build clean (0 `error CS`); embedded zip manifest, pluginmaster, and template json all set to 1.0.4.81 with this changelog.

## v1.0.4.80 (2026-07-22)

### Changed
- **Synced upstream WrathCombo `0519de6d5` -> `ad2493662`** (5 commits: PR #1235 `DbgStatuses`, PR #1224 `June`, `SafeStatusList`, "Added Status reads as part of reading target info", CODEOWNERS). Upstream csproj version unchanged at 1.0.4.14; our fork lineage bumps 1.0.4.79 -> 1.0.4.80. Only one code file lands in the fork:.
- **Debug tab status-display refactor.** The inline Player Statuses and Target Statuses draw loops were extracted into a shared `private static void DrawStatuses(IGameObject?)` helper that iterates `SafeStatusList` (null-safe), and a new "Statuses" `TreeNode` was added under the target debug tree. Upstream also dropped the old inline Target-Statuses `ICD Tracker` sub-header. Developer-facing diagnostic window only - no autorotation, targeting, or gameplay behavior change.

### Merge method
- Per-file 3-way (`git merge-file -p ours base theirs`, RUNBOOK 3.3) against the WrathCombo-namespace base/theirs blobs, LF-normalized. 0 conflicts. The three upstream hunks (base lines 240-338, 1469-1477, 1527-1532) carry no rename tokens and sit clear of every local divergence, so no forward-rename was required and all fork edits survived verbatim.
- (upstream repo governance) intentionally NOT pulled - out of scope for the fork.

### Preserved (fork divergences carried through unchanged)
- local edits verified present post-merge: "Gluttony IPC" / "Gluttony Leased:" UI branding, `GluttonyCombo.P` qualification (22 sites), no-BOM + LF file conventions.
- All autorotation divergences untouched (this merge touches no rotation code): Amnesia / Pacification / Silence, Pyretic / Reflect penalties, 15s raidwide-mitigation gate, WHM Divine Caress ground-heal, SMN "Aegis Uptime", BattleData, BossMod IPC, BLU engine.

### Notes
- `SafeStatusList` confirmed pre-existing in (not a new upstream symbol) - build-safe.
- Build clean (0 `error CS`); embedded zip manifest, pluginmaster, and template json all set to 1.0.4.80 with this changelog.

## v1.0.4.79 (2026-07-20)

### Changed
- **Synced upstream WrathCombo 1.0.4.14 (`93559998d`) -> `0519de6d5` (autorotperf, PR #1234)** - 13 commits, 14 files, +174/-110. Method: per-file 3-way in WrathCombo namespace + forward Wrath->Gluttony rename (RUNBOOK 3.3), token-protected `fwd` guarding the `WrathCombo.json` literal. `git merge-file`: 11 clean, 2 conflicts, 1 hand file.
- **Autorotation caching (`autorotperf`).** `GetJobAutorots` now caches the computed job->autorotation dictionary (`field`-backed) and only rebuilds when `UpdateDue`, cutting per-frame recompute. Invalidation wired through /.
- ** `TogglePreset` converged to upstream** (delegates to `DisablePreset` instead of inline disable). Our only local delta here was `GluttonyCombo.P` qualification (no behavioral divergence) - took upstream.

### Fixed
- **Opener no longer resets on area transition** (upstream `c8db6f681`). The `WrathOpener.CurrentOpener` reset moved out of the unconditional top of `UpdateCaches` into the `if (onJobChange || firstRun)` guard - reconciled onto our fork's restructured `UpdateCaches` (keeps the early `SelectOpener` and the role-based `SetMaxDistanceToTarget` block).
- **NIN** ( / ): better prevents queueing duplicate mudras on bad ping.
- **Ghimlyt Dark battle data** fix.

### Added
- **Vauthry invulnerability** entries; Custom Actions window resized.
- Debug tab party info now sourced from the group manager.

### Preserved (fork divergences carried through unchanged, token counts verified >= pre-merge)
- Amnesia / Pacification / Silence handling, Pyretic / Reflect penalties (`EnemyHasReflectPenalty`), 15s raidwide-mitigation gate, `IsRaidwide` / `IgnoreRaidwide`, WHM Divine Caress ground-heal targeting, SMN "Aegis Uptime" preset, BattleData subsystem, BossMod IPC (`SetMaxDistanceToTarget` / `SuspendLeases`), `EnteringInstancedContent` tracking. BLU autorotation engine untouched this merge (upstream has none).

### Notes
- Build: 0 errors, 11 pre-existing warnings, 12.6s. LF output per RUNBOOK Â§9. `"WrathCombo.json"` config literal preserved via token-protected rename.

## v1.0.4.78 (2026-07-17)

### Added
- **Upstream BattleData subsystem** ( + per-expansion
 `BattleData_2.0_ARR` through `BattleData_7.0_DT`). Curated per-encounter action-ID tables for
 tankbusters, raidwides, ignore-raidwides (gazes) and invulnerability, exposed via
 `PauseActions` / `IsRaidwide` / `IgnoreRaidwide` / `IsTankbuster` / `IsInvincible`.
 Loaded on territory change.

### Changed
- **Synced upstream WrathCombo 1.0.4.13 (`efe5d828b`) to 1.0.4.14 (`93559998d`)** â€” 68 commits,
 61 files, +2794/-1942. Method: per-file 3-way in WrathCombo namespace + forward Wrath->Gluttony
 rename (RUNBOOK 3.3). git merge-file reported 0 conflicts; the two escalation-flagged files
 converged cleanly (see Notes).
- **`RaidwideCasting` converged with upstream.** Upstream's
 1.0.4.14 `RaidwideCasting` already ORs our cast-bar heuristic
 with `BattleData.IsRaidwide(id)` and adds a `BattleData.IgnoreRaidwide(id)` gaze filter. Our 15s
 raidwide-mit gate and `RaidwideTimeRemaining` are unchanged.
- **`PlayerHasActionPenalty` rearchitected onto BattleData.**
 Adopted upstream's new signature `PlayerHasActionPenalty(bool fromAutorot)`; encounter-specific
 detection (e.g. Clyteum motion-scanner) now lives in `BattleData.PauseActions`, with the
 AccelerationBomb / Pyretic / Misc status scan retained as the fallback branch. Our divergent call
 sites in (x2) and now pass
 `fromAutorot: true` (matches upstream's sole call site).

### Preserved (fork divergences carried through unchanged, token counts verified vs pre-merge)
- Amnesia self-lockout (`AmnesiaStatusIds [5,1092,4210]`), Pacification / Silence handling,
 Pyretic / Reflect penalties (`EnemyHasReflectPenalty`), WHM Divine Caress ground-heal targeting,
 SMN "Aegis Uptime" preset, BossMod IPC (`IsAIActive` / `SetMaxDistanceToTarget`), 15s raidwide gate.

### Notes
- BLU taken-theirs (unprotected since; BLU autorotation is known-broken).
- Build: 0 errors, 11 warnings (all pre-existing). Resolves the nightly-upstream-merge
 escalation (upstream BattleData penalty rearchitecture vs. our divergences) â€” merged cleanly with
 every standing divergence intact.

## v1.0.4.77 (2026-07-11)

### Changed
- **Auto Positionals now skips when the target is targeting the player.** When the
 "Auto Positionals (Melee DPS)" option is enabled, `PositionalMover.MoveToPositional`
 now returns early if the current target has the local player as its target
 (`battleTarget.TargetObjectId == Player.Object.GameObjectId`). A mob focused on the player
 rotates to face the player during repositioning, so the flank/rear can never be reached and the
 mover would otherwise just circle-strafe it. It now holds position and lets attacks
 continue from the front. Complements the existing guards (True North, omnidirectional targets,
 BossMod AI, active player movement input)..

## v1.0.4.76 (2026-07-05)

### Added
- **Amnesia handling (statuses 5, 1092, 4210 â€” "unable to use abilities").** Eureka Orthos /
 deep-dungeon floor enchantments and traps apply Amnesia (1092), disabling all oGCD
 abilities; both rotation modes previously kept trying to use them and stalled.
 - Auto-rotation: `ProcessAutoActions` skips `ActionAttackType.Ability` actions while any
 Amnesia status is present..
 - Manual (button-press) combos: `CanWeave`/`CanDelayedWeave` return false and `ActionReady`
 rejects ability-type actions under Amnesia, so combos fall through to GCDs globally. New
 `HasAmnesia` helper + `AmnesiaStatusIds` in;
 `Amnesia = 5` added to `ALL.Debuffs`.

### Fixed
- **Pacification semantics were crossed since v1.0.4.23.** In-game, Pacification (status 6)
 blocks *weaponskills*; the v1.0.4.23 code skipped *abilities* under Pacification (Amnesia's
 rule keyed on the wrong status). Auto-rotation now skips weaponskill-type actions under
 Pacification..

### Notes
- Combos that return oGCDs without going through `CanWeave`/`ActionReady` are not covered by
 the global gates. Report any job that still stalls on an Amnesia floor.

## v1.0.4.75 (2026-07-02)

### Changed
- **Fork-branding cleanup (user-facing only).** All user-visible "Wrath" references now say
 "Gluttony": Settings tab strings ( en/ja/ko/zh), conflict notices
 ("Gluttony cannot work in this state", "Conflicting Gluttony" header in
 + ), MainWindow conflict tooltip
, "(In Gluttony Settings)" retarget hints (PvP job files +
 ), Debug tab "Gluttony IPC"/"Gluttony Leased" labels.
 Internal identifiers (WrathOpener, `###WrathCombo` ImGui IDs, WrathCombo.API project) are
 intentionally untouched to keep nightly upstream merges clean. "Primal Wrath" (WAR action)
 untouched.
- **Login MOTD no longer fetched from upstream.** `PrintMotD` previously pulled and printed
 (Wrath's news feed) to chat; now prints a local
 "Welcome to GluttonyCombo vX" line only..
- **IPC kill-switch repointed to this repo.** `IPCStatusEndpoint`
 previously read `ipc_status.txt` from the upstream PunishXIV repo, meaning upstream could
 remotely disable Gluttony's IPC (which LazyFateAutomation depends on). Now reads
 (new file, contents `enabled`). Fetch failure
 still defaults to enabled.
- **About tab de-Punished.** Replaced ECommons `PunishGui.AboutTab`
 with a fork credit line + GitHub repo button. Kept the alexisoffline custom-action icon
 credit..
- **Debug dump renamed.** `WrathDebug.txt` -> `GluttonyDebug.txt` (

### Notes
- Part of a fork-branding cleanup pass across all lalalazy forks.
- No rotation/behavior changes.

## v1.0.4.74 (2026-07-02)

### Added
- **Custom Actions** (upstream 1.0.4.10-1.0.4.13): native hotbar action UI with drag/drop slots, per-action icon overrides, and the `/gluttony customactions` command. New, plus 4 targeting-mode icons shipped in the package.
- **OpCode-based health-tick detection** - DoT logic no longer drops targets at 0 HP from natural regen ticks.
- **BLU broken warning**: prominent red banner on the BLU job page and `*** CURRENTLY BROKEN - DO NOT USE ***` prefixes on both BLU Auto-Rotation preset descriptions. BLU auto-rotation is known non-functional in this release.

### Changed
- **Merged upstream WrathCombo 1.0.4.9 -> 1.0.4.13** (~180 commits, 78 files): full DRG rewrite, VPR rewire, MNK Perfect Balance/burst rework + opener, MCH hypercharge/tools/hotshot splits, RPR fixes (soul overcap, Soul of Death refresh, custom-action brick), NIN Buff Rush opener, healer retargeting fixes (WHM/SGE/SCH/AST), plus BLM/SAM/BRD/DNC/DRK/GNB/PLD/PCT/RDM/SMN/WAR updates and BossMod/BMR autorotation-conflict checks (`Data/Conflicts/*`).
- **WHM Liturgy of the Bell** retarget now uses the replaced action (upstream fix) while keeping our RaidwideMedica timing hooks.

### Notes
- All fork divergences preserved: healer raidwide shield/regen system (v1.0.4.55-.73), Pacification/Silence handling, Pyretic/action-penalty hard-block, HP-scaled raidwide gate, SMN Aegis Uptime, Gluttony IPC lease API (`SetMaxDistanceToTarget`/`IsAIActive` retained alongside upstream's reworked BossMod IPC).
- motd URL restored to upstream (previous fork rename had pointed it at a nonexistent repo).

## v1.0.4.73 (2026-07-01)

### Changed
- **STABLE PROMOTION of the healer raidwide rework (testing v1.0.4.55-.72).** Everything validated in live play: SGE shield-first Eukrasian Prognosis + one mit per raidwide (hard intention-lock, v65), SGE tank-shield upkeep, SCH Succor commit-latch through the hard cast (v68), WHM Medica II/III and AST Aspected Helios timed AoE regens - controller-owned, arm-at-detect + fire-by-clock, aimed to complete ~1.2s after the raidwide cast bar so the heal lands on post-hit HP (v69-72).

### Removed
- **All `[RWS]` diagnostic logging stripped** (SGE/SCH/WHM/AST locks in, combo-fire log - clean production build.

## v1.0.4.72 (2026-07-01)

### Fixed
- **AST timed regen now actually fires: arm-at-detect + fire-by-clock (WHM too).** Test logs proved the v71 mechanism worked when it triggered (one perfect `rem=0.27 castS=1.48` Helios) but almost never triggered: the trigger gates were only sampled while `remaining bar <= castS - 1.2s`, a window just ~0.3s wide for AST's 1.5s Helios cast (vs ~1.1s for WHM's 2s Medica - why WHM felt fine and AST didn't). Any mid-GCD moment inside that sliver = total miss. The locks now ARM as soon as the raidwide bar appears (gates evaluated with the whole bar of leeway), schedule an absolute fire time (`bar end + RegenLandDelaySeconds - own cast time`), and fire by the clock. Armed state disarms if the bar vanishes early or the party picks up the HoT another way; movement delays the fire instead of cancelling it..
- Log also showed rotation-cast Heliae coinciding with a detection window being counted as the raidwide regen (bare `COMPLETE` lines burning the 10s gate); with arming now happening at bar start this dedupe only engages in the actual fire window.

### Notes
- New `[RWS] WHM/AST ARM rem= castS= fireIn=` log lines record the scheduled timing for tuning.

## v1.0.4.71 (2026-07-01)

### Fixed
- **WHM/AST timed regen: aim at damage APPLICATION, not the cast bar; measured logging.** v1.0.4.70 aimed the regen to complete 0.5s after the boss cast bar - but raidwide damage applies ~0.6-1.5s AFTER the bar (effect-packet delay, per-spell, not present in the game sheets), so the heal still landed in the gap before the hit. The aim point is now `RegenLandDelaySeconds = 1.2s` after the bar. New `RaidwideTimeRemaining` exposes the actual remaining bar time; the locks use it directly and only apply timed logic when a cast bar exists - VFX/stack-marker detections (which carry no timing) fire immediately instead of pretending to be timed. `[RWS]` issue logs now record `rem=` (measured bar remaining, or "VFX") and `castS=` (our adjusted cast time) so the delay constant can be tuned from live data..

## v1.0.4.70 (2026-07-01)

### Fixed
- **WHM/AST timed regen now completes just AFTER the raidwide hits, not before.** v1.0.4.69 used fixed trigger windows (WHM 2.5s / AST 1.5s) that were wider than the regen's own cast time, so the heal finished ~0.5s before the damage landed (live testing). The trigger window is now computed per-cast: `GetAdjustedCastTime(regen) - RegenLandOffsetSeconds (0.5s)`, i.e. the cast starts late enough that it completes ~0.5s after the boss cast bar resolves, landing the heal + HoT on post-hit HP. Floor of 0.5s (covers Swiftcast/instant edge)..

## v1.0.4.69 (2026-07-01)

### Fixed
- **WHM & AST timed AoE regens now fire reliably under auto-rotation (controller-owned locks).** `WHM_Raidwide_Medica` and `AST_Raidwide_AspectedHelios` previously lived only in the per-job combo-replacement path (`WHM_Helper.RaidwideMedica` / `AST_Helper.RaidwideAspectedHelios`), which under autorot only runs when the DPS combo happens to be invoked inside the short timing window - the same architecture flaw that made the SGE/SCH shields hit-or-miss before v1.0.4.57/.65. Ported both into `AutoRotationController` as `WhmRaidwideRegenLock` / `AstRaidwideRegenLock`, dispatched from `HealerRaidwideShieldLock`, using the proven SCH commit-latch pattern: claim the next GCD via direct `UseAction` (base action via `OriginalHook` + self `GameObjectId`), HOLD the lock through the entire hard cast, and mark the 10s shield-slot gate only on cast COMPLETION. WHM starts Medica II/III at ~2.5s before impact; AST starts Aspected Helios / Helios Conjunction at ~1.5s (fires with or without Neutral Sect). Movement releases an uncommitted lock instead of dead-locking; 4s safety expiry..

### Changed
- **Raidwide mit list no longer burns the timed regens early.** When `WHM_Raidwide_Medica` / `AST_Raidwide_AspectedHelios` are enabled, `HandleRaidwide` skips / in `RaidwideActions` - firing them as generic mits at detect time applied the HoT too soon and made the timed cast skip itself on the party-already-has-the-HoT check.

### Notes
- Combo-path helpers unchanged (manual play still works); `[RWS]` diagnostic logging retained pending healer validation.

## v1.0.4.68 (2026-06-27)

### Fixed
- **SCH raidwide shield: added a commit-latch so the hard cast survives `GroupDamageIncoming` flipping false.** Test logs showed `SchRaidwideShieldLock` issuing Succor once (`cast=True`) then never holding or completing - because `wanted` was gated solely on `GroupDamageIncoming`, which is only true for a brief detection window. The instant it flipped false the lock released mid-cast, the rotation resumed and cancelled the half-started ~2s Succor. Added `_schShieldPending` (mirrors SGE's `_shieldEukrasiaPending`): once Succor is issued the lock stays engaged until the cast COMPLETES (or a 4s safety expiry), so the rotation can't interrupt it..

## v1.0.4.67 (2026-06-27)

### Fixed
- **SCH raidwide shield: hold the lock through the whole hard cast, and mark it done only on completion.** Succor/Concitation is a ~2s hard cast with no instant version (Recitation only removes cost + guarantees a crit; it does NOT grant instant cast), so v1.0.4.66's mark-used-on-cast-start released the lock mid-cast and let the rotation resume while Succor was still casting. `SchRaidwideShieldLock` now HOLDS the lock for the entire cast and calls `MarkRaidwideShieldUsed` only when the cast actually COMPLETES (watched cast-state transition + `JustUsed`), never on start. Also dropped the `GetPartyBuffPercent(Galvanize) <= 50` gate so a Galvanize already on the party (e.g. a tank's Adloquium) can't suppress the raidwide Succor..

## v1.0.4.66 (2026-06-27)

### Fixed
- **SCH raidwide shield now uses the same hard intention-lock as SGE.** SCH's Succor/Concitation was still cast through the per-job combo path (the controller only *held* mitigation for it), so on a tight window it could be skipped entirely - it missed on the very first raidwide in testing. Generalized `SgeRaidwideShieldLock` into `HealerRaidwideShieldLock`; the new `SchRaidwideShieldLock` claims the next GCD for the AoE shield (single hard cast, no Eukrasia two-step) and LOCKS the rest of the rotation until the Galvanize shield is up, then a mitigation weaves in during the cast..

## v1.0.4.65 (2026-06-27)

### Fixed
- **SGE raidwide shield: hard intention-lock so Eukrasian Prognosis ALWAYS follows the Eukrasia.** When the auto-rotation casts Eukrasia for the raidwide shield it now sets a lock and the entire rest of the rotation is suppressed until Eukrasian Prognosis is out - so the Eukrasia can never be spent on Eukrasian Dosis (or anything else) first. The lock waits out any in-progress cast, lets the GCD free up, casts Eukrasia, then casts Eukrasian Prognosis, then releases. `SgeRaidwideShieldLock` in.

## v1.0.4.64 (2026-06-27)

### Changed
- Diagnostic build: `[RWS]` logging now records GCD/casting/moving state at raidwide detection and combo-fire, to see why the 2-GCD Eukrasian Prognosis sometimes can't slot into a tight raidwide window. No behavior change.

## v1.0.4.63 (2026-06-27)

### Fixed
- **SGE/SCH raidwide shield: handed the cast back to the combo path.** The `[RWS]` trace from testing showed the controller's direct shield cast (added in 1.0.4.57) spamming Eukrasia (rejected ~1s while the GCD rolled, then queued) and the 1.0.4.61 Run-hold STARVING the per-job combo - the path that actually casts Eukrasian Prognosis correctly (via the heal-cast routine, which prioritises the shield over Eukrasian Dosis so the Eukrasia is not stolen). Removed `TryRaidwideShield` and the Run-hold; the shield is cast solely by the combo (`RaidwideEprognosis` / `RaidwideSuccor`) and `RaidwideShieldPending` (preset-gated again) only holds the mitigation until the shield lands. Requires the sub-preset on (SGE: SGE_Raidwide -> Eukrasian Prognosis; SCH: SCH_Raidwide -> Succor). One `[RWS]` combo log kept for verification.

## v1.0.4.62 (2026-06-27)

### Changed
- **Diagnostic build.** Added temporary `[RWS]` logging to the SGE/SCH raidwide-shield path (entry state, Eukrasia/Prognosis/Succor cast attempts and their results) so the exact point of failure can be read from the Dalamud log (`/xllog`, filter `RWS`). No behavior change; logging will be removed once the shield sequence is confirmed.

## v1.0.4.61 (2026-06-27)

### Fixed
- **SGE raidwide shield: Eukrasian Prognosis now follows the Eukrasia even when Eukrasia was not already up.** The cast itself was fine - it worked whenever Eukrasia happened to already be up - but when the auto-rotation had to put Eukrasia up first, the DPS rotation immediately spent it on Eukrasian Dosis before the Prognosis follow-up. (That is also why the tank-shield always worked: it fires in 3+ enemy AoE where the rotation uses Dyskrasia, not Eukrasian Dosis.) Fix: while SGE/SCH still owe the AoE shield this raidwide, the rest of the rotation is held for that tick so nothing consumes the Eukrasia between it and Eukrasian Prognosis. `Run` in.

## v1.0.4.60 (2026-06-27)

### Fixed
- **SGE Eukrasian Prognosis now casts under auto-rotation - the self target id was missing.** The working AoE-heal/mit combos cast it via `UseAction(OriginalHook(Prognosis), player.GameObjectId)`: the BASE Prognosis WITH a self target id, which the game transforms into Eukrasian Prognosis. v1.0.4.58 used the base Prognosis but with NO target id (did not fire); v1.0.4.59 added a Retarget/target but on the explicit Eukrasian id - and Prognosis takes no selectable target, so that was wrong. Now mirrors the proven combo cast exactly. SCH Succor also passes the self target id now. `TryRaidwideShield` in.

## v1.0.4.59 (2026-06-27)

### Fixed
- **SGE raidwide shield now casts the Eukrasian Prognosis follow-up.** Eukrasia fired but the second GCD did nothing. The fix mirrors the working tank-shield path (`UpdateSgeTankShield`, which casts Eukrasian Diagnosis): use the explicit Eukrasian Prognosis action id with `Retarget(Self)` and an explicit self target id. Casting the base Prognosis (v1.0.4.58) or the Eukrasian id with no target (v1.0.4.57) did not fire. `TryRaidwideShield` in.

## v1.0.4.58 (2026-06-27)

### Fixed
- **SGE Eukrasian Prognosis now actually casts under auto-rotation.** v1.0.4.57 issued the Eukrasian* action id directly (`UseAction(EukrasianPrognosis)`), which the game won't cast, so the SGE shield never went out. With Eukrasia up the controller now uses the BASE `Prognosis` and lets the game transform it into Eukrasian Prognosis - the same proven pattern the DPS rotation uses for Eukrasian Dosis. The shield also only marks its cooldown when `UseAction` actually succeeds, so a missed cast retries instead of gating itself off. `TryRaidwideShield` in.

## v1.0.4.57 (2026-06-27)

### Fixed
- **SGE/SCH raidwide shield now fires reliably under auto-rotation.** It previously came only from the per-job combo path (needs the `SGE_Raidwide_EPrognosis` / `SCH_Raidwide_Succor` sub-preset AND the right combo invoked that tick), while the mitigations fire from the controller's preset-independent list - so the mit reliably went out but the shield often didn't ("felt like upstream"). The AoE shield (SGE Eukrasia -> Eukrasian Prognosis, SCH Succor) is now cast directly in the auto-rotation controller, FIRST, the same way the mits fire, gated only on raidwide-handling being on (no separate sub-preset needed for auto-rotation). New `TryRaidwideShield` + preset-independent `RaidwideShieldPending` in. The manual heal-combo raidwide feature (still uses the sub-presets) is unchanged.

## v1.0.4.56 (2026-06-27)

### Changed
- **Raidwide shield: removed the cast-interrupt.** SGE/SCH no longer cancel an in-progress hard-cast to force the AoE shield out - cancelling the cast could leave the shield unable to slot in (GCD/animation-lock thrash: "stops casting but doesn't start the shield"). The AoE shield (Eukrasian Prognosis / Succor) is still the highest-priority raidwide action and now slots in cleanly on the next available GCD. Removed `IsHardCastingDamage` + the per-job damage-cast tables and the `Hotbar.CancelCast` call in; the shield-first mitigation deferral (`RaidwideShieldPending`) is unchanged.

## v1.0.4.55 (2026-06-27)

### Added
- **SGE/SCH raidwide "shield-first" reaction.** On an incoming raidwide OR stack, SGE/SCH now fire ONE AoE shield FIRST (Eukrasian Prognosis / Succor) then ONE mitigation, instead of only a single mit. New `RaidwideShieldOnCooldown` (10s) gate in, separate from the 15s mit gate, lets both land on the same raidwide; the shield helpers (`RaidwideEprognosis`, `RaidwideSuccor`) were moved off the mit gate and the combos mark the shield gate only on the actual shield step. Auto-rotation also cancels an in-progress damage hard-cast (Dosis/Broil, scoped via `IsHardCastingDamage`) so the instant shield fires immediately. Applies to auto-rotation and the manual heal combos .
- **WHM `WHM_Raidwide_Medica` (new toggle).** Times Medica II / Medica III so the regen lands as a raidwide/stack resolves (fires at <= 2.5s left on the incoming cast), skipped if the party already has the HoT or while moving.,.
- **SGE `SGE_TankShield` (new toggle, auto-rotation).** While MORE THAN 2 enemies are on a tank, keeps Eukrasian Diagnosis up on that tank (Eukrasia -> Diagnosis, flag-driven so it never hijacks an Eukrasian Dosis), and spends Addersting with Toxikon at cap so the breaking shields don't waste the gauge..

### Changed
- **AST raidwide regen timing.** `AST_Raidwide_AspectedHelios` now fires only once the incoming damage is <= 1.5s from landing so the Aspected Helios / Helios Conjunction HoT recovers the hit, and now also applies the regen without Neutral Sect when the party lacks the HoT..

### Notes
- The SGE/SCH AoE-shield helpers moved off the shared 15s mit gate onto their own 10s shield gate; other healers' raidwide mit behavior is unchanged.
- Hardcoded tunables: shield gate 10s, AST window 1.5s, WHM Medica window 2.5s, tank threshold > 2, Addersting cap 3.
- Testing build.

## v1.0.4.54 (2026-06-19)

### Changed
- **Upstream sync (WrathCombo `main` 1.0.4.9 tip, 3 commits `06877cca..1c7049c64`).** Per-file 3-way merge; all fork divergences preserved.
- **Autorotation override-target lifecycle.** `OverrideTarget` is now cleared automatically when it points at a dead/invalid object (self-wiping getter) and wiped when autorotation is disabled (`if (!cfg.Enabled) OverrideTarget = null;`), replacing the per-early-exit `OverrideTarget = null` cleanups in. Invoke paths now use `OverrideTarget = target ?? OverrideTarget` and pass `OverrideTarget` into range/face/target-id checks.
- **Ability queue window.** oGCD queueing now uses `AnimationLock <= cfg.QueueWindow` instead of requiring `AnimationLock == 0`, so weaves fire more reliably..
- **Target helpers.** `HasBattleTarget` is now null-safe (`CurrentTarget?.IsHostile == true`); `OverrideTarget` getter drops dead targets., (penalty path no longer force-nulls the override).

### Notes
- Preserved fork divergences: 15s raidwide-mit gate, Pyretic/`PlayerHasActionPenalty` + enemy-reflect gating, Pacification/Silence handling, WHM Divine Caress ground-heal, BLU autorotation engine, SMN Aegis Uptime.
- Removed unused `using ECommons.DalamudServices.Legacy;` per upstream.

# Gluttony Combo â€” Changelog

## v1.0.4.53 (2026-06-18)

### Fixed
- **BLU auto-rotation no longer idles when damage spells are available.** The terminal GCD filler
 was a hand-picked list of specific spells; if none matched it returned nothing. It now iterates
 the entire slotted spellbook (`ActiveBLUSpells`) and casts the first off-cooldown, in-range
 damage spell. Only an explicit exclusion set is skipped â€” buffs, heals, mitigation, hard CC,
 knockbacks/draws, suicides/self-damage, instant-KO/%HP gimmicks, and the cooldown-managed damage
 + DoTs the cascade already handles. Any slotted damage spammable is picked up automatically with
 no per-spell configuration.

## v1.0.4.52 (2026-06-18)

### Fixed
- **BLU filler: Bristle now snapshots onto DoTs.** Breath of Magic / Mortal Flame / Song of Torment
 cast Bristle first (when available and not already up) so the DoT is buffed.
- **BLU: Mortal Flame no longer double-applies.** Added a `JustUsed` guard so the permanent DoT is not
 re-cast during the status-application delay (applies to all three DoTs).
- **BLU: Surpanakha dumps all 4 charges.** Once charges cap at 4 it now fires the full chain
 consecutively (ready-flag pattern) instead of a single charge.
- **BLU: Winged Reprobation / Conviction Marcato combo no longer stalls at 2.** The filler returns
 `OriginalHook(WingedReprobation)` so the 3rd stack and the Conviction Marcato payoff resolve. This
 also fixes the rotation stalling after DoTs (it was returning an uncastable raw Winged Reprobation
 at the stack transition).
- **BLU: explicit Sonic Boom terminal filler** so the GCD keeps rolling when everything else is down.

## v1.0.4.51 (2026-06-18)

### Fixed
- **BLU auto-rotation reported "0 active" and never auto-cast.** The `BLU_AutoRotation_DPS`
 preset lacked the `[SimpleCombo]` tag that every other auto-rotation preset carries, so
 `PresetData.ComboType` resolved to `Feature` (a non-combo UI toggle) instead of `Simple`. Tagged
 it `[SimpleCombo]` so it registers as a real single-target auto-rotation combo. Also removed a
 stray `[ConflictingCombos(BLU_MeleeCombo)]` that was added in the previous build.

## v1.0.4.50 (2026-06-18)

### Added
- **BLU mimic-aware auto-rotation (Phases 1-3).** New opt-in single-target DPS auto-rotation preset
 `BLU_AutoRotation_DPS` (`[AutoAction(false,false)]`, replaces Sonic Boom) that reads the current
 Aetheric Mimicry stance and runs DPS / Tank / Healer lanes from one combo. Because the engine's
 heal/tank automation is hard-gated to `CombatRole.Healer`/`Tank` and never runs for BLU
 (magical-ranged DPS), the heal and tank lanes live inside the DPS `Invoke`. New file
; left untouched for upstream-merge friendliness.
- **124 per-ability toggles + tuning sliders** in (was an empty stub).
 Every learnable BLU spell gets a `UserBool` allow-list toggle (rotation on by default; the suicides
 plus Diamondback / Basic Instinct off), grouped under collapsible headers. Sliders: Final Sting boss
 HP%, Cold Fog lead time, party / single-target / emergency heal HP% thresholds, prophylactic mit,
 Surpanakha hold-for-burst window, per-mimic BossMod Reborn distance (Tank/DPS/Healer), DoT refresh
 lead. A second config-only preset `BLU_AutoRotation_Heal` hosts the heal thresholds and gates the
 heal lane.
- **Mimic-aware behaviour.** Pushes BossMod Reborn `MaxDistanceToTarget` per stance on mimic change
 (`ConflictingPluginsChecks.BossModReborn.SetMaxDistanceToTarget`). Tank lane auto-ensures Mighty
 Guard is on and never auto-cancels it (player call); Healer lane heals generously (party-HP% gated),
 emergency-only under DPS/Tank mimic. Moon Flute burst reuses the proven `BLU_NewMoonFluteOpener`
 sequence; Cold Fog -> White Death pre-raidwide window via `GroupDamageIncoming`; Final Sting
 kill-range behind a default-off toggle + HP% slider.

### Notes
- Additive and opt-in - existing manual BLU button-replacement combos are untouched.
- ~18 utility/mitigation spells have toggles but no cascade predicate yet (dormant by design). Final
 Sting currently gates on HP% only (no boss-only check yet); heal triggers use party-average HP as a
 proxy. Tuning to follow after in-game testing.

## v1.0.4.49 (2026-06-18)

### Added
- **Healer raidwide mitigation gating for SCH / AST / SGE.** Raidwide mit oGCDs now respect the
 shared `AutoRotationController.RaidwideMitOnCooldown` window and call `MarkRaidwideMitUsed`
 when they fire, mirroring the existing WHM implementation. Stops the autorotation from dumping
 multiple raidwide mitigations onto a single incoming hit. AST Aspected Helios is intentionally
 exempt (it is a reactive heal cast on need, not a pre-cast mitigation). Files:

## v1.0.4.48 (2026-06-17)

### Changed
- **Upstream sync â€” WrathCombo `main` 1.0.4.8 â†’ 1.0.4.9 (~44 commits, 30 files).** Merged the upstream range `0e6e5a9eâ€¦06877cca6` across job rotations, autorotation, and UI, preserving all Gluttony fork divergences.
 - **MCH:** fixed AoE tools firing incorrectly; Reassemble/Hypercharge handling; helper refactors.
 - **SAM:** adopted upstream's completed ST/AoE rotation rebalance (Getsu/Ka + Fugetsu/Fuka refresh guards on Mangetsu/Oka/Gekko/Kasha). Our fork carried an earlier, incomplete form of the same logic â€” converged to upstream to reduce future merge friction.
 - **SGE:** AoE simple-heal oGCD spread rebalance; autorotation shield check now optional.
 - **BLM:** fixed level-90 Ice phase. **VPR:** early-buff opener. **WAR:** Fell Cleave cleanup + helper tidy. **MNK PvP** update.

### Added
- **Encounter safety / Action Penalty Gaze & Motion handling.** New plus content-specific action checks â€” Windurst Motion/Gaze VFX checks, content-specific fallbacks, Clytemnestra motion-scanner range check.
- **p3 invincible status** added to status handling and Pyretic check moved to post-pre-pull.
- **Healer "Include Shields" autorotation setting** and **DTR bar updates while hidden** (`AutoRotation/*`).
- **Opener DTR bar is now click-to-toggle** the current opener preset.

### Notes
- Upstream WrathCombo `.csproj` advanced 1.0.4.8 â†’ 1.0.4.9; merge base advanced `0e6e5a9e` â†’ `06877cca6`.
- **Fork divergences preserved:** AutoRotation tab keeps the `UnTargetAndDisableForPenalty` plain-checkbox variant + the Auto Positionals (Melee DPS) feature at their existing location; upstream relocated that checkbox to the top of DPS settings, so the relocated duplicate was dropped to avoid a doubled control. Pacification/Silence handling, WHM Divine Caress ground-heal targeting, 15s raidwide-mit gate, HP-scaled raidwide `numberOfCasts`, SMN "Aegis Uptime", and the manual BLU combos all live in files outside this upstream range and are untouched.
- Build clean (0 errors, 9 pre-existing warnings).

## v1.0.4.44 (2026-06-08)

### Changed
- **Upstream sync â€” Auto-Rotation tab UI.** Merged WrathCombo `main` commits `27fcf666` (Update autorot UI) and `0e6e5a9e` (More rewords) into and `Resources/Localization/UI/AutoRotation/AutoRotationUI.{resx,}`.
 - Label rewords: `Checkbox_OnlyInCombat` "Only in Combat" â†’ "Restrict to Combat Only"; `Checkbox_BypassFATETargets`/`Checkbox_BypassQuestTargets` "Bypass Only in Combat for â€¦" â†’ "Bypass for â€¦"; matching `HelpText_PreEmptiveHoT` update.
 - Tab reorganized: added "Combat Settings" and "Automatic Activation Settings" `ImGuiEx.TextUnderlined` headers; combat settings (InCombatOnly, bypass options, delay) render unconditionally instead of being gated behind `P.IPC.GetAutoRotationState`.

### Notes
- Upstream WrathCombo `.csproj` is still 1.0.4.8 â€” these were UI-only commits with no upstream version bump. Merge base advanced cab2ae9e â†’ 0e6e5a9e.
- Preserved fork divergences: `UnTargetAndDisableForPenalty` plain-checkbox variant and the `/gluttony ignore` command string. The tab's `GluttonyCombo.P.`-qualified `UIHelper`/`IPC` calls were collapsed to bare `P.` to converge with upstream (functionally identical; `P` resolves to `GluttonyCombo.P`, as already used in /).
- No autorotation engine, combo, ActionID, or StatusID changes.

## v1.0.4.43 (2026-06-07)

### Added
- **HP% threshold for the Radiant Aegis "Maintain Uptime" feature.** The maintain block now fires only when `PlayerHealthPercentageHp` is at or below a per-mode configurable threshold, instead of unconditionally re-applying whenever the buff was down in combat.
 - new `SMN_ST_RadiantMaintainHP` / `SMN_AoE_RadiantMaintainHP` `UserInt`s (default 90); `DrawSliderInt(0, 100,...)` cases for `Preset.SMN_ST_Advanced_Combo_RadiantMaintain` and `Preset.SMN_AoE_Advanced_Combo_RadiantMaintain`, labeled via `FormatAndCache(Generics.HPPercentageThreshold, RadiantAegis.ActionName)`.
 - maintain block gated on `PlayerHealthPercentageHp <= radiantAegisMaintainHP`; threshold = `flags.HasFlag(Combo.ST) ? SMN_ST_RadiantMaintainHP : SMN_AoE_RadiantMaintainHP` (mirrors the existing Lucid ST/AoE selector).

### Changed
- Default 90%: Radiant Aegis is kept up as a near-constant buffer and only stops topping up at full HP. Set the slider to 100 to restore the previous always-maintain-in-combat behavior.

### Notes
- The overcap block (fire at 2 charges to avoid wasting a charge) is intentionally left ungated by HP.
- Reuses the existing `Generics.HPPercentageThreshold` localization string and mirrors the BLM Manaward HP-threshold pattern (`BLM_ST_ManawardHPThreshold`).

## v1.0.4.42 (2026-06-06)

### Added
- **Enemy damage-reflect / "spikes" pause (Eureka).** Autorotation now stops and targets self when any nearby hostile (the rotation's `DPSTargeting.BaseSelection`) has a reflect / counter / elemental "spikes" status, and resumes once it clears on all mobs. Mirrors the player-side Pyretic handling but scans enemies instead of the player. Built for Eureka's **Gelid Charge** (action 1284 -> Ice Spikes) and **Static Charge** (action 1283 -> Shock Spikes), and also covers the elemental Counter stances used in deep dungeons.
 - new `PausingStatuses.EnemyReflects` FrozenSet, resolved by English status name so every ID variant is caught - Ice Spikes / Shock Spikes / Blaze Spikes + Shocking/Burning/Freezing/Cutting/Burying/Drowning/Unrelenting Counter (status IDs 948-954).
 - new `EnemyHasReflectPenalty` - scans `DPSTargeting.BaseSelection`, and on a hit targets self (`Svc.Targets.Target = Player.Object`), clears `OverrideTarget`, and `UIState.Instance->Hotbar.CancelCast`. Called from `ShouldSkipAutorotation` gated behind `cfg.DPSSettings.UnTargetAndDisableForPenalty`. Added `using FFXIVClientStructs.FFXIV.Client.Game.UI;`.

### Notes
- Reuses the existing "Un-target and stop actions for Pyretics" toggle (opt-in, off by default). Because it also matches the generic Spikes family, a boss with non-lethal elemental spikes could trip the pause while the toggle is on - acceptable for the Eureka / deep-dungeon farming use case. The enemy scan only runs when that toggle is enabled.
- Status IDs identified by datamining the live game Status/Action sheets via Lumina.

## v1.0.4.41 (2026-06-06)

### Fixed
- In-game changelog display: the packaged manifest's Changelog had been stuck at v1.0.4.35 (template was never updated on release), so 1.0.4.36-1.0.4.40 notes never showed in Dalamud. Template + embedded manifest + pluginmaster now synced.

## v1.0.4.40 (2026-06-06)

### Changed
- Synced upstream WrathCombo 1.0.4.6 -> 1.0.4.8 (80 commits, 44 files): job-combo updates (BRD/DRG/MCH/MNK/PLD/RDM/SGE/WAR/WHM), IPC (Leasing/Provider/Search), ActionWatching/StatusCache, localization, debug tab.
- **Raidwide cap converged to upstream:** dropped our hard `AutorotRaidwides >= 1` in favor of upstream's HP-scaled `numberOfCasts` (1 when party healthy, 2 at <=60%, 3 at <=30%). Less future merge friction.

### Preserved
- Our customizations kept: 15s raidwide-mit cooldown gate, WHM Divine Caress ground-heal targeting, Pacification/Silence handling, BLU autorotation engine, SMN 'Aegis Uptime' (Radiant Aegis maintain) preset.

### Notes
- TESTING build pending in-game validation; production stays 1.0.4.39 until promoted. Merge conflicts resolved: (cap->upstream), (took upstream debug UI), (kept both SMN + MCH entries).

## v1.0.4.37 (2026-05-31)
### Removed
- **BLU autorotation ALPHA reverted.** Removed, BLU_ST_AdvancedMode, BLU_Heal_AdvancedMode, the ALPHA warning banner, and the ST Advanced Engine debug readout. Manual BLU combos (Moon Flute Opener, Final Sting, Primal Combo, etc.) are unchanged.
- **DismountOnAbility removed.** The auto-dismount-on-ability-press feature has been removed from ActionWatching and Configuration.

## v1.0.4.35 (2026-05-31)
### Added
- **File-based debug log** writes to `C:\temp\blu-debug.log` on each decision frame of `BLU_ST_AdvancedMode.Invoke`. Controlled by `DebugLogEnabled` static bool (default: true).
- Each log line is a tab-separated record with: timestamp, chosen action + DPET, alternative DPET top-3, all ready oGCDs with potency, all ready GCDs with potency and DPET, DoT up/down status, buff states (MF/BR/WH/TI), Surpanakha dump state (charges, JustUsed), WR chain state (stacks, Winged Redemption status).
- **Cooldown blockers section** logs every slotted spell with CD > 0 that is NOT being cast, with the specific reason: CD remaining, not slotted, melee range required, moving with cast time, shared recast on CD, missing required status.
- File auto-rotates at 5 MB (current ->.bak, new file started). All logging is wrapped in try/catch so failures never crash the engine.## v1.0.4.33

### Fixed
- **Surpanakha charge dump.** Added a dump guard in Invoke and BestWeave so that once the first Surpanakha charge fires, all remaining charges fire consecutively without the engine interleaving other actions. Consecutive uses gain +50% potency each (200/300/450/675 = 1625 total vs 800 spread out).
- **Winged Reprobation chain DPET.** The chain-start value was divided by GcdCost*5 (=12.5), making it too low to ever win priority. Corrected to 296 potency/GCD (total chain 1480 over 5 GCDs), so the chain competes fairly in BestGcd.
- **ReadyGcd cooldown gating.** Spells with a real cooldown (CooldownS > 0 in the catalog, e.g. Magic Hammer 90s, Devour 60s, Ruby Dynamics 30s) now use IsOffCooldown instead of the generic CooldownTotal <= 3f check, preventing them from appearing ready when still on cooldown.
- **Heal preset placement.** Moved BLU_Heal_AdvancedMode (70031) to immediately follow BLU_ST_AdvancedMode (70030) in, matching the layout convention used by other jobs (AST, WHM, SGE, SCH).

### Added
- **Flame Thrower** (11402) added to the spell catalog as a channel (220 potency, cone AoE, 10s channel duration). Previously missing despite being a damaging BLU ability.

## v1.0.4.30 (2026-05-31)

### Complete Rewrite
- **Complete BLU autorotation engine rewrite with full spell catalog.** Replaced the ~317-line partial catalog with a ~730-line engine covering the entire Blue Mage damage kit (100+ spells cataloged). Every candidate spell is now scored by damage-per-effective-time (DPET) with AoE-aware target counting, so the engine naturally transitions from ST to AoE priority based on how many enemies each spell will hit.

### Added
- **AoE-aware scoring.** Every AoE spell multiplies its effective potency by `NumberOfEnemiesInRange(spellId)` so multi-target situations automatically shift priority from ST fillers to AoE nukes without a separate AoE preset.
- **Conditional/gated spells.** White Death (needs Touch of Frost 2494), Divine Cataract (needs Auspicious Trance 2497), and Conviction Marcato (needs Winged Redemption 3641) fire instantly when their enabler buffs proc.
- **Full spell catalog.** All ST fillers (Sonic Boom, Water Cannon, Sharpened Knife, Goblin Punch, Glower, Mustard Bomb, Abyssal Transfixion, Reflux, Matra Magic, Triple Trident, Revenge Blast, Flying Sardine, Blood Drain), all AoE GCDs (40+ spells from Drill Cannons to Candy Cane), all oGCDs (Feather Rain through Being Mortal + Surpanakha), DoTs (Song of Torment, Breath of Magic, Mortal Flame, Aetherial Spark), channels (Phantom Flurry with finisher, Apokalypsis), and self-KO/percent-HP gimmick spells (cataloged but never auto-cast).
- **Movement awareness.** Cast-time GCDs and buff spells are skipped while moving; only instant-cast spells are selected.
- **Shared recast handling.** Being Mortal / Apokalypsis and Magic Hammer / Candy Cane correctly share cooldowns.
- **DPS Mimicry awareness.** Matra Magic scores at 800 potency when DPS Mimicry (status 2125) is active.
- **New BLU_Heal_AdvancedMode preset** (enum 70031). Heal mode raises dead party members (Angel Whisper), heals when anyone drops below 50%% HP (Gobskin, Angels Snack, Pom Cure, White Wind, Rehydration, Exuviation), then falls through to the full DPS engine when nobody needs healing.
- **Expanded debug readout.** Shows buff states, movement, melee range, and per-spell active/ready/AoE/channel flags with enemy counts.

### Notes
- Still ALPHA. Greedy priority (fires on cooldown), no Moon Flute burst window optimization yet.
- Self-KO spells (Final Sting, Self-destruct, Wild Rage) and percent-HP gimmick spells (Missile, Tail Screw, Dimensional Shift, Launcher) are cataloged but never auto-cast.


## v1.0.4.29 (2026-05-31)

### Fixed
- **The Ram's Voice spam + cooldowns never firing (same root cause).** GCD nukes were gated on `IsOffCooldown`, which for an instant GCD just reflects the rolling 2.5s global GCD, so at the decision moment every standard nuke read 'on cooldown' and the engine fell to a 2s-cast filler. Those hardcasts consumed the whole GCD, leaving no weave window -- which is why oGCD cooldowns stopped firing. GCD spells are now gated by `ReadyGcd` (only a REAL cooldown > the GCD blocks them), so instant nukes are selected normally and weave windows return..
- **Surpanakha now fires.** Dropped the max-stack latch (which never triggered if charges were not full); it now fires on any available charge.
- **Mortal Flame double-cast.** Suppression window widened for permanent DoTs so it is not re-applied after the status readback lapses.

### Added
- **Channels implemented (Phantom Flurry, Apokalypsis), not excluded.** Cast on cooldown when stationary and in range, then HELD with a no-op (All.SavageBlade) so no other action cancels the channel; Phantom Flurry fires its 600 finisher just before expiry. Apokalypsis yields to the instant Being Mortal when both are slotted (shared recast).
- **Revenge Blast modeled by its synergy** -- valued at 500 only when HP < 20% (never self-harms to set it up), otherwise treated as the ~50 it is.
- **Debug readout.** Settings -> Debug -> Blue Mage Data -> 'ST Advanced Engine' shows CanWeave, the chosen weave/GCD action, and a per-spell active/ready/charge table for diagnosing what the engine sees.

### Notes
- Still ALPHA, greedy single-target priority.

## v1.0.4.28 (2026-05-31)

### Fixed
- **Breath of Magic (and DoT) spam fixed.** DoT up-detection used the per-TARGET `JustUsedOn`, but Breath of Magic is a cone with no single target, so its cast was recorded against target 0/self and the per-target lookup always missed -- once the debuff readback also lagged, the DoT (worth ~960 DPET vs ~160 for a nuke) won every GCD and monopolized them. Now uses the per-ACTION `JustUsed` timestamp (reliably recorded on every cast) for cadence, with the debuff readback as secondary. Permanent DoTs skip on presence alone..
- **Cooldowns resume.** With the DoT no longer hogging every GCD, the weave lane fires oGCD cooldowns normally again.
- **The Ram's Voice moved to filler-only.** It freezes the target (Ultravibration setup), so it no longer competes for DPS GCDs and is only used when nothing else is available.

### Added
- **Winged Reprobation chain implemented.** Re-added (it was removed in 1.0.4.27). It is a 4-stack chain that resets its own recast and upgrades to Conviction Marcato at max stacks; once the chain is started (1-3 stacks) or Conviction Marcato is ready, the engine finishes it before other GCDs via `OriginalHook`. A fresh chain starts through the normal priority.

### Notes
- Still ALPHA, greedy single-target priority. The DoT cadence backstop is per-action, so on rapid target swaps a DoT may be considered up briefly on a new target (single-target focus for now; AoE/multi-target weighting is a later phase).

## v1.0.4.27 (2026-05-31)

### Added
- **Full damaging-spell catalog for the BLU autorotation.** The engine now covers the entire Blue Mage damage kit (single-target AND AoE), not a curated subset, so it casts whatever damaging spells are actually slotted instead of idling once a few were on cooldown. Added (verified IDs via Garland): Goblin Punch (34563), Mountain Buster (11428), Quasar (18324), Both Ends (23287), Aqua Breath (11390), High Voltage (11387), Glower (11404), Plaincracker (11391), Drill Cannons (11398), 1000 Needles (11397), Stotram (23269), Aetherial Spark (23281), Water Cannon (11385), plus the damaging spells already in constants (Mustard Bomb, Peripheral Synthesis, Ram's Voice, Knight's Tours, Perpetual Ray). AoE oGCDs/GCDs are included because they also hit the primary target and serve as filler..

### Fixed
- **DoT re-application while already up.** Mortal Flame is a permanent DoT, so `GetStatusEffectRemainingTime` returns 0, which defeated the old `remaining > 3s` skip and caused constant re-casting. DoTs are now treated as up if the debuff is detected with time left OR we cast it on this exact target within its own duration (per-target wall-clock via `JustUsedOn`), with explicit handling for permanent DoTs. This also hardens Breath of Magic / Song of Torment against status-readback gaps.
- **Mortal Flame now gets Bristle.** It was mis-tagged as Physical; it deals fire (magic) damage, so it never matched the Bristle path. It is now Magical and is a Bristle target -- and because it is permanent, the Bristle snapshot applies for the whole fight, making it one of the best Bristle payloads.

### Removed / deferred
- **Winged Reprobation removed from greedy auto** -- it is a 3-stack `OriginalHook` combo the flat engine half-fired; it will be handled properly in the burst phase.
- **Channels excluded from greedy auto** (Flame Thrower, Phantom Flurry, Apokalypsis): pressing any other action cancels an active channel, so auto-spamming them loses damage. They need dedicated handling (later phase).
- Self-KO (Final Sting, Self-destruct) and Revenge Blast (needs a low-HP setup) remain excluded by default.

### Notes
- Still ALPHA and greedy single-target-priority (AoE target-count weighting, Moon Flute burst window, heals, and tank/mitigation are later phases). Pure utility/CC/heal/mitigation/buff spells are not auto-cast. A few potencies are approximate and affect only ordering between near-equal options.

## v1.0.4.26 (2026-05-31)

### Fixed
- **BLU autorotation no longer double-casts Mortal Flame (and DoTs generally).** The DoT lane now skips a DoT within `JustUsed` of its last cast, closing the application-delay window where the debuff had not yet registered on the target and the engine re-fired it..
- **BLU autorotation no longer stalls / leaves much of the kit uncast.** P1's catalog was too small, so once the few modeled spells were on cooldown the engine idled. Catalog expanded to the full verified level-80 single-target damage kit (added Winged Reprobation, Eruption, Sea Shanty, plus the previously omitted oGCDs). Melee-range spells (Sharpened Knife) are now gated on `InMeleeRange` so a higher-DPET melee pick can't permanently stall the engine at range. Sonic Boom is the guaranteed filler.
- **Anchor corrected.** `BLU_ST_AdvancedMode` now anchors on the verified Sonic Boom action; the previous Water Cannon anchor used an unverified id and has been removed.

### Notes
- Still ALPHA / greedy single-target only; no Moon Flute burst window, AoE, heals, or tank/mitigation yet. Slotted spells outside the catalog are still not auto-cast -- coverage broadens in later phases.

## v1.0.4.25 (2026-05-31)

### Added
- **Blue Mage single-target autorotation (ALPHA).** New `BLU_ST_AdvancedMode` preset (`[AutoAction(false,false)]`, anchored on Water Cannon) backed by a new potency-priority engine in. Not a fixed rotation: it scores every spell active in the player's spellbook by damage-per-execution-time (potency x current buff multiplier / time cost, where an oGCD costs ~0.6s weave lock and a GCD costs 2.5s), weaves the best damage oGCD when `CanWeave`, maintains DoTs only when absent or about to fall (no clipping), dumps Surpanakha as a full 4-charge bundle via the `SurpanakhaDumping` latch, and only spends a GCD on Bristle/Whistle/Tingle in front of a payload >=400 potency (the "worth-it" gate). Greedy (fires on cooldown). Potencies are the level-80 set, hardcoded in `StCatalog`.
- **ALPHA banner on the Blue Mage section.** `PrintBLUMessage` now renders a red experimental / work-in-progress notice above the BLU feature list.

### Notes
- ALPHA quality: not yet verified in-game. The engine is structurally complete but fine ordering between near-equal options depends on potency values that still need an in-game verification pass. Scope is BLU single-target only -- Moon Flute burst window, AoE, heals, and tank/mitigation are not implemented yet, and no other job is affected. Existing manual BLU feature combos are unchanged.

## v1.0.4.24 (2026-05-30)

### Changed
- Gluttony combo priority adjustment in the Ifrit phase; version bumped to 1.0.4.24. (CHANGELOG entry backfilled in v1.0.4.25 to close the narrative gap.)

## v1.0.4.23 (2026-05-30)

### Added
- **Pacification handling (status 6).** Autorotation now detects Pacification on the player and skips oGCD abilities, falling through to GCD weaponskills. Implemented in by checking `ActionAttackType.Ability` against the next-action's `ReplaceSkill!.ActionIDs.First` and `continue`-ing to the next priority. New `Pacification = 6` constant added to `Debuffs`.
- **Silence handling (status 7).** Autorotation tries to clear Silence with Echo Drops (item 4566, +1,000,000 HQ offset) when off cooldown; if Echo Drops are unavailable, skips spells and falls through to weaponskills. Same location, gated on `ActionAttackType.Spell`. New `Silence = 7` constant added to `ALL.Debuffs`.
- **DismountOnAbility toggle (default ON).** Auto-dismounts when the plugin tries to fire an ability (`ActionType.Action`) while the player is mounted (`ConditionFlag.Mounted` or `RidingPillion`). The triggering press is swallowed -- user re-presses after dismount completes. Renders in the settings UI under Rotation Behavior Options via the existing `[SettingCategory]` / `[Setting]` attribute system. Originally drafted in the May 27 handoff; finally shipped here in `UseActionDetour` and.

### Fixed
- **Hardcoded version regression repaired.** The earlier `b30be61a1` feat commit set `<Version>1.0.4.8</Version>` in the csproj (carried over from a copy-pasted script template), which is *lower* than the previously shipping v1.0.4.22. Dalamud only offers updates when the manifest `AssemblyVersion` is higher than installed, so every existing user was stranded on 1.0.4.22 without the new debuff handling. Corrected to 1.0.4.23 in follow-up commit `8859aed55`. csproj, `pluginmaster.json`, embedded `GluttonyCombo.json`, and `latest.zip` all consistent.

### Notes
- This release bundles two distinct features (debuff handling + DismountOnAbility) because the dismount work from May 27 had never actually been committed. They share no code.

## v1.0.4.22 (2026-05-21)

### Added
- **Dynamic BossMod / BossModReborn target-distance adjustment on job change.** New `SetMaxDistanceToTarget(float)` IPC helper in reaches into BossMod's internal `_ai.Config.MaxDistanceToTarget` field via reflection (`GetFoP` / `SetFoP`). Wired into `onJobChanged` to set role-appropriate distances:
 - Tank, MeleeDPS -> `3f`
 - Healer -> `15f`
 - RangedDPS, MagicalDPS -> `20f`
- Falls back silently if BossMod isn't loaded or the field reflection fails.

## v1.0.4.21 (2026-05-21)

### Changed
- **Merged WrathCombo 1.0.4.6+ upstream into `CanQueueActionDetour`**. The detour now computes additional-recast-group remaining time directly from `additionalRecastGroupDetail->Total - Elapsed` and blends it with the main recast group via `Math.Max`, instead of the older charges-based `CooldownTotal / charges - CooldownElapsed` math. More accurate queueing window detection during oGCD weaves. The `QueueAdjust` config now controls the *threshold* (default 0.5s when disabled) rather than gating the detour itself.

### Added
- **Locale resource DLLs** shipped with the upstream merge: `latest/de/`, `latest/fr/`, `latest/ja/`, `latest/ko/`, `latest/zh-Hans/`, `latest/zh-Hant/` -- each with a satellite `GluttonyCombo.resources.dll`.

## v1.0.4.20 (2026-05-21)

### Added
- **Dark Knight (DRK) Blackest Night (TBN) Enhancements**:
 - Automatically casts TBN when an incoming tankbuster is detected (uses `HasIncomingTankBusterEffect`).
 - Automatically casts TBN on cooldown during trash pulls (when 3 or more enemies are targeting the player), bypassing the normal health threshold gates.
 - Added new target utility helper `EnemiesTargetingPlayerCount` to reliably track current hostile aggro count.

## v1.0.4.19 (2026-05-18)

### Fixed
- **Targeting loop during Pyretic.** Pyretic damage stopped in v1.0.4.17 but Gluttony autorotation kept running because the `NoActStatus` hardcoded ID list (960 / 1387 / 2127) didn't match the latest dungeon's Pyretic variant. `Run` kept swapping targets, AutoDuty cleared them, `Run` swapped back.
- **Swapped `NoActStatus.Active` for Wrath's `CustomComboFunctions.PlayerHasActionPenalty`** at both call sites. Builds the Pyretic lookup dynamically from Lumina's status sheet by icon (215647) plus encounter-specific IDs, plus Acceleration Bomb expiry timing.
- **Deleted ** - superseded.
- **Cleaned up the duplicate `using GluttonyCombo.Data;` lines** in (v1.0.4.17 patch script bug).

## v1.0.4.18 (2026-05-18)

### Fixed
- **Gluttony auto mode now works while AutoDuty is running a duty.** The v1.0.4.13 `ShouldYield` gate at `ShouldSkipAutorotation` shut down Gluttony for the entire duration of AutoDuty operations (combat, navigation, all of it), not just during mechanics. Seen in normal play: auto mode did nothing while AutoDuty was active, then resumed the second AutoDuty stopped. Gate removed. Pyretic / Acceleration Bomb safety from v1.0.4.17 remains intact via `NoActStatus` at both `ShouldSkipAutorotation` and `UseActionDetour` - the actual protective mechanism. The AutoDuty yield was a workaround for the same problem with collateral damage; cutting it lets autorotation do its job during normal combat phases.

### Notes
- IPC subscriber stays instantiated. Cheap to keep around in case we want a finer-grained gate later (e.g., yield only on specific untarget mechanics), without re-introducing the broken blanket yield.

## v1.0.4.17 (2026-05-18)

### Fixed
- **Pyretic / Acceleration Bomb safety (was killing the player).** v1.0.4.13 added an AutoDuty-yield check at `ShouldSkipAutorotation`, but Gluttony was still firing actions during Pyretic via two paths the yield didn't cover: (a) AutoDuty's already-in-flight queued action draining after the status lands, and (b) Gluttony's `UseActionDetour` intercepting and combo-replacing the call. Verified in live play on the first boss of the latest dungeon. New helper checks for status IDs 960 (Pyretic) and 1387/2127 (Acceleration Bomb), and is now gated at both `AutoRotationController.ShouldSkipAutorotation` (suppresses plugin-driven autorotation) and at the top of `ActionWatching.UseActionDetour` (returns `false` to swallow any UseAction call entirely while the status is active, no matter who queued it).

### Removed
- **Hold-to-Repeat is gone.** Moved to a standalone plugin (LazyPress, coming separately) so it doesn't ride along with the combo plugin. Removes `Configuration.HoldToRepeatEnabled`, the `OnFrameworkUpdate` block, the `ActionWatching.OnActionSend` subscriber, and the `_holdLastUserPressTickMs` / `_holdSelfFireWindowEndMs` trackers.

## v1.0.4.16 (2026-05-18)

### Changed
- **Hold-to-Repeat re-implemented as event-driven button-state detection.** The v1.0.4.15 version still used `TimeSinceLastAction` as a proxy for "button still held," which was fragile in practice. The new implementation subscribes to `ActionWatching.OnActionSend` and uses the game itself as the held-button oracle: while the user holds a hotbar button, the game's input layer queues an auto-fire at each GCD which keeps our press tracker fresh; when the user releases, the game stops queueing and the tracker goes stale within 350ms. A short self-fire suppression window (80ms) prevents our own `UseAction` call from feeding back into the tracker and looping forever. Removed the v1.0.4.15 self-cooldown gate (no longer needed).
- **Subscribe/unsubscribe wiring**: `ActionWatching.OnActionSend += HoldToRepeat_OnActionSend` added next to the `AutoDutyIPC = new` init; matching unsubscribe in `Dispose`.

### Notes
- Still default-OFF. Enable under Main UI Options > Hold to Repeat.
- The 350ms gate is set wider than a frame interval but tighter than half a GCD, which catches every game-side queue refresh while held but releases promptly on let-go.

## v1.0.4.15 (2026-05-18)

### Fixed
- **Install/Update failure (CRITICAL)**: `pluginmaster.json` advertised AssemblyVersion 1.0.4.14 but the bundled `GluttonyCombo.json` inside `latest.zip` reported 1.0.4.12 - the csproj `<Version>` was never bumped in v1.0.4.13 / v1.0.4.14. Dalamud rejected the install with a manifest mismatch and silently uninstalled the plugin on attempted update. csproj `<Version>` is now `1.0.4.15` and `pluginmaster.json` matches.
- **AutoDuty IPC integration (was a no-op)**: subscribed to `AutoDuty.isRunning` / `AutoDuty.isPaused` / `AutoDuty.currentState` - none of which AutoDuty exports. Every call threw, `SafeInvoke` swallowed the error, `ShouldYield` was `false` forever, and the targeting-loop fix from v1.0.4.13 never actually engaged. Rewritten using the project's `ReusableIPC` pattern with the correct PascalCase IPC names (`AutoDuty.IsStopped`, `AutoDuty.IsNavigating`); `ShouldYield` is now `IsEnabled && !IsStopped` so Gluttony yields rotation + targeting whenever AutoDuty has the wheel.
- **Hold-to-Repeat runaway**: the v1.0.4.13 gate was `TimeSinceLastAction < 1500ms`, which would self-perpetuate (each plugin re-fire resets the timer) and could spam an action indefinitely. Tightened the window to 400ms and added a 2600ms self-cooldown so at most one assist fire per GCD cycle, with hard stop the moment the user stops feeding fresh button presses.

### Notes
- Hold-to-Repeat remains disabled by default and is still time-based; a future revision will hook `UseActionDetour` for true button-state detection.

## v1.0.4.14 (2026-05-18)

### Added
- **Hold to Repeat**: New toggleable option (Main UI Options > Hold to Repeat) that continuously fires the last combo-replaced action while the hotbar button is held. Automatically respects GCD, animation lock, and casting state. Stops immediately when the button is released.

## v1.0.4.13 (2026-05-18)

### Fixed
- **AutoDuty IPC Integration**: Added AutoDuty IPC subscriber to detect when AutoDuty has paused for mechanics (Pyretic, Untarget, etc.). Gluttony now yields autorotation and target acquisition when AutoDuty is in control, preventing the targeting loop where AutoDuty clears the target and Gluttony immediately retargets.
 - New file:
 - Patched: â€” initializes and disposes AutoDuty IPC
 - Patched: â€” checks `AutoDutyIPC.ShouldYield` in `ShouldSkipAutorotation`

---
*Previous versions: see release tags on GitHub.*
