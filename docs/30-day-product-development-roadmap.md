# Ember — 30-Day Product, Engineering, QA & UX Plan

**Audit date:** 2026-12-14  
**Application version:** 1.0.1 (`Ember.csproj`)  
**Scope:** the WPF desktop app in this repository, its embedded data, network integrations, tests, documentation, release tools, and the public competitor landscape.  
**Method:** full source and documentation review, static analysis of every feature area, inspection of 89 current and historical renders, execution of the free test suites, and public competitor research. Competitor desktop apps were not installed; vendor claims are labelled as claims and not treated as verified behavior. No paid OpenRouter suite was run.

---

## 1. Executive summary

Ember is already an unusually deep companion for a small project. Its item workbench, waystone/tablet hazard audit, anonymous trade checks, per-character build notes, campaign/Atlas references, trade-whisper workflow, and local-only operating model are stronger than the typical overlay. The codebase builds cleanly and its three free test suites pass.

The product risk is not “missing everything.” It is **trust and continuity**:

- Users cannot easily tell how fresh the bundled game data is, or why a price/upgrade verdict says what it says.
- A few failure paths used to lose settings/inventory or leave price checking dead for days. Those are now fixed.
- The strongest workflows are fragmented: a price check, a whispered sale, a map run and a build note live in separate places.
- The test harness is broad for a no-framework project, but it is fragile, has silent skips, and does not cover several money paths.
- The UI is polished in the main paths, but compact mode, focus, contrast, empty/error states and discoverability still have concrete defects.

**30-day thesis:** make Ember the **trustworthy local companion** — every number explainable, every saved thing recoverable, every important workflow reachable in one or two actions, and every critical path tested.

**Five outcomes for the month**

1. **Trust:** data provenance, price confidence, unique-variant caveats, and a local, explainable upgrade verdict.
2. **Continuity:** recoverable settings and inventory, an opt-in session/trade ledger, and a one-click session recap.
3. **Reach:** first-run log detection, campaign “what next,” and Build ↔ Settings navigation that actually works.
4. **Quality:** a named, repeatable test foundation with recorded HTTP fixtures, a real `Client.txt` fixture, and performance checks.
5. **Accessibility and polish:** readable metadata, visible focus, keyboard-complete dialogs, and compact layouts that keep the important context.

### What was implemented during this audit

| Area | Change | Verification |
|---|---|---|
| Price accuracy | Downside modifiers (“increased Damage Taken”, “reduced maximum Life”) are filtered in the beneficial direction instead of always using a minimum | Core query tests |
| Price reliability | A corrupt trade reference cache is detected, deleted and re-fetched instead of disabling price checks for three days | Core cache-repair test |
| Reference outage fallback | Unique checks no longer require the stat index; a missing stat/static endpoint falls back to a base/name-only search and common currency names instead of failing every price check | Core failure-fallback test |
| Data safety | `profile.json` keeps a `.bak`, recovers from it, and preserves a corrupt copy; inventory files now do the same | Core recovery tests |
| Crash safety | UI/background exceptions are written to a local 512 KB rotating log; the game-context timer cannot kill the process | Build + diagnostics test |
| Session UX | A “This session” card shows maps, pace, sold whispers, ex/hr, loads and level-ups, with a Discord-ready **Copy recap** | Core + desktop tests |
| Item UX | Compare shows a local **Likely upgrade / Sidegrade / Likely downgrade** verdict with up to four reasons and cap/Spirit context | Core + desktop tests |
| Navigation | Settings and My build now go through the same panel-switching path, eliminating visible dead ends | Desktop test |
| Context stability | Game context no longer rebuilds the entire campaign checklist every four seconds | Desktop test |
| Compact/feedback | Chat composer has a visible focus cue; modifier status is actually visible; over-limit regex copy is blocked; league changes clear stale trade results | Desktop/Phase3/core tests |
| Settings | Reset shortcuts to defaults; opt-in startup update check; local crash log | Desktop/core tests |
| Session continuity | Opt-in local ledger (`Sessions/ledger.json`) with per-character sessions, maps, trades, campaign/Atlas snapshots, timestamps, `.bak` recovery and retention caps | Core ledger tests |
| Trade tracking | Pending / completed / cancelled trade states, sold/cancel controls, restart persistence, historical trade rows without seller names | Core + desktop tests |
| Session history | Per-character history with maps/pace, trade counts, campaign/Atlas counts, copy/export/clear, compact render | Desktop test |
| Progression | Campaign **Next** recommendation and per-character Atlas milestone checks | Core + desktop tests |
| Data | Exchange categories for Verisium, Forgemarks, Uncut Gems and Lineage Support Gems | Core routing tests |
| Compact/UX | Price card keeps its trust basis in compact mode and hides the advanced filters (the resource override bug is fixed) | Desktop compact assertion |

All free suites pass after these changes: `PASS` (core), `Desktop PASS`, and every `--phase3` live public check.

---

## 2. Existing architecture and feature inventory

### 2.1 Stack and structure

- **Platform:** Windows-only WPF, .NET 10 (`net10.0-windows`), WPF + WinForms tray, Markdig and HtmlAgilityPack as the only NuGet dependencies.
- **Shell:** `MainWindow.xaml` is a two-column shell (icon rail + content). Each panel is a `Views/*View.xaml` UserControl; the instance keeps the old panel name (`Chat`, `Library`, `Toolkit`, `Inspector`, `Editor`, `Options`).
- **Code-behind:** `MainWindow` is one partial class split by feature: `Shell.cs` (navigation/wiring), `Chat.cs`, `Desktop.cs` (settings/model picker), `Overlay.cs` (hotkeys/window/timer), `WindowTools.cs` (Win32/capture/game input), `ItemTools.cs`, `Workbench.cs`, `Profiles.cs`, `History.cs`, `Review.cs`, `Helper.cs`, plus `MiniTimer.cs`, `WhisperToast.cs`, `PriceCheck.cs`, `Tour.cs`.
- **Generated accessors:** `Views/Accessors.g.cs` is generated by `tools/accessors.py`; handlers are wired in code, not XAML.
- **Theme:** `Theme/Palette.cs` owns colors/fonts/icons/density; `Theme.Install()` must run before XAML; `Theme/Theme.xaml` holds styles.
- **Injection seams:** `MainWindow(Profile?, Journal?, Router?)`; init-only `Game`, `Startup`, `RefreshModels`, `PersistBounds`, `Prices`, `Lookups`, `GuideImporter`. These are good and should be preserved.
- **Storage:** `%LOCALAPPDATA%\EmberPoE2`:
  - `profile.json` (plain JSON; API key DPAPI-encrypted inside), `.bak`, and preserved `.corrupt-*` files.
  - `Chats/*.chat` (DPAPI per Windows account).
  - `Inventory/*.json` (plain JSON per character/league; now with `.bak`).
  - `Cache/trade-stats.json`, `trade-static.json` (3-day disk cache).
  - `logs/ember.log` (new local crash log).
- **Embedded data:** `models.json` (466 models), `campaign.json` (6 acts / 32 steps / 24 permanent), `atlas.json` (3 groups / 18 entries), `anoints.json` (50), `runes.json` (183), `omens.json` (30). None currently records a patch, source or generation date.

### 2.2 Network surface

| Destination | Trigger | Data sent | Cache / limits |
|---|---|---|---|
| OpenRouter `/chat/completions` | Send / screenshot review only | Question, up to 12 messages, gated context, attached item, screenshot, references | 120 s deadline; image JPEG ≤1920 px |
| OpenRouter `/models`, `/rankings` | First Settings open | None | Process lifetime; bundled fallback |
| poe.ninja economy APIs | Price card, Trade/Stash expanders, tally, anoint/rune/omen prices | League, category, currency id | 5 min memory; no size cap |
| PoE2DB / PoE2 Wiki | Research lookup; affix pool | Matched page/topic names | 30 min memory; no size cap; guide fetch is capped at 512 KB |
| pathofexile.com trade2 | Alt+W, live listings, base search, saved search run | League, base/unique, stat IDs and minima/maxima, price cap | Anonymous; request budget learned from headers; 3 min result cache |
| `ember.ritzcar.dev/version.json` / GitHub Releases | Manual or opt-in startup update check | None personal | 8 s per source |

The app never imports browser cookies, `POESESSID`, or credentials. Clipboard reads happen on explicit user actions; the only game input is the game’s own copy chord and a `PrintWindow` capture. This matches the privacy promises in `README.md` and the product rules in `AGENTS.md`.

### 2.3 Feature inventory

| Panel / area | Feature | Status | Notes |
|---|---|---|---|
| Shell | Rail navigation, Ctrl+1–7, tray, single instance, bounds persistence | Complete | Settings/Build dead ends fixed this session; rail still has no labels and can be tight at 400 px |
| Chat | Streaming answers, stop, Markdown, references, token/cost, attachments, new chat, model badge | Complete | Visible focus fixed; partial answers are discarded on error; no retry |
| Chat history | Per-character DPAPI chats, search, all characters, totals, resume/delete | Complete | Corrupt chats are silently skipped; no export |
| Workbench Compare | Paste A/B, saved equipped slots, delta, quality normalization, full text, unique grade, hazards | Complete | New upgrade verdict; still two columns at 360; no clear-A/swap |
| Workbench Craft | Open affix count, targets, stop conditions, base search, regex builder, anoints/Spirit, runes, omens | Complete | Research-off hides tier/craft content silently; regex copy now blocks over-limit |
| Workbench Trade | League/rates/split, saved searches, stat filters, live asks, estimates, history, browser link | Complete | Primary action buried below the form; stale league results now cleared; unique saved search name still not re-applied |
| Workbench Stash | Holdings, stack import, manual values, reprice, snapshots, 30-day history, tally | Complete | Inventory now recoverable; holdings still unbounded/no search; manual-value change now merges |
| Game context | Character/level/area/act, campaign, Atlas, zone tips, whispers, session pace, AI preview | Complete | Session card added; privacy toggles also disable whispers/timer but labels do not say so |
| My build | Per-character profiles, guide URL/fetch, snippet/PoB import, tracker, checklist, share | Complete | No official `.build` import; guide metadata only; unsaved edits can be lost |
| Settings | Key/models/tone/length, research/history, overlay/density/hotkeys, startup, lease, replies, export/import, updates | Complete | Reset + startup check + local log added; nested scroll and inconsistent field labels |
| Overlay | Alt hotkeys, click-through, capture, price card, orb, mini timer, whisper toast/chime | Complete | Price card compact/filter bug; toast only latest whisper; focus/hit-target issues |
| Site (`site/`) | Static homepage, regex builder, anoint tools, release manifest | Complete | Not part of the WPF test suite; deployed separately |
| Tests | Core, desktop, live/phase3, packaging checks | Partial | No framework, no coverage, silent skips, live-dependent phase3 |

