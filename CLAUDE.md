# lalalazy — Claude Development Rules

## Version Management (MANDATORY — read before ANY version change)

All four version locations MUST match in every release commit for any plugin `<PluginName>`:

1. `src/<PluginName>/<PluginName>.csproj` (or `src/<PluginName>/<PluginName>/<PluginName>.csproj`) `<Version>`, `<AssemblyVersion>`, `<FileVersion>` - all present fields equal, absent ones derive from `<Version>` (the packager refuses disagreeing fields; partial bumps overwrite live release assets)
2. `pluginmaster.json` → `<PluginName>` `TestingAssemblyVersion` (testing releases) or `AssemblyVersion` (production promotes)
3. `plugins/<PluginName>/testing/` (testing) or `plugins/<PluginName>/latest/` (production) `<PluginName>.json` `AssemblyVersion` (inside the zip AND the standalone copy)
4. `src/<PluginName>/CHANGELOG.md`

### Rules

- **Read the current version from the `.csproj` file BEFORE setting any version.** Never assume the version from conversation context or from `pluginmaster.json` alone.
- **If the version you're about to write is LOWER than or EQUAL to what's there, STOP.** That's a regression. Dalamud won't offer downgrades — users get stranded.
- **After running the packaging script, check the `git diff` of `pluginmaster.json` and verify the version actually increased and did not regress.** Always perform a manual or command-line diff inspection before staging.
- **Channel separation (testing-first workflow + 7-day auto-promotion):** `-Channel testing` updates ONLY `TestingAssemblyVersion` and `plugins/<Plugin>/testing/*`. The production pointer (`AssemblyVersion`) and `plugins/<Plugin>/latest/*` move ONLY on `-Channel production`. Ship every change as a testing build first; `~/ops/lalalazy-auto-promote.py` on the ops host runs daily and automatically promotes any roster plugin whose testing build has aged past 7 days with no open GitHub issue, no `ERR`/`FTL` in `ffxivdb`, no unreleased `src/` commits after the testing tag, and no entry in `tools/auto-promote-holds.json` (for nightly upstream-sync forks `LazyWTMath`, `LazyHub`, and `PvPSolver`, promotion also triggers once production has trailed testing for more than 7 days with all safety gates clean). `IsTestingExclusive` (`0.0.0.0`) plugins stay manual until their first production promote. Add a plugin to `tools/auto-promote-holds.json` to pause auto-promotion. Dalamud must have "Receive plugin testing versions" enabled for the plugin to be offered the test build.
- **Retired rule:** the pre-2026-07-30 requirement that testing builds also bump `AssemblyVersion` came from a stale-zip `(load failed)` incident and coupled the two channels (every test build hit production). What actually matters: the testing zip's embedded manifest version must equal `TestingAssemblyVersion` — Package-Plugin.ps1 guarantees this. If a testing install ever shows `(load failed)`, check that pairing first; do NOT touch `AssemblyVersion`.
- **`TestingDalamudApiLevel` is mandatory on any entry with a `TestingAssemblyVersion`.**
  Dalamud discards the testing version outright when it is missing and logs
  `[WRN] [PluginRepository] ... has a testing version available, but it lacks an associated
  testing API. The 'TestingDalamudApiLevel' property is required.` — the build is simply never
  offered in the installer, with no error on the plugin's own row. Package-Plugin.ps1 sets it
  from the built manifest since 2026-08-01; before that fix every packager-produced testing
  build was invisible (LazyFoodBuff 0.1.2.0, LazyGearCollector 0.0.1.0).
