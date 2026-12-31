## v0.1.0.9 (2026-12-30) [testing]
- Fixed the server info bar button becoming unclickable after a plugin load or live update (for example in Umbra's top bar): the entry is now registered on the game's framework thread with its click handler, tooltip and label set together, after a brief pause that lets the bar clear any previous entry on reload.

## v0.1.0.8 (2026-12-30) [testing]
- Mapping The Realm 2.0 or later is now required. Version 1.x cannot land and dismount on request, so the character could stay in the air above a mark. With 1.x installed, the plugin check line asks for the update.

## v0.1.0.7 (2026-12-29) [testing]
- Fixed A-rank marks reached by flight being skipped: the initial flight route now runs to completion and lands before handing off to the on-foot approach, instead of cancelling mid-air into a ground-only route.
- Fixed combat engagement while still airborne: when the character enters engage range while flying, LazyHunt asks Mapping The Realm to land and dismount instead of pressing Dismount in mid-air; Dismount is now used only when grounded on a mount.
- Route retries while mounted or airborne now request a landing route rather than repeating the same ground-only call from the air.

## v0.1.0.6 (2026-12-29) [testing]
- Consolidated the Mapping The Realm 2.0+ IPC client with the shared suite helper (no behavior change).

## v0.1.0.5 (2026-12-29) [testing]
- Fixed Mapping The Realm 2.0+ being rejected as too old: Mapping The Realm 2.0 reset its IPC API version to 1; LazyHunt now accepts Mapping The Realm 2.0+ alongside 1.x (API 6+).

## v0.1.0.4 (2026-12-29) [testing]
- Fixed: Installed Plugins testing opt-in now works (packaged manifest carries RepoUrl).

## v0.1.0.3 (2026-11-30) [testing]
- The A-rank list now scrolls inside its card with a fixed height of up to 14 rows: the header row stays visible while the list scrolls, and the settings card keeps its natural height when Sonar lists many A ranks.
- Table cells carry horizontal padding, and a value longer than its column ends in an ellipsis with a hover tooltip instead of touching a column rule at the default window width.

## v0.1.0.2 (2026-11-30) [testing]
- The window now uses the same design as the other lalalazy plugins: drawn top bar with the plugin name, status and close button; page header; Target, To hunt and Plugins cards; the list of A ranks on Sonar's list beside the settings card; a footer with the live state and the Start hunting / Stop button. The list's columns can be resized and hidden.
- New setting "Go home when nothing is left" (on by default): a minute after the last mark with nothing else to hunt, Lifestream's house teleport takes the character home to the house (via the home world). It runs once per hunting spell and only after the character left the place where the hunt started; a new mark cancels the trip home.
- A stop reason (for example after the character died) stays visible in the footer; typed HP slider values are kept within 0-90%.
- The plugin check line (Sonar, Mapping The Realm, Lifestream, Gluttony Combo) lives in the settings card.

## v0.1.0.1 (2026-11-30) [testing]
- Fixed the hunt never starting while Sonar listed live A ranks: marks Sonar had not had an update on for 5 minutes were treated as stale, but an untouched mark at 100% gets no updates and Sonar keeps it listed for an hour. "Follow Sonar's settings" now uses Sonar's own list as it is; "Choose here" treats a mark as stale after an hour, like Sonar.
- When no A rank qualifies, the status line says how many Sonar lists and why each was skipped.

## v0.1.0.0 (2026-11-30) [testing]
- New plugin: hunts A-rank marks that Sonar reports. It reads Sonar's live hunt list (Sonar has no API, so LazyHunt reads Sonar's own tracker; if a Sonar update changes it, LazyHunt says so in one line and stays idle).
- Which A ranks count: "Follow Sonar's settings" (Sonar's own A-rank report settings decide) or "Choose here" (one checkbox per expansion, A Realm Reborn to Dawntrail, plus this world only or the whole data center).
- Picks the closest live mark first (same zone and instance, then same zone, then same world, then other worlds on the data center). Marks in another zone below the HP limit (default 30%) are skipped.
- Travel: Lifestream changes world (same data center only) and instance; Mapping The Realm flies or runs to the mark's last reported spot, then closes in on foot.
- Fight: lands and dismounts next to the mark, targets it and turns on Gluttony Combo Auto-Rotation with manual targeting; follows the mark if it moves out of reach. When the mark dies it moves on to the next one. A mark not reached within 8 minutes is skipped; a mark already being fought is never given up on.
- Off at load. Start and stop from the window (/lazyhunt), /lazyhunt on and /lazyhunt off, the server info bar entry (stop on one click; start takes two clicks) or the lalalazy hub.
- Pauses in duties and cutscenes and releases Gluttony Combo. Stop also stops travel (including a world visit or instance change LazyHunt started) and hands Gluttony Combo back to its own settings. Logging out or the character dying stops the hunt.
- Not in this version: dodging, B and S ranks, data-center travel.