### 2.4 Preference fields

All current `Preferences` fields are consumed by behavior. The important gaps are **scope and persistence**, not unused fields:

- `Research` also gates PoE2DB affix tiers and Craft pool content, not only “references and exchange rates.”
- Turning off both log-context fields stops **all** log reading, including whisper toasts, mini-timer timing, campaign auto-act and session pace.
- `Vision only`, `All characters`, 20% quality and the selected Trade league are not persisted.
- `UpdateOnStartup` and `SaveSessionHistory` are new and opt-in.

### 2.5 Session continuity

The opt-in ledger is documented in `docs/session-continuity.md`: `%LOCALAPPDATA%\EmberPoE2\Sessions\ledger.json`, schema version 1, `.bak`/corrupt-copy recovery, per-character sessions, map-run and trade dedupe, pending/completed/cancelled trade states, campaign/Atlas snapshots, retention caps and local export/clear controls. Seller names are hashed out; raw whisper ids never enter the ledger.

---

## 3. Codebase audit findings

### 3.1 Verified healthy

- Clean build: 0 warnings, 0 errors.
- Core suite: ~243 top-level assertions, PASS.
- Desktop suite: ~164 top-level assertions, PASS; 60+ renders produced.
- Phase3 live public suites: all 34 checks PASS (affix pool, market data, trade listings, estimates, snapshots).
- Privacy gate tests prove disabled area/character/build/workbench context never reaches the request.
- SSRF/XXE protections are real and tested: HTTPS-only, private/loopback blocking, DNS validation, manual redirect re-validation, DTD prohibited, 512 KB decompression cap.
- Trade API client is anonymous, rate-limit aware, and caches results; no cookies are sent.
- UI has genuine task-oriented design: a glanceable price card, explicit empty states, high-contrast figures, tabular numbers in key places, and a guided tour.

### 3.2 Confirmed bugs and defects (fixed this session)

| ID | Defect | Evidence / reproduction | Root cause | Fix | Regression test |
|---|---|---|---|---|---|
| B-01 | Price filters searched **worse** downside rolls on items with “increased Damage Taken” etc. | `Market.Query` always emitted `min`; `Gear.InvertedStat` existed only for unique grading | Direction was never modelled in the query builder | Emit `max` for positive downside modifiers, keep `min` for negative values; expose `Gear.IsDownside` | Core query direction + detection |
| B-02 | Corrupt `trade-stats.json` disabled live prices until the 3-day TTL | Write invalid JSON into `%LOCALAPPDATA%\EmberPoE2\Cache\trade-stats.json`, restart, Alt+W | Reference cache was read and parsed with no validation; no delete/refetch | Validate JSON, delete bad cache, validate downloads, keep a readable stale copy on network failure | Core cache-repair test |
| B-03 | One corrupt `profile.json` lost all builds/settings, and Save could overwrite the evidence | Truncate `profile.json`, start app | No backup or recovery | `.bak` on load/save; restore on corrupt primary; move both corrupt files aside with a notice | Core profile recovery test |
| B-04 | Corrupt per-league inventory could be silently overwritten with an empty file | Corrupt an `Inventory/*.json`; open Stash/Compare and save | No backup; callers treated read failure as empty | `.bak`, restore, preserve corrupt copy, notice in Workbench | Core inventory recovery test |
| B-05 | Game context rebuilt the campaign checklist, Atlas and whispers every 4 s, stealing focus/scroll | Open Game context during play; change log | Timer called `UpdateGame` → full `RenderInspector` unconditionally | Signature guard; card text still updates every tick | Desktop identity test |
| B-06 | Chat input had no visible keyboard focus | Tab to the composer; only a caret was visible | `BorderThickness=0` + `FocusVisualStyle=null` | Composer border turns amber on focus | Desktop focus test |
| B-07 | “Roll status” (modifier pool loading/error/tier legend) was never visible | `Visibility="Collapsed"` set and never raised; Phase3 only checked `.Text` | Visibility was never updated | `RollStatusSet` helper; Phase3 now asserts visible | Phase3 check |
| B-08 | Settings and My build had navigation dead ends | From My build click Settings → nothing; from Settings click My build → Build behind Settings | Both bypassed the `Go`/`Cancel` navigation path; `Settings` returned when Editor visible | Route both through `Go`; `Settings` hides Editor when allowed | Desktop navigation test |
| B-09 | League switch left old live/base rows from the previous league | Run live listing, switch league, old rows remain | `TradeChanged` reset rates but not result panels | Clear `LiveSection`, `BaseRows`, `BaseBasis`, `QuoteCard` | Manual + code review; add UI regression in Week 1 |
| B-10 | Whisper regex missed the standard “I’d like to buy…” contraction | Paste `Hi, I'd like to buy your X listed for 2 Divine Orbs...` | Pattern required whitespace between `I` and `'d` | Accept `I'd` and `I would`; test added | Core whisper test |
| B-11 | New Chat claimed history was saved even when `SaveChats` was off | Turn off history saving, start a new chat | Message ignored the setting | Conditional truthful message | Code review; add UI test |
| B-12 | Changing a stash item’s manual value created a duplicate holding | Add item with `div ea`, then add the same item with a new value | Duplicate key included `Manual` | Match name+category, sum count, replace manual | Core `Inventory.Add` test |
| B-13 | Over-limit regex filters could still be copied into the game | Add a long custom term; click Copy filter | Copy only checked for empty | Block copy with a 250-character explanation | Code + core builder test |
| B-14 | Invalid saved hotkey preferences could throw at startup | Hand-edit `profile.json` with an empty `Toggle` | `keys[i][0]` unguarded | Validate saved letters, fall back to Q/S/D/P/W with a notice | Build; add desktop reload test in Week 1 |
| B-15 | Session recap labeled the class/level line as the character name, and did not enable Copy for level-only sessions | Copy recap; inspect clipboard | `character` is “Class · Level”, not the name; enable check omitted levels | Use `active + " · " + character`; include levels | Core + desktop clipboard test |
| B-16 | A thrown panel-render exception could kill the app from the 4 s timer | Simulate a bad embedded/data render | `UpdateGame()` was outside the `try` | Wrap it and write a local diagnostic | Build; diagnostics test |

### 3.3 Confirmed / potential issues still open

| ID | Issue | Severity | Evidence | Recommended action |
|---|---|---|---|---|
| O-01 | Missing current poe.ninja categories | P1 (data) | Live audit found Verisium 23, Forgemarks 17, UncutGems 42, LineageSupportGems 86 lines; app only requested 11 categories | Categories added to routing/table; verify live and update tests/fixtures next |
| O-02 | Price check depends on `/data/stats` and `/data/static` even for uniques/base-only searches | P1 | `Market.Check` fetches stats before every query; `Band` needs currency names | Fetch stats only when explicit stats exist; provide a name/base-only browser fallback |
| O-03 | Unique price band is “same unique, any rolls” | P1 (accuracy) | `Market.Query` filters name+base only; card says so | Add variant/roll awareness or a prominent “rolls not filtered” warning and price-history comparison |
| O-04 | Embedded datasets have no patch/source/date metadata | P1 (trust) | All JSON files lack metadata; UI shows “1.0” only in prose | Add `patch`, `source`, `updated` metadata and a visible data banner |
| O-05 | `Knowledge.Get` caches unvalidated 200 bodies and has no size cap | P2 (reliability) | A Cloudflare HTML 200 can poison a URL for 5–30 min; poe.ninja bodies buffered whole | Parse/validate before caching; cap bytes; show “reference unavailable” |
| O-06 | Game log reads only the last 4 MiB each time | P2 (data) | `GameLog.Read` seeks to `length - 4 MiB`; long sessions lose `SessionStart`, early maps and whispers | Incremental tail reader with persisted session state; fixture at the 4 MiB boundary |
| O-07 | Mixed-currency bands drop all but the most common currency when one rate is missing | P2 (accuracy) | `Market.Band` falls back to one currency if *any* listing lacks a rate | Convert available listings and count the rest; show coverage |
| O-08 | Unique saved searches store `Unique` but do not re-apply it | P2 | `ApplySavedSearch` sets `TypeFilter` to base only | Restore name/base/rarity together or mark the search as needing a fresh item |
| O-09 | `BuildImporter` can put an invalid base64-looking note into Goals | P2 (UX) | Invalid PoB tokens fall through to plain parsing | Return a clear “not a valid build export” error instead of silently treating it as notes |
| O-10 | Privacy labels understate behavior | P2 (privacy UX) | Turning off both log fields stops whispers, mini timer and campaign auto-act; no label says so | Add a warning line and a “keep local session features” option |
| O-11 | `ConfigureKeys`/status still assume valid letters until edited | P2 | Fixed at runtime, but no UI recovery path beyond Settings | Surface a visible warning and offer Reset shortcuts |
| O-12 | Price card compact mode hides the basis but keeps filters | P2 (UX) | `ClearValue(Visibility)` defeats `RoomyVis` | Use resource-driven visibility and keep the basis in compact |
| O-13 | Global notice uses the alert icon for success and cannot be dismissed | P2 (UX) | `Notice` always renders `Icon Kind="alert"`; used for “exported”, “started a new chat” | Severity + icon + dismiss + `LiveSetting` |
| O-14 | Faint metadata fails WCAG AA contrast | P2 (accessibility) | `#636E7E` on dark ≈3.3–3.6:1 at 11.5 px | Lighten Faint or use Muted for meaningful metadata |
| O-15 | Mixed-DPI placement uses the main window’s scale for separate windows | P2 (reliability) | `AllWorkAreas`, card/toast/timer placement divide by one DPI | Per-window/per-monitor DPI |
| O-16 | Statistics can be inflated by portal time | P3 | Map merge sums durations across a town trip | Subtract safe-zone time or label the metric |
| O-17 | Unique/rare price cards ignore rune/fractured/crafted stat groups | P2 (accuracy) | `Market.Stats` indexes explicit/implicit/pseudo only | Index all trade stat groups and map rolls correctly |
| O-18 | Built-in 16 stat IDs bypass the live index | P3 | `Trade.Stats` uses a hardcoded table | Validate against the index and refresh |
| O-19 | `RegexBuilder` emits quoted groups/negation whose in-game semantics are unverified | P3 | Current game limit test only checks length | Test in game; add a “verified” note or simpler syntax |
| O-20 | Inventory/trade writes are not fully atomic/backed up under all paths | P2 | `Inventory.Save` now `.bak` + tmp/move; trade cache write still non-atomic | Atomic cache write; recovery notice |