- **Dalamud manifest-contract gate is mandatory (`tools/check-dalamud-manifest.py`).**
  Both `tools/Package-Plugin.ps1` and `tools/package-pvpsolver.sh` run
  `python tools/check-dalamud-manifest.py --plugin <Plugin> --channel <production|testing>`
  as a hard, fail-closed gate right before commit/push/publish and abort on any mismatch:
  `InternalName`, exact `RepoUrl` matching `pluginmaster.json` (Dalamud pairs installed
  plugins to feed entries by `InternalName == && RepoUrl ==` and grays out "Receive plugin
  testing versions" whenever they differ), `AssemblyVersion`/`TestingAssemblyVersion`,
  `DalamudApiLevel`/`TestingDalamudApiLevel`, `IsTestingExclusive` vs `0.0.0.0`, standalone
  vs in-zip `<Plugin>.json` parity, and download URL version/asset match.
  **`curl -I` HTTP 200 on a zip NEVER proves a Dalamud install or channel-switch path** —
  it only proves the bytes exist. Always validate the zip manifest itself with
  `python tools/check-dalamud-manifest.py --plugin <Plugin> --channel <production|testing> --remote`
  (or `--audit-all` across the suite).
- **No two presets may share a numeric value — run `python tools/check-preset-ids.py .` before every release.** Duplicate values in the `Preset` enum are legal C# with no warning, but `PresetStorage.BuildPresets` assigns with `dict[preset] = ...`, so the two names collapse to one entry: one becomes unreachable in the UI and in `PresetsByName`, and `IsEnabled(A)` silently reads B's bit. It ships looking fine and behaving wrong. This has bitten twice, both from an upstream merge claiming a value this fork already used — 2026-08-30 (BLU 70026/70027) and 2026-09-20 (`Phantom_RedMage_OccultLibra_Refresh` vs `Phantom755_RequireWeakness` at 110140).
- **When you must renumber to break a collision, renumber the side that has NEVER SHIPPED.** Presets persist by value in `EnabledActionsV6`, so renumbering one that has already shipped silently switches an existing user onto a different feature. A preset that upstream just added and this fork has never released is free to move; one this fork has published is not. If both sides have shipped it is a product decision — escalate, do not pick. Move the region's `//Last Value =` comment with it.
- **Never use `git push --force` or `git commit --amend` on this repo.**
- **Never touch game files** (XIVLauncher installedPlugins, pluginConfigs, etc.) — only work on the repo and push. The game downloads from GitHub.

### Auto-Market safety doctrine (0.2.0.0, 2026-09-27 — binding after the 0.1.70.0 incident)

Full design: `docs/AutoMarket-Design.md`. The rules that bind every future change to the
market/vendor machinery:

- **No IRREVERSIBLE action (vendoring, pulling a listing) may act on unconfirmed price data**
  (amended 0.2.8.0; see `docs/AutoMarket-Design.md` §14). Unconfirmed means the stock stays where
  it is and is never vendored or pulled. It does NOT mean an Auto-Market item is kept off the
  board: the plugin's job is to list what is on the list, and the listing price comes from the
  live board through Auto Pinch, not from the Universalis quote. Only a fresh quote from the HOME
  world can vendor or pull; a data-center quote (`ItemQuote.DataCenterScope`) is the cheapest
  listing on any of eight worlds and never does (2026-09-28: eight stacks vendored for ~245 gil
  that list at ~12,500 gil at home). The Item sheet's PriceMid/PriceLow is NEVER a confirmed
  vendor payout — it is an enablement check for the bounded junk path only, never a comparison
  input (2026-09-27: 99,999/unit sentinel sheet prices vendored market-valuable stock and
  five-figure HQ gear en masse). Stock that is NOT on the Auto-Market list is never touched at
  all: the list is the boundary of what may be sold.
- **Automated vendoring is the bounded junk path only**: confirmed market net at or under the
  value-gate threshold, NQ, non-equippable, sheet-vendorable, keep floor respected.
- **"Keep N" is one number across bags + retainer stock**; listings never reduce it.
- **No change to vendor/list/delete paths ships without its dry-run exercised against recorded
  real inventory states first.** Dry-run is the offline harness's job (since 0.2.4.0 there is
  no in-game gate): the recorded incident fixtures replay through the decision core with zero
  execution, in `tests/LazyMarketCompanion.Harness` (cases 130-136) — a behavior change to
  the decision core adds/updates a fixture case, fails it against the OLD code first when the
  old behavior was the defect, and ships only with the suite at 0 fail.
