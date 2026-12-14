# Ember Continuity v1 — Journal design

**Date:** 2026-12-14  
**Status:** builder review complete; design for approval; no product code written for this initiative yet  
**Scope:** the Windows WPF app in this repository, its local session/trade ledger, and the new Journal surface.  
**Decision summary:** add an eighth rail panel, **Journal**, with Session, History, Trades and Progress tabs; extend the existing opt-in local ledger to schema v2; keep one-click `Mark sold` / `Cancel` and add optional corrections; never infer a completed trade, quest completion, XP, currency spent or profit.

## 1. Intent and why

Ember already knows a surprising amount about a play session, but the knowledge is scattered across Game context, Trade whispers, My build, Stash and the existing session-history expander. A player who returns after a restart can see fragments, not a coherent story.

Continuity v1 makes Ember understand the ongoing Path of Exile 2 experience: what was played, with which character and build, what maps and trades happened, what was evaluated, what progressed, and what the player wants to do next. It must do that without inventing facts, without a cloud account, and without reading anything the game did not already put in `Client.txt` or the player did not explicitly confirm.

The product promise is:

> Ember remembers what it can prove, asks when it cannot, and shows which is which.

## 2. What exists today (verified recon)

- **Existing ledger:** opt-in `%LOCALAPPDATA%\EmberPoE2\Sessions\ledger.json`, schema v1, per-character sessions, map runs, pending/completed/cancelled trades, campaign/Atlas snapshots, `.bak` and corrupt-copy recovery, export and clear.
- **Existing live surfaces:** Game context session card, map-run log, campaign checklist with **Next**, Atlas milestones, trade whispers with `Mark sold`/`Cancel`, session history expander, Copy recap.
- **Reliable log signals:** `Generating level N area "..." with seed N`, `You have entered ...`, `[SCENE] Set Source [...]`, `Name (Class) is now level N`, `@From`/`@To` trade whispers, and `Closing game gracefully`.
- **Weak or unusable log signals:** window focus is present but noisy; there is no quest-complete, XP-percent, currency-spent, stash-change or trade-complete event.
- **Ember-owned signals:** explicit price checks, compare/upgrade verdicts, saved searches, stash snapshots and the player's `Mark sold` / `Cancel` choices. These are reliable because Ember performs or receives them locally.
- **Current gaps:** no session notes/goals, no item-evaluation records, no provenance labels, no actual-price correction, no per-category opt-in, no retention/import UI, limited historical analytics, and fragmented live/history/trade surfaces.

The real log sample confirms `Closing game gracefully`; that is the one new session-end signal this design depends on. When it is absent (crash, kill), Ember falls back to explicit user end, process replacement or inactivity.

## 3. Goals, non-goals and anti-goals

### Goals

1. One Journal surface that connects current session, history, trades and progression.
2. Preserve useful context across Ember restarts and game sessions.
3. Make every stored fact traceable to **Detected**, **User-confirmed**, **User-entered** or **Inferred**.
4. Keep local-first storage, opt-in collection, transparent fields and user-controlled export/deletion.
5. Make trade history useful without pretending a whisper is a sale.
6. Make analytics explainable: every number has a definition, a source and a caveat.
7. Survive corrupt files, schema upgrades, partial writes, missing logs, duplicate/out-of-order events and long histories.
8. Keep the change incremental: existing panels and workflows keep working.

### Non-goals (v1)

- No automatic trade completion, sale-price inference, quest completion, XP percentage, currency gain/spend, stash change or profit calculation.
- No screen reading, OCR of the game, memory reading, input automation or credentials/cookies.
- No cloud sync, account, telemetry, ads or background polling beyond the existing 4-second `Client.txt` tail.
- No full build planner, DPS simulator, loot filter or boss-readiness system.
- No merge-on-import; v1 import replaces after a backup and confirmation.

### Anti-goals

- A dashboard that shows a precise-looking `div/hr` built from asking prices or unconfirmed whispers.
- A "completed trade" created because Ember copied a whisper.
- Storing seller names, chat text, screenshots, API keys or raw listing payloads in the ledger.
- A second competing source of truth next to the existing profile/inventory files.
- Breaking the existing Game context/Trade workflows to make the Journal look tidy.

## 4. Constraints

- Windows-only WPF, .NET 10, existing code-behind style; no MVVM rewrite.
- `MainWindow` remains one partial class; new feature code goes in `Continuity.cs`; new view in `Views/ContinuityView.xaml`. The user-facing panel is called **Journal**, but the internal names avoid the existing chat-history `Journal` class in `Journal.cs`. The view instance is `Continuity`.
- `Views/Accessors.g.cs` is generated; never hand-edit.
- `Theme.Install()` before XAML; use Obsidian Ember palette and resources.
- No test framework; inline `throw` assertions, with new test files to reduce contention.
- Existing privacy promises in `README.md` are requirements.
- No paid OpenRouter suites. Journal v1 adds no new network surface; it may reuse the existing on-demand poe.ninja currency lookup for displayed conversions.
- The current working tree contains the uncommitted continuity/stabilization batch. It must be preserved; no reset, stash, discard or main-branch commit without approval.
- **Local log reading is separate from AI sharing.** Today, turning off both `IncludeArea` and `IncludeCharacter` stops all log reading. With Journal enabled, the master history toggle owns local log reading: if history is on, Ember reads `Client.txt` locally even when both AI context toggles are off. The AI toggles only control what is sent to the model. Settings, the privacy preview and README must say this in plain language. With history off, the old behavior remains.