### 3.4 Dead code, duplication and architectural debt

- **Dead/unused:** `Knowledge.WikiSearch`, `ItemData.Parse` (and most `ItemData` fields), `Choice.Label`, `Palette.Paper`, `ProfileBundle.Version` (never validated), `SavedSearch.SavedAt` (never displayed), `Listing.Seller` (never used), `Diagnostics.LastError` (set, not surfaced).
- **Duplicated logic:** window bounds/`ApplyDisplay`, trade query builders (`Trade.Query` vs `Market.Query`), percentile bands (`Trade.Estimate` vs `Market.Band`), whisper reply buttons, `FormatPace`, three price-text parsers, `ItemData.Explain` vs `Worth`, and navigation semantics.
- **Monolith risk:** `Workbench.cs` is ~1,500 lines and mixes UI, network orchestration, persistence and formatting. Split by tab/service only when touching a feature; avoid a wholesale rewrite.
- **No MVVM/state store:** manual UI synchronization is the source of several bugs (status visibility, stale rows, panel overlap). Keep the current pattern in the short term; add small presenter helpers where it removes duplication.
- **Static state:** `Profile.StorageFolder`, `Profile.LastLoadNotice`, `Inventory.LastNotice`, static `HttpClient`s. Tests rely on them; a `TestEnvironment` fixture would reduce ordering hazards.
- **No clock abstraction:** `DateTime.Now/UtcNow` is used in session, timer, toast and history. Add a small `Clock` seam before adding time-sensitive tests.
- **Data pipelines:** no schema/version fields, no generation script in the repo, no “data freshness” UI. This is the largest long-term maintainability risk.

### 3.5 Performance

- **UI-thread log parse:** every log write triggers a full 4 MiB read/regex scan on the UI thread. On a modern machine this is usually short, but it is avoidable and can stutter on a busy disk. Move to a background parse and marshal the result; keep a 4 s poll.
- **Unbounded lists:** stash holdings, live listings, search results and snapshot contents are fully realized `StackPanel`s. Use virtualization/search when lists grow.
- **Unbounded HTTP bodies:** no cap on poe.ninja/PoE2DB/Wiki responses; a bad response can allocate a large string and remain in the 36-entry cache.
- **Context rebuild fixed:** the 4 s full campaign/Atlas/whisper rebuild is gone; only the session text updates each tick.
- **No measurements yet:** startup time, memory and log-parse p95 are not baselined. Add a `--perf` suite in Week 1 rather than guessing.

### 3.6 Security and privacy

**Strong:** anonymous trade API; no cookies/credentials; DPAPI for key/chats; SSRF/XXE guards; HTTPS-only links; model output sanitized; images resized; clipboard only on explicit action; no game automation.

**Gaps:**
- Item and area names are sent to PoE2DB/Wiki during research; the README’s blanket “item names never leave your PC” sentence is too broad. Fix the wording and keep the privacy preview honest.
- `Knowledge.Get` can cache a bad 200 response.
- DNS validation before guide fetch has a TOCTOU/rebinding gap; acceptable for a desktop fan tool but document it.
- Plaintext inventory and `.bak`/`.corrupt` copies need a README mention.
- Screenshot dimensions are not capped (file size is); add a pixel cap.
- The new local crash log can contain exception text; document that it is local only.

---

## 4. Competitive research

### 4.1 Sources and confidence

Public pages, changelogs, update notes, GitHub READMEs and community threads were read on 2026-12-13/14. Desktop apps were not installed, so claims about exact in-app flows are limited to public screenshots, feature pages, changelogs and documentation. “Vendor claim” means the project says it; it was not independently reproduced.

Primary sources:

- PoE Overlay II: <https://www.poeoverlay.com/poe2>, `/features/price-checker`, `/changelog/poe-overlay-ii`
- PoE2.dev: <https://www.poe2.dev/>, GitHub `JayRichh/poe2`
- Vaal Tools: <https://vaal.tools/>, `/crafting/`, `/skills/`, `/passive-tree/`
- Solved Exile: <https://app.solvedexile.com/poe2>, `/updates`, `/about`
- Craft of Exile: <https://www.craftofexile.com/?game=poe2>, beta site
- PoE2DB: <https://poe2db.tw/us/>, `/Tools`
- Secondary: Exiled Exchange 2, Sidekick, ExileCompass, Exile Advisor, Scalpel/exiled overlay, community Reddit threads, GGG developer policy.

### 4.2 Competitor profiles

**PoE Overlay II** — the closest direct competitor. Free (ads) / Premium; Overwolf or standalone; Windows only. Verified from public pages/changelog:
- Instant price estimates for rares using an ML model trained on sales, with range and reliability; the vendor claims no trade-site rate limit.
- Uniques matched by variant and rolls, with hand-tuned roll direction; price history by variant.
- Currency exchange rates with 7-day trends; market history; stash tracker for exchange items (no public PoE 2 stash API).
- Campaign guide with route, optional rewards, reward filters, export/import share codes; currently Acts 1–4 with 5–6 planned (page says new acts will be added).
- Market browsing/buying, saved searches, folders/favorites, share codes.
- Home/session/mapping summaries, recent maps, stash gains, market movements, recommended actions.
- Service Board for boss/trial carries, account sign-in, localization, auto-updates, ultrawide modes.
- Recent changelog work: unique pricing tab, first-run tour/troubleshooting, favorite-search sharing, price-confirmation filters, stash snapshot history, localization.

**PoE2.dev** — free/open-source web toolkit (Next.js, Supabase, Vitest), no account. Verified:
- Build planner (equipment, skills, stats, notes, import/export), DPS/speed/currency calculators, interactive passive tree with ascendancies, ascendancy pages, mechanics, guides, patch news/RSS, ladder archive (page labels its data as Early Access Feb 2025).
- Data from PoE2DB and open tree projects; 391 commits, 16 GitHub stars.
- Strength: fast, free, no install; weakness: build/calc depth and data freshness depend on community data; no overlay or live game context.

**Vaal Tools** — deep database + reference. Verified:
- Bases, uniques, mods, skills/gems, ascendancies, passive tree, Atlas tree, currency/crafting, mechanics, patch notes.
- Release filters (`new`, `changed`), keyboard shortcuts, 1.0 data; 620 currency/crafting entries, 226 runes, 52 soul cores on the fetched page.
- Strength: breadth, search, keyboard UX; weakness: no build simulator/overlay; price column was present but not populated in the fetched page (not verified).

**Solved Exile** — browser build simulator for PoE 1/2 by subtractem + LocalIdentity. Verified:
- Passive tree, items, skills, config, calcs, trade, compare, notes, import from game/PoB, share, mobile/touch, i18n.
- Rust engine; “about a millisecond” typical calculation (project claim).
- 1.0 PTR with Duelist/Shadow and new ascendancies; Master at Arms not implemented; some ascendancy passives nonfunctional because game data was unknown.
- Paid cloud build slots; community controversy about monetization/openness.
- Strength: full build simulation and iteration; weakness: not an overlay, data completeness at patch boundaries, account/cloud.

**Craft of Exile** — the crafting reference. Verified:
- Calculator, simulator, emulator; import item; requirement groups; open-affix queries; diagnostics; mass simulation; inventory; patch comparison; multi-language.
- PoE 2 1.0 data update; beta site is more feature-complete; some mechanics/weights are extrapolated and the site says so.
- Strength: exact crafting odds and process simulation; weakness: steep UI, no overlay/build/live game context.

**PoE2DB** — the data source everyone uses. Verified:
- Items, gems, modifiers, desecrated mods, crafting, quests, acts, ascendancies, passive tree, Atlas tree, waystones/endgame, mechanics, game constants, currency exchange, PoB code/character tools, 12 languages, patch version.
- Strength: authoritative/fresh datamined reference; weakness: reference only, no planner/overlay/workflow.

