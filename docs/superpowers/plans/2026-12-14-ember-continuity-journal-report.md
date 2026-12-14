# Ember Continuity v1 — implementation and verification report

**Date:** 2026-12-14  
**Status:** implemented in the working tree; **not committed** pending user sign-off.  
**Design:** `docs/superpowers/specs/2026-12-14-ember-continuity-journal-design.md`  
**Plan:** `docs/superpowers/plans/2026-12-14-ember-continuity-journal.md`  
**Brainstorming:** `docs/superpowers/specs/2026-12-14-ember-continuity-brainstorming.md`

## What shipped in the working tree

- New **Journal** panel (`Ctrl+8`, after Settings) with Session, History, Trades and Progress tabs.
- Schema-v2 local ledger: client id, end reasons (including character switch), actual/manual trade values, provenance, item evaluations, session notes, dismissed trades, build-goal snapshots, ingest watermarks, clear marker, import/export.
- Truthful trade model: whispers stay Pending; Sold/Cancel/Undo are explicit; manual trades are outside the whisper completion-rate denominator; confirmed and whisper-priced values are separate; purchases separate from sales.
- Local log reading controlled by the history master toggle, not the AI sharing toggles; AI toggles only gate the model request.
- Save failures roll back user edits and report failure; log ingest remains retryable.
- Clear writes the timestamp marker before destructive changes, removes `.tmp`/`.bak`/`.corrupt-*`/pre-import copies, and resets the live pace.
- Import: 16 MB cap, preview, backup, atomic replace, legacy raw v1, future-schema refusal.
- Read-only/off/empty/corrupt/import-error states; 360/440 layouts.
- Pinned builds no longer re-attribute the logged character's session, trades, evaluations or progression snapshots.
- README, continuity doc and roadmap updated; `Ember-win-x64.zip` ignored as a build artifact.

## Workstreams and worktrees

| Workstream | Branch | Files |
|---|---|---|
| W1 domain | `journal/w1-domain` | `SessionLedger*`, `GameLog.cs`, `JournalModels.cs`, `tests/JournalCoreCheck.cs`, `tests/Program.cs` |
| W2 live/settings | `journal/w2-live` | `Profiles.cs`, `Overlay.cs`, `Desktop.cs`, `PriceCheck.cs`, `ItemTools.cs`, `Workbench.cs`, `WindowTools.cs`, `Views/SettingsView.xaml`, `tests/JournalDesktopCheck.cs` |
| W3 UI | `journal/w3-ui` | `Continuity.cs`, `Views/ContinuityView.xaml(.cs)`, `MainWindow.xaml`, `Shell.cs`, `Overlay.cs`, `Theme/Palette.cs`, `Views/ContextView.xaml`, `Campaign.cs`, `tests/JournalUiCheck.cs` |
| W4 QA | `journal/w4-qa` | `tests/JournalFixtures.cs`, `tests/JournalQaCheck.cs`, `tests/DesktopCheck.cs` |
| Coordinator | main tree | interfaces, `Companion.cs`, accessors, docs, integration, reviews |

Worktrees were created from `HEAD` and seeded with the current uncommitted tree because `HEAD` did not contain the prerequisite batch. No commits were made anywhere.

## Final verification

```
dotnet build Ember.csproj --no-incremental       -> 0 warnings, 0 errors
dotnet run --project tests/Check.csproj          -> Journal core PASS (59 checks), PASS
dotnet run --project tests/Check.csproj -- --desktop
  -> Journal desktop PASS (22 checks)
  -> JournalUI PASS
  -> Journal QA PASS (22 checks, 26 renders)
  -> Desktop PASS
dotnet run --project tests/Check.csproj -- --phase3 -> PASS
```

Not run: paid suites (`--review`, `--model`, `--desktop --live`).

## Review history and fixes

- W1a: schema/lifecycle approved after reset/resume close, character switch, tail-slide, clear residue and exact close-phrase fixes.
- W1b: trades/evaluations/policy/import-export approved after unified `Configure`, post-clear baselines, character-aware manual trade, pre-import cleanup.
- W2: settings/live approved after strict blocked-check mode, off-state `.bak`, pinned ownership, HUD trade gating, Editor guard and atomic save-failure fixes.
- W3: Journal UI approved after trade-value split, explicit Sold/Bought labels, strict mode, off-state `Load(backup:false)`, league filters, `Summarize`/`ForCharacter`, off/stale wording and Add-trade disabled states.
- W4: QA approved after compact empty/off renders and stronger assertions.
- Final whole-branch review: two Critical (pinned attribution, silent save failures) and eight Important findings were fixed; the final scoped re-check returned **Ready to merge: Yes** after the pinned progression guard and QA-count reconciliation.

## Outstanding risks / deferred work

- `Update` log ingest is intentionally non-atomic; a failed save is retried on the next tick and `LastSaveFailed` is set.
- Evaluation records are counts-only in the Journal; row-level detail is deferred.
- Historical `ex/hr` is not shown; live `ex/hr` remains in Game context.
- Merge-on-import, incremental 4 MiB tailing, active-time analytics, per-session goals, and moving campaign/Atlas editing into Journal are deferred.
- Compact History/Trades/off action rows may require a small scroll; no clipping.
- Some pre-existing tests are environment-flaky around clipboard/hotkey/focus; they passed on retry and the final runs are green.
- The working tree contains the previous 30-day batch plus this initiative, uncommitted. No reset/stash/discard or commit was performed.

## Uncommitted state

All Journal files and the previous batch remain in the working tree. `Git status` shows modified/new source, tests, docs, generated accessors, and the prior site/packaging artifacts. No secrets, `Client.txt` excerpts, `profile.json` or build artifacts are intended for commit. `Ember-win-x64.zip` is now ignored. Sign-off and a deliberate commit plan are still required.