## 5. Approaches considered

### 5.1 Where the experience lives

| Option | What it gives | Trade-off |
|---|---|---|
| **New Journal panel (chosen)** | A dedicated place for Session, History, Trades and Progress; Game context stays the live HUD; room for provenance and analytics | Eighth rail slot, Ctrl+8, docs/tests updates, some overlap with existing history expander |
| Rebuild Game context | No new icon; one surface for live and history | The pin panel becomes dense; history browsing competes with in-play information |
| Deepen current panels only | Lowest risk; no navigation change | The fragmentation the initiative exists to solve remains |

**Chosen:** New Journal panel. The user selected this in brainstorming.

### 5.2 How trades are captured

| Option | What it gives | Trade-off |
|---|---|---|
| **One-click + optional edit (chosen)** | Fast `Mark sold`/`Cancel`; actual amount/currency/note can be corrected; provenance labels | Default records the whisper price as unconfirmed; accuracy depends on optional edits |
| Confirm details every time | Consistent actual-price records | Interrupts the trade flow on every sale |
| One-click only | Simplest; current behavior | No way to distinguish listed price from final price |

**Chosen:** One-click + optional edit. The user selected this in brainstorming.

### 5.3 Storage model

| Option | What it gives | Trade-off |
|---|---|---|
| **Extend the existing `SessionLedger` to schema v2 (chosen)** | One store, one migration path, existing recovery/dedupe/tests retained | The class grows; schema v2 needs careful migration |
| New event-sourced `JournalStore` beside the ledger | Cleaner event model, easy projections | Two stores, two recovery paths, migration risk |
| UI aggregation over current in-memory/ledger data | Least work | Cannot persist evaluations, notes or actual prices |

**Chosen:** extend `SessionLedger`. New behavior is additive; v1 files migrate on read and are written as v2 on the next save. A future-version file is preserved and opened read-only instead of being treated as corrupt.

### 5.4 Detection model

| Option | What it gives | Trade-off |
|---|---|---|
| **Passive log parsing + local action recording (chosen)** | Honest, read-only, no game input; Ember knows its own checks | Limited to what logs and Ember expose |
| Screen capture/OCR or memory reading | More events in theory | Invasive, brittle, against the product rules |
| Trade-site polling for completion | Could confirm listings | Rate limits, no authentication, cannot prove a sale; rejected |

**Chosen:** passive log parsing plus explicit local actions. No new network calls for detection.

### 5.5 Builder review resolutions

A fresh builder review asked seven planning questions. All are settled here as design calls:

| Question | Resolution |
|---|---|
| What creates an evaluation row? | Only explicit price checks and compares, at the action boundary, one row per distinct item+kind per session; rendering never records. `Item` is the candidate title, `Result` the verdict, optional `Note` the equipped comparison. Saved/trade searches are not evaluations in v1. |
| Do manual trades count? | Yes in total completed, recorded value and ex/hr; no in the whisper completion-rate denominator. Labels always show `whisper · manual` split. |
| What does Off show with existing data? | Stored rows are shown read-only with an off banner; Export/Clear stay reachable. No live Journal data when the master is off; Game context/My build remain the live surfaces. |
| How do toggles/retention reach the ledger? | A `LedgerPolicy` passed to `Configure`; watermarks prevent backfill when re-enabled; retention is applied on save. |
| Does Clear reset live pace? | Yes. Clear is storage plus a fresh live baseline. The ledger file is deleted; a separate timestamp-only marker prevents old log lines from reappearing. |
| Fallback vs real session? | One open session per character; a log-backed session wins. A fallback is closed with `ProcessReplaced` when a real log session starts. |
| Are 100-row views hard caps? | No; History and Trades page by 100, so retention up to 500 sessions is reachable. |

## 6. Product design

### 6.1 Navigation and shell

- Add `NavContinuity` to the rail after Settings, with a journal/book icon and tooltip **Journal · Ctrl+8**.
- Add `ContinuityView` (`Views/ContinuityView.xaml`) and `Continuity.cs` partial. The visible title is **Journal**; the internal names avoid the existing `Journal` chat-store class.
- Ctrl+1–7 keep their existing meanings (Chat, Workbench, Stash, History, Game context, My build, Settings); Ctrl+8 opens Journal. This avoids breaking muscle memory and existing docs/tests.
- Update shortcut text everywhere from "Ctrl+1 to Ctrl+7" to "Ctrl+1 to Ctrl+8".
- Game context keeps its live session card, campaign/Atlas reference, whispers and existing session-history expander in v1. Add an **Open Journal** action next to the session card and history expander. The Journal is the deep surface; Game context remains the in-play HUD. Removing the duplicate history expander is deferred to avoid breaking a working workflow.

