# ![](https://raw.githubusercontent.com/dajoey/lalalazy/main/LalaImages/repo-icon.png)

# lalalazy — FFXIV Dalamud Plugins

A collection of Dalamud plugins for Final Fantasy XIV, maintained by [dajoey](https://github.com/dajoey).

## Plugins

| Plugin | Description | Status |
|--------|-------------|--------|
| **Gluttony Combo** | XIVCombo for very lazy players. Condenses combos and mutually exclusive abilities onto a single button — and then some. Fork of Wrath Combo. | Production 1.0.4.340 · Testing 1.0.4.347 |
| **PvP Solver** | Auto-rotation for PvP combat. All jobs. Activates automatically in PvP zones. Designed to run alongside Gluttony Combo. | Production 0.1.2.18 · Testing 0.1.2.41 |
| **Lazy Market Companion** | Auto-lists your always-sell items through your retainers (bags + retainer inventory, configurable stack size / reserve), matches board prices, optional AutoRetainer hook. Successor to Dagobert Price Matcher. | Production 0.2.8.26 · Testing 0.2.8.29 |
| **AutoPotion** | Auto-uses HP potions and deep dungeon regen potions at configurable HP thresholds. | Production 0.2.5.10 |
| **Armoire Auto-Fill** | Per-dungeon view of armoire-eligible gear pieces you're still missing. Detects in-armoire, in-inventory, and equipped state. | Production 0.5.7.6 |
| **Lazy WT Math** | Adds row probabilities to the Wondrous Tails display along with the average probability of what would happen if you shuffled. Fork of EzWondrousTails. | Production 3.2.3.8 · Testing 3.2.3.17 |
| **Lazy Currency Spender** | Finds the best way to spend your tomestones, scrips, and Poetics — backed by live Universalis market prices. Surfaces tomestone gear and missing collectibles you can buy. Fork of CurrencySpender. | Production 1.3.1.8 · Testing 1.3.1.9 |
| **Lazy Fate Automation** | Fully automated FATE grinding utilizing vnavmesh, lifestream, and Gluttony Combo. | Production 0.0.3.14 · Testing 0.0.3.15 |
| **Lazy Skyward Tracker** | Track your Skybuilders' (Skyward) points for all jobs toward the Pteranodon mount. | Production 0.0.3.7 · Testing 0.0.3.8 |
| **LazyFoodBuff** | Auto-eats food in combat duties incl. deep dungeons. Per-job food selection, auto-select based on best stats, and a low-food (running-out) warning. | Production 0.1.5.6 |
| **LazyRetainerLive** | Serves the logged-in character's live retainer/venture table to the ffxiv dashboard over loopback HTTP, so venture countdowns stay current. Read-only AutoRetainer companion. | Production 0.1.0.7 · Testing 0.1.0.8 |
| **LazyCrafter** | Catalogs every recipe you can craft, prices it with Universalis, and hands the missing materials to Artisan / GatherBuddyReborn / AutoRetainer / Lifestream. | Production 0.1.7.13 · Testing 0.1.7.16 |
| **Lazy Fish Sitter** | Sits you down while you fish. Checks every few seconds while fishing and runs /sit if you are standing. Never re-sits once you are seated (ground, chair, or pose). | Production 0.1.5.7 · Testing 0.1.5.9 |
| **LazyCrucible** | Beastmaster Crucible of the Unbroken helper. Fills the ten-familiar run roster at Bentbranch Meadows and the three Battlehorn slots before every fight with the familiars best suited to that fight's mechanics (weakness element, interrupts, crowd control, dispels), skipping knocked-out and badly hurt familiars. Every automation has its own toggle and manual edits always win. Includes a beast-pick advisor panel. Split out of Gluttony Combo, which keeps the Beastmaster rotation. | Production 0.1.9.24 · Testing 0.1.9.25 |
| **Lazy Hub** | One in-game window for the whole suite: a switch and the common settings for every plugin, Gluttony Combo's Auto-Rotation switch and hotbar buttons, and an Open button for each. Open it with /lazy. | Production 0.1.1.1 · Testing 0.1.1.16 |
| **LazyHunt** | Watches Sonar for A-rank hunt marks and kills them: Lifestream changes world (same data center) and instance, Mapping The Realm flies there, Gluttony Combo fights. Which A ranks count is Sonar's own settings or a per-expansion choice. | Testing only 0.1.0.3 |

## Installation


Add this custom plugin repository URL in Dalamud:

```
https://raw.githubusercontent.com/dajoey/lalalazy/main/pluginmaster.json
```

1. In-game, type `/xlsettings` and go to the **Experimental** tab
2. Scroll to **Custom Plugin Repositories**
3. Paste the URL above into the text field and click **+**
4. Click the **Save** icon (bottom-right)
5. Plugins will appear in the **Available Plugins** tab in `/xlplugins`

> **Note:** Gluttony Combo replaces Wrath Combo. Disable Wrath Combo before installing Gluttony Combo — they cannot be loaded at the same time.

## Credits & Origins

### Gluttony Combo
Fork of [WrathCombo](https://github.com/PunishXIV/WrathCombo) by Team Wrath / PunishXIV. Licensed under GPLv3. Lalalazy-branded fork with custom improvements including healer raidwide mitigation overlap protection and ground-targeted heal auto-placement on tanks.

### PvP Solver
Fork of [RotationSolverReborn](https://github.com/FFXIV-CombatReborn/RotationSolverReborn) by ArchiDog1998 / FFXIV-CombatReborn. Licensed under GPLv3. Rewired for PvP-only operation — PvE rotations stripped, action IDs remapped to PvP equivalents. Designed to run alongside Gluttony Combo for PvE coverage.

### Lazy Market Companion
Original plugin, successor to Dagobert Price Matcher (the Dagobert fork was retired from this repo on 2026-09-05). Carries Dagobert's price-matching engine (AGPLv3, credit SHOEGAZEssb) and adds the Auto-Market list, listing from bags and retainer inventory via InventoryManager.MoveToRetainerMarket, and the AutoRetainer postprocess hook. Planner is Dalamud-free and unit-tested in 	ests/LazyMarketCompanion.Harness.

### AutoPotion
Original plugin by dajoey. Built from scratch using the Dalamud plugin SDK.

### Armoire Auto-Fill
Original plugin by dajoey. Reads the in-game Cabinet sheet for the canonical armoire-eligible item list, joined with [LuminaSupplemental.Excel](https://github.com/Critical-Impact/LuminaSupplemental) (GPL-3.0, by Critical-Impact) for dungeon drop attribution. Cabinet observation technique inspired by [seventhxiv/Collections](https://github.com/seventhxiv/Collections).

## Build

Each plugin builds with the Dalamud SDK (.NET 10 SDK required). See individual plugin READMEs in `src/` for details.

```bash
cd src/GluttonyCombo && dotnet build --configuration Release
cd src/PvPSolver && dotnet build --configuration Release
cd src/LazyMarketCompanion && dotnet build --configuration Release
cd src/AutoPotion && dotnet build --configuration Release
cd src/ArmoireAutoFill && dotnet build --configuration Release
cd src/LazyWTMath && dotnet build --configuration Release
cd src/LazyCurrencySpender && dotnet build --configuration Release
cd src/LazyFateAutomation && dotnet build --configuration Release
cd src/LazySkywardTracker && dotnet build --configuration Release
cd src/LazyGearCollector && dotnet build --configuration Release
cd src/LazyFoodBuff/LazyFoodBuff && dotnet build --configuration Release
cd src/LazyCrafter && dotnet build --configuration Release
cd src/LazyFishSitter && dotnet build --configuration Release
cd src/LazyCrucible && dotnet build --configuration Release
cd src/LazyHub/LazyHub && dotnet build --configuration Release
cd src/LazyHunt && dotnet build --configuration Release

```

### LazyCrafter
Original plugin by dajoey. Catalogs every craftable recipe, prices it with Universalis, and dispatches the missing-material work to [Artisan](https://github.com/PunishXIV/Artisan), GatherBuddyReborn, [AutoRetainer](https://github.com/FFXIV-CombatReborn/ARControl) and Lifestream via their IPC / reflected interfaces.

## License

Individual plugins retain the licenses of their origin projects. See `COPYING` / `LICENSE` files in each `src/` subdirectory.