**Secondary direct competitors**
- **Exiled Exchange 2:** Awakened PoE Trade fork; price checks for gems/rares/uniques/currency, translations, Windows/Linux, open source. Strong price-check familiarity; not a session/build companion.
- **Sidekick:** price check + dangerous map modifiers; lightweight.
- **ExileCompass:** open-source overlay for campaign quest/gem reward tracking, PoB passive tree viewing, regex, speedrun splits; Windows/Linux.
- **Exile Advisor:** Python, local, gear verdict (“UPGRADE/SIDEGRADE/DOWNGRADE”), gear goals, loot filter generation, boss cards, multi-language item parsing, strong privacy documentation.
- **Scalpel / exiled overlay / loot-value overlays:** item valuation, crafting/arbitrage, session loot lists.

### 4.3 Comparison matrix

Legend: ● strong / ◐ partial / ○ absent / ? not verified. This is a product-level comparison, not a benchmark.

| Dimension | Ember | PoE Overlay II | PoE2.dev | Vaal Tools | Solved Exile | Craft of Exile | PoE2DB |
|---|---|---|---|---|---|---|---|
| In-game overlay / hotkey | ● WPF overlay, click-through, price card, toast, mini timer | ● | ○ | ○ | ○ | ○ | ○ |
| Price check | ● live trade listings + median/asks; no ML | ● ML estimates, variants, history | ○ | ◐ prices column not verified | ◐ trade tab | ○ | ○ |
| Price confidence / explanation | ◐ sample count, asks, filters; new verdict for gear | ● range/reliability/mod impact | ○ | ○ | ◐ | ○ | ○ |
| Build notes / character context | ● per-character notes, import, tracker, checklist | ◐ Home/session, no full planner | ● planner | ○ | ● simulator | ○ | ◐ PoB tools |
| Passive tree / Atlas planning | ○ reference only | ○ | ● | ● viewer | ● planner | ○ | ● viewer |
| DPS/defence calculation | ◐ listed hit DPS + heuristic verdict | ◐ estimates, not full sim | ● calculators | ○ | ● Rust engine | ○ | ○ |
| Crafting | ◐ guidance, bases, regex, anoints, runes, omens | ◐ price/craft base profiles | ○ | ◐ database | ◐ items/config | ● calculator/simulator/emulator | ◐ data |
| Item/skill/mod database | ◐ curated offline sets + live lookups | ◐ | ◐ | ● | ◐ | ● | ● |
| Campaign assistance | ● checklist, auto-act, zone tips | ● route/rewards/custom guides | ◐ guides | ◐ | ○ | ○ | ◐ act pages |
| Endgame/Atlas | ◐ boss/Atlas reference, zone tips | ● mapping/session/home | ◐ mechanics | ● Atlas tree | ◐ | ○ | ● |
| Trading workflow | ● whispers, invite/1m/TY, mark sold, estimates | ● browse/buy/saved searches/service board | ○ | ○ | ◐ trade tab | ○ | ○ |
| Stash value | ◐ manual/import/unique/currency snapshots | ● exchange items | ○ | ○ | ○ | ◐ inventory | ○ |
| Session recap / sharing | ● new copyable recap | ● Home/session | ○ | ○ | ◐ share builds | ○ | ○ |
| Mobile / responsive | ○ Windows desktop | ○ | ● web | ● web | ● mobile/touch | ● web | ● web |
| Account / cloud | ● none; local + BYO key | ◐ account/premium sync | ● none | ● none | ◐ paid cloud | ● none | ● none |
| Privacy posture | ● local-first; no cookies; BYO key | ◐ ads/account/ML service | ● web/local | ● web | ◐ cloud | ● web | ● web |
| Updates | ◐ manual + opt-in check | ● auto-update | ● web | ● web | ● web | ● web | ● web |
| Localization | ○ English UI | ● many languages | ◐ web | ● 12 languages | ● i18n | ● 12 languages | ● 12 languages |
| Price/effort | ● free/MIT | ◐ free+ads/premium | ● free/open | ● free | ◐ free+paid slots | ● free/Patreon | ● free |

### 4.4 What users clearly value, and where they are frustrated

Verified themes from public pages/community threads:

- **“Which mods matter?”** Price is not enough; users want the mods that drive value and a range/reliability signal.
- **Rate limits and blank results.** The official in-game checker is limited to town/hideout and owned items; third-party checkers are still needed inside maps. Blank results and over-filtering are common complaints.
- **Fragmentation.** Players juggle a price overlay, a build planner (PoB/Solved Exile/Maxroll), a database (PoE2DB/Vaal), a crafting calculator, and a campaign route. None knows the others’ state.
- **Patch-boundary data uncertainty.** Build planners and databases lag the 1.0 launch; users do not know which numbers are current.
- **Overlay trust.** Users ask what a tool reads, whether it touches the game, and whether it will get them banned. Clear privacy documentation is a differentiator.
- **Monetization fatigue.** The Solved Exile launch surfaced strong preference for free/open/local tools alongside paid cloud options.
- **Mobile/web access.** Console/cloud players and people away from the PC value browser tools; desktop overlays cannot serve them.

### 4.5 Adopt, improve, differentiate

**Adopt (table stakes, but do them Ember’s way)**
- A clear “why this price” breakdown and sample confidence (PoE Overlay II).
- Variant/roll awareness for uniques (PoE Overlay II; Exile Advisor-style caveats).
- Campaign reward filters and a “next objective” view (PoE Overlay II / ExileCompass).
- Saved-search sharing/import (PoE Overlay II) — optional, local JSON share codes.
- Session/mapping summary and recent-map history (PoE Overlay II Home).

**Improve beyond competitors**
- **One local session ledger:** map runs + sold whispers + prices + stash snapshots, no account, one-click recap. Competitors split these across screens/services.
- **Explainable gear verdict with build caps:** not a black-box score; show exactly which cap crosses and which mods matter.
- **Direction-aware price filtering:** most tools filter all mods upward; Ember handles downside rolls correctly.
- **Waystone/tablet safety:** keep and expand the local hazard audit; it is a genuine niche strength.
- **First-run trust:** show exactly what leaves the PC, detect the log automatically, and make every AI request opt-in.
- **Data provenance:** display patch/source/date for every bundled table; competitors largely do not.

**Differentiate (do not copy blindly)**
- **Local-first + BYO AI:** no account, no ads, no telemetry; AI is optional and context-gated. This is Ember’s strongest identity.
- **Overlay ↔ notes ↔ trade whispers ↔ session:** combine fragmented workflows rather than adding another database.
- **Open source/MIT and portable exe:** allow inspection and sharing; avoid a service board or cloud lock-in.
- **“Explain, don’t oracle”:** a learning aid with uncertainties, not a promise of exact DPS or sale price.

### 4.6 Underserved needs

1. A trustworthy price/upgrade explanation that names the mods and caps, not just a number.
2. A single place to see what happened this session (maps, sales, pace, best recent find) without a cloud account.
3. Frictionless first-run setup across Steam/Epic/custom installs, with a diagnostic when the log is missing.
4. Data freshness transparency at patch boundaries.
5. Build-context-aware item checks (does this fix my resistance/Spirit/requirements?) without a full simulator.
6. Campaign “what next” integrated with the live zone, not a static guide in another tab.
7. Trade-whisper workflow that survives a restart and produces a shareable recap.
8. Local-only tooling for players who do not want accounts, ads, or telemetry.

### 4.7 UX patterns worth considering

- Sticky primary action per panel; keep the estimate/live results near it.
- Progressive disclosure: summary card first, advanced filters behind a clear “Adjust filters” control.
- Severity-aware notices (info/success/warn/error) with a dismiss action and screen-reader announcement.
- “Why” popovers/tooltips on figures; link to the exact listings/source.
- Command palette / global search (Ctrl+K) for panels, items, campaign steps, runes, models.
- Empty-state checklists that turn into a first successful action.
- Data badges (“PoE 2 1.0 · updated 2026-12-10”) next to references.
- Keyboard-first dialogs with focus traps and restore-focus behavior.
- Mobile/responsive equivalents for the site tools, not the overlay.

---

## 5. Missing functionality and product gaps

### A. Missing functionality

| Gap | Evidence | Why it matters | Complexity | Impact |
|---|---|---|---|---|
| Data provenance/patch banner | No JSON metadata; UI says “1.0” only in prose | Users cannot judge whether a rune/omen/campaign reward is current | Low | High |
| First-run log auto-detection | `Context.Locate` checks fixed Steam/GGG folders only; no Epic/custom Steam libraries | New users see “Waiting for game” and give up | Low–medium | High |
| Build import from official `.build` / deeper PoB | Current PoB parser extracts skills/items/notes but not passives; no `.build` JSON import | GGG now ships an official build planner; users expect import | Medium | High |
| Persistent session/trade ledger | Map runs, sold marks and whispers are in memory | Restart loses the session story; no history or recap continuity | Medium | High |
| Price confidence/variant handling | Unique search ignores rolls; sample count is shown but no coverage | Wrong expectations on high-value uniques | Medium | High |
| Campaign next-objective/route | Checklist only; static act selector; no route line | “What do I do now?” remains manual | Low–medium | Medium–high |
| Stash search/sort/export | Unbounded StackPanel; no CSV | Stash value becomes unusable at scale | Medium | Medium |
| Watchlist/price alerts | None; background polling deliberately avoided | Users miss price movements | Medium (on-demand only) | Medium |
| Loot filter generation | Only regex presets | Adjacent to Exile Advisor; high QoL for mapping | Medium–high | Medium |
| Boss readiness/death recap | Zone tips only | The “why did I die?” moment is underserved | Medium | Medium |
| Passive tree/DPS calculator | None | Large gap vs planners, but outside overlay scope | Very high | High (defer/integrate) |
| Localization | English UI only | 1.0 added English item names for international clients, reducing urgency | High | Medium |
| Auto-update/signing | Manual download; unsigned exe warns | Friends hit SmartScreen and stale versions | Medium (release/signing) | Medium |