### 6.2 Journal tabs

Four tabs, wrapping at 360 px:

1. **Session** — current open session, live detected metrics, provenance legend, session note, `Copy recap`, `End session`, `Open Game context`.
2. **History** — per-character session timeline with filters, expandable detail, `Copy`, `Export`, `Import`, `Clear`.
3. **Trades** — trade ledger with status/direction/character filters, listed vs recorded/actual price, provenance chips, `Sold`/`Cancel`/`Edit`/`Delete`, `Add trade`; 100 filtered rows per page with `Load more`.
4. **Progress** — per-character campaign/Atlas counts, next objective, build-checklist progress (done/total and next unchecked goal), progress-over-time timeline, `Open campaign guide` and `Open My build`.

Analytics live in the History tab: a top summary strip (current character or all characters) and a per-session detail block. This keeps the tab count manageable at 360 px.

### 6.3 Key flows

#### First open / history off

- Master off, no stored history: Journal shows an empty state: "Session history is off. Ember can remember maps, trades and progress locally." with a button to open Settings. No hidden writes.
- Master off, stored history exists: Journal shows the stored history **read-only** with an off banner; Export and Clear stay reachable. The Session and Progress tabs say that live history is off and link to Game context/My build for the live surfaces. Nothing new is written.
- Master on, a category toggle off: the affected tab shows its existing rows read-only with a "New <trades/evaluations/notes> are not being saved" banner; new actions do not create rows. Export and Clear stay reachable.
- Journal never shows a live session that it is not recording; the live Game context and My build remain the places to see current data when history is off.

#### During play

- Game context continues as today.
- On entering an endgame map, the current session map count updates.
- On a `@From` whisper, the trade appears as **Pending · Detected whisper**. Nothing is marked complete.
- On an explicit price check or compare, if evaluations are enabled, the Journal records one local evaluation row for that item. A row is created at the action boundary, never from `DrawItems`/`DrawVerdict` rendering. Price checks record after the check completes (including "no listings"); compares record when the candidate B item is set by the item hotkey, a paste, or a saved-slot choice. `Item` is the candidate title; `Result` is the verdict; `Note` may say `vs <equipped title>`. Repeating the same item+kind in a session updates that row's timestamp/result instead of adding duplicates. Saved searches and trade searches are not item evaluations in v1. No seller names, no raw item text.
- The Session tab shows `This session: 6 maps · 2h 14m wall clock · 3 whispers · 1 confirmed sale · 8 items evaluated`.
- `Copy recap` uses the existing Discord-ready format plus the new counts, with the same no-seller-name rule.

#### Marking a trade

- `Mark sold` sets **Completed · User-confirmed** and keeps the listed amount/currency as the recorded price.
- `Edit` opens an inline row for actual amount, currency, item and note. Saving sets **Completed · User-edited** and records `ActualAmount`/`ActualCurrency`; the listed values remain visible.
- `Cancel` sets **Cancelled · User-confirmed**.
- Clicking the active state returns it to Pending (existing behavior).
- A completed trade with no edit is labelled `Whisper price`, not `Final price`.
- `Add trade` creates a **User-entered** row for a purchase/sale that had no whisper; it is completed by default and clearly marked manual.

#### Ending a session

- `End session` asks for confirmation, closes the open session with `UserEnded` at the current time, and resets the in-memory pace window (same effect as the existing Reset session). It sends nothing to the game.
- `Closing game gracefully` closes the session with `GameClosed` at the log timestamp.
- A new game process (client id / PID change) closes the previous open session with `ProcessReplaced` at its last seen time. A sliding 4 MiB log tail that moves `SessionStart` later is **not** a new process when the client id is unchanged.
- A character switch closes the previous character's open session with `CharacterSwitch` at its last seen time; switching back starts a fresh session and never re-attributes the other character's maps/trades.
- A fallback (non-log) session created by a manual trade/evaluation is closed as `ProcessReplaced` when a real log session for that character starts; it stays in history as a short manual session. Only one session per character is open.
- An open session idle for more than two hours is shown as ended; it is closed as `Inactivity` on the next update. Viewing history does not write.
- A session note is saved on the Session tab; notes are user-entered and opt-in.

#### History and progression

- History lists 100 sessions per page, newest first, filtered by character/league, with `Load older` up to the retention limit. Each card shows date, duration, maps, confirmed trades, evaluations, campaign/Atlas/build-goal counts and a provenance summary.
- Expanding a card shows the six most recent maps and trades for that session, plus the note.
- Progress shows the same campaign/Atlas sets as Game context, with a per-session delta timeline. It also shows the per-character build checklist (done/total and next unchecked goal) from My build. Manual checks still happen in Game context/My build in v1; the Progress tab links there. This avoids two editable copies of the same checklist.

#### Export, import, clear

