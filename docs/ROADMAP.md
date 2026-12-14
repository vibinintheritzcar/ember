# Ember roadmap

This is the shared plan for every agent working on Ember (Claude Code, Antigravity, and others). Read it before starting a milestone. When you ship one, update it in the same commit: move the milestone to "Shipped" and record anything new you learned.

Last updated: 2026-12-14 (v1.1.0).

## Shipped

| Milestone | Commit | Summary |
|---|---|---|
| M1 | `25ba0aa` | Panels split into `Views/`, overlay redesign |
| M2 | `6611fb5` | Alt+W price card, live trade listings, base search, value hints, model picker, persona, workbench context |
| M3 | `240701c` | Currency rates with 7-day trend, unique roll grading, price history |
| M4 | `98c07ad` | Saved trade searches, waystone/tablet modifier warnings |
| M5 | `e2eb933` | PoE 2 1.0 campaign guide, Obsidian Ember redesign |
| M6–M8 | `0dbecf8`, `fbf6114`, `7d49374` | Hazard muting, regex generator, Atlas reference, pseudo-stat filters, whisper log, map pace timer, anoints |
| Tracks 1–11 | `ac7da1d` … `9a1c4de` | Polish, poe.ninja stack pricing, whisper toast, build importer, runes/soul cores, omens/essences, loot tally, mini-timer, packaging, update check, 1.0 exchange parity |
| Track 12 (v1.0.1) | `70f7f6e` | Map runs count only endgame maps; a portal out and back into the same map instance is one run; update check reads `ember.ritzcar.dev/version.json` first |
| Stabilization & Continuity v1 (v1.1.0) | `main` | Stabilization (downside trade filters, self-healing trade cache, `.bak` backup/recovery, local crash log, gear upgrade verdict, opt-in startup update check, 4 new poe.ninja 1.0 exchange categories, Campaign Next + Atlas milestones) + new **Journal** panel (`Ctrl+8`, schema-v2 local ledger, Session/History/Trades/Progress tabs, truthful trade provenance/edits/manual entries, item evaluation counts, import/export/clear) |

### v1.1.0 notes & deferred items

- Full product/engineering/QA/UX audit and four-week plan: `docs/30-day-product-development-roadmap.md` (tracker: `docs/30-day-task-tracker.md`).
- Session continuity & Journal design: `docs/session-continuity.md`, `docs/superpowers/specs/2026-12-14-ember-continuity-journal-design.md`, `docs/superpowers/plans/2026-12-14-ember-continuity-journal.md`. Build import research: `docs/build-import-research.md`. Signing/updater investigation: `docs/signing-and-updates.md`.
- Deferred from v1.1.0: HTTP body size caps (`P1-10`), price-card retry/scroll (`O-12`), merge-on-import, incremental 4 MiB tailing, active-time analytics, per-session goals, row-level item-check detail, and moving campaign/Atlas editing into Journal. Build import (`M14` / `P1-06`) is the next planned batch.

## Next milestones (proposed; the user picks the order)

### M13: Playtest hardening (v1.0.2)
- Fix what the user and friends report from real play.
- Confirm in a real endgame session that map area IDs start with `Map`. `GameLog` counts runs only for those, or when no area ID is known.
- Turn real `Client.txt` lines, with player names removed, into test fixtures in `tests/Program.cs`.
- 1.0 `Conquerors_*` areas show no act, because act detection only matches `G<n>_`. Label them.

### M14: Path of Building import
- Paste a PoB code or a pobb.in link into My build. Decode it locally (base64 + zlib XML) into skills, gear, passives and resistances.
- Make the decoded build available to the Ember helper (behind `ShareBuild`) and to upgrade compare.
- Fetching a pobb.in link sends data off the PC: document it in the README Privacy section.

### M15: Crafting odds
- For a copied base and item level: the modifiers that can roll, with tiers and weights.
- The chance of hitting a target mod with common currency and omens.
- Risk: a trustworthy 1.0 modifier data source. RePoE-style exports may lag behind the patch.

### M16: Endgame loop
- Attach a Quick loot tally to its map run, and show profit per map in the Map run log.
- An end-of-session summary card (maps, ex/hr, best drop) that copies to the clipboard for Discord.

### Open questions for the user
- Unsigned exe: SmartScreen warns friends. Acceptable for now?
- An optional "check for updates once at startup" setting (off by default, listed in Privacy)? Today the check only runs when clicked.

## Facts worth knowing

- Real log: `D:\SteamLibrary\steamapps\common\Path of Exile 2\logs\Client.txt`. 1.0 format: `Generating level N area "G1_2" with seed N`. The same instance keeps its seed on re-entry. Towns use seed `1`.
- The GitHub repo has been public since 2026-12-14. `ember.ritzcar.dev/version.json` is still the first update source, and GitHub Releases is the fallback. Keep both current on every release. Never commit secrets, logs or `profile.json`: anyone can read the history.

## Release steps

1. Bump `<Version>` in `Ember.csproj` and `tag_name` in `site/version.json`.
2. Run the free suites (core, `--desktop`, `--phase3`). Commit and push `main`.
3. Close Ember, then run `powershell -ExecutionPolicy Bypass -File tools/package.ps1`.
4. Run `gh release create vX.Y.Z Ember-win-x64.zip --target main`.
5. Copy `Ember-win-x64.zip` into `site/downloads/` and `.cloudflare/output/v1/workers/default/assets/downloads/`. Copy `site/version.json` into `.cloudflare/output/v1/workers/default/assets/`.
6. Run `cf deploy --prebuilt`. Check `https://ember.ritzcar.dev/version.json`.

`site/` and `.cloudflare/` are not committed.

## Standing rules (from the user)

- No paid OpenRouter calls unless the user asks in that session.
- Ember never acts in game and never reads credentials or session cookies.
- Fetch on demand, cache heavily, no background polling.
- Update `README.md` with every feature, including Privacy when new data leaves the PC.
- High polish bar: check empty, loading, error and rate-limited states, and the 360 px and 440 px renders.