- **The buyback confirm after vendoring is answered Yes** (amended 0.2.8.30, `docs/AutoMarket-Design.md`
  §7), exactly as AutoRetainer does; a sweep never stops there. Only that one prompt is ever
  clicked. The protection is upstream: only the bounded junk path may vendor at all.
- **The retainer list's Auto Market button and the AutoRetainer session decide identically.**
  Any state that affects what a retainer lists, pulls, prices or vendors is reset in
  `BeginRetainerSession`, which both paths run per retainer.
- **Rollback path (documented, rehearsed 2026-09-27 on the testing feed):** flip
  `TestingAssemblyVersion` + `DownloadLinkTesting` in pluginmaster.json back to the
  last-known-good testing build, push main — that stops every NEW update from getting the bad
  build within minutes. Rolling CLIENTS back additionally needs a reversion build (version
  above the bad one, code = last-known-good — the 0.1.71.0 build is the worked example),
  because Dalamud ignores downgrades.

## Changelog voice: impersonal, never second person (STANDING RULE, decided 2026-09-06)

**Changelog bullets describe what the plugin does, not what "you" do.** No "you can now", "your bags", "tells you", "sends you there", "your retainers", "when you log out". A changelog is a record of changes to the software, addressed to nobody. Write "inventory" not "your bags", "the character" / "the player" when the distinction matters, "the list" not "your list", "routes to the vendor" not "sends you to the vendor". This applies to `CHANGELOG.md`, the `pluginmaster.json` `Changelog` field, and manifest `Changelog` fields alike (the packager derives all of them from CHANGELOG.md).

Exceptions, kept verbatim:
- **Quoted UI labels and setting names** (e.g. `"Also shield tankbusters outside your party"`, `"Only skip when nobody else is undercutting you"`) — they name real config strings; paraphrasing them makes the note useless. Renaming the label is a code change, not a changelog fix.
- **NEVER quote a person** (STANDING RULE, tightened 2026-11-07). No verbatim quotes of the requester's words, in-game reports, chat lines, test verdicts or card text — not even "prefer indirect speech" framing like "live report:", "reported live as", "the test verdict, verbatim", "recorded from the <date> session". Describe the defect in neutral words ("Fixed AoE heals casting when a party member is out of range"), with no requester name, no session reference, no internal ids, no internal host/IP detail. The requester's words are private; the changelog is public (plugin feed, in-game popup, GitHub Release). `tools/check-changelog-privacy.py` (run automatically by `tools/Package-Plugin.ps1`) fails the release on any of these.
- The landing site (`docs/`) is marketing copy and MAY address the reader.

### In-game changelog popup (STANDING RULE, decided 2026-09-05 — Hermes card `t_add3c479`)

**Every plugin carries the shared changelog popup; never remove it in an upstream merge.** After any update, the plugin shows its own `CHANGELOG.md` once in-game (every version between the last-seen one and the running one), gated until the player is logged in and out of combat/duty. Because the popup renders `CHANGELOG.md` verbatim, **the CHANGELOG entry IS the user-facing release note — write it for the player.**

- Code is **shared SOURCE, never a shared DLL**: `src/Shared/LalaChangelog/` (`ChangelogGate.cs`, `ChangelogWindow.cs`, `ChangelogSeenStore.cs`, `Core/ChangelogParser.cs`, `Core/ChangelogModels.cs`), namespace `Lalalazy.Changelog`. Each plugin lives in its own AssemblyLoadContext and the `PruneOutputDlls` keep-lists would strip a DLL.
- Each csproj compiles it and embeds its own changelog (path depth differs for inner-folder plugins):
  `<Compile Include="..\Shared\LalaChangelog\**\*.cs" />` + `<EmbeddedResource Include="CHANGELOG.md" LogicalName="CHANGELOG.md" />`.