- `Export` writes an envelope with app version, schema version, export time and the store. The file contains item names and notes; the confirmation says so. It never contains seller names, chat text, screenshots or the API key.
- `Import` validates size (≤ 16 MB), JSON, app marker and schema. It accepts the old raw `SessionStore` export as v1 for compatibility, previews session/trade counts, then requires **Replace current history** confirmation. The current ledger is backed up as `ledger.json.pre-import-<timestamp>` before replacement. Future-schema files are refused with an explanation.
- `Clear` offers **Clear all** and **Clear this character**, each with confirmation. Trade and evaluation rows go with the selected scope.

### 6.4 States and polish

Every tab covers:

- **Off:** master or category toggle off. With stored rows, show them read-only plus an off banner; with no rows, show the empty/off state and a Settings link.
- **Empty:** no sessions, no trades, no evaluations, no progress.
- **Corrupt/recovered:** visible notice, preserved copy, no silent data loss.
- **Read-only future schema:** visible notice, all write actions disabled.
- **Import error:** specific reason (size, JSON, schema, app marker), no partial write.
- **Save failure:** notice with the local path, in-memory data retained.

Compact rules: 360 px and 440 px renders; tabs wrap; rows stack; money/pace figures use tabular numerals and right alignment; metadata uses `Muted`, not failing `Faint`; status is text plus color, never color alone. One amber primary action per tab: `Copy recap` (Session), `Export` (History), `Add trade` (Trades), `Open campaign guide` (Progress).

## 7. Detection and provenance rules

| Fact | Source | Provenance | Rule |
|---|---|---|---|
| Session start | `GameLog.SessionStart` / PID | Detected | First parsed event for the client process |
| Session end | `Closing game gracefully` | Detected | Close at the log timestamp |
| Session end | user action | User-confirmed | Close at now; reset pace |
| Session end | PID change / client id change | Inferred | Previous session closed at last seen with `ProcessReplaced`; a moved 4 MiB tail start with the same client id is not a new process |
| Session end | character switch | Inferred | Previous character's session closes with `CharacterSwitch`; switching back starts a fresh session |
| Session end | > 2h idle | Inferred | Shown as ended; closed on next update |
| Character/class/level | `is now level` | Detected | Snapshot on the session; may be stale before the first level-up |
| Map run | area generation + entry/exit | Detected | Existing endgame-only and portal-merge rules |
| Incoming whisper | `@From ... to buy your ...` | Detected | Creates a **Pending** trade; never completed |
| Outgoing whisper | `@To ...` | Detected | Creates a pending outgoing row; not counted as a sale |
| Trade completed/cancelled | player action | User-confirmed | Only the player can change state |
| Actual sale price | player edit | User-edited | Preserved separately from the listed whisper price |
| Manual trade | player form | User-entered | Clearly marked; no whisper id |
| Price check / compare | Ember local action | Detected (local) | Optional; item title + kind only |
| Campaign/Atlas done | player checkbox | User-confirmed | Snapshot into the session; not auto-detected |
| Build checklist progress | My build checkbox | User-confirmed | Snapshot done/total; not auto-detected |
| Next objective | campaign data + checks | Inferred | Recommendation, not a claim about the game state |
| Currency conversion | poe.ninja rates at display time | Estimated/External | Never baked into the ledger; missing rates are shown |
| Playtime | wall clock between start/end | Detected | Includes AFK; label says wall clock |
| Profit | — | Not shown | Currency gain/spend is not reliably known |

## 8. Data model (schema v2)

`SessionStore` (JSON, indented, `SchemaVersion = 2`):

```
SessionStore
  SchemaVersion, UpdatedAt
  TradeIngestAfter?, EvaluationIngestAfter?   // no retroactive backfill when re-enabled
  Sessions[]
LedgerSession
  Id, Character, ClientId, Class, Level, League
  LogSessionStart, StartedAt, LastSeenAt, ClosedAt?, EndedReason
  BaseVisits, BaseLevels, AreaLoads, LevelUps
  Notes
  Maps[], Trades[], Evaluations[]
  DismissedTradeIds[]              // hashed ids the player deleted
  CampaignDone[], AtlasDone[]
  BuildGoalsDone, BuildGoalsTotal  // snapshot of the per-character checklist
LedgerMapRun
  Key, Zone, AreaLevel, DurationSeconds, FinishedAt
LedgerTrade
  Id (hash), At, Incoming, Item
  Amount, Currency                 // listed whisper values; unchanged names
  ActualAmount?, ActualCurrency?  // user edit; null when not recorded
  State, UpdatedAt, Note
  LedgerPriceSource PriceSource (ListedWhisper, UserEdited, UserEntered, Unknown)
  UserEdited (bool)               // protects the row from re-ingest overwrites
  Manual (bool)                   // user-entered, not from a whisper
LedgerEvaluation
  Id, At, Kind, Item, BaseType?, Slot?
  Result?                         // upgrade/sidegrade/downgrade/price band summary
  Note?
EndedReason = Unknown | UserEnded | GameClosed | ProcessReplaced | CharacterSwitch | Inactivity
TradeState = Pending | Completed | Cancelled
EvaluationKind = PriceCheck | Compare
```

`LedgerStats` keeps `Completed` as the total **sold** count (incoming whisper + manual sale) and adds `Whispers`, `CompletedWhisper`, `CompletedManual`, `Purchases` (outgoing completed, whisper + manual), `Evaluations`, `DistinctItems`, `BuildGoalsDone`, `BuildGoalsTotal` for the Journal labels.

