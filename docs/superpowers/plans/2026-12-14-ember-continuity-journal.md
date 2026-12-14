# Ember Continuity v1 — Journal Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a local, truthful Journal panel that carries session, trade, evaluation and progression context across Ember restarts, with provenance, recovery and explainable analytics.

**Architecture:** Extend the existing `SessionLedger` to schema v2 and add a new `ContinuityView` (visible title **Journal**). W1 owns domain/persistence; W2 owns live integration/settings; W3 owns the Journal UI/shell; W4 owns QA/fixtures/verification. Shared interfaces are frozen by the coordinator before parallel work. No new network surface, no game automation, no seller names.

**Tech Stack:** C# / .NET 10 / WPF, existing inline `throw` test harness, `System.Text.Json`, DPAPI only for the existing chat store (not the ledger). No new NuGet packages.

**Spec:** `docs/superpowers/specs/2026-12-14-ember-continuity-journal-design.md`

## Global Constraints

- Windows-only WPF; `net10.0-windows`; existing partial-class/code-behind patterns.
- The user-facing panel is **Journal**; internal names are `Continuity`/`ContinuityView` because `Journal` is already the encrypted chat-store class.
- Rail: Chat 1, Item workbench 2, Stash 3, Chat history 4, Game context 5, My build 6, Settings 7, **Journal 8**. Ctrl+1–7 keep their meanings.
- The ledger is local plain JSON at `%LOCALAPPDATA%\EmberPoE2\Sessions\ledger.json`; no account, cloud, telemetry or ads.
- Master opt-in remains `SaveSessionHistory` (off by default). Journal reads `Client.txt` locally when the master is on, even if `IncludeArea`/`IncludeCharacter` are off; the AI toggles only control what reaches the model.
- No seller names, raw whisper ids, chat text, screenshots, API key, cookies or raw listings in the ledger or exports.
- Never create a completed trade from a whisper. Only `Mark sold`/`Cancel` (or a manual trade) changes state.
- `Mark sold` keeps the listed whisper price as `Whisper price`; `Edit` records actual price/item/note as `User-edited`; `Add trade` is `User-entered`.
- Manual trades count in completed/value/ex/hr, never in the whisper completion-rate denominator.
- Evaluations: only explicit price checks and compares, one row per distinct item+kind per session, at the action boundary; never from `DrawItems`/`DrawVerdict`.
- No backfill when a category toggle is re-enabled; watermarks live in the ledger.
- Clear deletes `ledger.json` and `.bak`, writes only a timestamp marker, and resets the live pace.
- Schema v2 migrates v1; future versions open read-only and are never overwritten.
- History and Trades page by 100; retention choices 50/100/250/500.
- Analytics: wall-clock duration, detected maps, whisper/manual split, confirmed vs whisper-priced values. No historical ex/hr, profit, currency spent/gained or automatic-sale claim.
- 360 px and 440 px renders; one amber primary per tab; metadata uses `Muted`, not failing `Faint`; text+color for status.
- No paid suites (`--review`, `--model`, `--desktop --live`). Only free core/desktop/phase3 checks.
- **No commits without user approval.** Every "Commit" step in this plan is replaced by a **Checkpoint**: stop, report files and test evidence, and wait for the coordinator.
- Preserve the existing uncommitted working tree. No reset, stash, discard or main-tree commit.

## Review Focus

These are the failure modes most likely to hurt a player; each has a test in the task that owns it.

1. **Cleared history reappears from the 4 MB log tail** — Task 5: clear, advance a log fixture, assert the old maps/whispers are not re-added; assert the ledger file is gone and only the marker remains.
2. **Re-ingest overwrites user edits or resurrects deleted trades** — Task 3: edit actual price/item, re-run `Update` on the same log, assert the edit and deletion survive.
3. **History on + AI toggles off still reads locally and leaks nothing to AI** — Task 6/11: read a fixture locally with both AI toggles off, assert the ledger updates and `Router.Messages` contains none of the area/character text.
4. **Manual trades inflate completion rate** — Task 3/9: 2 whispers + 1 completed + 1 manual yields `2 whisper · 1 manual` and a completion rate based on whispers only.
5. **Off/read-only states make Export/Clear unreachable** — Task 9: master off with existing rows still renders the rows, keeps Export/Clear enabled, and shows the banner.

---

## File Structure and Ownership

### New files

| File | Responsibility | Owner |
|---|---|---|
| `JournalModels.cs` | enums/records/policy/import result/summary; no behavior | Coordinator |
| `SessionLedger.Continuity.cs` | schema v2, lifecycle, trades, evaluations, clear, import/export, stats | W1 |
| `Continuity.cs` | Journal UI partial: tabs, rendering, dialogs | W3 |
| `Views/ContinuityView.xaml` | Journal view layout | W3 |
| `Views/ContinuityView.xaml.cs` | constructor only | W3 |
| `tests/JournalCoreCheck.cs` | core TDD checks | W1 |
| `tests/JournalDesktopCheck.cs` | settings/live integration TDD checks | W2 |
| `tests/JournalUiCheck.cs` | Journal UI TDD checks + renders | W3 |
| `tests/JournalFixtures.cs` | shared recorded fixtures (v1 ledger, Client.txt) | W4 |
| `tests/JournalQaCheck.cs` | end-to-end/failure-matrix checks | W4 |

### Modified files

