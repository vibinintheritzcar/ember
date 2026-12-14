# Session continuity and the local Journal

**Status:** implemented in the working tree (2026-12-14), not committed.  
**Scope:** opt-in local persistence of sessions, map runs, trades, item checks, notes and campaign/Atlas/build progress, plus the **Journal** panel (`Ctrl+8`). Local-first; no cloud, account or telemetry.

## Goals

1. Remember the current session and recent sessions across app restarts.
2. Keep character-, league- and client-specific history without mixing events.
3. Track pending, completed and cancelled trades with explicit provenance and optional actual-price corrections.
4. Track campaign, Atlas and build-checklist progress and recommend the next campaign step.
5. Record explicit item checks (price checks and compares) without turning rendering into history.
6. Produce a shareable session summary and exportable/importable local history.
7. Recover from missing/corrupt files, future schemas and failed writes, and let the player clear everything.
8. Make collection transparent: master/category toggles, stored fields, retention, export/import and clear are visible.

## Storage

- File: `%LOCALAPPDATA%\EmberPoE2\Sessions\ledger.json`
- Format: indented JSON, `SchemaVersion: 2`.
- Backup: `ledger.json.bak` written before a normal save; a corrupt primary is restored from it.
- Clear residue cleanup removes `ledger.json`, `.tmp`, `.bak`, `.corrupt-*` and `pre-import-*` copies (and marker temp/corrupt copies). Both-unreadable files are preserved as `ledger.json.corrupt-<timestamp>` and the app starts empty with a notice.
- Clear marker: `ledger.json.cleared.json`, containing only `ClearedAt` and optional per-character timestamps. It contains no item, trade, note or character history. `Update` ignores log events older than the relevant marker so cleared history does not reappear from the 4 MiB log tail.
- Ingest watermarks: `TradeIngestAfter` / `EvaluationIngestAfter` prevent retroactive backfill when a category is re-enabled.
- Retention: at most 50/100/250/500 sessions (settings), 500 map runs and 200 trades/evaluations per session. Open sessions are always kept; pruning runs on save.
- Master toggle: **Settings → Game context → Remember session and trade history on this PC** (off by default).
- Category toggles: **Remember trade whispers, prices and status**, **Remember item checks**, **Remember session notes** (on when the master is on). Turning one off stops new writes for that category; existing rows stay visible read-only. Re-enabling never backfills the log tail.
- Clear: **Journal → History → Clear all / Clear character** (inline confirmation), or **Game context → Session history → Clear**. Clear also resets the live pace window.
- Export/Import: **Journal → History**. Export is an envelope with app marker, schema, export time and store; it excludes the clear marker. Import accepts the envelope or the legacy raw v1 store, caps at 16 MB, previews counts, backs up the current ledger as `ledger.json.pre-import-<unique>`, then replaces it. Import is disabled while history is off.

## Data model (schema v2)

```
SessionStore
  SchemaVersion, UpdatedAt, TradeIngestAfter?, EvaluationIngestAfter?, Sessions[]
LedgerSession
  Id, Character, ClientId, Class, Level, League
  LogSessionStart, StartedAt, LastSeenAt, ClosedAt?, EndedReason
  BaseVisits, BaseLevels, AreaLoads, LevelUps
  Notes
  Maps[], Trades[], Evaluations[]
  DismissedTradeIds[]
  CampaignDone[], AtlasDone[]
  BuildGoalsDone, BuildGoalsTotal
LedgerMapRun
  Key, Zone, AreaLevel, DurationSeconds, FinishedAt
LedgerTrade
  Id(hash), At, Incoming, Item
  Amount, Currency                  // listed whisper values
  ActualAmount?, ActualCurrency?    // user edit
  State, UpdatedAt, Note
  LedgerPriceSource, UserEdited, Manual
LedgerEvaluation
  Id, At, Kind(PriceCheck|Compare), Item, BaseType?, Slot?, Result?, Note?
EndedReason = Unknown | UserEnded | GameClosed | ProcessReplaced | CharacterSwitch | Inactivity
TradeState = Pending | Completed | Cancelled
```

- Trade `Id` is `SHA-256(raw Client.txt id)[..20]`; the raw id contains the seller name and is never stored.
- Evaluation id is `SHA-256(session.Id + kind + normalized item)[..20]`; repeating the same item+kind updates one row.
- Map identity is `areaId|seed|map-entry timestamp`, preserved across a portal out/back merge.
- No chat text, screenshots, API key, credentials, cookies, seller names or raw listings are stored.

## Session boundaries

- A session is keyed by **character + client id** (the parsed `Client.txt` pid), with `LogSessionStart` as the v1/empty-client fallback.
- Restarting Ember while the same game session continues resumes the same open session; maps/trades/evaluations are deduplicated by key/hash. A moved 4 MiB tail start with the same client id is **not** a new process.
- A new client process closes the previous open session with `ProcessReplaced` at its last seen time.
- Switching characters closes the previous character's open session with `CharacterSwitch`; switching back starts a fresh session and never re-attributes the other character's maps/trades.
- A fallback (non-log) session created by a manual trade/evaluation is closed with `ProcessReplaced` when a real log session for that character starts; it stays in history as a short manual session. Only one session per character is open.
- `Closing game gracefully` closes the open session with `GameClosed` at the log timestamp. The match is the exact system-message shape, not a chat line containing the phrase.
- `End session` closes with `UserEnded` at now and resets the in-memory pace.
- Sessions left open across a long gap are shown as ended after two hours; the next update closes them with `Inactivity`. Viewing history does not write.
- `Clear` records a persistent baseline; a resumed session starts at the clear time and its visit/level counters start from zero, so pre-clear play cannot inflate duration or analytics.