Clear marker (separate tiny file; no history content):

```
Sessions/ledger.json.cleared.json
  ClearedAt?, Characters? Dictionary<string, DateTime>
```

Keeping the marker separate lets `Clear` delete `ledger.json` and its `.bak` exactly as the README promises, while still preventing old log lines from reappearing after a restart. The marker is not included in export.

Compatibility rules:

- v1 JSON loads unchanged; new fields get defaults. `Amount`/`Currency` keep their v1 meaning (listed values).
- `ClosedAt` keeps its name for compatibility; `EndedReason` is additive.
- Unknown future fields are ignored on read; a future `SchemaVersion` is never overwritten.
- IDs: trade hash remains `SHA-256(raw Client.txt id)[..20]`; evaluation id is `SHA-256(sessionId + kind + normalized item title)[..20]`, so a repeat updates the same row; map key remains area id + seed + entry timestamp.
- No seller names, chat text, screenshots, API key, raw listings or cookies.
- **Re-ingest never overwrites user intent.** A trade with `UserEdited=true` keeps its item, actual price and note when the same whisper is read again. Deleted trade ids are stored in the session's `DismissedTradeIds` and skipped on re-ingest.
- **Clear is persistent.** `ClearAll`/`ClearCharacter` delete `ledger.json`, its `.tmp`, `.bak`, `.corrupt-*` and `pre-import-*` copies (plus the marker temp/corrupt copies), write the separate clear marker, and reset the live pace in the UI. `Update` ignores log events older than the relevant marker, so a cleared session does not immediately reappear from the 4 MiB log tail. Clearing also removes the affected sessions and their dismissed ids. A failed marker write returns false and does not claim success.

## 9. Service contracts

`SessionLedger` (extended; no new competing store):

```
public sealed record LedgerPolicy(
    bool SaveTrades = true,
    bool SaveEvaluations = true,
    bool SaveNotes = true,
    int RetentionSessions = 100);

void Configure(bool enabled, LedgerPolicy? policy = null, DateTime? now = null)
bool Update(GameLog log, string character, string league, DateTime now)
bool CloseCurrent(string character, EndedReason reason, DateTime now)
bool SetTradeState(string id, TradeState state, DateTime now)
bool SetTradeActual(string id, decimal? amount, string? currency, string? item, string? note, DateTime now)
bool AddManualTrade(LedgerTrade trade, DateTime now)                 // legacy; attaches to preferred open session
bool AddManualTrade(string character, LedgerTrade trade, DateTime now) // character-aware; used by the Journal
bool DeleteTrade(string id, DateTime now)
bool SetNote(string sessionId, string note, DateTime now)
bool RecordEvaluation(string character, LedgerEvaluation evaluation, DateTime now)
// Manual trades/evaluations/notes attach to the character's open log-backed session.
// If there is none, the ledger creates a fallback session keyed by character + app start,
// with EndedReason=Unknown and LogSessionStart=default; it is clearly not a log session.
// Only one session per character is open: a log-backed session wins. When a real log
// session starts, any open fallback for that character is closed with ProcessReplaced
// at the real session start. Character-based writes never choose the fallback while a
// log-backed session is open.
bool SetCampaign(string character, IEnumerable<string> done, DateTime now)
bool SetAtlas(string character, IEnumerable<string> done, DateTime now)
bool SetBuildGoals(string character, int done, int total, DateTime now)
JournalImportResult PreviewImport(string json)
JournalImportResult Import(string json, DateTime now)
string Export(DateTime now)
bool ClearAll()               // deletes ledger.json/.bak, writes the clear marker
bool ClearCharacter(string character) // same, scoped to the character
IEnumerable<LedgerSession> ForCharacter(string character)
static LedgerStats Stats(LedgerSession session, DateTime? now = null)
static JournalSummary Summarize(IEnumerable<LedgerSession> sessions, DateTime? now = null)
// JournalSummary is the aggregate the History strip renders:
// Sessions, Duration, Maps, AverageMap, MapsPerHour, Whispers,
// CompletedWhisper, CompletedManual, Purchases, Pending, Cancelled, Evaluations,
// DistinctItems, CampaignDone, AtlasDone, BuildGoalsDone, BuildGoalsTotal, plus the
// date range and the count of completed rows with actual/manual prices. Completion rate
// is computed from CompletedWhisper / Whispers, never from manual sales or purchases.

```

`GameLog` additions:

```
DateTime SessionClosedAt
bool SessionClosed
```

`Preferences` additions:

```
bool SaveTradeHistory = true
bool SaveItemEvaluations = true
bool SaveSessionNotes = true
int HistoryRetentionSessions = 100  // clamped to 50/100/250/500
```

`LedgerPolicy.From(Preferences)` maps the master and four category/retention values into the ledger policy. (The existing `SaveSessionHistory` master stays where it is.)

`SaveSessionHistory` remains the master opt-in. Sub-toggles only control new writes; existing data remains and is shown read-only. Re-enabling never backfills. Retention values are clamped to a known set (50/100/250/500) before use.