| File | Change | Owner |
|---|---|---|
| `SessionLedger.cs` | make class `partial`; keep existing v1 behavior | Coordinator (one-line) then W1 |
| `Companion.cs` | new `Preferences` fields | Coordinator |
| `GameLog.cs` | `SessionClosedAt`/`SessionClosed` parsing | W1 |
| `Profiles.cs` | live session/whisper/clear/build-goal integration | W2 |
| `PriceCheck.cs` | record price-check evaluation | W2 |
| `ItemTools.cs` | record compare evaluation at candidate boundary | W2 |
| `Workbench.cs` | record compare/evaluation when B changes; no render hooks | W2 |
| `Desktop.cs` | settings load/save for category toggles/retention; receives `Settings`/`Save` moved from `Overlay.cs` in Task 0 | W2 |
| `Views/SettingsView.xaml` | settings controls | W2 |
| `WindowTools.cs` | Ctrl+1–8 hint text | W2 |
| `Views/ContextView.xaml` | Open Journal action | W3 |
| `Campaign.cs` | `NextStep` pure helper for Journal Progress | W3 |
| `MainWindow.xaml` | rail Journal button + view instance | W3 |
| `Shell.cs` | rail wiring, Ctrl+8, SyncRail/FindName | W3 |
| `Overlay.cs` | hide Journal in Cancel; local log gate; help row; `Settings`/`Save` moved out in Task 0 | W3 |
| `Theme/Palette.cs` | journal icon path | W3 |
| `Views/Accessors.g.cs` | regenerated after x:Name freeze | Coordinator only |
| `tests/Program.cs` | `--journal` dispatch and core call | W1 |
| `tests/DesktopCheck.cs` | calls `JournalDesktopCheck.Run()` and `JournalUiCheck.Run()` | W4 |
| `README.md`, `docs/session-continuity.md`, `docs/ROADMAP.md`, `docs/30-day-task-tracker.md` | docs | Coordinator |
| `tools/accessors.py` | no change unless a generator rule is needed | Coordinator |

### Prohibited edits

- W1 must not edit UI files, `Companion.cs`, or docs.
- W2 must not edit `SessionLedger*`, `GameLog.cs`, `Continuity.cs`, `Views/ContinuityView.xaml`, `Views/ContextView.xaml`, `Campaign.cs`, `MainWindow.xaml`, `Shell.cs`, `Overlay.cs`, `Theme/Palette.cs`, or `Views/Accessors.g.cs`.
- W3 must not edit `SessionLedger*`, `GameLog.cs`, `Profiles.cs`, `PriceCheck.cs`, `ItemTools.cs`, `Workbench.cs`, `Desktop.cs`, `Views/SettingsView.xaml`, `WindowTools.cs`, `Companion.cs`, or `Views/Accessors.g.cs`.
- W4 must not edit product code; only its test files and `tests/DesktopCheck.cs`.
- No agent edits `JournalModels.cs`, `Companion.cs`, `README.md`, roadmap or tracker. `Views/Accessors.g.cs` is generated: W2/W3 may run `python tools/accessors.py` in their own worktree after freezing their `x:Name`s; only the coordinator regenerates it in the main tree. Never hand-edit it.
- If an agent believes it needs another owner's file, it stops and reports to the coordinator; it does not edit it.

## Worktree and Branch Assignment

Because the tree contains the previous uncommitted batch, worktrees are created from `HEAD` and then seeded with a copy of the current working tree (tracked and untracked, excluding `.git`, `bin`, `obj`, `dist`, `site`, `.cloudflare`, `Ember-win-x64.zip`). This preserves the main tree and gives every agent its own build output. No commits are made.

| Workstream | Branch | Worktree path |
|---|---|---|
| W1 Domain | `journal/w1-domain` | `C:\Users\siner\AppData\Local\Temp\opencode\ember-worktrees\w1-domain` |
| W2 Live | `journal/w2-live` | `C:\Users\siner\AppData\Local\Temp\opencode\ember-worktrees\w2-live` |
| W3 UI | `journal/w3-ui` | `C:\Users\siner\AppData\Local\Temp\opencode\ember-worktrees\w3-ui` |
| W4 QA | `journal/w4-qa` | `C:\Users\siner\AppData\Local\Temp\opencode\ember-worktrees\w4-qa` |

Integration order: W1 → main tree; then W2 and W3 (their files are disjoint); then W4; coordinator regenerates accessors, builds, runs suites and reviews renders. Each agent reports its intended files before starting and its changed files + test evidence at the end. The coordinator keeps a baseline copy and reviews only owned-file diffs.

---

## Task 0: Interface Freeze (Coordinator)

**Files:**
- Create: `JournalModels.cs`
- Modify: `SessionLedger.cs` (class becomes `public sealed partial class SessionLedger`)
- Modify: `Companion.cs` (new `Preferences` fields)

**Interfaces:**
- Produces: all types/signatures W1/W2/W3 compile against. No behavior.

- [ ] **Step 0: Move settings methods out of the shell file**

Move `Settings(object, RoutedEventArgs)` and `Save(object, RoutedEventArgs)` from `Overlay.cs` to `Desktop.cs` verbatim (same `MainWindow` partial class). Leave `Cancel`, navigation and `ReadArea` in `Overlay.cs`. Build; behavior must be unchanged. This gives W2 the settings file and W3 the shell file without a shared-file conflict.

- [ ] **Step 1: Add the shared models**

```csharp
public enum EndedReason { Unknown, UserEnded, GameClosed, ProcessReplaced, Inactivity }
public enum EvaluationKind { PriceCheck, Compare }

public sealed class LedgerEvaluation
{
    public string Id { get; set; } = "";
    public DateTime At { get; set; }
    public EvaluationKind Kind { get; set; }
    public string Item { get; set; } = "";
    public string? BaseType { get; set; }
    public string? Slot { get; set; }
    public string? Result { get; set; }
    public string? Note { get; set; }
}

public sealed record LedgerPolicy(
    bool SaveTrades = true,
    bool SaveEvaluations = true,
    bool SaveNotes = true,
    int RetentionSessions = 100)
{
    public static LedgerPolicy From(Preferences p) => new(
        p.SaveTradeHistory, p.SaveItemEvaluations, p.SaveSessionNotes, p.HistoryRetentionSessions);
}

public sealed record JournalImportResult(bool Ok, string Message, int Sessions, int Trades, int Evaluations);

public sealed record JournalSummary(
    int Sessions, TimeSpan Duration, int Maps, TimeSpan AverageMap, double MapsPerHour,
    int Whispers, int CompletedWhisper, int CompletedManual, int Purchases,
    int Pending, int Cancelled, int Evaluations, int DistinctItems,
    int CampaignDone, int AtlasDone, int BuildGoalsDone, int BuildGoalsTotal,
    DateTime From, DateTime To, int PricedCompleted);
```