### B. Existing feature improvements

| Feature | Improvement | Reason | Complexity | Impact |
|---|---|---|---|---|
| Chat | Inline retry, keep partial answer, disable/rename Send when stopping, announce errors | Current error path discards work and the button lies | Low | High |
| History | Corrupt-file notice, export, group by date, full question tooltip | Silent disappearance and poor scanning | Low–medium | Medium |
| Context | “Next objective” card, auto-follow act, reset confirmation, label privacy coupling | Session card is now visible but “what next” is still manual | Low | High |
| Compare | Clear A/swap A↔B, requirement checks, all-ele cap handling, unique-effect caveat | Current workflow can get stuck; verdict needs more build context | Medium | High |
| Craft | Visible loading/errors for rune/omen/anoint prices; show “unpriced” explicitly | Silent failures look like missing data | Low | Medium |
| Trade | Sticky CTA, stale-result badge, league-change regression test, unique saved-search reapply | Primary action is buried; old rows confuse | Low–medium | High |
| Stash | Search/sort/virtualize, right-aligned tabular values, CSV export, explicit empty state | Real inventories grow | Medium | Medium |
| Build | Unsaved-change guard, official `.build` import, preview before overwrite, per-level notes | Data loss and patch-time workflows | Medium | High |
| Settings | Section navigation/search, wrapping hints, opacity readout, model full-name tooltip, diagnostics button | Long form; nested scroll | Low–medium | Medium |
| Overlay | Price-card scroll/max height, compact basis, pin/retry, toast queue | Signature feature state bugs | Medium | High |
| Price card | “Why” reasons, confidence, copy listing, unique-roll warning | Trust and actionability | Medium | High |
| Data | Patch/source/date, generation script, freshness check in tests | Long-term accuracy | Medium | High |

### C. New feature recommendations

Each recommendation states the problem, competitor/user evidence, why Ember, complexity (S/M/L), and expected impact.

1. **Price confidence panel** (S–M, high): show sample count, middle 50%, listing age, filter coverage, and a plain “thin market” warning. PoE Overlay II demonstrates demand for ranges/reliability; Ember already has the data. Problem: a single median hides uncertainty.
2. **Unique variant/roll-aware checks** (M, high): at minimum, show the variant/roll scope and a “cheapest listed rolls may be lower than yours” warning; later filter by the key roll. Competitor: PoE Overlay II matches variants. Problem: current “any rolls” band can mislead.
3. **Official `.build` and PoB import v2** (M, high): accept the documented `*.build` JSON from `Documents/My Games/Path of Exile 2/BuildPlanner`, map passives/skills/items into My build notes and a shareable summary; keep the existing PoB XML decoder. Differentiator: no overlay does this well today.
4. **Persistent, opt-in session ledger** (M, high): store map runs, sold whisper ids/amounts, and a session summary under `Inventory` with a clear privacy toggle. Enables recap history, profit per map, and “last session” without cloud.
5. **Session dashboard** (S, high; first version landed): combine pace, sales, recent maps, campaign next step, and one-click recap. Competitor: PoE Overlay II Home/session.
6. **Build-aware upgrade verdict v2** (M, high): add attribute requirements, all-ele resistance handling, unique caveats, weapon type/attack-vs-spell checks, and “what to look for next” goals. Competitor: Exile Advisor; Ember can do it locally with its build notes.
7. **Campaign “next objective” + route** (S–M, medium-high): show the next unchecked permanent reward, the current zone’s step, and an optional compact route; auto-select the act from the log. Competitor: PoE Overlay II route/ExileCompass.
8. **Boss readiness/death recap** (M, medium): on entering a known boss area, show a short readiness card (resistance gaps, key mechanics); after deaths in the same area, surface a local hint. Competitor: Exile Advisor boss cards. Use log/zone data only; no screen reading.
9. **Loot filter generator** (M–L, medium): build a `.filter` from the current build goals (bases, resistances, weapon type) and let the user save it to the game folder. Adjacent to Exile Advisor; strong QoL but must respect GGG rules and file ownership.
10. **Stash export/import** (S, medium): CSV/JSON export of holdings and snapshots; local share, spreadsheet analysis. No public stash API exists.
11. **Watchlist with on-demand checks** (M, medium): a saved list of bases/uniques with a “Refresh selected” action; no background polling. Avoids rate-limit abuse.
12. **Diagnostics panel** (S, medium): app version, log path/status, storage folder, data dates, last error, “copy diagnostics” and “open log folder.” Pairs with the new crash log.
13. **Unified reference search** (M, medium): one search box across bundled runes/omens/anoints/atlas and live PoE2DB/Wiki, with clear source badges. Competitor: Vaal/PoE2DB breadth; Ember can stay focused.
14. **Share codes for saved searches/regex presets** (S, low–medium): local JSON/URL share, no server. Competitor: PoE Overlay II share codes.
15. **Optional high-contrast theme** (M, medium): respect Windows high-contrast; keep the Obsidian Ember identity.

### D. UX opportunities

- Make the **primary action** obvious in every state (Compare, Craft, Trade).
- Use **severity-aware notices** instead of a single alert icon.
- Keep **context** in compact mode: hotkey line, price-card basis, campaign notes (or a one-line summary).
- Add **focus entry/restore** for dialogs and panels.
- Add **search/sort** to long lists; virtualize holdings and listings.
- Add **empty/loading/error/rate-limited** states to every network-backed section.
- Use **tabular numerals** consistently for money/pace; right-align values.
- Replace the low-contrast `Faint` for meaningful metadata.
- Make destructive actions **confirm or undo**, especially build overwrite/import.
- Add **data badges** and links to sources.

---

## 6. UI/UX audit

### 6.1 What is working

- The Obsidian Ember palette and large figures make prices, grades and hazard counts readable at a glance.
- The rail, header and sticky footers give a stable frame; the price card and toast are genuinely useful over the game.
- Empty states exist for Chat/Compare/Craft/Trade/Stash/History; the guided tour covers the first-run basics.
- Key figures use tabular numerals and right alignment; warning states often pair color with a drawn icon.
- Compact mode reaches 360 px with most panels usable; the settings model list and hotkey grid adapt.

### 6.2 Top issues (ranked by impact)

1. **Trade buries its primary action** below the entire filter form. Fix with a sticky action row and an advanced-filter disclosure.
2. **Price-card compact/error states are inconsistent**: the basis (trust caveat) disappears while filters remain; errors point to hidden controls; no scroll/retry.
3. **Compare has no primary action** and no clear-A/swap; at 360 it stays two narrow columns.
4. **Notice severity is wrong**: success uses the red alert icon, cannot be dismissed, and is not announced.
5. **Chat input focus is invisible** (fixed) and the transcript's read-only boxes add invisible tab stops. Finish the transcript focus/selection work.
6. **Faint metadata fails AA contrast** (`#636E7E`, ~3.3–3.6:1). Use Muted for meaningful text or lighten Faint.
7. **Modifier status was invisible** (fixed); keep the same pattern for every async section.
8. **Dialogs are not modal**: the tour/hotkey sheet leave the rail clickable and do not take focus.
9. **No visible scrollbar in Chat** (fixed by the margin) and low-contrast 8 px scrollbars elsewhere.
10. **Settings is a long nested-scroll form**; labels mix styles; opacity has no readout.
11. **Stash holdings are unbounded**, unsearchable, and prices are left-aligned under names; the empty state contradicts the hidden reprice button.
12. **Selected Workbench tab is barely distinguishable** (surface contrast ≈1.2:1) and violates the design’s amber active-state rule.
13. **Hotkey discoverability**: capture/price/item hotkeys are only registered while the game (or Ember) is focused, but the UI presents them as global; the price hint disappears in compact.
14. **Color-only status orb**; log errors are tooltip-only, especially in compact.
15. **Mixed-DPI/multi-monitor placement** uses one scale for all windows; several hit targets are below 24 px.
16. **Accessibility metadata is incomplete** on dynamic rows, tabs, figure toggles and live regions.
17. **Decorative amber** (zone tips, level, tour progress) competes with the one-primary rule.
18. **Campaign/Atlas lists lack search** and campaign notes disappear in compact.
19. **Destructive actions** (holdings remove, saved search/preset delete, session reset, build cancel) lack confirmation/undo.
20. **New features need documentation** — session recap, verdict, crash log, backup, reset shortcuts, startup check (mostly updated in README now).

### 6.3 State coverage

| Area | Loading | Empty | Error | Rate-limited | Disabled | Success |
|---|---|---|---|---|---|---|
| Chat | Good (“Thinking…”) | Good | Notice only; no retry | Missing specific state | Send never disabled | Usage/copy |
| Compare | Invisible modifier status (fixed) | Good | Generic notice | n/a | Unexplained disabled buttons | Delta/verdict |
| Craft | Base search only | Good | Silent price failures | Base cooldown | Copy enabled when invalid (fixed) | Targets/presets |
| Trade | Partial; no stat-index/league loading | Good | Generic | Explicit countdown | Partial | Estimate/history |
| Stash | None | Contradictory | Generic | n/a | Reprice hidden | Snapshot/net worth |
| History | n/a | Good | Generic | n/a | n/a | Totals |
| Context | None (4 s poll) | Good | Orb tooltip | Whisper rates silent | Reset always on | Checks/recap |
| Build | Partial | Good | Generic/field-level missing | n/a | No pre-validation | Save closes silently |
| Settings | Model list appears instantly | Good | Hotkey card good | n/a | Save always enabled | Notice/close |
| Price card | Good | Good | No retry | Good text | Figure hit-test trick | Copy/open |

