# Ember 30-day task tracker

Companion to `docs/30-day-product-development-roadmap.md`. Update status and dates here as work lands. One commit per milestone after sign-off.

**Last updated:** 2026-12-14  
**Release target:** v1.1.0 (Week 4), with an optional v1.0.2 stabilization cut at the end of Week 2.
**Current batch:** shipped as `v1.1.0` (stabilization + Continuity/Journal v1). Next planned batch: `P1-06` (`.build`/PoB import v2).

## Status key

`Done` · `In progress` · `Blocked` · `Planned` · `Deferred`

## Session continuity batch (2026-12-14)

| Item | Status | Evidence |
|---|---|---|
| Opt-in local ledger (`Sessions/ledger.json`) | Done | Core persistence/dedupe/recovery tests |
| Per-character session history | Done | `SessionLedger.ForCharacter`, desktop UI |
| Map/trade dedupe across restarts | Done | `GameLog.MapRun.Key`, hashed trade IDs, core restart test |
| Pending/completed/cancelled trades | Done | Core status test, desktop sold/cancel UI |
| Campaign **Next** recommendation | Done | Core/desktop test |
| Per-character Atlas milestones | Done | `Inventory.AtlasDone`, desktop check/progress test |
| Copy/export/clear history | Done | Desktop reload, export-payload and clear checks; core `Clear`/JSON checks |
| Corrupt/missing ledger recovery | Done | `.bak`, both-corrupt preservation tests |
| Build import research | Done (research note) | `docs/build-import-research.md` |
| Signing/updater architecture | Done (research note) | `docs/signing-and-updates.md` |
| Build import implementation | Planned (next batch) | Validate formats and mapping first |

Batch verification (2026-12-14, after the final regression additions):

- build: 0 warnings, 0 errors;
- core: `PASS`;
- desktop: `Desktop PASS` (includes New Chat truthfulness, league-change clearing, over-limit regex copy, invalid-shortcut reload, ledger reload/export/clear);
- live public feeds: `--phase3` PASS, including Verisium 24, Forgemarks 17, UncutGems 42 and LineageSupportGems 86 lines on the live league.

Two areas in the wider 30-day plan remain deliberately partial: `P1-10` (HTTP body size caps) and `O-12` (price-card retry/scroll) are follow-up work, not blockers for this batch.

## Continuity v1 — Journal batch (2026-12-14)

| Item | Status | Evidence |
|---|---|---|
| Journal panel (`Ctrl+8`) with Session/History/Trades/Progress | Done (W3) | `ContinuityView`, rail/`Ctrl+8`, renders |
| Schema v2 migration, future read-only, clear marker/residue | Done (W1) | 59 `JournalCoreCheck` checks |
| Session lifecycle: graceful close, PID/client id, character switch, fallback, inactivity | Done (W1) | Core restart/failure tests |
| Trade actual price, manual trades, delete/dismiss, re-ingest protection | Done (W1/W2) | Core + desktop checks |
| Item evaluations (price check/compare) and policy/retention watermarks | Done (W1/W2) | Core + desktop checks |
| Campaign/Atlas/build-goal snapshots and Journal Progress | Done (W1/W2/W3) | Core + desktop checks |
| Import/export/preview/backup + legacy v1 | Done (W1) | Core import/export checks |
| Off/read-only, league filters, paging, provenance labels | Done (W3) | Journal UI checks/renders |
| QA fixtures, end-to-end/failure matrix, 360/440 review | Done (W4) | 22 QA checks, 26 renders, full desktop PASS |
| Docs/privacy/roadmap and final phase3 verification | Done (coordinator) | README, this doc, roadmap; build 0/0, core/desktop/phase3 PASS |

Design: `docs/superpowers/specs/2026-12-14-ember-continuity-journal-design.md`. Plan: `docs/superpowers/plans/2026-12-14-ember-continuity-journal.md`.

Final verification (2026-12-14): build 0/0; core PASS (59 Journal checks); desktop PASS (22 settings/live, UI, 22 QA, 26 renders); Phase3 PASS. No commits; uncommitted pending sign-off.

## Week 1 — Stabilization, trust baseline, tests