- [ ] **Step 2: Extend the existing model fields in `SessionLedger.cs`**

Add to `LedgerSession`: `Class`, `Level`, `EndedReason`, `Notes`, `Evaluations`, `DismissedTradeIds`, `BuildGoalsDone`, `BuildGoalsTotal`.
Add to `LedgerTrade`: `ActualAmount`, `ActualCurrency`, `UserEdited`, `Manual`, `PriceSource`.
Add to `SessionStore`: `TradeIngestAfter`, `EvaluationIngestAfter`.
Add `LedgerPriceSource` enum `{ ListedWhisper, UserEdited, UserEntered, Unknown }`.
Add `SessionStore.ClearedAt` is **not** added; the clear marker is separate.

- [ ] **Step 3: Add preferences fields**

```csharp
bool SaveTradeHistory = true,
bool SaveItemEvaluations = true,
bool SaveSessionNotes = true,
int HistoryRetentionSessions = 100
```

Append to the `Preferences` record without reordering existing parameters; update the backwards-compatibility test expectations only if a compile error requires it.

- [ ] **Step 4: Build**

Run: `dotnet build Ember.csproj`
Expected: 0 warnings, 0 errors.

- [ ] **Step 5: Checkpoint**

Report `JournalModels.cs`, the `partial` change and the preference additions. No commit.

---

## Task 1: Schema v2, Migration and Clear Marker (W1)

**Files:**
- Modify: `SessionLedger.cs`, `SessionLedger.Continuity.cs`
- Test: `tests/JournalCoreCheck.cs`, `tests/Program.cs`

**Interfaces:**
- Consumes: `JournalModels.cs`, `Preferences`.
- Produces: `SessionStore.SchemaVersion = 2`; `SessionLedger.ReadOnly`; `SessionLedger.ClearMarkerPath`; `Load/Save` migration; `ClearAll/ClearCharacter`; `SessionLedger.LastNotice`.

- [ ] **Step 1: Write failing tests**

In `tests/JournalCoreCheck.cs`:

```csharp
public static class JournalCoreCheck
{
    public static void Run()
    {
        V1Migration();
        FutureSchemaIsReadOnly();
        ClearMarkerRoundTrip();
        Console.WriteLine("Journal core PASS");
    }
    // V1Migration: write a v1 SessionStore JSON (SchemaVersion=1, one session/trade),
    // load it, assert SchemaVersion is still 1 on disk until Save, then Save and assert
    // SchemaVersion=2 on disk, new fields default, old map/trade values intact, .bak exists.
    // FutureSchemaIsReadOnly: write SchemaVersion=99 with a session; load; assert ReadOnly,
    // LastNotice mentions "newer", file bytes unchanged, Save returns false.
    // ClearMarkerRoundTrip: seed a session plus a stale ledger.json.tmp/.corrupt-*; ClearAll();
    // assert ledger.json, .tmp, .bak and corrupt copies are gone; marker exists with only
    // ClearedAt/Characters; Load() sees empty history and the marker.
}
```

Add to `tests/Program.cs`:

```csharp
if (args.Contains("--journal")) { JournalCoreCheck.Run(); return; }
```

and call `JournalCoreCheck.Run();` in the normal core path near the other checks.

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: FAIL (`SchemaVersion`/`ReadOnly`/marker missing).

- [ ] **Step 3: Implement**

- Add a `ClearMarker` class (private) and `ClearMarkerPath => path + ".cleared.json"`.
- `TryRead` accepts v1/v2; if `SchemaVersion > SchemaVersion`, set `ReadOnly=true`, keep the parsed known fields if possible, set `LastNotice = "Session history was created by a newer Ember; this version will not modify it."`, and return.
- `Save` returns false when `ReadOnly`.
- `ClearAll`: delete `path`, `path + ".tmp"`, `path + ".bak"`, `path + ".corrupt-*"`, `path + ".pre-import-*"` and the marker temp/corrupt copies; write the marker atomically (`tmp` + move); reset in-memory store; set `Loaded=true`; return false if the marker cannot be written.
- `ClearCharacter`: remove only that character's sessions/rows, delete the stale `.bak`, write the per-character marker, and delete the ledger only when no sessions remain. Other characters stay. This scoped behavior is required by design §6.3/§8 and Task 5's test.
- `Load` reads the marker after the ledger; missing marker = no baseline.
- Prune never deletes the open session.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: `Journal core PASS`.

- [ ] **Step 5: Run the full core suite**

Run: `dotnet run --project tests/Check.csproj`
Expected: `PASS`.

- [ ] **Step 6: Checkpoint**

Report test output and changed files. No commit.

---

## Task 2: Session Lifecycle and Fallback Sessions (W1)

**Files:**
- Modify: `GameLog.cs`, `SessionLedger.cs`, `SessionLedger.Continuity.cs`
- Test: `tests/JournalCoreCheck.cs`

**Interfaces:**
- Produces: `GameLog.SessionClosedAt`, `GameLog.SessionClosed`, `GameLog.Client` (pid); `SessionLedger.CloseCurrent(string character, EndedReason reason, DateTime now)`; `SessionLedger.OpenSessionFor(string character)`; `EndedReason` (including `CharacterSwitch`) and `LedgerSession.ClientId`; `SessionLedger.EndOf`.

- [ ] **Step 1: Write failing tests**

Add to `JournalCoreCheck`:

```csharp
GracefulCloseEndsSession();      // line "Closing game gracefully" -> SessionClosedAt; Update closes GameClosed at that timestamp
PidChangeReplacesSession();      // new PID -> previous open session ClosedAt=lastSeen, EndedReason=ProcessReplaced
FallbackClosesOnRealStart();     // manual evaluation creates fallback; real log update closes fallback ProcessReplaced and opens log session
InactivityIsInferred();          // open session lastSeen >2h; Stats/EndOf show ended; next Update closes Inactivity
UserEndClosesAtNow();            // CloseCurrent(..., UserEnded, now) sets ClosedAt/EndedReason
RestartSamePidResumes();         // reload and Update same log; one session, no duplicate maps/trades
GracefulCloseAfterReset();       // reset/end -> replacement session -> Closing game gracefully closes the replacement GameClosed
CharacterChangeSplitsSession();  // new character -> new session, old closes CharacterSwitch; switch back -> fresh session, no mixed maps/trades
LeagueChangeUpdatesSession();    // league change updates the session league, no duplicate session
TailSlideSameClient();           // moved 4 MiB tail start with same ClientId -> one session, no ProcessReplaced, no re-ingest
ClockSkewAndOutOfOrder();        // timestamps go backwards -> LastSeenAt never moves back, durations clamp >=0
MissingLogStartsEmptyNoThrow();  // new/empty GameLog -> no session, no exception
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: FAIL on missing `SessionClosedAt`/`EndedReason` behavior.

- [ ] **Step 3: Implement**

- In `GameLog.Parse`, match `Closing game gracefully`; set `SessionClosedAt = lineAt ?? DateTime.Now`; set `SessionClosed=true`; include it in the prefilter in `Read`.
- `ResetSessionIfChanged` resets `SessionClosedAt`/`SessionClosed`.
- In `SessionLedger.Update`:
  - If `log.SessionClosed && open session exists`, close with `GameClosed` at `SessionClosedAt`, save, return changed.
  - Match an open session by character + `ClientId` when known; do not treat a moved 4 MiB tail start as a new process when the client id is unchanged. With an empty/v1 client id, fall back to `LogSessionStart`.
  - If the client id changed, close the previous open session with `ProcessReplaced` at its `LastSeenAt`.
  - When the active character changes, close the other character's open session with `CharacterSwitch` at its `LastSeenAt`; switching back starts a fresh session.
  - Prefer a log-backed open session over a fallback in `OpenSessionFor`.
  - Close fallback sessions when a real log session starts.
  - `CloseCurrent` sets `ClosedAt` and `EndedReason`; a graceful close after a reset/inactivity close must still close the replacement session.
  - `Update` fills `Class`/`Level` from `log.Characters`/`log.Latest` when known, keeping the highest level seen.
  - `LastSeenAt` only moves forward; `ClosedAt` is never before `StartedAt`; durations are clamped non-negative; display sorts records by timestamp.
  - A league change updates the open session's league; a character change creates a new session and leaves the old one in history.
- `EndOf` returns `ClosedAt` unless it is more than 2h after `LastSeenAt`, then `LastSeenAt` (existing clamp); `Stats` uses it.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: `Journal core PASS`.

- [ ] **Step 5: Run full core**

Run: `dotnet run --project tests/Check.csproj`
Expected: `PASS`.

- [ ] **Step 6: Checkpoint**

No commit.

---

## Task 3: Trade Ledger v2 (W1)

**Files:**
- Modify: `SessionLedger.cs`, `SessionLedger.Continuity.cs`
- Test: `tests/JournalCoreCheck.cs`

**Interfaces:**
- Produces: `SetTradeActual(id, amount, currency, item, note, now)`, `AddManualTrade(LedgerTrade, now)` plus the character-aware `AddManualTrade(string character, LedgerTrade, now)`, `DeleteTrade(id, now)`, `LedgerStats` fields `Whispers`, `CompletedWhisper`, `CompletedManual`, `Purchases`, `Evaluations`, `DistinctItems`, `BuildGoalsDone`, `BuildGoalsTotal`.

- [ ] **Step 1: Write failing tests**

```csharp
TradeEditPreservesListed();     // Mark sold; edit actual 4 divine; Amount/Currency stay whisper values; ActualAmount=4; PriceSource=UserEdited; UserEdited=true
ReingestKeepsUserEdit();        // Update same log again; item/actual/note unchanged
DeletedTradeStaysDeleted();     // DeleteTrade; Update same log; trade not re-added; DismissedTradeIds contains hash
ManualTradeCountsSeparately();  // 2 incoming whispers, 1 completed whisper, 1 manual sale; CompletedWhisper=1, CompletedManual=1, Whispers=2
ManualPurchaseSeparate();        // outgoing manual purchase -> Purchases=1, not in Completed sales
CompletionRateNeverOver100();   // 1 whisper completed + 1 manual sale => 100%, not 200%
NoSellerNameInLedger();         // serialize; no "Buyer"/raw id
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: FAIL on missing methods/stats.

- [ ] **Step 3: Implement**

- `SetTradeActual` updates only actual/item/note; sets `PriceSource=UserEdited`, `UserEdited=true`, `UpdatedAt`; never changes `Amount`/`Currency`.
- `AddManualTrade` sets `Manual=true`, `PriceSource=UserEntered`, `Incoming` from the caller, `State=Completed` by default; if `Id` is empty it generates `manual-<guid>`; attaches to the open log-backed session or creates a fallback.
- `DeleteTrade` removes the row and adds its id to the session's `DismissedTradeIds`; `Update` skips dismissed ids.
- `Update` never overwrites `UserEdited` rows; it may update listed values only for non-edited rows and never changes state.
- Extend `LedgerStats`/`Summary` with the split fields (`CompletedWhisper`, `CompletedManual`, `Purchases`) and `BuildGoals*`; purchases are outside sold value and completion rate.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: `Journal core PASS`.

- [ ] **Step 5: Run full core**

Run: `dotnet run --project tests/Check.csproj`
Expected: `PASS`.

- [ ] **Step 6: Checkpoint**

No commit.

---

## Task 4: Evaluations, Policy and Retention (W1)

**Files:**
- Modify: `SessionLedger.cs`, `SessionLedger.Continuity.cs`
- Test: `tests/JournalCoreCheck.cs`