### 6.4 Accessibility checklist

- **Keyboard:** rail/panel shortcuts exist; dialogs lack traps; focus entry/restore is missing; read-only chat boxes are tab stops; no access keys/default/cancel buttons.
- **Focus:** amber 1.5 px ring; chat composer fixed; model list has no focus style; focus can be clipped at edges.
- **Screen reader:** many icon buttons are named; dynamic rate rows, history rows, figure toggle, status orb and live notices are not. No heading levels or live regions.
- **Contrast:** Muted passes; Faint fails; Edge borders/scrollbars ~1.4–1.5:1; selected tab ~1.2:1.
- **Targets:** card/toast close ~18–19 px, scrollbar 8 px, mini restore 20 px, star 24 px; raise critical targets.
- **High-DPI:** single-scale placement math; no per-monitor DPI; no high-contrast theme.
- **Motion:** no issue (minimal animation).

### 6.5 Renders to review

Current renders are in `obj/`: `preview.png`, `answer.png`, `workbench.png`, `compare-quality20.png`, `unique-grade.png`, `waystone-warnings.png`, `trade-live.png`, `stash.png`, `stash-tally.png`, `context.png`, `campaign-guide.png`, `atlas-reference.png`, `whispers-session.png`, `settings.png`, `model-picker.png`, `price-card.png`, `price-card-compact.png`, `whisper-toast.png`, `mini-timer.png`, plus compact variants. The new `context.png` and `compare-quality20.png` show the session card and verdict.

---

## 7. Testing assessment and improvement plan

### 7.1 Baseline

| Suite | Command | What it covers | Result |
|---|---|---|---|
| Core | `dotnet run --project tests/Check.csproj` | Parsing, privacy, market offline, gear/verdict, preferences, import/SSRF, campaign/session, UI shell, packaging | PASS |
| Desktop | `... -- --desktop` | Synthetic game input, fake trade HTTP, settings, cards, workbench, stash, whispers, tour, compact renders | PASS |
| Phase3 | `... -- --phase3` | Live public poe.ninja/pathofexile: affixes, rates, trade, listings, estimates, snapshots | PASS (all checks) |
| Live/Review | `--live`, `--model`, `--review` | Public services / paid model/OCR | Not run (paid/avoided) |

Approximate assertion sites: core ~243, desktop ~164, Phase3 ~35, live ~10. No coverage report. The suites are inline `if (...) throw` checks in a WPF console app; a failure aborts the rest.

### 7.2 Coverage assessment

| Subsystem | Status | Main gap |
|---|---|---|
| Game log/session | Strong core, weak edges | 4 MiB boundary, CRLF/BOM, multi-client, `I'd like` (now fixed), DST, unknown format |
| Gear/grading/quality | Strong | Unit parsing, enchant/rune markers, malformed/non-English text |
| Market query/listing | Strong offline | Band edge cases, cache key/league, full stat groups |
| Economy/poe.ninja | Partial | New categories, unit assertions, corrupt bodies, 429/5xx |
| Trade filter/paste estimate | Partial; live-only parts | `Trade.Parse/Link/ListingPrices/Estimate` offline |
| Stash snapshots | Essentially live-only | Offline value math, unit mismatch, save failure |
| Build import | Strong security/happy path | Invalid PoB fallback, `.build`, overwrite preview |
| Router/privacy | Strong direct | UI wiring of Research, SaveChats, log toggles |
| Chat/history | Partial | Save off, stop, corrupt chats, vision guard, token estimates |
| UI panels | Happy-path renders | Error/loading/rate-limited states, keyboard/focus/DPI |
| Hidden apps | None | App single instance, tray, real hotkeys |
| Packaging | Conditional | Clean-clone zip, version consistency, signing |

### 7.3 Weak or unreliable tests (examples)

- Real-log test prints an area but never asserts; it also reads the user’s actual `Client.txt`.
- Profile-switch setup is skipped when no profile exists.
- `site/version.json` and packaged-zip checks are conditional; missing files pass.
- Clipboard checks often swallow `COMException`; tour Finish is never exercised (only Skip).
- Price-card compact render/assertions are skipped if the card never opens.
- Several sleeps (`Thread.Sleep(25/40/50)`) are used as async synchronization; the chime regression can pass without exercising the chime.
- Phase3 depends entirely on live public data, with no retry/fixture; it can fail on a network change without a product regression.
- `--live` can throw on a null `Market` result while printing.
- Reflection/private-field coupling makes refactors fail at runtime.
- Temp cleanup was incomplete (Phase3 now deletes recursively; desktop guard still only checks `profile.json`).
- No test asserts `Profile.StorageFolder` is actually under temp (now added to core/desktop).
- No test sets `SaveChats=false`, `Research=false` in the UI, or corrupts a chat/inventory before opening the panel.

### 7.4 Recommended testing architecture (pragmatic)

Keep the existing harness to avoid a risky rewrite, but introduce:

1. **Named test cases and a result table.** A small `Case(name, action)` helper that catches `Exception`, prints `PASS name`/`FAIL name`, and accumulates failures. This gives filtering and a summary without a test framework.
2. **Temp-environment fixture.** One `TestEnvironment` that sets `Profile.StorageFolder`, creates `Journal`/cache/trade folders, asserts the path is under temp, and deletes recursively in `finally`.
3. **Recorded HTTP fixtures.** Extend `TradeFixture` with recorded poe.ninja categories, PoE2DB HTML, Wiki JSON, OpenRouter SSE, update manifests and guide pages. Keep one optional live contract suite.
4. **Real `Client.txt` fixtures.** Anonymized English log with CRLF/BOM, multiple clients, a truncated last line, a 4 MiB tail boundary, `I'd like`, and unknown-format lines; assert a visible “format not recognized” state.
5. **Clock seam.** `Func<DateTime>`/`TimeProvider` in session/timer/toast/history; remove wall-clock sleeps.
6. **Performance suite (`--perf`).** Parse 4 MiB log p95, 10k listings, 500 holdings, startup model load; print timings and fail on agreed budgets.
7. **Coverage measurement.** Run `dotnet-coverage`/Coverlet over the console suites in a separate Windows job; target critical modules, not a global percentage.
8. **UI state tests.** For each network panel: loading, empty, error, rate-limited, retry; assert visible text, not only `.Text`.
9. **Accessibility checks.** Assert AutomationProperties names on dynamic controls, focus entry/restore on dialogs, tab order for footer-first XAML, and contrast tokens.

### 7.5 Prioritized test backlog

| ID | Test initiative | Acceptance criteria | Priority |
|---|---|---|---|
| T-01 | Temp-environment + real-profile guard (incl. `.bak`/`.corrupt`) | Core/desktop fail if storage is not under temp; no real profile/inventory mutation | P1 |
| T-02 | `Client.txt` fixture matrix | CRLF/BOM, 4 MiB boundary, multi-client, `I'd like`, malformed line; expected parses | P1 |
| T-03 | Offline trade estimate/link suite | Parse, Link round-trip, ListingPrices caps, <3 samples, missing rates, even quantiles | P1 |
| T-04 | Offline stash valuation/snapshot suite | Unit conversion, manual values, empty/missing prices, save failure | P1 |
| T-05 | Recorded poe.ninja/PoE2DB/Wiki fixtures | New categories, primary unit, bad body, 429/5xx, cache TTL | P1 |
| T-06 | Price-card state matrix | Compact basis, filters, error/retry, no listings, hazard, scroll/max height | P1 |
| T-07 | UI privacy toggles | `SaveChats=false`, `Research=false`, log toggles off; no save/reference/whisper/timer behavior; labels explain | P1 |
| T-08 | Navigation/focus/keyboard suite | Rail round-trip, dialog focus trap/restore, composer focus, tab order | P2 |
| T-09 | Corrupt journal/inventory recovery | Notice shown, data preserved, no silent loss | P2 |
| T-10 | Perf budget | Log parse p95, startup, holdings render; fail on regression | P2 |
| T-11 | Packaging/version consistency | Clean clone, csproj vs site manifest vs zip; signed/shortcut checks | P2 |
| T-12 | Accessibility assertions | Names/roles/contrast/hit targets | P2 |

---

## 8. Prioritized backlog

Effort is one senior developer familiar with the codebase, in working days; “S” ≤ 2, “M” 3–5, “L” 6–10.

### P1 — High