- Wiring in `Plugin.cs`: construct a `ChangelogGate` after the `WindowSystem` exists; `/<cmd> changelog` (alias `whatsnew`) calls `ShowNow()`; `Dispose()` it. Originals persist `LastSeenChangelogVersion` in their `Configuration` via `DelegateSeenStore`; **forks use `SidecarSeenStore`** (`<ConfigDirectory>/lalachangelog.json`) so their upstream-owned config never conflicts in a merge.
- Pass `ExistingInstall = pi.ConfigFile.Exists` (read BEFORE the first `SavePluginConfig`): an existing install with no recorded version is an update and gets the newest block once; a fresh install records silently and does not open. Never read the lossy pluginmaster `Changelog` field.
- **Lint:** `tests/LalaChangelog.Harness` (plain console, no Dalamud) parses every `src/*/CHANGELOG.md` and fails if the newest entry does not equal that plugin's csproj `<Version>`. Run it before any release commit: `dotnet build tests\LalaChangelog.Harness -c Release; dotnet tests\LalaChangelog.Harness\bin\Release\net10.0\LalaChangelog.Harness.dll`.
- Reference wiring: `src/LazyFoodBuff/LazyFoodBuff/Plugin.cs` (pilot, 0.1.3.1).

### Release Checklist

```
TEST BUILD (default for every change):
1. Read current csproj version; increment to the next patch version in `<Version>`, `<AssemblyVersion>` and `<FileVersion>` together (bump all present fields; the packager refuses disagreeing ones)
2. Update csproj + src/<Plugin>/CHANGELOG.md (player-facing: the in-game popup renders it verbatim)
2b. Run tests/LalaChangelog.Harness — every plugin PASS, newest CHANGELOG entry == csproj <Version>
2c. python tools/check-preset-ids.py .  — MUST print 0 duplicate values (silent-breakage gate, see Rules)
2d. python tools/check-changelog-privacy.py --changelog src/<Plugin>/CHANGELOG.md — MUST print OK (privacy gate; the packager runs it too and refuses to publish on failure)
2e. python tools/check-window-design.py --plugin <Plugin> — MUST print OK (window design gate; the packager runs it too)
3. tools/Package-Plugin.ps1 -PluginName <Plugin> -Channel testing   (it commits the release commit itself and pushes it — see step 6)
4. ** VERIFY: git show HEAD -- pluginmaster.json — ONLY TestingAssemblyVersion + TestingDalamudApiLevel + DownloadLinkTesting moved; AssemblyVersion and the production links untouched, no regression **
4b. ** VERIFY: DownloadLinkTesting == https://github.com/dajoey/lalalazy/releases/download/<Plugin>-v<version>/<Plugin>-testing.zip (a testing-exclusive plugin's Install/Update move with it). A raw.githubusercontent.com link means the packager printed "GitHub Release publish failed" and pushed the raw fallback: fix the cause, re-run with -Republish **
5. ** VERIFY: `python tools/check-dalamud-manifest.py --plugin <Plugin> --channel testing` (run automatically by both packagers before commit/push; re-run with `--remote` after publish). `curl -I` HTTP 200 on a zip never proves a Dalamud install or channel-switch path **
6. The packager already made the release commit (src/<Plugin>, plugins/<Plugin>, pluginmaster.json ONLY — it refuses the run if anything else is dirty, so commit your source changes, and every other plugin's prep for a joint release, BEFORE packaging) and pushed it; the release tag names exactly that pushed commit
7. python tools/check-release-tags.py — MUST exit 0 (every release tag names its own release commit on origin/main)
8. Verify in-game from the testing channel

PROMOTE TO PRODUCTION (automatic after 7 days on testing via ~/ops/lalalazy-auto-promote.py, or manually after in-game verification; list in tools/auto-promote-holds.json to pause):
1. Same csproj version — no new bump
2. tools/Package-Plugin.ps1 -PluginName <Plugin> -Channel production
3. ** VERIFY: git show HEAD -- pluginmaster.json — AssemblyVersion increased to the tested version, no regression; DownloadLinkInstall/Update == .../releases/download/<Plugin>-v<version>/<Plugin>.zip **
4. ** VERIFY: `python tools/check-dalamud-manifest.py --plugin <Plugin> --channel production` (and `--remote` after publish; `curl -I` HTTP 200 never proves a Dalamud install or channel-switch path) **
5. The packager already committed and pushed (same paths as a testing build); the release's tag keeps naming its own release commit
6. python tools/check-release-tags.py — MUST exit 0

AFTER ANY MERGE THAT TOUCHED pluginmaster.json (upstream merges, rebases, conflict fixes):
   powershell -NoProfile -File tools\Migrate-ToReleases.ps1 -Check   — MUST print OK before pushing
```

