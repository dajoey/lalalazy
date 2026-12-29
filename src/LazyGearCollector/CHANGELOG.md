## v0.0.2.8 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.2.7 (2026-12-29)
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.0.2.6 (2026-11-16) [testing]
- The collector window no longer re-plans every frame.

## v0.0.2.5 (2026-11-15) [testing]
- The window was polished for the real in-game font and scale: text no longer clips or sits against card borders.
- The window uses a branded top bar with Overview, Roles and Settings, a status pill and a close button, plus a page header and a two-line status footer.
- Overview shows progress cards, a role progress list and a requirements card beside the settings.
- Role pages list each piece with its owned state and the materials still needed, with long material names shown in full.
- Search results open in a floating list under the search box so the page does not shift while typing, and narrow windows collapse the page choices into a dropdown.

## v0.0.2.4 (2026-11-15) [testing]
- The collector window now presents role progress, material requirements, ownership and collection settings in a responsive card-based layout with custom navigation, a close button and search across roles and pages. Collection planning, ownership scanning, shop and trade-up logic, saved settings and hub quick controls are unchanged.

## v0.0.2.3 (2026-11-14) [testing]
- The plugin windows have been rebuilt on the shared LalaUiKit: one consistent layout with themed section headers, unified spacing and colour accents. All settings and behaviour are unchanged, and existing configuration loads as-is.

## v0.0.2.2 (2026-11-10) [testing]
- Rebuilt against the Dalamud 15.0.4.0 payload for game patch 7.58. No functional changes.

# LazyGearCollector â€” Changelog

## v0.0.2.1 (2026-10-03) [testing]
### Added
- **Quick controls for the Lazy Hub window.** The plugin now offers whether the saddlebag and retainers count and the target tier to Lazy Hub (`/lazy`) over Dalamud IPC, so they can be changed from one window next to the other lalalazy plugins. Each change does exactly what the matching setting in the plugin's own window does.
### Notes
- Testing channel only; the production channel is unchanged.
- Without Lazy Hub installed the plugin behaves exactly as before.

## v0.0.2.0 (2026-09-05)

- Added the in-game "What's new" popup. After Lazy Gear Collector updates, its changelog now opens once inside the game so the changes are visible without a trip to GitHub. It waits until the character is logged in and out of combat, duty, cutscenes and zoning; closing it (Got it, X or Escape) marks it read. Type `/lazygear changelog` any time to reopen it.
- No change to collection tracking: the Phantom Vision set, tier detection, ownership counting and the remaining-cost figures are all unchanged.

## v0.0.1.0 (2026-07-30)

### Added
- **First release.** Tracks upgradable gear collections: which pieces are owned, what tier each one
  is at, and exactly what it costs to finish.
- **Phantom Vision (Occult Crescent: North Horn, patch 7.55)** as the first collection â€” 7 role sets
  x 5 armour slots x 4 tiers (base / +1 / +2 / +3), 140 item IDs.
- **Runtime shop-derived pricing.** `ShopGraph.cs` builds a reverse index over the entire
  `SpecialShop` sheet at load ("what trades produce item X, at what price"), and
  `FamilyProvider.cs` walks it to discover every tier's cost. No item IDs, prices or set contents
  are hardcoded, so the numbers stay correct when Square Enix retunes a patch.
- **Arcanaut's trade-up detection** (`Planner.DetectShortcut`). Arcanaut's +1 and +2 exchange into
  Phantom Vision +1/+2 for free. Base Arcanaut's has no exchange, so the planner also spots the
  two-step route â€” upgrade it in South Horn first, then trade in â€” which saves 4,000 Silver Obols
  and 3 Fixative per piece over buying into the set fresh.
- **Ownership scanning** across bags, armoury chest and equipped gear (live), plus opportunistic
  snapshots of saddlebag and retainer containers, replayed from config with a "last seen"
  timestamp so the UI never passes off remembered data as live.
- Role roster UI with click-through to per-piece detail, a wallet strip, per-role and
  whole-collection shortfalls, and a selectable goal tier. `/lazygear` to open.

### Notes
- **The glamour dresser cannot be enumerated** at Dalamud API level 15 â€” `MirageManager` exposes
  only `RestorePrismBoxItem`, with no readable item array. Pieces parked in the dresser will show
  as missing. This is stated in the UI rather than silently undercounted.
- `ItemCostsStruct.CostType` is honoured when reading shop costs. `CostType == 0` means the cost
  row is a real Item; `CostType == 2` is a special-currency *index*. Treating type 2 as an item is
  what makes tomestone shops decode as nonsense like "Ice Shard x495" â€” those rows are skipped.
- Reference data behind this release, including the full item-ID matrix and the shop table, is in
  the Cowork FFXIV Mods workspace as `north-horn-datamine.md`.

### Verification
- Release build: 0 warnings, 0 errors.
- The set-construction and pricing logic was re-implemented independently against a raw Lumina dump
  of the live 7.55 sheets and asserted: 35 chains / 140 items / 7 roles x 5 slots, tiers 0-3
  complete, currencies resolve to exactly {Enlightenment Silver Obol, Final Final Fixative},
  base = 4,000 obol, upgrades = 3 / 4 / 8 Fixative, trade-ups present only at +1 and +2 and only
  from Arcanaut's, collection total = 140,000 obol + 525 Fixative. 18/18 checks passed, including a
  negative control for the lazy-regex family-split bug caught pre-release.