| ID | Task | Problem solved | Implementation | Outcome | Effort | Depends on | Acceptance / tests |
|---|---|---|---|---|---|---|---|
| P1-01 | Price confidence + variant caveat | Median hides uncertainty; uniques ignore rolls | Add sample/coverage/age badges; show “rolls not filtered” and cheapest-roll warning; add variant filter when safe | Trustworthy asks | 2–3 | Trade API | Card shows confidence; tests for 0/1/2/mixed listings |
| P1-02 | Data provenance | Bundled tables have no date/source | Add `patch/source/updated` fields to JSON + loader metadata; show a “Data: 1.0 · updated …” line and stale warning | Users can judge freshness | 1–2 | Data files | Every dataset has metadata; test asserts presence |
| P1-03 | Opt-in session ledger | Restart loses maps/sales/recap | Persist per-league session under Inventory with a privacy toggle; cap size; show “last session” | Continuity | 3 | Inventory | Restart test; privacy toggle test |
| P1-04 | First-run log detection + diagnostics | Steam/Epic/custom installs need manual work | Scan Steam libraryfolders.vdf, Epic manifests, common paths; add a “Why is my log missing?” panel + Browse | Faster onboarding | 2 | Context | Fixture paths; no private paths in UI logs |
| P1-05 | Campaign next objective | “What do I do now?” | Show next unchecked permanent step, current-zone step, act auto-follow; optional compact route | Better progression | 1–2 | Campaign data | Auto-act test; next-step assertions |
| P1-06 | `.build`/PoB import v2 | Official build planner exists; import is shallow | Parse documented `.build` JSON (passives/skills/inventory) + existing PoB XML; preview before apply | Build continuity | 3–4 | Build UI | Schema fixtures; invalid input leaves notes unchanged |
| P1-07 | Trade workflow polish | Primary action buried; stale results; unique saved search | Sticky CTA, stale badge, clear old results, restore unique name/base/rarity; offline tests | Faster, safer trades | 2–3 | Workbench | UI test for league switch; saved unique test |
| P1-08 | Test foundation | Silent skips/fragility | Named cases, temp fixture, recorded HTTP, log fixtures, `--perf` skeleton, storage assertions | Reliable suite | 3–4 | None | All new checks run on clean clone; no real-data mutation |
| P1-09 | Privacy-toggle honesty | Labels understate log coupling | Gate labels + warning; separate “local session features” from AI context if feasible | Informed consent | 1 | Settings | UI test; README update |
| P1-10 | Price/reference resilience | Stats/static outage blocks all checks | Fetch stats only when explicit mods exist; base/name-only fallback; cache validation/size caps | Price tool stays useful | 2–3 | Market/Knowledge | Offline failure tests |

### P2 — Medium

| ID | Task | Problem | Implementation | Outcome | Effort |
|---|---|---|---|---|---|
| P2-01 | Notice severity/dismiss/live region | Success looks like an error | `Notice` severity model, icons, dismiss, auto-clear info/success, `LiveSetting` | Clear feedback | 1–2 |
| P2-02 | Accessibility pass | Contrast/focus/names/targets | Lighten Faint, focus composer/list, names for dynamic controls, 24 px targets, heading levels | Inclusive UI | 2–3 |
| P2-03 | Stash search/sort/tabular/export | Unbounded list | Virtualized list, search/sort, right-aligned values, CSV/JSON export | Usable stash | 3 |
| P2-04 | Trade listing actions/watchlist | Read-only asks | Copy whisper/open listing, on-demand watchlist refresh, no background polling | Actionable market | 3 |
| P2-05 | Boss readiness/death recap | No “why did I die” help | Zone-triggered readiness card + death count from log + local hints | Better endgame | 3 |
| P2-06 | Loot filter generation | Regex only | Generate `.filter` from build goals; preview/save; document file location | Mapping QoL | 4–5 |
| P2-07 | Stash import/export | No API, manual only | CSV/JSON import with preview; export snapshots | Data portability | 2 |
| P2-08 | Diagnostics panel | Crash log exists but no UI | Version/log/storage/data dates/last error, copy diagnostics, open folder | Supportability | 1–2 |
| P2-09 | DPI/placement/hit targets | Mixed-DPI bugs | Per-window DPI, clamp to target monitor, larger critical targets | Reliable overlay | 2–3 |
| P2-10 | Log performance | UI-thread 4 MiB parse | Incremental tail reader + background parse + persisted session | Smooth play | 3 |
| P2-11 | Update/release trust | SmartScreen/stale versions | Signed build if feasible, checksum/auto-update design, version consistency test | Safer distribution | 3–5 |

### P3 — Low / later

| ID | Task | Why deferred |
|---|---|---|
| P3-01 | Passive tree/DPS/defence planner | Very large; better integrated with PoB/Solved Exile than reimplemented |
| P3-02 | Crafting odds/simulator | Data-source and modeling risk; Craft of Exile is the reference |
| P3-03 | Localization | High effort; English item names in 1.0 reduce urgency |
| P3-04 | Light/high-contrast theme | Accessibility value, but not product-critical this month |
| P3-05 | Mobile/site parity | Site tools are separate; desktop overlay is the product |
| P3-06 | Portal-time refinement | Metric nuance; current documented behavior is acceptable |
| P3-07 | ML price estimates | Requires a data pipeline and training set; not realistic in 30 days |

---

## 9. Four-week roadmap

Capacity assumption: one senior developer, five working days per week, ~20% buffer for playtesting and surprises. The audit/fixes above consumed part of Week 1; the schedule below starts from the current working tree.

### Week 1 — Stabilization, trust baseline, test foundation

**Objectives:** make the baseline measurable and trustworthy; finish the small defects found in the audit; establish test fixtures.

| Task | ID | Effort | Dependencies | Deliverable | Acceptance | Tests |
|---|---|---|---|---|---|---|
| Land the audit fixes already implemented | — | done | — | Working tree changes | Build/core/desktop/phase3 pass | Existing + new |
| Named test cases + temp environment + storage guard | P1-08/T-01 | 1.5d | — | `tests` helpers, cleanup | No real profile/inventory mutation; failures name the case | All suites |
| Client.txt fixture matrix | T-02 | 1d | — | Fixture files + checks | CRLF/BOM, 4 MiB, multi-client, `I'd like`, unknown format | Core |
| Data provenance metadata | P1-02 | 1d | Data files | JSON fields + visible badge | Every dataset has patch/source/date | Core |
| First-run log detection/diagnostics | P1-04 | 1.5d | Context | Path resolver + diagnostics UI | Finds Steam/Epic/custom; clear missing-log help | Desktop |
| Price confidence/variant caveat | P1-01 | 1d | Trade | Card badges/warnings | Thin market and unique-roll warnings visible | Core/desktop |

**Deliverables:** a reliable baseline report, data badge, log diagnostics, confidence card, named tests.
**User impact:** fewer “why is this number?” and “why is nothing loading?” moments.

### Week 2 — Core improvements and continuity

**Objectives:** close the major workflow gaps and make sessions/builds survive.

| Task | ID | Effort | Dependencies | Deliverable | Acceptance | Tests |
|---|---|---|---|---|---|---|
| Opt-in session ledger | P1-03 | 2d | Inventory | Persisted session summary + history | Restart restores maps/sales; toggle off deletes/ignores | Core/desktop |
| Campaign next objective + auto-act polish | P1-05 | 1d | Campaign | Next-step card, current-zone highlight | Correct act from log; next permanent reward | Desktop |
| `.build`/PoB import v2 | P1-06 | 2d | Build UI | File picker + preview + apply | Invalid input leaves notes unchanged; schema fixture passes | Core/desktop |
| Privacy-toggle honesty | P1-09 | 1d | Settings | Labels/warning/README | User can tell what stops when log reading stops | Desktop |
| Price/reference resilience | P1-10 | 1.5d | Market/Knowledge | Base-only fallback, cache validation/size cap | Price check still works if stats/static fail | Core |
| Notice severity + chat error recovery | P2-01 | 1d | — | Severity model, retry/keep partial | Success is not red; retry restores the question | Desktop |

**Deliverables:** v1.0.2 candidate; persisted session; build import; clearer privacy.
**User impact:** continuity across restarts and faster recovery from failures.

### Week 3 — Differentiation and UX

**Objectives:** make Ember’s unique combination visible and pleasant; close accessibility and layout gaps.

| Task | ID | Effort | Dependencies | Deliverable | Acceptance | Tests |
|---|---|---|---|---|---|---|
| Upgrade verdict v2 | — | 2d | Compare/tracker | Requirements, all-ele, unique caveat, next goals | Correct cap/req reasons; no false “upgrade” on wrong slot | Core/desktop |
| Stash search/sort/export | P2-03 | 2d | Stash | Virtualized list, search, CSV/JSON | 500 holdings usable; values right-aligned | Desktop |
| Accessibility pass | P2-02 | 2d | Theme | Contrast/focus/names/targets | AA for meaningful text; dialogs focus-trapped | UI assertions |
| Notice/price-card compact fixes | P2-01/O-12 | 1d | Theme | Basis kept, filters hidden correctly, retry/scroll | 360 render passes | Desktop |
| Boss readiness v1 | P2-05 | 1.5d | Atlas/log | Zone card + death count | Known boss areas show a card; no false positives | Core/desktop |
| DPI/placement | P2-09 | 1d | WindowTools | Per-window DPI | Mixed-DPI card/toast/timer placement | Manual + test |

**Deliverables:** accessible, differentiated v1.1.0 candidate; better stash and compare.
**User impact:** Ember feels like one coherent product, not a collection of tools.

### Week 4 — Quality, performance, release readiness

**Objectives:** harden, measure, document, and ship.

| Task | ID | Effort | Dependencies | Deliverable | Acceptance | Tests |
|---|---|---|---|---|---|---|
| Log parse performance | P2-10 | 2d | GameLog | Incremental/background parse | p95 < 50 ms for 4 MiB; no UI stall | `--perf` |
| Crash/diagnostics polish | P2-08 | 1d | Diagnostics | Diagnostics panel + copy | Version/log/data dates visible | Desktop |
| Full regression + renders | — | 1.5d | All | 360/440 renders, error/empty/loading states | All suites pass; renders reviewed | All |
| Docs/README/privacy/roadmap | — | 1d | All | Updated manual + release notes | Every new feature/network path documented | Review |
| Release/package/version consistency | — | 1d | Build | v1.1.0 package + manifest | Clean clone packages; version matches | Packaging test |
| Next-month plan | — | 0.5d | All | Week 5–8 backlog | Priorities and deferred list agreed | Review |

**Deliverables:** release candidate, documented support path, measured performance, next plan.
**User impact:** a stable, supportable release friends can install without surprises.