### Release downloads — GitHub Releases (since 2026-09-25)

Every packaged zip is also published as a **GitHub Release asset**, and pluginmaster.json links
point at the asset, because GitHub counts Release downloads and counts nothing on
raw.githubusercontent.com (before this there was no install count anywhere). The owner asked for
install counts on 2026-09-25; a daily job on the ops host (`github-traffic-snapshot.py`) records them
next to the repo's traffic.

- **Naming contract** (the snapshot job parses exactly this; change both together):
  tag `<Plugin>-v<version>` (one release per plugin version, shared by both channels), asset
  `<Plugin>.zip` (production) or `<Plugin>-testing.zip` (testing). A testing build creates the
  release as a pre-release; the production promote of that version adds `<Plugin>.zip` and clears
  the flag. No release is ever marked Latest (`make_latest=false`): one "latest" across 16 plugins
  would mislead.
- `tools/PackageRelease.ps1` does it; `Package-Plugin.ps1` calls it after zipping and before
  writing pluginmaster.json. Token: `GITHUB_TOKEN` from the environment, else `/infra/GITHUB_TOKEN`
  from the vault via the credentials file in the user profile. Uploads are verified by the
  SHA-256 digest GitHub returns, never by downloading, so packaging adds no downloads.
- **If publishing fails the build still ships** on the raw copy (loud WARNING, uncounted). `-NoRelease`
  does that on purpose. A run moves only its own channel's links; the other channel's stay.
- The zips are still committed under `plugins/` (fallback + history). **Never delete a release or
  asset**: its download count goes with it.
- Tests: `tools/tests/Test-PackageLinks.ps1` (link policy) and `tools/tests/Test-PackageRelease.ps1`
  (naming; `-Live` does a real publish/promote/replace round trip on a throwaway `ZzReleaseProbe`
  release and deletes it).
- `tools/Migrate-ToReleases.ps1` moved the zips that were live on 2026-09-25 onto Releases; `-Check`
  is the post-merge guard in the checklist above.

## Plugin window design (fixed; enforced by `tools/check-window-design.py`)

Every plugin window is built on the suite shell. There is no other window style.

- **Shell:** the window sets `ImGuiWindowFlags.NoTitleBar` and draws its own top bar: bordered brand chip with the plugin name, fixed-width neutral status pill, 36 px drawn close box with its tooltip. Below it: page header (tile, title, one-line description, count on the right, no divider), stat cards, content cards in main + rail columns (stacked when narrow), and a full-width footer with the state dot, a "State · action" line, a one-line reason and the primary button (one Stop style).
- **Spacing:** gutter 24 / 16 / 12 px by window width, 68 px header band, 36 px controls, 16 px between cards; first-use height follows the screen and a saved size wins.
- **Reference implementation:** `src/LazyFishSitter/ConfigWindow.cs` + `FishSitterChrome.cs` (`src/LazyHunt/HuntWindow.cs` + `HuntChrome.cs` are the same chrome). A new window starts as a copy of these. Never build a window on `LalaUiKit.Layout.Shell` or Dalamud's native title bar.
- **Overlays and HUDs** draw no shell and set `ImGuiWindowFlags.NoDecoration`.
- **Proof before release:** every window has `tests/<Plugin>.UiHarness` rendering the real source with `--game` (Dalamud font, 1.02 scale, Standard style); layout is judged on those renders. A rewrite of an existing window ends with a capability-parity check against the previous source.
- **Gate:** `tools/Package-Plugin.ps1` runs `tools/check-window-design.py --plugin <Plugin>` and refuses a release whose window keeps a native title bar or uses `Layout.Shell`. The gate's allowlist (windows that keep a native title bar on purpose) is the owner's decision, never a way through.