| ID | Task | Priority | Effort | Owner | Status | Acceptance | Notes |
|---|---|---|---|---|---|---|---|
| B-01 | Downside-aware trade filters | P1 | S | — | Done | Direction test passes | `Market.Query`, `Gear.IsDownside` |
| B-02 | Trade cache self-heal | P1 | S | — | Done | Corrupt cache repaired test | `Market.Reference` |
| B-03 | Profile backup/recovery | P1 | S | — | Done | Recovery + corrupt copy test | `Companion.cs` |
| B-04 | Inventory backup/recovery | P1 | S | — | Done | Recovery + corrupt copy test | `Economy.Inventory` |
| B-05 | Game-context render guard | P1 | S | — | Done | Desktop identity test | `Profiles.InspectorSignature` |
| B-06 | Chat composer focus cue | P1 | S | — | Done | Desktop focus test | `Shell.cs` |
| B-07 | Modifier status visibility | P1 | S | — | Done | Phase3 visible check | `ItemTools.RollStatusSet` |
| B-08 | Settings/Build navigation | P1 | S | — | Done | Desktop rail test | `Shell.Go` |
| B-09 | Clear stale trade results on league change | P1 | S | — | Done | Desktop league-switch regression | `Workbench.TradeChanged` |
| B-10 | Whisper `I'd like` parsing | P1 | S | — | Done | Core whisper test | `GameLog.Whisper` |
| B-11 | Truthful New Chat message | P2 | S | — | Done | Desktop on/off history test | `Chat.NewChat` |
| B-12 | Stash manual-value merge | P2 | S | — | Done | Core merge test | `Inventory.Add` |
| B-13 | Regex copy limit | P2 | S | — | Done | Desktop over-limit copy test | `Workbench.CopyGeneratedRegex` |
| B-14 | Validate saved hotkeys on load | P1 | S | — | Done | Desktop invalid-preference reload test | `WindowTools.ConfigureKeys` |
| B-15 | Session recap identity/enable | P1 | S | — | Done | Core + clipboard test | `Profiles.CopySessionRecap` |
| B-16 | Crash-safe context timer | P1 | S | — | Done | Build + diagnostics | `Overlay.ReadArea` |
| P1-02 | Data provenance metadata | P1 | S | — | Planned | Every dataset has patch/source/date | Start Week 1 |
| P1-04 | First-run log detection + diagnostics | P1 | M | — | Planned | Steam/Epic/custom paths | Week 1 |
| P1-08 | Named cases/temp fixture/storage guard | P1 | M | — | In progress | Clean-clone pass | Storage guard done |
| T-02 | `Client.txt` fixture matrix | P1 | M | — | Planned | CRLF/BOM/4 MiB/multi-client | Week 1 |
| O-01 | Current poe.ninja categories | P1 | S | — | Done | Routing + live checks: Verisium 24, Forgemarks 17, UncutGems 42, LineageSupportGems 86 | `Knowledge.cs`, `Economy.cs` |
| P1-01 | Price confidence/variant caveat | P1 | M | — | Planned | Thin market + roll warning; live/cached/estimated/unavailable labels with timestamp | Week 1/2 |

## Week 2 — Core improvements

| ID | Task | Priority | Effort | Status | Acceptance |
|---|---|---|---|---|---|
| P1-03 | Opt-in session ledger | P1 | M | Done | Core restart/recovery plus desktop reload, export-payload and clear checks |
| P1-03a | Session history UI, trade statuses, export/clear | P1 | M | Done | History expander, pending/completed/cancelled, Copy, Export dialog and confirmed Clear |
| P1-03b | Campaign next objective + Atlas milestone tracking | P1 | S | Done | Next step shown; Atlas checks persist/export; tests |
| P1-05 | Campaign next objective + auto-act | P1 | S | Done | Next permanent reward shown; auto-act already existed |
| P1-06 | `.build`/PoB import v2 | P1 | M | Planned | Next batch after session continuity |
| P1-09 | Privacy-toggle honesty | P1 | S | Planned | Labels/README match behavior |
| P1-10 | Price/reference resilience | P1 | M | In progress | Base-only fallback done; size caps pending |
| P2-01 | Notice severity + chat retry | P2 | S | Planned | Success not red; retry restores |
| T-03 | Offline trade estimate/link suite | P1 | M | Planned | Parse/Link/ListingPrices/Estimate |
| T-04 | Offline stash valuation suite | P1 | M | Planned | Units/manual/empty/save failure |

## Week 3 — Differentiators and UX

| ID | Task | Priority | Effort | Status | Acceptance |
|---|---|---|---|---|---|
| U-01 | Upgrade verdict v2 | P1 | M | Planned | Requirements/all-ele/unique caveat |
| P2-02 | Accessibility pass | P2 | M | Planned | AA text, focus, names, targets |
| P2-03 | Stash search/sort/export | P2 | M | Planned | 500 holdings usable |
| O-12 | Price-card compact states | P2 | S | In progress | Basis kept, filters hidden; retry/scroll remain |
| P2-05 | Boss readiness v1 | P2 | M | Planned | Known boss cards only |
| P2-09 | DPI/placement/hit targets | P2 | M | Planned | Mixed-DPI placement |
| T-05 | Recorded poe.ninja/PoE2DB/Wiki fixtures | P1 | M | Planned | New cats/429/5xx/bad body |
| T-06 | Price-card state matrix | P1 | M | Planned | Compact/error/retry/no listings |

## Week 4 — Quality and release

| ID | Task | Priority | Effort | Status | Acceptance |
|---|---|---|---|---|---|
| P2-10 | Log parse performance | P2 | M | Planned | p95 ≤ 50 ms, off UI thread |
| P2-08 | Diagnostics panel | P2 | S | Planned | Version/log/data dates/copy |
| R-01 | Full regression + renders | P1 | M | Planned | All suites pass, 360/440 reviewed |
| R-02 | Docs/privacy/roadmap | P1 | S | Planned | README accurate |
| R-03 | Package/version consistency | P1 | S | Planned | Clean clone package + manifest |
| R-04 | Next-month plan | P2 | S | Planned | Week 5–8 prioritized |

## Deferred

| ID | Task | Reason |
|---|---|---|
| P3-01 | Passive tree/DPS/defence planner | Better integrated with PoB/Solved Exile; very large |
| P3-02 | Crafting odds/simulator | Data/model risk; Craft of Exile is the reference |
| P3-03 | Localization | High effort; English item names in 1.0 reduce urgency |
| P3-04 | High-contrast theme | Accessibility value, not this month’s critical path |
| P3-05 | Mobile/site parity | Site tools are separate |
| P3-06 | ML price estimates | Requires data/training pipeline |
| P3-07 | Auto-update installer/signing | Release-engineering follow-up |

## Release gates

- No open P0; P1s met or explicitly deferred with reason.
- Core, desktop and Phase3 free suites pass.
- 360/440 renders reviewed for every panel and state.
- README privacy matches behavior; every new feature documented.
- `Ember.csproj` version and `site/version.json` tag agree.
- Package from a clean build; no secrets/logs/profile data committed.


