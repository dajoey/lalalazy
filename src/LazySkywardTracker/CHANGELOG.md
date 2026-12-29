## v0.0.3.10 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.3.9 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.3.8 (2026-11-16) [testing]
- The tracker window now says when progress tracking is offline instead of showing empty bars.

## v0.0.3.7 (2026-11-15) [testing]
- The completed-jobs count stays visible in short windows.
- Progress bars of finished jobs are visibly different from ones still in progress.
- The inventory projection tooltip is reachable in the narrow layout.
- The What's new window and the Report a problem popup now use the same custom window style as the plugin windows.

## v0.0.3.6 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- Job rows and the Refresh button keep a clear margin inside their card edges, so the points text no longer sits against the border.
- Job rows are compact and vertically centred, with the job, achievement, progress bar and points aligned on one line.
- Stat cards show a larger value at the same height; cards with a real ratio get a green progress bar and the inventory card shows no empty track.
- The header has a bordered brand chip, a rounded status pill with only the state word and a drawn close button with a Close tooltip; log-in and no-data messages are tinted, rounded notices, and the footer stays visible even at the minimum size.

## v0.0.3.5 (2026-11-15) [testing]
- The tracker window now has a close button in its header, placed beside the status pill, and the redundant outer scrollbar is gone. The job list keeps its own scrolling for narrow windows. Tracking, settings, commands and refresh behaviour are unchanged.

## v0.0.3.4 (2026-11-15) [testing]
- The tracker window shows job progress, inventory projections and completion state in a responsive card-based layout: a custom header without the native title bar, summary and job-progress cards, job rows that adapt to the window width, and a persistent footer with the live state. Tracking, settings, commands and refresh behaviour are unchanged.

## v0.0.3.3 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.0.3.2 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# Changelog â€” Lazy Skyward Tracker

## v0.0.3.1 (2026-10-04) [testing]

- Fixed a rare game crash when the plugin updates while the game is running: while the achievement-progress hook is active and the plugin is updated again, it is disabled only after any call still inside it has finished, so a call can no longer land on a hook that is already gone. Skybuilders' point tracking is unchanged.
- Testing channel only; the production channel is unchanged.

## v0.0.3.0 (2026-09-05)

- Added the in-game "What's new" popup. After Lazy Skyward Tracker updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/lazysky changelog` any time to reopen it.
- No change to tracking: Skybuilders' points per job, the achievement progress read and the Diadem crediting all work exactly as before.

## v0.0.2.2 (2026-06-26)

### Fixed
- **Gathered Diadem items are now credited to the correct gathering class.** Miner
  vs. Botanist was decided by a fragile item-name keyword heuristic
  (`LooksLikeMinerItem` in `InventoryScanner.cs`, matching "ore/stone/sand" etc.),
  which misfiled every quarried Miner material that lacks such a keyword â€”
  Spring Water, Truespring Water, Cloud Drop Water, Basalt, Jade, Lutinite, Alumen,
  Clay, Granite, Silex, Ice Stalagmite, Fossil Dust, Basilisk Egg, and the Umbral
  Levinshard / Levinite / Magma Shard line â€” into the **Botanist** projection.
  18 point-bearing Miner items (Grades 2-4, including their Artisanal forms) were
  affected, so mining those collectables moved the Botanist bar instead of Miner.

### Changed
- **Class is now read from the game's own data.** `BuildGathererLookup` derives the
  achievement from the `HWDGathererInspection` row index (row 1 = Miner -> 2515,
  row 2 = Botanist -> 2518, row 3 = Fisher -> 2521) instead of guessing from the
  item name. The `LooksLikeMinerItem` heuristic was removed.

### Notes
- No change to which items count or their point values. Raw, non-collectable node
  materials (e.g. Grade 4 Skybuilders' Iron Ore) still award 0 Skyward achievement
  points per the game's `HWDGathererInspection` data â€” they yield Skybuilders'
  Scrips, not Pteranodon progress, so they correctly do not move any bar.