UI integration points:

- `Continuity.cs` renders the four Journal tabs and calls `SessionLedger`.
- `Profiles.cs` keeps the live session card/whispers; add `Open Journal` and pass close reasons.
- `PriceCheck.cs` / `ItemTools.cs` call `RecordEvaluation` only after a successful local action and only when enabled.
- `Desktop.cs` / `SettingsView.xaml` add the category toggles and retention choice, then call `ledger.Configure(profile.Prefs.SaveSessionHistory, LedgerPolicy.From(profile.Prefs))`.
- `Shell.cs` wires the rail and Ctrl+8; `Overlay.cs` maps the key; `Theme/Palette.cs` adds the journal icon.
- `Profiles.cs` resets `sessionResetAt` and `soldWhispers` after Clear/End session so the HUD and Journal agree.
- `tools/accessors.py` regenerates `Views/Accessors.g.cs` after x:Name freeze.

## 10. Persistence, migration and reliability

- **Atomic save:** keep tmp + move; copy the previous valid file to `.bak`.
- **Load:** primary → `.bak` → preserve both as `.corrupt-*` and start empty with a notice.
- **Migration:** v1 read → in-memory v2 defaults → next save writes v2. A migration failure preserves the original and starts empty with a notice.
- **Future schema:** load read-only, notice, disable writes/clear/import until the app is updated.
- **Import:** validate size, JSON, app marker and schema; preview; backup; atomic replace. No partial file.
- **Clear marker:** `ledger.json.cleared.json` stores only timestamps. A corrupt marker is preserved as `.corrupt-*` with a notice; the ledger still opens, but the player may see older log events again until they clear once more.
- **Clear:** delete the ledger and its `.bak`, write the marker, reset the in-memory pace (`sessionResetAt`, `soldWhispers`) so the HUD and Journal agree. Clear is storage plus a fresh live baseline, not storage alone.
- **Policy:** `Configure(enabled, policy)` receives the category toggles and retention. `Update` skips trades when `SaveTrades` is false; `RecordEvaluation`/`SetNote` no-op when their toggle is off; `Save` prunes with `RetentionSessions` (clamped to 50/100/250/500).
- **No backfill:** enabling a category stores `TradeIngestAfter`/`EvaluationIngestAfter` in the store and ignores events before that watermark. Turning a category off never deletes existing rows, and turning it on never collects the log tail retroactively. Notes are user-entered; the same rule applies (new notes only).
- **Retention:** prune closed sessions beyond `RetentionSessions`; keep the open session; cap maps/trades/evaluations per session (500/200/200). Prune on save, not on read. History and Trades are paged (100 rows), so retention up to 500 sessions remains reachable.
- **Clock skew/out-of-order:** `LastSeenAt` only moves forward; durations are clamped non-negative; records are sorted by their event timestamps for display; duplicate keys are ignored.
- **Large data:** aggregates are computed over the store; the Trades tab shows 100 filtered rows per page with `Load more`, and History shows 100 sessions per page with `Load older`. Export includes the full store.
- **Save failure:** return false, roll back user mutations (trade state/actual, manual trade, delete, note, evaluation, build goals, campaign/Atlas, close), report the local path and a retry hint, and never leave a partial primary file. Log-derived ingest may remain in memory for the next attempt.
- **No new background work:** the only timer remains the 4-second `Client.txt` tail.

## 11. Analytics definitions

| Metric | Calculation | Source | Display caveat |
|---|---|---|---|
| Session duration | `EndOf(session) - StartedAt`, clamped ≥ 0 | log timestamps / user end | "wall clock; includes AFK" |
| Maps | count of detected endgame map runs | `Client.txt` | existing endgame/portal rules |
| Average map time | mean map duration | `Client.txt` | includes portal/re-entry time |
| Maps/hr | maps / max(duration, 1 min) | derived | wall clock; not a clear-speed claim |
| Logged whispers | count of detected incoming `@From` trade whispers | `Client.txt` | none |
| Completed sales | whisper-completed + manual incoming completed rows | user action | show the split: `2 whisper · 1 manual`; both user-confirmed |
| Purchases | outgoing completed rows (whisper + manual) | user action | separate from sales |
| Completion rate | whisper-completed incoming / detected incoming whispers | derived | manual sales are outside the denominator and shown separately; never exceeds 100% |
| Recorded sold value | sum of completed trade values in their recorded currencies (whisper + manual) | whisper price, user edit or manual entry | show `confirmed` / `whisper-priced` / `manual` counts; no cross-currency total without rates |
| Ex/hr (current session only) | recorded value (whisper + manual) converted at current rates / max(duration, 1 min) | derived + on-demand rates | `Estimated` when any completed trade uses a whisper price; `Confirmed` only when all completed rows have actual/manual values |
| Historical ex/hr | not shown | — | rates at the time were not stored; history shows counts and recorded currencies instead |
| Journal ex/hr | not shown in v1 | — | the Journal shows recorded values; live `ex/hr` remains in Game context, based on marked sold whispers. Ledger-based `ex/hr` is deferred. |
| Items evaluated | count of local price-check/compare events; distinct item titles | Ember actions | only when evaluations are enabled |
| Level-ups | detected `is now level` events | `Client.txt` | session scope |
| Campaign/Atlas | counts at the session snapshot | user checkboxes | not auto-detected |
| Build checklist | done/total and next unchecked goal at the session snapshot | user checkboxes in My build | not auto-detected |
| Character comparison | aggregate per character, same league, date range shown | derived | sample count and date range always shown |