**Release gates:** no open P0; all P1 acceptance criteria met or explicitly deferred; free suites pass; 360/440 renders reviewed; README privacy accurate; package and manifest versions match.

---

## 10. Dependencies and implementation risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| poe.ninja/trade API/HTML changes | High over a league | Price/data features break | Recorded fixtures, schema-tolerant parsing, visible errors, category fallbacks |
| PoE 2 patch changes item/mod text | High at patches | Wrong tiers/filters | Data provenance, patch banner, regression fixtures, “verify in game” copy |
| GGG policy changes | Low–medium | Feature removal | Stay read-only, no automation, document data use, keep an audit trail |
| Unsigned exe/SmartScreen | High | Friends cannot install | Signing/checksum/update plan; document SmartScreen in README |
| WPF test harness fragility | High | False PASS/FAIL | Named cases, temp fixture, clock seam, recorded fixtures |
| Feature creep (tree/DPS/crafting) | High | Missed 30-day goals | Defer to PoB/Craft of Exile integration; focus on overlay strengths |
| Data migration/corrupt files | Medium | Lost settings | `.bak`/corrupt copies; profile bundle versioning; explicit recovery UI |
| Rate-limit abuse | Medium | Temporary lockout | Existing budget/headroom; no background polling; watchlist on demand |
| Maintainer capacity | Medium | Slipped Week 3/4 | Cut P2/P3, keep P1 gates; ship a smaller v1.1.0 |
| Accessibility regressions | Medium | Usability | Token contrast tests, focus tests, review renders |

---

## 11. Success metrics and acceptance criteria

### Baselines (measured this audit)

| Metric | Baseline |
|---|---|
| Build warnings/errors | 0 / 0 |
| Core suite | PASS (~243 top-level assertions) |
| Desktop suite | PASS (~164 top-level assertions) |
| Phase3 live suite | PASS (34 live checks) |
| Renders | 60+ current PNGs in `obj/` |
| Embedded data | 6 acts/32 steps, 18 Atlas entries, 50 anoints, 183 runes, 30 omens, 466 models |
| Known P0 | 0 confirmed |
| P1 defects fixed this session | 6+ (price direction, cache, profile, inventory, navigation, session/recap) |
| Test coverage metric | None |
| Performance baseline | Not measured (add in Week 1) |

### Targets

| Area | Metric | Target | Measurement |
|---|---|---|---|
| Critical bugs | Open P0 | 0 at every release | Backlog |
| Reliability | Unhandled UI exceptions per 2 h session | 0; all logged | Crash log |
| Reliability | Corrupt settings/inventory recovery | 100% recover or preserve | Recovery tests |
| Tests | Critical workflows with a named offline check | 100% of P1 workflows | Test matrix |
| Tests | Suite pass reliability | 10/10 consecutive free-suite runs on a clean machine | CI/local log |
| Performance | 4 MiB log parse p95 | ≤ 50 ms, off UI thread | `--perf` |
| Performance | Cold start to interactive | ≤ 1.5 s on the dev machine (measure first) | `--perf` |
| UX | 360/440 render review | Every panel, empty/loading/error/rate-limited | Render checklist |
| UX | Meaningful text contrast | ≥ 4.5:1 (AA) | Token audit |
| UX | Keyboard path | Every panel/action reachable; dialogs trap/restore focus | UI assertions |
| Data | Datasets with patch/source/date | 100% | Metadata test |
| Data | Price-query direction cases | Covered for positive/negative/downside | Core tests |
| Workflow | Price check to card | 1 hotkey | Manual |
| Workflow | Session recap | 1 click | Manual/test |
| Workflow | Upgrade verdict | 0 extra clicks after Compare | Manual/test |

**Acceptance for the month:** all Week 4 release gates, no open P0, P1s met or explicitly deferred with a reason, README/privacy accurate, and the next-month plan written.

---

## 12. Deferred features and next-month recommendations

Deliberately deferred:

- **Full passive tree/DPS/defence planner.** This is a different product and a large ongoing data/calculation commitment. Integrate PoB/Solved Exile links or `.build` import rather than reimplementing a simulator.
- **Crafting odds/simulator.** Craft of Exile is the reference; Ember should provide targeted “what can roll / what to stop on” advice and link out, not claim exact odds without a trustworthy weights pipeline.
- **ML price estimates.** Requires sales data and training; Ember’s transparent live-listing approach is the right identity.
- **Service board/accounts/cloud sync.** Contradicts local-first positioning and adds moderation/security burden.
- **Full localization.** High effort; revisit after the UI stabilizes and if 1.0’s English item names prove insufficient.
- **Mobile app.** The site already covers browser tools; a native mobile overlay is not the product.
- **Background price alerts/polling.** Respect rate limits and the “fetch on demand” principle; use an explicit watchlist refresh.
- **Auto-update installer/signing.** Valuable but a release-engineering project; plan after v1.1.0.

Next-month candidates (Week 5–8): official `.build` round-trip/share, boss readiness v2, loot filter generation, stash export/import, watchlist, diagnostics panel, accessibility/high-contrast, signed release, and a first-class data generation/update pipeline.

---

## 13. Execution log (this audit)

### Files changed

- `Gear.cs`, `Market.cs`: downside-aware trade filters; self-healing reference cache.
- `Companion.cs`: profile backup/recovery; `Preferences.UpdateOnStartup`.
- `Economy.cs`: inventory backup/recovery; new poe.ninja categories; stash manual-value merge.
- `Knowledge.cs`: new exchange categories/routing.
- `GameLog.cs`: `I'd like` whisper parsing.
- `Profiles.cs`: inspector render guard; session card; recap identity/enable; clipboard feedback.
- `ItemTools.cs`: upgrade verdict card; modifier status visibility.
- `Shell.cs`: rail navigation through `Go`; composer focus; reset shortcuts.
- `Overlay.cs`: Settings navigation, crash-safe game-context update, startup update check.
- `Desktop.cs`: update-check refactor/startup check.
- `WindowTools.cs`: hotkey preference validation; reset-shortcuts action.
- `Workbench.cs`: league-change clearing; regex over-limit copy block; inventory notice; stash merge.
- `PriceCheck.cs`, `Views/PriceCardView.xaml`: compact basis retained, filters collapsed correctly.
- `Chat.cs`: truthful New Chat message.
- `App.xaml.cs`: global exception logging.
- New: `Session.cs`, `Upgrade.cs`, `Diagnostics.cs`, `SessionLedger.cs`, `docs/session-continuity.md`, `docs/build-import-research.md`, `docs/signing-and-updates.md`.
- Views: `ContextView.xaml` (session card), `WorkbenchView.xaml` (verdict card), `SettingsView.xaml` (reset/startup check), `ChatView.xaml` (scroll/focus), `Views/Accessors.g.cs` regenerated.
- Tests: `tests/Program.cs`, `tests/DesktopCheck.cs`, `tests/Phase3.cs`, `tests/TradeFixture.cs`.
- Docs: `README.md`, `docs/ROADMAP.md`, this plan.

### Verification

- `dotnet build Ember.csproj`: 0 warnings, 0 errors.
- Core suite: `PASS`.
- Desktop suite: `Desktop PASS`.
- Phase3: all live checks pass, including `modifier status visible`.
- Renders refreshed: `obj/context.png`, `obj/context-compact.png`, `obj/compare-quality20.png`, `obj/compare-quality20-compact.png`, `obj/settings*.png`, etc.
- New regression coverage: price direction, cache repair, profile/inventory recovery, diagnostics, verdict, session recap, navigation, focus, modifier status, whisper contraction, stash merge, regex limit, storage isolation, session ledger persistence/dedupe/trade statuses/progression snapshots/recovery, and session history UI.

### Outstanding / not done in this pass

- Session continuity is implemented in this pass (ledger, session history, trade statuses, campaign next, Atlas milestones, recovery); see `docs/session-continuity.md`.
- Trade listing confidence/variant filter, `.build` import (next batch), stash search/export, accessibility pass, DPI pass, performance suite, recorded HTTP fixtures, packaging/signing.
- Live contract fixtures for the new poe.ninja categories and the full trade stat groups.
- README/privacy wording for item/area names leaving to PoE2DB/Wiki and the local crash log/inventory backup (partially updated; review before release).
- A release version bump/commit. Per `AGENTS.md`, milestone work is shown and signed off before one commit per milestone; this audit leaves the working tree uncommitted.

---

## Appendix — research notes

- PoE Overlay II feature pages and changelog 1.72.0/1.71.0/1.70.0/1.61.0/1.57.0/1.38.0 (accessed 2026-12-13).
- PoE2.dev homepage and GitHub README (accessed 2026-12-13); ladder page labels its data “Early Access (Feb 2025)”.
- Vaal Tools navigation/crafting/skills pages, 1.0 release cards (accessed 2026-12-13).
- Solved Exile app/updates/about and press coverage of the 1.0 PTR (accessed 2026-12-13).
- Craft of Exile PoE 2 landing/beta notes (accessed 2026-12-13).
- PoE2DB home and Tools index (accessed 2026-12-13); Version_1.0.0.
- Exiled Exchange 2 README, Sidekick, ExileCompass, Exile Advisor README (accessed 2026-12-13).
- r/PathOfExile2 price-checker threads and GGG third-party policy summaries (accessed 2026-12-13); policy details should be re-read at release.
- Ember `README.md`, `AGENTS.md`, `CLAUDE.md`, `GEMINI.md`, `DESIGN.md`, `PRODUCT.md`, `docs/ROADMAP.md` for project rules and intended behavior.

**Uncertainty statement:** competitor UI behavior not exercised in-app is an assumption based on public documentation; data counts and vendor claims are dated snapshots. Ember behavior statements are code-backed unless marked as a render/layout inference.