## Build

```bash
dotnet build src/GluttonyCombo/GluttonyCombo.slnx -c Release
```

- Build log is UTF-16 on Windows — use `Select-String "error CS"` (NOT grep) to check for errors.
- Stage: GluttonyCombo.dll, GluttonyCombo.json, ECommons.dll, PunishLib.dll, System.Speech.dll, WrathCombo.API.dll
- Zip with 7z: `7z a -tzip plugins/GluttonyCombo/latest/latest.zip stage/*`

## pluginmaster.json Encoding

This file is **UTF-8 without a BOM** — `tools/Package-Plugin.ps1` writes it with `[System.IO.File]::WriteAllText(..., [System.Text.UTF8Encoding]::new($false))` (corrected 2026-09-21; an older note here said it had a BOM). When writing it by hand:
- PowerShell: use `[IO.File]::WriteAllText` with `[Text.UTF8Encoding]::new($false)`; never `-Encoding UTF8` in PS 5.1 (that adds a BOM)
- Direct string replacement (not regex) is more reliable than regex for this file
- Always do a post-write verification read

## Push host — `git push` runs from the build host (standing rule, added 2026-09-18)

**Pushes run from the build host, like builds.** The remote is HTTPS and only the build host has credentials: on other hosts (the ops host has no credential helper and no `gh`) `git push` fails with `fatal: could not read Username for 'https://github.com': No such device or address`. Edit anywhere, but commit and push from the canonical checkout at `C:\Users\dajoey\lalalazy` — or, safer while release agents are using that checkout, a throwaway `git worktree add --detach` off it. **This applies to text-only commits too**: a CHANGELOG or docs change still cannot be pushed from a non-credentialed host; don't burn a cycle rediscovering that.

## Test Machine

Testing runs on **test-machine** (Linux/Wine) — not on the build host, which is the build/repo host only.

## BLU Autorotation

- **Retired 2026-08-30 in v1.0.4.161 - the fork no longer has one.** The ALPHA engine
  (`Combos/PvE/BLU/BLU_AutoRotation.cs`, presets `BLU_AutoRotation_DPS` / `_Heal` at
  70026 and 70027, its 124 per-ability toggles and its `blu-debug.log`) was deleted in
  favour of upstream WrathCombo's own Blue Mage suite. A design decision, made when upstream's
  37 new BLU presets claimed those same two enum values.
- **`BLU.cs`, `BLU_Helper.cs` and `BLU_Config.cs` are all upstream's now and carry no fork
  divergence** - `BLU_Helper.cs` in particular is upstream's file, NOT the old fork engine
  it used to name here. Take theirs on every merge unless a divergence is deliberately
  added and recorded.

## Landing site (`docs/`) & design system — maintenance rules

The repo ships a public landing site at **https://dajoey.github.io/lalalazy/**, served by **GitHub Pages from `main` → `/docs`** (repo Settings → Pages → Deploy from a branch → `main` / `/docs`). The green pixel-art "sleeping lalafell" look is the brand — keep it consistent.

### CRITICAL — the GitHub Pages path gotcha (do not regress this)

Because Pages serves from `/docs`, **`docs/` is the web root**. Anything *outside* `docs/` is NOT reachable by a relative path. The icons live in `LalaImages/` at the **repo root**, which Pages does **not** publish. So every icon in `docs/` is referenced by **absolute URL**:

```
https://raw.githubusercontent.com/dajoey/lalalazy/main/LalaImages/<slug>-icon.png
```

**Never** use `../LalaImages/…`, `../../LalaImages/…`, or `assets/icons/…` inside `docs/` — they 404 under Pages. (This exact bug shipped 2026-06-06 and was fixed by switching to absolute `raw.githubusercontent.com` URLs.) CSS/JS that live *inside* `docs/` stay relative.

### Layout