## Statistics

Computed from raw records, not stored as fixed numbers:

- maps, average map time, maps/hr; wall-clock duration (includes AFK and portal/re-entry time);
- logged incoming whispers, completed whisper sales, completed manual sales, purchases, pending and cancelled;
- whisper completion rate = whisper-completed / logged incoming whispers; manual sales are outside the denominator and can never push it above 100%;
- recorded sold value split into confirmed (actual/user-entered) and whisper-priced, per currency; currencies are never silently combined;
- item checks and distinct items; campaign/Atlas/build-goal snapshots.

Journal shows completed-sale values in their recorded currencies, split into confirmed and whisper-priced. Historical `ex/hr` is deliberately not shown because the rates at the time were not stored. Live `ex/hr` remains in **Game context** and is based on marked sold whispers; Journal does not claim a ledger-based `ex/hr`. No profit, currency spent/gained, XP or sale-probability metric is shown.

## Trade workflow

- Incoming and outgoing whispers are ingested as `Pending` with provenance `Detected whisper`; a whisper never completes a trade.
- **Sold** sets `Completed` / `User-confirmed`; **Cancel** sets `Cancelled`; the active state is an explicit undo (for example `Undo sold`), not a silent toggle.
- **Edit** records actual amount/currency/item/note, keeps the listed whisper values, and sets `UserEdited`; re-ingest never overwrites an edited row.
- **Add trade** creates a `User-entered` sale or purchase, completed by default, with no whisper id.
- **Delete** removes the row and remembers its hashed id in `DismissedTradeIds` so re-ingest cannot resurrect it.
- Historical rows show item, listed/actual amount and currency, time, state and provenance; seller names remain only in the live `Client.txt` whisper log.

## Campaign, Atlas and build progress

- Campaign checks remain in the per-character inventory (`CampaignDone`), exported/imported with the profile bundle. **Next** is the first unchecked step in the selected act, preferring the current zone; it is a recommendation, not a detected quest state.
- Atlas milestones use a per-character `AtlasDone` set keyed by `group|entry`, persisted in the inventory and included in profile export/import.
- The current session snapshots campaign/Atlas completion and build-checklist done/total; Journal Progress shows the counts and per-session deltas. Editing stays in Game context/My build in v1.
- Ember does not detect quests, XP, Atlas completion or currency spent/gained from the game.

## Failure handling

- Missing file: start empty, no error.
- Corrupt primary with valid backup: recover, copy the backup back to primary, show a notice.
- Both corrupt: preserve both as `.corrupt-*`, start empty, show a notice.
- Future schema (`SchemaVersion > 2`): open read-only, never rewrite/rename/clear/import over it, show a notice. A corrupt marker is preserved without moving it while read-only.
- Disabled history: no new writes; existing rows remain visible read-only; Export/Clear stay available; Import is disabled. Opening stored history with history off uses `Load(backup: false)` so it does not create/update `.bak`.
- Save failure: user edits (trade state/actual, manual trade, delete, note, evaluation, build goals, campaign/Atlas, close) are rolled back and the failure is reported; log-derived ingest may remain in memory for the next save attempt. No partial JSON is left at the primary path (tmp + move).
- Import failure: no partial write; the previous store is restored; the pre-import backup remains.
- Clear failure: the marker is written before destructive changes. If the marker cannot be written, nothing is touched and the previous store/baseline remain. If a later deletion or scoped rewrite fails, the clear is reported as failed; a scoped rewrite failure restores the previous store, while a residue deletion failure leaves the marker in place so old log lines stay suppressed. A failed scoped clear does not delete the only good recovery backup.

## Tests

Core (`tests/JournalCoreCheck.cs`, 59 checks): v1 migration and future read-only; clear marker/residue/anti-backfill; graceful close/reset/PID/character switch/tail slide/inactivity; trade edit/manual/delete/dismissed/re-ingest; stats/summary splits; evaluation dedupe/policy/no-backfill; retention/prune; notes/build goals; import/export/preview/legacy/validation/backup/rollback.

Desktop (`tests/JournalDesktopCheck.cs`, `tests/JournalUiCheck.cs`, `tests/JournalQaCheck.cs`): 22 settings/live checks, the UI checks, and 22 QA checks covering settings/policy, evaluation hooks, rail/Ctrl+8, Session/History/Trades/Progress, off/read-only/future/corrupt/import-error states, paging, league filters, trade edits/manual purchases, privacy gate, restart/recovery, seller-name audit, and 26 renders at 360/440.

Phase3 remains the live public-data smoke suite; no new network surface was added.

## Known limitations / deferred

- `GameLog` reads only the last 4 MiB; a very long session can lose its original start. Incremental tailing is deferred.
- Sessions use local log timestamps; a clock change or mixed time zones can shift durations.
- Historical trade value is shown in recorded currencies; historical `ex/hr` is not shown.
- Import replaces history; merge-on-import is deferred.
- Campaign/Atlas editing stays in Game context/My build; moving it into Journal is deferred.
- Item checks are stored with item/result/note but the Journal currently shows counts, not a row-level list; a detail list is deferred.
- The one-click session/map reset and the Journal `End session` are local only and never send game input.

## Future integration

- Incremental log tailing and richer active-time analytics.
- Session → build/goal correlation and per-session goals.
- Merge-on-import and richer character comparisons.
- Signed release / updater architecture remains separate in `docs/signing-and-updates.md`.