**Interfaces:**
- Produces: `public LedgerPolicy Policy { get; private set; }`, `Configure(bool enabled, LedgerPolicy? policy = null, DateTime? now = null)`, `RecordEvaluation(string character, LedgerEvaluation evaluation, DateTime now)`, `SetNote(string sessionId, string note, DateTime now)`, `SetBuildGoals(string character, int done, int total, DateTime now)`, policy/watermark behavior.

- [ ] **Step 1: Write failing tests**

```csharp
EvaluationDedupe();             // same item+kind twice -> one row, At updated
EvaluationDisabledWritesNothing(); // SaveEvaluations=false -> no row
TradeToggleNoBackfill();        // trades off, log has whisper; Update; no row; re-enable; Update same log; still no row; new whisper after watermark -> row
RetentionClampsAndPrunes();     // set 50; 51 closed sessions -> 50; open session kept; map/trade/eval caps
NotesToggle();                 // SaveNotes=false -> SetNote returns false; true -> persists
BuildGoalsSnapshot();          // SetBuildGoals writes done/total
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: FAIL.

- [ ] **Step 3: Implement**

- `Configure` stores the policy; when `SaveTrades`/`SaveEvaluations` transitions false→true, set `Store.TradeIngestAfter`/`EvaluationIngestAfter = now`; when master was off, set both to now when enabling.
- `Update` skips whispers older than `TradeIngestAfter`; `RecordEvaluation` rejects `At < EvaluationIngestAfter`.
- `RecordEvaluation`: id = `SHA-256(session.Id + kind + normalized item)[..20]`; if exists, update `At/Result/Note`; else add; cap 200/session.
- `Prune` uses `RetentionSessions` clamped to 50/100/250/500; keep the open session; caps 500 maps, 200 trades, 200 evaluations.
- `SetNote` checks `SaveNotes`; `SetBuildGoals` stores the snapshot only if changed.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: `Journal core PASS`.

- [ ] **Step 5: Run full core**

Run: `dotnet run --project tests/Check.csproj`
Expected: `PASS`.

- [ ] **Step 6: Checkpoint**

No commit.

---

## Task 5: Clear, Import and Export (W1)

**Files:**
- Modify: `SessionLedger.cs`, `SessionLedger.Continuity.cs`
- Test: `tests/JournalCoreCheck.cs`

**Interfaces:**
- Produces: `string Export(DateTime now)`, `JournalImportResult PreviewImport(string json)`, `JournalImportResult Import(string json, DateTime now)`, `ClearAll()`, `ClearCharacter(string character)`, `ClearMarker` read/write.

- [ ] **Step 1: Write failing tests**

```csharp
ClearDeletesAndMarks();         // ledger.json + .bak gone; marker exists; Load empty; old log update does not re-add old maps/whispers
ClearCharacterOnly();           // other character's sessions/rows remain
ExportEnvelope();               // app marker, SchemaVersion, ExportedAt, Store; no marker; no "Buyer"
ImportRoundTrip();              // export -> clear -> import -> same session/map/trade counts
ImportPreviewDoesNotWrite();    // PreviewImport returns counts; ledger bytes unchanged
ImportLegacyRawV1();            // old raw SessionStore accepted
ImportRejectsBadFiles();        // >16MB, bad JSON, wrong app marker, future SchemaVersion
ImportBacksUpCurrent();         // pre-import file exists, current store replaced atomically
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: FAIL.

- [ ] **Step 3: Implement**

- Export envelope: `{"app":"EmberJournal","schema":2,"exportedAt":..., "store":{...}}`.
- `PreviewImport`: size cap, parse, validate envelope/app/schema, return counts without writing.
- `Import`: call the same validation, write `path + ".pre-import-" + timestamp`, replace atomically, set `Loaded=true`.
- Clear: delete primary/bak; write marker; reset store; marker path `path + ".cleared.json"`; corrupt marker preserved with notice.
- `Update` ignores events before the global/character marker.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --journal`
Expected: `Journal core PASS`.

- [ ] **Step 5: Run full core**

Run: `dotnet run --project tests/Check.csproj`
Expected: `PASS`.

- [ ] **Step 6: Checkpoint**

No commit. W1 is complete; coordinator copies its owned files to the main tree after review, then W2/W3 can build on them.

---

## Task 6: Settings and Live Integration (W2)

**Files:**
- Modify: `Desktop.cs`, `Views/SettingsView.xaml`, `Profiles.cs`, `WindowTools.cs`
- Test: `tests/JournalDesktopCheck.cs`

**Interfaces:**
- Consumes: W1 `Configure`, `LedgerPolicy`, `ClearAll`, `SetBuildGoals`, `EndedReason`.
- Produces: settings controls `SaveTradeHistory`, `SaveItemEvaluations`, `SaveSessionNotes`, `HistoryRetention`; `Profiles` resets pace and snapshots build goals; hint `Ctrl+1 to Ctrl+8`.

- [ ] **Step 1: Write failing tests**

In `tests/JournalDesktopCheck.cs`, create a temp profile/window (same injection seams as `DesktopCheck`) and assert:

```csharp
SettingsPersist();        // toggle each new checkbox/retention, save, reopen, values match
PolicyReachesLedger();    // ledger.Enabled == master; ledger.Policy == mapped values (W1 exposes public Policy)
ClearResetsPace();        // seed session, Clear button path/invoke ledger.ClearAll + reset; sessionResetAt != null, soldWhispers empty
BuildGoalsSnapshot();     // checklist done/total reaches the open ledger session
KeyHintSaysCtrl8();       // WindowTools.KeyHint.Text contains "Ctrl+1 to Ctrl+8"
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL on missing controls/behavior.

- [ ] **Step 3: Implement**

