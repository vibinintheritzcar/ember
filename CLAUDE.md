# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Ember is a Windows-only WPF overlay companion for Path of Exile 2 (.NET 10, `net10.0-windows`, WPF + WinForms for the tray). It reads the game's `logs/Client.txt`, keeps per-character build notes, sends questions to OpenRouter chat completions (streamed), enriches them with excerpts from the PoE 2 Wiki, PoE2DB and poe.ninja, and includes a local item workbench (compare / craft / trade / stash). `README.md` is the user-facing manual, including the privacy promises the code must keep.

## Roadmap

`docs/ROADMAP.md` is the shared plan for all agents: what has shipped, the next milestones, and the release steps. Read it before starting a milestone, and update it when you ship one.

## Commands

Requires the Windows .NET 10 SDK.

- Run the app: `dotnet run --project Ember.csproj`
- Core checks (parsing, privacy, streaming, settings UI): `dotnet run --project tests/Check.csproj`
- Mode flags passed after `--`, each runs a separate suite:
  - `--desktop`: isolated desktop test with synthetic game input, fake HTTP and temp encrypted storage (`tests/DesktopCheck.cs`)
  - `--phase3`: workbench UI, tier matching, market data, listings, equipment, stash snapshots (`tests/Phase3.cs`); hits live public feeds
  - `--live`: public reference and market services
  - `--review`, `--model`, `--desktop --live`: call a real model with the saved OpenRouter key and **consume API quota** (`tests/Live.cs`). Don't run these unless asked.
- Publish: `dotnet publish Ember.csproj -c Release -o dist --self-contained false`

There is no test framework. `tests/Program.cs` `Main` dispatches on the flags above; checks are inline `if (...) throw new Exception(...)` assertions, and a run passes if it exits without throwing. To check one area, run the suite that covers it; to add a check, add an assertion to the relevant file. `tests/Check.csproj` references `Ember.csproj` directly (which excludes `tests/**` from its own compile), so tests call internal statics such as `Router.Messages`, `GameLog.Read` and `Context.ItemTitle`.

## Architecture

- **`MainWindow` is one `partial class` split across many files**, one per feature: `Chat.cs` (sending, streaming, attachments), `Desktop.cs` (settings, model catalog), `Overlay.cs` (hotkeys, click-through, floating button), `WindowTools.cs` (Win32 interop, game window detection, screenshot capture; also `GameInput`, the injectable input seam used by tests), `ItemTools.cs`, `Workbench.cs` (compare/craft/trade/stash UI), `Profiles.cs` (My build), `History.cs`, `Review.cs` (screenshot→AI import of prices/stacks). Layout is split: `MainWindow.xaml` is only the shell (icon rail, header, notice), and each panel is a UserControl in `Views/` (`ChatView`, `HistoryView`, `WorkbenchView`, `ContextView`, `BuildView`, `SettingsView`). Their instances keep the old panel names: `Chat`, `Library`, `Toolkit`, `Inspector`, `Editor`, `Options`. Feature code still lives in the `MainWindow` partials. It reaches controls through `Views/Accessors.g.cs`, which is generated: rerun `python tools/accessors.py` after changing `x:Name`s. Handlers are wired in code in `Shell.cs`, not in XAML, which also overrides `FindName` so tests can find controls inside views. The theme is installed into *application* resources by `Theme.Install()` before `InitializeComponent`. That's needed because views parse their XAML before joining the window, and tests create a bare `Application`. `Theme/Palette.cs` is the single source for colors, fonts, icons and densities (`Theme.Density`). Design context: `PRODUCT.md` and `.impeccable/surfaces/mainwindow-xaml.md` (Dispensary Label direction). The constructor `MainWindow(Profile?, Journal?, Router?)` exists so tests can inject config, storage and a fake HTTP backend.
- **`Companion.cs`**: `Profile` (settings record persisted as JSON, key encrypted with DPAPI via `Profile.Protect`/`Key()`), `Preferences`, `Context` (log location, item title parsing), and `Router`, which builds the prompt (`Router.Messages`) and streams SSE from OpenRouter (`Ask`). `Router.Messages` is where the privacy toggles (`IncludeArea`, `IncludeCharacter`, `ShareBuild`) are enforced; the core test asserts disabled context never leaks into the request.
- **`Knowledge` is a `partial class`** across `Knowledge.cs` (wiki/PoE2DB lookup, term matching, caching, returns `Source` records), `Economy.cs` (poe.ninja quotes, `Trade` query building and price bands, `Inventory` stash snapshots) and `Gear.cs` (item text parsing into `Gear`/`Roll`, affix tier matching).
- **`Market.cs`**: anonymous client for the official PoE 2 trade API (`/api/trade2/search` + `/fetch`). It paces requests with its own sliding windows, learned from the `X-Rate-Limit-*` headers, and throws `RateLimited` instead of waiting long. It builds queries from `Gear` and turns listings into a `PriceBand` through poe.ninja rates. `PriceCheck.cs` is the price key (hotkey id 5) and the non-activating cursor card (`Views/PriceCardView`, a separate window, so its parts are not in `Accessors.g.cs`). `Worth.cs` is the curated per-slot list of price-driving modifiers. `MainWindow.Prices` and `MainWindow.Lookups` are init-settable so tests inject `tests/TradeFixture.cs`.
- **Helper**: `Persona.cs` holds Ember's character and the tool guide (with the player's own keys). `Helper.cs` `ToolContext()` builds the compact "workbench" object that `Router.Messages` adds only while `Preferences.ShareTools` is on. The model picker (`Desktop.cs`) is an inline searchable `ListBox` named `Model`. `MainWindow.Order` sorts starred, then free, then paid by `rank`, which comes from parsing openrouter.ai/rankings (`MainWindow.Ranks`). The bundled `models.json` carries a snapshot of those ranks.
- **`GameLog.cs`** parses the tail of `Client.txt` into area, act, characters/levels and session counts. **`Journal.cs`** stores conversations DPAPI-encrypted. **`RichAnswer.cs`** renders Markdown (Markdig) and validates source URLs (`RichAnswer.Safe`).
- **`models.json`** is an embedded resource: the offline OpenRouter model catalog, refreshed at runtime from `/api/v1/models` without a key.
- Storage is under `%LOCALAPPDATA%\EmberPoE2` (settings and build notes as plain JSON, `Chats/` encrypted, `Inventory/` per-league JSON).

## Constraints from the README

- The app must never act in game: no equipping, moving items, spending currency or reading credentials/session cookies. Hotkeys only copy item text (Ctrl+Alt+C) or capture a screenshot, and never send a model request by themselves; screenshot→AI is an explicit button.
- Hotkeys for capture and item analysis register only while a matching game window is in the foreground.
- Screenshots are converted to JPEG, capped at 1920 px on the long side, detached after a successful answer, and never written to chat history.
- Requests send at most six previous exchanges plus enabled context; the local profile name is not included.
