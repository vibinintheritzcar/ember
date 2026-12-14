# Ember Continuity — brainstorming findings

**Date:** 2026-12-14  
**Scope:** the session-continuity initiative that became the Journal design. This note records what was inspected, what the product can truthfully detect, the approaches considered, and the product decisions the user made.

## What was inspected

- `GameLog.cs`, `SessionLedger.cs`, `Profiles.cs`, `Session.cs`, `Workbench.cs`, `PriceCheck.cs`, `Economy.cs`, `Companion.cs`.
- The real `Client.txt` tail on this machine, including `Closing game gracefully`, scene changes, level-ups, whispers and window-focus noise.
- The existing session card, map-run log, whispers, campaign/Atlas checks, build checklist, stash snapshots, profile/inventory backups and tests.
- The previous 30-day audit/roadmap and the public competitor notes already in the repository.

## What can be detected truthfully

**Reliable from `Client.txt`:** game process/client start, zone entries, endgame map completions (with portal re-entry merge), character/class/level-ups, incoming/outgoing trade whispers, and `Closing game gracefully` as a session-end signal. Window focus exists but is too noisy to call playtime.

**Reliable because Ember performs it:** explicit `Alt+W` price checks, local Compare/verdict actions, saved searches, stash snapshots, and the player's explicit `Mark sold` / `Cancel` choice.

**Not reliably detectable:** trade completion, the actual sale price, currency gained/spent, quest completion, XP percentage, stash changes, or which items the player evaluated. A whisper is intent, not a sale.

**Existing gaps found:** no session notes, no item-evaluation records, no provenance labels, no actual-price correction, no per-category opt-in, no retention/import UI, limited historical analytics, and fragmented live/history/trade surfaces.

## Approaches considered

### Surface

| Option | Outcome |
|---|---|
| New Journal panel | **Chosen by the user.** Dedicated Session/History/Trades/Progress surface; Game context stays the live HUD. |
| Rebuild Game context into tabs | Rejected: the pin panel becomes dense and history competes with in-play information. |
| Deepen current panels only | Rejected: the fragmentation remains. |

### Trade capture

| Option | Outcome |
|---|---|
| One-click + optional edit | **Chosen by the user.** Keep `Mark sold`/`Cancel` fast; `Edit` records actual price/item/note; provenance labels. |
| Confirm details every time | Rejected: interrupts the trade flow. |
| One-click only | Rejected: cannot distinguish listed from final price. |

### Storage

| Option | Outcome |
|---|---|
| Extend `SessionLedger` to schema v2 | **Chosen.** One store, one migration/recovery path, existing dedupe/tests retained. |
| New event-sourced store beside it | Rejected for v1: two stores and migration risk. |
| UI aggregation only | Rejected: cannot persist edits, notes or evaluations. |

### Detection

Passive log parsing plus explicit local actions was chosen. Screen/OCR, memory reading and trade-site polling were rejected as invasive, brittle or unable to prove a sale.

## Product decisions

- Visible panel **Journal**; internal `Continuity` to avoid the existing encrypted-chat `Journal` class.
- Journal rail slot is `Ctrl+8`, preserving Ctrl+1–7.
- Local log reading is owned by the history master toggle, not the AI sharing toggles; AI toggles only gate the model request.
- Manual trades count in totals/value/ex/hr but never in the whisper completion-rate denominator.
- Item checks are one row per distinct item+kind per session, at explicit action boundaries; rendering never records.
- Off-with-data is read-only; category-off shows existing rows with a banner; import is disabled while off.
- Clear deletes the ledger and all recovery/pre-import copies, leaves only a timestamp marker, and resets the live pace.
- Historical `ex/hr` is not shown; current-session `ex/hr` is marked estimated when any sale is whisper-priced.
- No profit, currency spent/gained, XP, quest detection or automatic-sale claim.

## Open questions resolved during review

- Session end after a reset, character switch, PID change and 4 MiB tail slide.
- Character-aware manual-trade fallback.
- Re-ingest preserving user edits and deleted trades.
- Clear not resurrecting old log lines.
- Future-schema read-only and corrupt recovery.
- Import validation/backup/legacy raw v1.
- Paging/retention/league scoping.
- Strict test modes so blocked checks cannot print PASS.

## Deferred

Merge-on-import, incremental 4 MiB tailing, active-time (focus) analytics, automatic quest detection, per-session goals beyond the build checklist link, trend charts beyond a sparkline, and moving campaign/Atlas editing from Game context into Journal.