- `SettingsView.xaml`: add a "Journal data" group with three checkboxes and a retention ComboBox (50/100/250/500). Use existing styles; no new visual language.
- `Desktop.cs` `Settings()` load and `Save()` read; call `ledger.Configure(prefs.SaveSessionHistory, LedgerPolicy.From(prefs))`.
- `Profiles.cs`:
  - `ResetSessionButton` calls `ledger.CloseCurrent(active, EndedReason.UserEnded, now)`.
  - `ClearSessionHistory` calls `ledger.ClearAll()`, sets `sessionResetAt = now`, clears `soldWhispers`, redraws whispers/history.
  - `DrawSessionHistory` uses the new split stats and shows manual/whisper provenance.
  - `RenderInspector` calls `ledger.SetBuildGoals(active, done, total, DateTime.Now)`.
  - `CopySessionRecap` appends `Evaluations: N` and `Build goals: D/T` when the current session has them; no seller names.
- `WindowTools.cs` `KeyHint` text becomes `Ctrl+1 to Ctrl+8`.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: `Desktop PASS` (or W4's dispatch reports `Journal desktop PASS` once wired).

- [ ] **Step 5: Checkpoint**

No commit.

---

## Task 7: Evaluation Hooks (W2)

**Files:**
- Modify: `PriceCheck.cs`, `ItemTools.cs`, `Workbench.cs`
- Test: `tests/JournalDesktopCheck.cs`

**Interfaces:**
- Consumes: W1 `RecordEvaluation`, `LedgerEvaluation`, `EvaluationKind`.
- Produces: one `PriceCheck` row per explicit check; one `Compare` row per distinct candidate B; no rows from render/tab switch.

- [ ] **Step 1: Write failing tests**

```csharp
PriceCheckRecordsOne();       // invoke the price key once; one PriceCheck row for the item title
PriceCheckRepeatUpdates();    // same item twice; still one row
CompareRecordsOne();          // set candidate B via item hotkey/paste; one Compare row, Result=verdict, Note contains equipped title if any
CompareRepeatUpdates();       // same candidate; still one row
RenderDoesNotRecord();        // switch tabs / DrawItems / DrawVerdict; row count unchanged
DisabledEvaluationWritesNothing(); // SaveItemEvaluations=false; price/compare; no row
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL (no rows).

- [ ] **Step 3: Implement**

- In `PriceCheck.cs`, after a completed `Prices.Check` (including no listings) call `ledger.RecordEvaluation(active, new LedgerEvaluation { Kind=PriceCheck, Item=title, Result=... }, DateTime.Now)` only when enabled.
- In `ItemTools.cs`/`Workbench.cs`, call a private `RecordCompareEvaluation()` only where candidate B is set (hotkey, paste, saved slot), not in `DrawItems`/`DrawVerdict`. Use `Context.ItemTitle(candidate.Raw)`, verdict text, and `"vs " + Context.ItemTitle(equipped.Raw)` if A exists.
- No row for `TradeSearch`/saved searches.
- Do not add a new event type; call W1 directly.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: `Desktop PASS`.

- [ ] **Step 5: Checkpoint**

No commit.

---

## Task 8: Journal Shell and Session Tab (W3)

**Files:**
- Create: `Continuity.cs`, `Views/ContinuityView.xaml`, `Views/ContinuityView.xaml.cs`
- Modify: `MainWindow.xaml`, `Shell.cs`, `Overlay.cs`, `Theme/Palette.cs`
- Test: `tests/JournalUiCheck.cs`
- Coordinator later regenerates: `Views/Accessors.g.cs`

**Interfaces:**
- Consumes: W1 `SessionLedger`, `LedgerStats`, `LedgerPolicy`; W2 settings/profile fields.
- Produces: `Continuity` view instance; `NavContinuity`; Ctrl+8; `RefreshContinuity()`; Session tab controls `JournalSession*`, `JournalNote`, `JournalEndSession`, `JournalCopyRecap`, `JournalOpenContext`; tab buttons `JournalTab0..3`; `OpenContinuity(object, RoutedEventArgs)`.
- Uses (same partial class, owned elsewhere): `SessionLedgerSummary(LedgerSession, LedgerStats)` from `Profiles.cs` (W2 must keep the signature), `CopySessionRecap`/`InspectContext`/`EditBuild` from `Profiles.cs`, `ledger`/`active`/`game`/`profile` fields.

- [ ] **Step 1: Write failing tests**

```csharp
RailHasJournal();       // NavContinuity exists after NavSettings; tooltip contains Ctrl+8
Ctrl8OpensJournal();    // send Ctrl+8; Continuity visible; Chat hidden
SessionShowsLive();     // seed ledger; Session tab shows maps/trades/evaluations
SessionNoteSaves();     // type note, save; reload window; note present
EndSessionCloses();     // click End session; ledger open session ClosedAt/EndedReason=UserEnded; pace reset
OffState();             // master off; "Session history is off" + Settings link; no writes
Render("journal-session", "journal-session-compact");
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL (`NavContinuity`/`Continuity` missing).

- [ ] **Step 3: Implement**

- `Theme/Palette.cs`: add `["journal"]` book icon path (24-unit outline).
- `MainWindow.xaml`: `NavContinuity` after `NavSettings` with `e:Icon Kind="journal"`, tooltip `Journal  ·  Ctrl+8`, automation name `Journal`; add `<v:ContinuityView x:Name="Continuity" Visibility="Collapsed"/>` in the content grid.
- `Shell.cs`: add to `rail` array; `NavContinuity.Click += (s,e) => Go(OpenContinuity)`; add `Continuity` to visibility watcher, `SyncRail` `on` array, `FindName`, and `RailKey` (`Key.D1`..`Key.D8`).
- `Overlay.cs`: add `Continuity` to `Settings`/`Cancel` hide lists; help row `("Ctrl+1 – 8", "Switch sidebar panels")`; change `ReadArea` gate to `profile.IncludeArea || profile.IncludeCharacter || profile.Prefs.SaveSessionHistory`; when only history is on, still read locally but keep AI fields hidden in `UpdateGame` (existing `Include*` logic already hides). Call `ledger.Configure(profile.Prefs.SaveSessionHistory, LedgerPolicy.From(profile.Prefs))` on startup/settings.
- `Continuity.cs`: `OpenContinuity`, `RefreshContinuity`, tab selection, Session tab rendering, note save, End session, Copy recap, Open Game context. Use `SessionRecap.Text` for the recap; redact character/league when `IncludeCharacter` is off as the existing card does.
- `ContinuityView.xaml`: header `Journal`, tab buttons, Session panel. Use `Theme` resources, `PanelPad`, `Head`, `Section`, `Hint`, `Small`, `Primary`; no new palette colors.
- `Views/ContextView.xaml`: add `OpenJournal` small button next to `CopyRecap`/Session history; wire in `Shell.cs` to `Go(OpenContinuity)`.
- After x:Name freeze, W3 may run `python tools/accessors.py` in its worktree; never hand-edit the file; coordinator regenerates in main.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: `Desktop PASS`; `obj/journal-session.png`, `obj/journal-session-compact.png` exist.

- [ ] **Step 5: Checkpoint**

No commit.

---

## Task 9: History and Trades Tabs (W3)

**Files:**
- Modify: `Continuity.cs`, `Views/ContinuityView.xaml`
- Test: `tests/JournalUiCheck.cs`

**Interfaces:**
- Consumes: W1 `ForCharacter`, `Stats`, `Summarize`, `Export`, `Import`, `ClearAll`, `ClearCharacter`, `SetTradeActual`, `DeleteTrade`, `AddManualTrade`.
- Produces: History filter/paging/expand/copy/export/import/clear; Trades filter/paging/mark/edit/add/delete; off-with-data read-only states.

- [ ] **Step 1: Write failing tests**

```csharp
HistoryFiltersAndPages();   // 120 sessions; 100 shown; Load older shows the rest; character filter
HistoryComparison();        // per-character comparison: sessions/maps/avg/completed/evaluations + date range; no cross-league mixing
HistoryTrend();             // last-10-session maps/hr sparkline uses only sessions with maps; label wall clock
HistoryOffWithData();       // master off; rows visible read-only; Export/Clear enabled; banner
HistoryExportImportJson();  // call export/import service; counts round-trip; no seller names
TradesFilters();            // status/direction/character; 120 rows -> 100 + Load more
TradeEditActual();          // Mark sold then Edit 4 divine; UI shows listed 5 ex and actual 4 div; ledger row correct
TradeManualAndRate();       // Add sale; Completed shows "2 whisper · 1 manual"; add purchase; Purchases shows separately; completion rate <=100%
TradeDelete();              // delete; no reappear after Update
TradesOffBanner();          // SaveTradeHistory=false; existing rows visible, no new rows
Render("journal-history", "journal-trades", both compact);
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL on missing tabs/controls.

- [ ] **Step 3: Implement**

- History tab: filter ComboBox (`All characters`/active), page of 100, `Load older`, session cards with date/character/league/duration/maps/trade split/evaluations/campaign/Atlas/build goals; expand shows six maps/trades + note; `Copy` uses `SessionLedgerSummary`; `Export`/`Import` use Save/OpenFileDialog and call W1; `Clear` offers all/character with confirmation.
- History summary strip: per-character comparison (sessions, maps, avg map, completed whisper/manual, evaluations, date range) and a last-10-session maps/hr sparkline; label wall-clock and do not mix leagues.
- Trades tab: filters status/direction/character; 100 rows + `Load more`; row shows item, listed price, actual/recorded price, state chip, provenance chip, time; `Sold`/`Cancel`/`Edit`/`Delete`; `Add trade` form (item, amount, currency, direction, note). No seller names.
- Off/read-only: when master off, show stored rows with banner; when category off, show banner and disable row-creating actions but keep Export/Clear.
- Use `Theme.Sized`, tabular numerals for money/pace, `Muted` for metadata, text+color for status.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: `Desktop PASS`; `obj/journal-history.png`, `obj/journal-trades.png`, compact variants exist.

- [ ] **Step 5: Checkpoint**

No commit.

---

## Task 10: Progress Tab (W3)

**Files:**
- Modify: `Continuity.cs`, `Views/ContinuityView.xaml`, `Campaign.cs`
- Test: `tests/JournalUiCheck.cs`

**Interfaces:**
- Consumes: `ForCharacter`, `Stats`, campaign/Atlas/build-goal snapshots, `InspectContext`, `EditBuild`.
- Produces: `Campaign.NextStep(int act, HashSet<string> completed, GameLog? log = null, bool permanentOnly = false) -> CampaignStep?`; character selector, campaign/Atlas counts, next objective, build-goal done/total and next unchecked goal, per-session delta timeline, links.

- [ ] **Step 1: Write failing tests**

```csharp
ProgressShowsCampaignNext(); // next objective from Campaign.NextStep; counts match session snapshots
ProgressShowsBuildGoals();   // done/total and next unchecked goal from Current.Checklist
ProgressDelta();             // two sessions with campaign counts 1 and 3 -> delta +2
ProgressLinks();             // Open campaign guide opens Game context; Open My build opens Editor
Render("journal-progress", "journal-progress-compact");
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL.

- [ ] **Step 3: Implement**

- Character ComboBox (`active` + characters in ledger).
- Add `Campaign.NextStep`: first unchecked step in the selected act, preferring a step whose zone matches `log.Area`; honor `permanentOnly`; return null when all checked.
- Read-only campaign/Atlas counts from the latest session snapshot; `Campaign.NextStep` for the next objective; build checklist from `Current.Checklist` (done/total + first unchecked).
- Timeline of sessions with campaign/Atlas/build-goal deltas; no editable duplicate checkboxes; links call existing `InspectContext`/`EditBuild`.
- Empty/off states; render.

- [ ] **Step 4: Run to verify pass**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: `Desktop PASS`; progress renders exist.

- [ ] **Step 5: Checkpoint**

No commit.

---

## Task 11: QA Fixtures and End-to-End (W4)

**Files:**
- Create: `tests/JournalFixtures.cs`, `tests/JournalQaCheck.cs`
- Modify: `tests/DesktopCheck.cs` (dispatch only)
- Test: run existing + new suites

**Interfaces:**
- Consumes: all prior tasks.
- Produces: recorded fixtures, end-to-end checks, render review, verification report.

- [ ] **Step 1: Create fixtures**

`JournalFixtures.cs`:
- `V1LedgerJson()`: a schema-v1 ledger with one session, map, trade, campaign/Atlas sets.
- `ClientSession()`: CRLF log lines for level-up, `Generating level 80 area "MapFixture" with seed 42`, entry, exit, hideout, `@From` whisper, `Closing game gracefully`.
- `LongClient()`: 120 sessions/maps/trades for paging/large data.
- `CorruptFiles()`: broken ledger/bak/marker.

- [ ] **Step 2: Add dispatch**

Before the temp-folder cleanup and `app.Shutdown()` at the end of `DesktopCheck.Run`, call:

```csharp
JournalDesktopCheck.Run();
JournalUiCheck.Run();
JournalQaCheck.Run();
```

Each `Run()` creates its own temp profile/window and closes it. W4 creates the calls only; W2/W3 own their files. If a Journal test needs the existing WPF `Application`, reuse `Application.Current` rather than creating a second one.

- [ ] **Step 3: Write failing QA checks**

```csharp
RestartAcrossApp();        // same PID: new window sees same open session, no duplicate maps/trades
CorruptRecovery();         // corrupt ledger + valid bak -> recovered; both corrupt -> preserved + empty
FutureSchemaReadOnly();    // no write, no clear, notice
PrivacyGate();             // history on, AI toggles off: ledger updates; Router.Messages contains no area/character
ClearNoReappear();         // clear; append old-timestamp lines; Update; no re-add
SellerNameAudit();         // export JSON does not contain fixture seller names/raw ids
LargeStorePaging();        // 120 rows -> 100 + Load more; aggregation completes under 2s
Renders();                 // all journal-* 440/360 exist and are non-empty
```

- [ ] **Step 4: Run to verify failure**

Run: `dotnet run --project tests/Check.csproj -- --desktop`
Expected: FAIL until all integrations land.

- [ ] **Step 5: Run all free suites**

Run:
- `dotnet build Ember.csproj`
- `dotnet run --project tests/Check.csproj`
- `dotnet run --project tests/Check.csproj -- --desktop`
- `dotnet run --project tests/Check.csproj -- --phase3`
Expected: build 0/0, `PASS`, `Desktop PASS`, phase3 PASS.

- [ ] **Step 6: Checkpoint**

Report suite output, render list and any flaky checks. No commit.

---

## Task 12: Docs, Accessors and Final Verification (Coordinator)

**Files:**
- Modify: `README.md`, `docs/session-continuity.md`, `docs/ROADMAP.md`, `docs/30-day-task-tracker.md`, `Views/Accessors.g.cs` (generated)
- Test: full free suites + renders

- [ ] **Step 1: Regenerate accessors**

Run: `python tools/accessors.py`
Expected: `Views/Accessors.g.cs` includes `Continuity` and Journal controls; no hand edits.

- [ ] **Step 2: Update docs**

- README: Journal panel, Ctrl+8, session/trade/evaluation/progress behavior, provenance labels, off/read-only states, retention/import/export/clear marker, privacy (local log reading independent of AI toggles; item names/notes local; no seller names; currency lookup reuse).
- `docs/session-continuity.md`: schema v2, lifecycle/end reasons, trade actual/manual/provenance, evaluations, clear marker, policy/watermarks, import/export, paging, tests.
- `docs/ROADMAP.md` and tracker: mark the initiative implemented, list verification, outstanding/deferred.
- `DESIGN.md`/`AGENTS.md`: update rail/Ctrl+8 and Journal if they enumerate panels.

- [ ] **Step 3: Run final verification**

Run the four commands from Task 11; inspect `obj/journal-*.png` at 360/440 and the error/off states. Confirm no seller names in export, no paid suite run.

- [ ] **Step 4: Report**

Write a short implementation report: files changed, test evidence, review findings, outstanding risks, uncommitted state. Do not commit.

---

## Execution Order and Parallel Safety

1. Coordinator Task 0 (interface freeze) is done in the main tree before worktrees are seeded.
2. W1 starts first; W2/W3 wait until the interface files exist in their seeded worktrees. They may start UI/test scaffolds against the frozen interfaces but must not edit W1 files.
3. W2 and W3 run in parallel; their file sets are disjoint (`Profiles/Desktop/settings/price/compare` vs `Continuity/shell/view/theme`).
4. W2/W3 create their test files with an empty `Run()` early; W4 adds the three dispatch calls as soon as those stubs exist, so each workstream can run its own tests with `--desktop`. W4 then adds fixtures/QA and runs end-to-end after W2/W3 are close to done.
5. Coordinator integrates W1 → W2 → W3 → W4 by copying only owned-file changes, reviews each diff, regenerates accessors, runs all suites.
6. Any ownership conflict stops the conflicting work; the coordinator resolves the boundary before continuing.

## Verification Checklist

- [ ] Build 0 warnings / 0 errors.
- [ ] Core suite PASS (existing + Journal).
- [ ] Desktop suite PASS (existing + Journal + renders).
- [ ] Phase3 free live suite PASS (no paid suites).
- [ ] v1 fixture migrates; future schema read-only; corrupt/bak recovery.
- [ ] Clear deletes ledger/bak, marker only; old log lines do not reappear.
- [ ] Re-ingest preserves user edits/deletions; no seller names.
- [ ] History/trades paging at 100; retention 500 reachable.
- [ ] Off/read-only states keep Export/Clear reachable.
- [ ] 360/440 renders for Session, History, Trades, Progress, off, empty, corrupt, import error.
- [ ] README privacy and feature docs match behavior.
- [ ] No commit, reset, stash or discard performed.