- `docs/index.html` — landing (hero, install box, plugin grid). The grid is generated from `docs/plugins.js` (the `PLUGINS` array).
- `docs/mods/<slug>.html` — one page per plugin. The bottom prev/next nav is a **loop in the same order as the `PLUGINS` array**.
- `docs/site.css` — layout. `docs/colors_and_type.css` — design tokens. **Do not delete `colors_and_type.css`**: `site.css` reads `--font-ui` (Noto Sans), `--font-pixel` (Pixelify Sans), `--font-mono` (JetBrains Mono), and `--gil-gold: #E8C148` from it.

### Icons / logos — the contract is `LalaImages/STYLE.md`

- Every icon: **500×500 PNG**, pixel-art sleeping lalafell on `#244A3A`, a thought bubble holding the per-mod "dream" icon, chunky pixels, 3–4 colors, **no anti-aliasing / no photoreal**. `repo-icon.png` is the bare base (no bubble).
- Generate with the kit: `LalaImages/kit/generate_logo.sh <slug> "<dream description>"` (img2img off `kit/assets/canonical-base.png`). Don't hand-drop photoreal or AI-illustrated art.
- **Size sanity check:** themed icons run ~225–415 KB. A 600 KB+ file is a red flag it's off-theme — that's how the bad Currency Spender icon was caught (a 719 KB photoreal coin purse; replaced 2026-06-06 with a 378 KB themed render).
- Single source of truth = `LalaImages/`. Both `pluginmaster.json` `IconUrl` and the landing site point at the same `raw.githubusercontent.com/.../LalaImages/<slug>-icon.png`. After replacing an icon, the raw CDN can serve the old image for a few minutes — that's cache lag, not a failed push.

### Keep the landing in sync with `pluginmaster.json`

Every shipping plugin should have a `PLUGINS` entry in `docs/plugins.js` and a `docs/mods/<slug>.html`. The slug must equal the icon basename `<slug>-icon.png`.

**Add a plugin** — touch all of: `src/<Plugin>/` (window on the suite shell, see "Plugin window design"), `tests/<Plugin>.UiHarness/`, `src/LazyHub/LazyHub/Core/Catalog.cs` + its 64 px icon, `plugins/<Plugin>/`, `pluginmaster.json` entry, `LalaImages/<slug>-icon.png` (per STYLE.md), `README.md` (table + build list), `docs/plugins.js` (`PLUGINS` entry), `docs/mods/<slug>.html`, the nav-loop neighbors, and `tools/sync-wiki.ps1` (name mapping).

**Remove a plugin** — reverse all of the above. (Done for **LazySightseeing** on 2026-06-06: removed from `src/`, `plugins/`, `pluginmaster.json`, its `LalaImages` icon, the `README` build line, and `tools/sync-wiki.ps1`.)

### Current roster (16 plugins, as of 2026-09-21)

GluttonyCombo, PvPSolver, LazyMarketCompanion, AutoPotion, ArmoireAutoFill, LazyWTMath, LazyCurrencySpender, LazyFateAutomation, LazySkywardTracker, LazyFoodBuff, LazyGearCollector, LazyCrafter, LazyFishSitter, LazyRetainerLive, LazyCrucible.

`pluginmaster.json` also carries `ARControlPRTest2`, a testing-exclusive entry with no source under `src/`; it is not part of the roster.

**DagobertPriceMatcher was RETIRED on 2026-09-05** (kanban t_138ee175) in favour of LazyMarketCompanion, which carries its price-matching engine (AGPLv3, credit SHOEGAZEssb) and imports its config on first load. Removed from `src/`, `plugins/`, `pluginmaster.json`, `README`, `docs/`, `tools/sync-wiki.ps1`, the nightly upstream-merge runbook/marker and the `dagobert` git remote. `LalaImages/dagobert-icon.png` is kept for history. Do not resurrect it.

**LazyOccultCrescent was RETIRED on 2026-09-06** by design decision (the related support thread). Removed from `src/`, `plugins/`, `pluginmaster.json`, `README` and `docs/`; the landing-page entry and the `tools/sync-wiki.ps1` mapping went with it. `LalaImages/lazyoccultcrescent-icon.png` is kept for history. Do not resurrect it.
