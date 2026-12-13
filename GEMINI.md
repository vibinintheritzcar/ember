# Ember · Project Context & Rules (Antigravity)

Ember is a Windows-only WPF overlay companion for Path of Exile 2 (`.NET 10`, `net10.0-windows`, WPF + WinForms tray). `README.md` is the user manual and its privacy promises are hard requirements. `CLAUDE.md` is maintained for another agent—do not remove or rewrite it.

## Commands

Requires the Windows .NET 10 SDK.

- Build: `dotnet build Ember.csproj`
- Run app: `dotnet run --project Ember.csproj`
- Core checks (parsing, privacy, streaming, settings UI): `dotnet run --project tests/Check.csproj`
- Desktop checks (synthetic input, fake HTTP, temp encrypted storage; writes renders to `obj/*.png`): `dotnet run --project tests/Check.csproj -- --desktop`
- Phase 3 checks (workbench UI, tier matching, live poe.ninja & PoE 2 trade API): `dotnet run --project tests/Check.csproj -- --phase3`
- Live public feeds only: `dotnet run --project tests/Check.csproj -- --live`
- Regenerate view accessors after any `x:Name` change in `Views/*.xaml`: `python tools/accessors.py`
- Publish: `dotnet publish Ember.csproj -c Release -o dist --self-contained false`

**NEVER run paid API calls:** Do not run `--review`, `--model`, `--desktop --live`, or anything else that spends OpenRouter credits unless the user explicitly asks in that session. Free public endpoints are fine.

## Architecture

- **`MainWindow` partial class** split by feature: `Shell.cs` (wires event handlers in code and overrides `FindName`), `Chat.cs`, `Desktop.cs` (settings, searchable model picker with stars & OpenRouter rankings), `Overlay.cs` (hotkeys, click-through, floating button), `WindowTools.cs` (Win32 interop, capture, injectable `GameInput`), `ItemTools.cs`, `Workbench.cs` (Compare/Craft/Trade/Stash UI), `PriceCheck.cs` (Alt+W hotkey id 5 + non-activating cursor card), `Profiles.cs`, `History.cs`, `Review.cs`, `Helper.cs` (`ToolContext()` for `ShareTools`).
- **Views & Theme**: `MainWindow.xaml` is the shell (rail, header, notice). Panels are UserControls in `Views/` (`ChatView`, `HistoryView`, `WorkbenchView`, `ContextView`, `BuildView`, `SettingsView`, plus separate window `PriceCardView`). Controls are accessed via generated `Views/Accessors.g.cs`. `Theme/Palette.cs` is the single source for colors, fonts, icons (24-unit grid, 1.8 stroke), and densities (`Theme.Density`); styles live in `Theme/Theme.xaml` and are installed into Application resources via `Theme.Install()`.
- **Core & Data**:
  - `Companion.cs`: `Profile` (JSON + DPAPI-encrypted key), `Preferences`, `Context`, `Router` (`Router.Messages` enforces privacy toggles; `Ask` streams OpenRouter SSE).
  - `Knowledge` partial class: `Knowledge.cs` (Wiki/PoE2DB lookup & caching), `Economy.cs` (poe.ninja quotes, `Trade` queries & `PriceBand`, `Inventory` stash snapshots), `Gear.cs` (item parsing & affix tier matching).
  - `Market.cs`: anonymous PoE 2 trade API client (`/api/trade2/search` + `/fetch`) with sliding-window rate limiting from `X-Rate-Limit-*` headers; throws `RateLimited` rather than waiting long.
  - `Worth.cs`: curated per-slot price-driving modifiers.
  - `Persona.cs`: Ember helper persona and tool guide.
  - `GameLog.cs` (`Client.txt` tail parser), `Journal.cs` (DPAPI-encrypted chat history), `RichAnswer.cs` (Markdig + URL validation), `models.json` (embedded offline OpenRouter catalog).
- **Storage**: `%LOCALAPPDATA%\EmberPoE2` (plain JSON settings/build notes, encrypted `Chats/`, per-league `Inventory/`, `Cache/`).
- **Tests**: No test framework—inline `throw` assertions in `tests/Program.cs`, `tests/DesktopCheck.cs`, `tests/Phase3.cs`, with `tests/TradeFixture.cs` for injected fake trade/lookup backends (`MainWindow.Prices`, `MainWindow.Lookups`).

## Non-Negotiable Rules

1. **No paid API calls** unless explicitly requested in the current session.
2. **Never act in game**: never equip, move items, spend currency, or read credentials/session cookies (no `POESESSID`). Hotkeys only copy item text (`Ctrl+Alt+C`) or capture a screenshot, and never trigger AI requests automatically. Capture/price/item hotkeys register only while a matching game window is foreground.
3. **Keep it light**: fetch on demand, cache heavily, no background polling beyond the 4-second `Client.txt` check. Respect trade site rate limits (`Market.cs`).
4. **Update `README.md` with every feature**, including the Privacy section whenever new data leaves the PC.
5. **Milestone check-ins**: at the end of a milestone, show screenshots (`obj/*.png`) and wait for user sign-off before committing and pushing to `main` (one commit per milestone).
6. **PoE 2 1.0**: PoE 2 1.0 launched 2026-12-11; verify leagues, acts, and item classes reflect 1.0, not early access.

## Design System ("Dispensary Label" — `DESIGN.md`)

- **Paper is only a fill** on labels (and the rail monogram)—never text on glass, buttons, banners, or secondary cards.
- **One Amber rule**: amber marks only selection, focus, and the single primary action per panel.
- **Marked Loss rule**: Oxblood/Warn appear only for warnings, losses, and destructive actions, always paired with a drawn icon (alert triangle, down triangle, or trash).
- **No kicker labels**: panel titles and section headings are sentence-case Barlow Condensed SemiBold; capitals belong only inside paper labels.
- **Tabular right-aligned figures**: numeric table columns and figures/units are tabular and right-aligned.
- **Separators & polish**: use `" · "` separators; bind runtime font sizes via `Theme.Sized(...)` (no hardcoded sizes); review empty, loading, error, and rate-limited states, edge alignment, and both compact (360 px) and comfortable (440 px) modes before sign-off.