Never shown: profit, currency spent/gained, XP per hour, sale probability, "best build" ranking.

## 12. Privacy and control

- Local only: `%LOCALAPPDATA%\EmberPoE2\Sessions\ledger.json`; no account, telemetry or cloud.
- No background polling: opening Journal does not fetch. If a visible `ex/hr` needs a non-exalted conversion, Journal reuses the existing on-demand poe.ninja currency lookup (league + `Currency` category only, cached five minutes) exactly like the Game context session card. If rates are unavailable, the amount is shown as recorded and excluded from `ex/hr` with a visible note.
- Master opt-in remains **Settings → Game context → Remember session and trade history on this PC** (off by default).
- When the master is on, Ember reads `Client.txt` locally for Journal even if both AI context toggles are off. The AI toggles no longer stop local history reading; Settings and README say so. When the master is off, the old behavior remains.
- Category toggles: sessions/maps (master), trades, item evaluations, session notes. Each is explained in plain language.
- Stored fields are listed in the Journal and README: character/class/level, league, timestamps, map zones/levels/durations, trade item/amount/currency/state/note, evaluation item title/kind/result, campaign/Atlas sets, session notes.
- Never stored: seller names, raw whisper ids, chat text, screenshots, API key, cookies, raw listings, account data.
- Export includes item names/notes and says so; import is local; clear is immediate and confirmed; per-character clear is available. Clear deletes the history file and leaves only a tiny timestamp marker so old log lines do not reappear; the marker contains no item, trade, note or character history.
- Retention is user-controlled by session count; per-session caps are safety limits and documented.

## 13. Integration and file map

| Area | Files |
|---|---|
| Domain/persistence | `SessionLedger.cs`, `GameLog.cs`, `Companion.cs` (Preferences), new `JournalModels.cs` if needed |
| Live integration | `Profiles.cs`, `PriceCheck.cs`, `ItemTools.cs`, `Workbench.cs`, `Desktop.cs`, `Views/SettingsView.xaml` |
| Journal UI | new `Continuity.cs`, new `Views/ContinuityView.xaml` (+ code-behind), `MainWindow.xaml`, `Shell.cs`, `Overlay.cs`, `Theme/Palette.cs`, generated `Views/Accessors.g.cs` |
| Tests | new `tests/JournalCoreCheck.cs`, `tests/JournalDesktopCheck.cs`, `tests/JournalFixtures.cs`; one owner edits `tests/Program.cs` / `tests/DesktopCheck.cs` dispatch |
| Docs | `README.md`, `docs/session-continuity.md`, `docs/ROADMAP.md`, this spec, task tracker |

## 14. Testing strategy

### Core (no UI, no network)

- v1 → v2 migration; defaults; `.bak` preserved.
- Future schema → read-only, no overwrite.
- Graceful close ends the session with `GameClosed`; PID replacement uses `ProcessReplaced`; user end uses `UserEnded`; >2h idle is `Inactivity`; a fallback session closes when a real log session starts.
- Restart while the same game session continues resumes the same session and does not duplicate maps/trades/evaluations.
- Category policy: disabled trades/evaluations/notes write nothing; re-enabling does not ingest events older than the watermark; retention prunes closed sessions only and keeps the open one.
- Trade state transitions; actual-price edit preserves listed values; manual trade; delete; no seller name in JSON; completion rate and ex/hr provenance.
- Re-ingest after an edit preserves the edited item/actual price/note; a deleted trade does not reappear; Clear all/character deletes the ledger, writes only the timestamp marker, and does not immediately re-create old sessions from the log tail.
- Evaluation dedupe (same item+kind updates one row), caps, disabled toggle writes nothing, re-enabling does not backfill.
- Campaign/Atlas/build-goal snapshot and next-objective data.
- Import/export round-trip; import validation (size/JSON/schema/app marker); replace backup; clear all/character.
- Clock skew, out-of-order events, duplicate events, missing log, large store (100 sessions/20k trades) aggregation.
- History on + both AI context toggles off: the log is read locally for history, but no context reaches an AI request. History off + both AI toggles off: no log read.
- Existing core suite remains green.

### Desktop

- Rail order, Ctrl+8, tooltip, focus, accessibility names.
- Journal tabs at 440 and 360; empty/off/corrupt/read-only/import-error states.
- Session note saves and reloads; End session closes and resets pace; Copy recap excludes seller names.
- History filter, paging (`Load older`), expand, copy, export/import dialog cancel path, clear confirmation.
- Trades filter, paging (`Load more`), Mark sold/Cancel, Edit actual price, Add manual trade, Delete; manual/completion-rate labels.
- Progress next objective, build-goal count and session delta.
- Off with stored data is read-only and keeps Export/Clear reachable; a category-off banner appears without hiding existing rows.
- Renders: `journal-session`, `journal-history`, `journal-trades`, `journal-progress`, all at 440 and 360, plus `journal-off`, `journal-off-with-data`, `journal-empty`, `journal-corrupt`, `journal-import-error`.
- Existing desktop suite remains green; no paid suites.

### Verification gates

- Build 0 warnings/0 errors.
- Core PASS, desktop PASS, Phase3 PASS (unchanged public feeds).
- New tests fail before implementation and pass after; evidence recorded.
- No seller names/chat text/API key in exported JSON.
- Existing v1 ledger fixture migrates and remains readable.
- README privacy and feature documentation updated.

## 15. Workstream decomposition (for the implementation plan)

These are boundaries, not assignments yet. The plan will add exact files, branches and worktrees.

1. **W1 Domain and persistence:** `SessionLedger.cs`, `GameLog.cs`, `Companion.cs`; schema v2, migration, session end reasons, trades/actual price/manual trades, evaluations, import/export, retention, stats; `tests/JournalCoreCheck.cs`.
2. **W2 Live integration and settings:** `Profiles.cs`, `PriceCheck.cs`, `ItemTools.cs`, `Workbench.cs`, `Desktop.cs`, `Views/SettingsView.xaml`; record evaluations, close reasons, notes, category toggles and retention; no Journal UI files.
3. **W3 Journal UI:** `Continuity.cs`, `Views/ContinuityView.xaml`, `MainWindow.xaml`, `Shell.cs`, `Overlay.cs`, `Theme/Palette.cs`; tabs, states, accessibility, compact layouts; no domain/settings files. Internal names avoid the existing `Journal` chat-store class; the visible title stays **Journal**.
4. **W4 QA and verification:** `tests/JournalFixtures.cs`, `tests/JournalDesktopCheck.cs`, dispatch edits in `tests/Program.cs`/`tests/DesktopCheck.cs`, render review, failure matrix, final verification report; no product code.
5. **Coordinator:** shared interfaces, `Views/Accessors.g.cs`, docs/tracker, integration, independent reviews, final build.

Shared-file rule: no two implementation agents edit the same file concurrently. `Views/Accessors.g.cs` is coordinator-only. `README.md` and roadmap/tracker are coordinator-only. Tests are split into new files; only W4 edits the dispatch files.

## 16. Risks and deferrals

| Risk | Mitigation |
|---|---|
| Ambiguous session end without `Closing game gracefully` | explicit end + PID replacement + inactivity fallback; show the reason |
| Very long sessions can lose their start because `GameLog` reads the last 4 MiB | document the limitation; incremental tailing is deferred, and a lost start is shown as an inferred session rather than a false exact duration |
| Players expect automatic sale confirmation | visible "Detected whisper / User-confirmed" provenance; no auto-complete |
| `ex/hr` can mislead | show confirmed vs whisper-priced counts; label Estimated/Confirmed; document wall-clock basis |
| Import can overwrite good history | size/schema validation, preview, confirmation, pre-import backup |
| Schema v2 migration loses v1 data | read v1, defaults, preserve `.bak`, tests with a recorded v1 fixture |
| Large store slows UI | caps, filtered 100-row views, aggregates over capped data, export full store |
| Journal duplicates Game context | additive v1; link both ways; remove duplication only after sign-off |
| Worktree baseline contains uncommitted work | seed each worktree from a copy of the current tree; no commits/main-tree changes without approval |

Deferred: merge-on-import, incremental `Client.txt` tailing beyond the 4 MiB window, active-time (focus) analytics, automatic quest detection, per-session goals beyond the build checklist link, trend charts beyond a simple sparkline, and moving campaign/Atlas editing from Game context into Journal.

## 17. Acceptance criteria

1. A player can enable history, play, restart Ember, and see the same open session plus past sessions in Journal.
2. A whisper appears as Pending/Detected; only `Mark sold`/`Cancel` changes state; `Edit` records an actual price without losing the listed price; manual trades are counted separately and completion rate never exceeds 100%.
3. `Closing game gracefully` closes the session; a crash leaves a recoverable open session with an inferred end; a fallback session is closed when a real log session starts.
4. Journal shows session notes, maps, confirmed trades, evaluations, build-goal progress and campaign/Atlas snapshots for the active character.
5. Every metric displays its basis and caveat; no profit or automatic-sale claim; historical ex/hr is not shown.
6. Export/import round-trips; import refuses invalid/future files; clear all/character deletes the ledger and leaves only a timestamp marker; cleared history does not reappear from the log tail.
7. Corrupt/missing/read-only ledger states are visible and never silently overwrite data; category toggles never backfill and never delete existing rows.
8. History and Trades page through the retained data; 360 px and 440 px renders pass design review; keyboard and screen-reader names are present.
9. Build, core, desktop and Phase3 suites pass; no paid suite is run.
10. README, session-continuity doc, roadmap and tracker match the shipped behavior.
