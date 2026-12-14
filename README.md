# Ember · Path of Exile 2 desktop companion

Homepage & browser tools: https://ember.ritzcar.dev

Open [Ember.exe](dist/Ember.exe) on Windows with the [.NET 10 Desktop Runtime (Windows x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Keep the files in `dist` (or extracted from `Ember-win-x64.zip`) together. Use windowed or borderless mode. Drag the header or the Ember emblem at the top of the rail to move the panel and resize from its edges; Ember remembers your window position and size across restarts (clamped safely to connected displays).

### Portable friend-ready installation (`Ember-win-x64.zip`)

1. Install the [.NET 10 Desktop Runtime (Windows x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if not already installed.
2. Extract all files from `Ember-win-x64.zip` together into any folder (for example `C:\Games\Ember`).
3. Run `Ember.exe`, or double-click `Create-Desktop-Shortcut.cmd` (or run `Create-Shortcut.ps1 -StartMenu` in PowerShell for a Start Menu shortcut). See `QUICKSTART.txt` inside the archive for hotkeys and privacy notes.

The icon rail on the left switches panels: Chat, Item workbench, Stash value, Chat history, Game context, My build and Settings. **Ctrl+1** to **Ctrl+7** select them from the keyboard, and **Tab** moves between controls. Click the **?** icon at the foot of the rail anytime to view your active keyboard shortcuts. The minimize icon at the foot hides Ember to the taskbar or Windows tray. Left-click the tray icon to restore, or right-click and select **Exit Ember** to quit.

## Quick start

1. Open **Settings** (gear icon) and save an [OpenRouter key](https://openrouter.ai/keys). Pick a model from the list:
   - Type in **Search models** to filter by name or id. Press Down to move into the list.
   - Click the star on a model to keep it at the top. Stars are saved with **Save settings**.
   - Free models come first, then paid ones. Within each group, models are ordered by recent token use on [OpenRouter's rankings](https://openrouter.ai/rankings), shown as #1, #2 and so on. OpenRouter publishes only its top models there, so unranked models follow, newest first. The [free router](https://openrouter.ai/openrouter/free), the default, which picks a free provider for you, stays first among free models.
   - Each row shows the price per million input tokens and whether the model accepts images. **Vision only** hides the rest.
   - The bundled catalog works offline. It refreshes from OpenRouter, rankings included, without sending a key.
2. On first launch, Ember opens a 4-step **Guided tour** to help you verify `Client.txt`, link your character, paste a Mobalytics/Maxroll build guide link, and review shortcuts (replay anytime from the **?** icon at the bottom of the rail). Open **My build** (person icon, `Ctrl+6`) anytime to edit skills, equipment, passives, goals, or your **Build guide link** (with **Fetch info** to pull public guide metadata on demand and **Open** to view in your browser). Expand **Import build snippet or export** to paste Mobalytics/Maxroll text, copied PoE 2 items, or a PoB-style export code and populate fields automatically. Each character profile also includes a **Resistances & Spirit tracker** (flagging uncapped elemental/chaos resistances below 75% or over-budget Spirit) and a persistent **Upgrade checklist**. Auto follows the latest English level-up entry. Pin a detected character or enter a name and select **Add character**. Save applies all edited profiles. Selecting a different character clears current chat and attachments. Saved chats remain accessible under **History**.
3. Use **Game context** (pin icon) to review the live connection indicator (green connected, orange waiting, red log error), logged class, level, location, inferred campaign act, offline **Campaign guide** (verified PoE 2 1.0 Acts 1–6 permanent rewards checklist totaling +24 passive points and +100 Spirit), offline **Endgame & Atlas reference** (Pinnacle bosses including Vessel of Kulemak, Conquerors of Wraeclast warlords & Bloodvials, and Atlas mechanics, plus automatic zone-entry boss/trial tip cards when `Client.txt` logs you entering a Pinnacle arena or Trial), read-only **Trade whispers** log (with one-click **Invite** (`/invite <player>`), **1m**, and **TY** clipboard reply buttons plus **Mark sold** session earnings tracking in `ex/hr`), and session/map pace history (maps completed, average clear time, `maps/hr` clear pace, recent **Map run log** rows with zone, area level, and duration, and a **Reset session** button to start a fresh pace window for `maps/hr`, `ex/hr`, and the mini-timer without modifying `Client.txt`). When a new incoming `@From` trade whisper arrives in `Client.txt`, Ember can show a non-activating corner toast with the item, price, and one-click clipboard copy buttons for `/invite <player>`, `1m`, and `TY`, and optionally play a subtle Windows notification chime (both toggleable independently in **Settings**, with customizable **1m** and **TY** reply templates reflected in button tooltips; 100% read-only—never sends input to the game). Preview shows base messages, including the system prompt, recent exchanges and draft. Live references are added on send. The screenshot thumbnail identifies an image that will be sent once.
4. **Enter** sends and **Shift+Enter** adds a line break. Stop cancels and restores your question. Open **Settings** to adjust tone and reply length. Answers stream, then render as Markdown. Right-click an answer to copy it. Select numbered references to open the retrieved pages.
5. **+** in the header starts a new conversation. Use **Chat history** (clock icon) to search previous questions and answers for the active character, or check **All characters** to browse conversations across every character (each row displays a character badge). Resume a conversation or delete it. History totals reflect the matching saved conversations. Per-answer tokens and cost in USD come from OpenRouter when available. Approximate values use the model catalog and text length. Missing image costs are marked unavailable. Failed, cancelled and unsaved requests can still count toward provider billing.

## Overlay controls

| Default | Action |
| --- | --- |
| Alt+Q | Show or hide the overlay. Drag the floating Ember orb to move it. Click it to restore the panel. |
| Alt+P | Toggle click-through. Opening the panel from the tray also restores mouse input. |
| Alt+S | With the game focused, attach a screenshot of the game client. |
| Alt+W | With an item under the cursor in the focused game, copy it and show live trade prices in a card beside the cursor. The game keeps focus. |
| Alt+D | With an item under the cursor in the focused game, copy it with Ctrl+Alt+C and open local analysis. |
| Escape | Return from the current panel or minimize chat. |

Change shortcut letters, compact layout (a narrower panel with secondary hints hidden), opacity, the floating Ember orb, the **compact always-on-top mini-timer pill** (non-activating, draggable, showing live map timer, `maps/hr`, and `ex/hr` while the main overlay is hidden—click the Ember emblem on the pill to restore the panel), and **Start Ember with Windows** (adds an optional `EmberPoE2` entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`) in **Settings**. Each shortcut requires a different letter from A to Z; duplicate letters and shortcuts that Windows could not register are highlighted directly in Settings. Capture, price and item shortcuts are registered only when a matching game window is in the foreground. Item copying replaces clipboard contents. No request to the model is sent by any shortcut.

## Price check

Hover an item in game and press **Alt+W**. Ember copies the item and searches the official PoE 2 trade site for online listings with the same base (or the same unique). It filters for each explicit modifier at 85% of its rolled value or more. When fewer than five rares match, it allows one modifier to be missing and says so. A card beside the cursor shows:

- the median of the cheapest asks, in exalted or divine depending on size (click the price figure to flip between Exalted and Divine equivalents when live league rates are available)
- a Waystone & Precursor Tablet hazard banner directly below the title whenever unmuted dangerous modifiers are detected (shown immediately even if no listings match or rate limits apply)
- the three cheapest asks, with their age
- how many listings match, and which filters were used

Mixed currencies are converted with current poe.ninja rates. Without rates, only asks in the most common currency count. Currency items, Liquid Emotions, Essences, Omens, Runes, Soul Cores, Idols, Abyssal bones, Expedition items, and Normal-rarity Splinters/Fragments show poe.ninja's exchange rate (unit price and total stack value) and 7-day trend directly without calling the trade API. Unique items copied with **Ctrl+Alt+C** also show their roll grade and 7-day poe.ninja trend when available. Waystones and Precursor Tablets flag unmuted dangerous modifiers in the cursor card's hazard banner (respecting any hazards muted for the active character in Compare). Expand **Adjust filters** on the card to toggle individual or pseudo modifiers (such as total Elemental Resistance) and **Re-check** live listings without opening the workbench. **Open in workbench** carries the listings into the Trade tab, where you can loosen or tighten the filters. **Trade site** opens the same search in your browser.

The card does not take focus. It closes when you move the cursor well away from it, after a minute, or on ×. Results are cached for three minutes, so pressing the key again on the same item sends nothing. Searches use the trade site's public endpoints anonymously and follow its published rate limits. If the site asks Ember to wait, the card says how long and nothing is sent until then. Asking prices are not sales: check a few listings before you trade.

## Item workbench

Press **Alt+D** over an item in the focused game or open the **Item workbench** (wrench icon). The hotkey copies English advanced item text once and replaces clipboard contents. To paste manually use **Ctrl+Alt+C** in PoE 2. Plain **Ctrl+C** also works, but some modifiers will be missing tier or range information.

### Compare

1. Copy the item you currently wear and choose **Paste item A** and **Save A as equipped**. Rings have a second slot. Saving a slot replaces the previous local copy. It never equips an item in game.
2. Hover a candidate and press **Alt+D**. Ember fills B from the active character’s matching saved slot. Use **Use B** to choose a different saved item, or paste B directly. Update saved slots after changing equipment. Slots use the copied English item class. This does not access private character data.
3. Differences show A minus B for matching single-value rolls and listed defenses. Listed hit DPS uses average displayed damage times attacks per second, with a **Phys DPS · Ele/Chaos DPS** sub-line directly underneath. It excludes critical strikes, reload time, skills and passive effects. A higher number is not always better.
4. **Normalize DPS / defences to 20% quality** (enabled by default when comparing gear) projects uncorrupted items below 20% quality to 20% using Path of Exile 2's multiplicative quality scaling (`1 + quality / 100`) on weapon Physical Damage (leaving Elemental/Chaos unchanged) and Armour / Evasion Rating / Energy Shield (including the weapon DPS breakdown sub-line). Uncorrupted 0%-quality weapons and armour also show a local Whetstones/Scraps reminder. Items already at 20%+ quality or Corrupted items stay unchanged. Runs 100% locally.
5. The game’s advanced tier takes precedence. With reference lookup enabled, PoE2DB supplies normal affix families for supported item classes. Only unambiguous numeric matches are inferred. T1 denotes the highest normal bracket. Special bases, hybrid, quality-scaled or exceptional rolls may be unmatched.
6. For unique items copied with **Ctrl+Alt+C**, Ember grades each variable roll locally against its displayed `(min–max)` range and shows the overall roll grade on the label. Downside modifiers (such as increased damage taken or cost) are scored with lower rolls higher.
7. For Waystones and Precursor Tablets, Ember scans modifiers locally for build-breaking and high-danger rolls (such as −maximum resistances, no regeneration, cannot leech, penetration, curses, and extra damage) and flags them on the card and beside each roll with an alert icon. Click **×** on any warning pill to mute that hazard for the active character, or **Reset muted** to restore all warnings.

### Craft

Inspect known affixes, possible additions at the item level and stop conditions. The suggested families depend on which sides are open. Check the game for base-specific restrictions. The AI button prepares a draft using these checks. You choose whether to send it. No game currency is spent automatically.

**Find a base to craft on** searches online listings for one base type at or above an item level, as Normal, Magic or either, cheapest first. It fills in from the attached item.

**Stash & vendor search filter** builds copy-pasteable Path of Exile 2 search filters (within the 250-character in-game limit) across three modes: **Waystone safety (exclude)** (including Reflect, Less recovery rate, and Reduced cooldown recovery), **Waystone juice (highlight)** (rarity, quantity, pack size, rare/magic monsters, waystone drops), or **Vendor gear (highlight)** (movement speed, life, resistances, skill levels, or Spirit), plus an optional custom filter term and saved custom regex presets (**Load**, **Copy**, and delete).

**Amulet anoints & Spirit** lets you search 50 verified PoE 2 1.0 Liquid Emotion amulet anoint recipes with live poe.ninja emotion pricing (hover for full Liquid Emotion names and per-emotion cost breakdown) and calculate remaining Spirit from your active buff costs.

**Runes & Soul Cores** provides a searchable reference of verified PoE 2 1.0 Runes (Lesser, Normal, Greater, Perfect, Ancient, and Special) and Soul Cores, filterable by type (`All`, `Rune`, `Soul Core`) or modifier text, showing exact effects for **Martial Weapons**, **Caster Weapons** (Wands & Staves), and **Armour**, and enriched on demand with cached `poe.ninja` league prices when expanded.

**Omens & Essences** provides an offline searchable reference of PoE 2 1.0 Ritual Omens (Whittling, Dextral/Sinistral Erasure, Annulment, Exaltation, Corruption, survival omens) and Essences, enriched on demand with cached `poe.ninja` league prices (converted to Exalted or Divine Orbs) when expanded.

### Trade

- Choose the correct league. Expand **Currency exchange rates** to browse and filter league rates in Exalted or Divine Orbs with 7-day trends and sparklines from poe.ninja; click any currency row to load its daily rate history. Use the **Divine ↔ Exalted split** calculator at the top of the panel (for example `2.4 div`, `240 ex`, or `2 div + 40 ex`) to convert into an exact `div + ex` trade split at live league rates with one-click **Copy**.
- Expand **Saved searches** to save the current Trade filters under a name for the active league (stored locally under `%LOCALAPPDATA%\EmberPoE2\Inventory`), then **Load**, **Run**, or delete them anytime.
- Adjust base, rarity, minimum item level, online status, currency, price ceiling and explicit or pseudo stat minimums (such as total Elemental Resistance and total Attributes). Defaults use 80% of the displayed roll, rounded down. Every explicit modifier the trade site knows can be filtered. Modifiers marked with a triangle usually drive the price on that slot (a hand-picked list per slot, brighter for top tiers). Compare shows the same marker beside each roll.
- **Check live listings** runs the search inside Ember and lists the cheapest online asks. Their median becomes the item's recorded estimate and is appended to **Price history**. **Trade site** opens the same filters in your browser. If asked to sign in there, reopen the search afterward. No credentials or session cookies are read by the app.
- For rares, paste at least three comparable asking prices such as **5 ex, 8 ex, 12 ex** or paste complete English item blocks with **~price** or **~b/o** notes. Full blocks are checked against base, rarity, level, stat thresholds and price cap locally. Plain prices must already be comparable. Use a single league. Mixed units use current poe.ninja rates. The estimate shows the median, middle 50%, sample count and time. It represents listing asks, not completed sales. Small samples are flagged.
- Use **Check price on poe.ninja** for supported unique and currency listings. **Price history** combines poe.ninja's 7-day trend with your locally recorded estimates for the attached item. Check exact variants and rolls before trading.

### Stash

The [official stash API](https://www.pathofexile.com/developer/docs/reference) is restricted to PoE 1. This tracker uses copies, imports and optional screenshot review. It never moves items. Select the league in Trade. Stash data belongs to that league across profiles.

- Add the copied item with its stack quantity. Optionally enter a fixed per-item value in Divine Orbs (`div ea`). An existing rare estimate is converted to a fixed value when added. Replace a fixed entry to update the estimate.
- Expand **Import currency stacks** and enter lines such as **12 Exalted Orb** or **3 Divine Orb**. Adding stacks is cumulative. Use +, − or × to correct quantities.
- **Reprice and save snapshot** refreshes supported currencies and unique items using the market cache. The most listed matching uncorrupted unique variant is used as an approximation. Unmatched lines are excluded and counted. The latest value, change since the preceding snapshot and 30 recent snapshots are shown. Hover a snapshot to see its original quantities.
- For screenshot import, attach an image first. In Trade or Stash, use the explicit **Send screenshot to AI** button. This sends the image to the chosen vision provider and may cost credits. Check the suggested rows before calculating or adding them. If the model cannot identify icons, use text input. The image is detached on success.
- **Quick map-loot tally** lets you paste currency/exchange lines (e.g. `14 Exalted Orb`, `2 Divine Orb`, `1 Omen of Whittling`, `3 Iron Rune`, `1 Soul Core of Tacati`, `2 Preserved Jawbone`, `1 Idol of Egrin`) or a copied PoE 2 item to calculate a live run total in Exalted and Divine Orbs without modifying your saved stash holdings or snapshots, with one-click **Copy** and **Add to stash** actions.
- Local gear, stash snapshots and recorded price bands are stored as JSON under %LOCALAPPDATA%\\EmberPoE2\\Inventory. Saved gear used as B is included with attached items in subsequent questions, even if the separate build notes are disabled. Detach the item before sending if needed.

## The helper

The helper is **Ember**, a veteran exile who keeps a fire going for anyone with a question. Ember leads with a verdict ("Keep it." "Sell it, about 3 ex."), then gives the numbers. Ember names modifiers and tiers instead of calling things "good", says plainly when it can't tell, and points you to the right tool and key when one answers better. Ember never pressures you to spend. **Tone** in Settings changes the delivery; the character stays the same.

Ember knows the app's tools and your shortcut letters. With **Share workbench results with the helper** on (Settings, on by default), each question also carries a short summary of what you produced with them:
- your latest price check or live listings (item, league, median, middle half, cheapest asks, filters, and how long ago)
- your latest crafting-base search
- the attached item's saved estimate and its price-driving modifiers
- your latest stash total

Results older than three hours are left out. Raw listings, seller names and account data are never sent. **Game context → Preview** shows exactly what goes with a question.

## Screenshots and references

- **Attach item** attaches a copied item. Click its label to detach both items. The Context panel lists attachments.
- **Screenshot** (under the chat box or in the workbench) accepts PNG, JPEG and BMP. Use this when Windows capture cannot read a rendered frame. Hover the attachment for a preview. Remove private information before sending. Images are converted to JPEG, limited to 1920 pixels on the longer side, and detached after a successful answer.
- Automatic reference lookup matches known game terms locally and fetches relevant [PoE 2 Wiki](https://www.poe2wiki.net/), [PoE2DB](https://poe2db.tw/us/) and market data. It selects excerpts from the patch version linked on PoE2DB. Coverage depends on indexing, site availability and matching terms. New hotfixes can lag. Check the dates and linked sources for important decisions. References are cached in memory for up to 30 minutes and market data for up to five minutes.

## Privacy

Settings control sharing of class, level, location and lookup terms. My build controls build sharing. The app checks the last 4 MiB of logs/Client.txt every four seconds. Turn off both log fields to stop reading it. Session counts use area loads and level-ups for the last recorded client process. Map runs and `maps/hr` count only endgame map areas (campaign zones are skipped), and portalling out and back into the same map instance continues one run instead of starting a new one; **Reset session** and the per-map run log (`MapRuns`) stay 100% local in memory. Visits span characters and do not establish quest completion. The last known character may be stale after switching before a level-up. The optional trade whisper notification chime and mini-timer pill run 100% locally from `Client.txt` (read-only) without sending any network traffic or game input; if non-exalted sales are marked sold, `ex/hr` converts them using the existing poe.ninja league exchange rates.

During lookup, reference sites receive requests for matched game pages, topics and league data. Explicit price checks work independently of automatic lookup. Clicking **Fetch info** in **My build** sends an on-demand HTTPS `GET` request (capped at 512 KB, blocking local/private network addresses) directly to the public build guide URL you entered to extract its page title, description, and section headings locally; nothing is fetched automatically without clicking **Fetch info**. Viewing currency exchange rates, using the **Divine ↔ Exalted split** calculator, flipping **Alt+W** price denominations, clicking a currency row for daily history, converting non-exalted **Mark sold** trade whispers for `ex/hr` session tracking, expanding **Omens & Essences** or **Runes & Soul Cores**, tallying items in **Quick map-loot tally**, or pressing **Alt+W** on currency, Liquid Emotions, Essences, Omens, Runes, Soul Cores, Idols, Abyssal bones, Expedition items, or Splinters/Fragments sends only the league (and category such as `Currency`, `Delirium`, `Essences`, `Breach`, `Fragments`, `Ritual`, `Expedition`, `Runes`, `SoulCores`, `Idols`, `Abyss`, or `Unique*`, or currency id) to poe.ninja on demand, cached in memory for five minutes, without sending any request to the trade site (whisper text, item names, split amounts, and player names never leave your PC). Waystone and Precursor Tablet hazard scanning and 20%-quality comparison normalization (including the weapon DPS breakdown and 0% quality reminder) run 100% locally on your PC using bundled offline rules and copied item text (no network requests). The price key on gear/uniques, **Check live listings** and **Find bases** send the league, the base type or unique name, and the modifier filters to pathofexile.com without signing in. The trade site's modifier list is cached for three days under %LOCALAPPDATA%\EmberPoE2\Cache. OpenRouter and its selected provider receive your submitted question, up to six previous exchanges, enabled context, workbench results (if shared), reference excerpts, attached items and any selected screenshot. Model rankings are read from openrouter.ai's public rankings page without a key. Clicking **Check for updates** in **Settings** sends an on-demand HTTPS `GET` request for the small public release manifest at `ember.ritzcar.dev/version.json` (falling back to GitHub Releases at `api.github.com`) to compare against your installed version. The request carries no personal data, and nothing is checked automatically in the background. Dragging the main overlay or Mini-Timer pill snaps cleanly to monitor edges within 18 px. Existing answers can mention earlier context. Use + to clear it. The app does not automatically include the local profile name.

The key and saved conversation files are encrypted for your Windows account. Settings and build notes are plain JSON under %LOCALAPPDATA%\EmberPoE2. Clear the key and save to remove it. Turning off history stops saving new replies. Existing saved files remain until deleted. Raw screenshot files are never written to chat history. Answers may describe their contents. **Export profile** in Settings saves builds, saved searches, custom regex presets, muted warnings, and campaign progress to a portable JSON file and never includes your OpenRouter API key.

## Development

Run with the Windows .NET 10 SDK.

- `dotnet run --project Ember.csproj`
- `dotnet run --project tests/Check.csproj` checks parsing, privacy, streaming and the settings UI.
- `dotnet run --project tests/Check.csproj -- --desktop` runs an isolated desktop test with synthetic game input, HTTP responses and temporary encrypted storage.
- `dotnet run --project tests/Check.csproj -- --phase3` checks the workbench UI, tier matching, market data, listings, equipment and stash snapshots against synthetic items and live public feeds.
- `dotnet run --project tests/Check.csproj -- --review` uses the selected Muse free model to read synthetic prices and stacks.
- `dotnet run --project tests/Check.csproj -- --live` checks public reference and market services.
- `dotnet run --project tests/Check.csproj -- --model` and `--desktop --live` use the saved Muse Ember 1.1 Free key for synthetic vision and desktop requests. These consume API quota.
- `dotnet publish Ember.csproj -c Release -o dist --self-contained false` builds the distributable folder.
- `powershell -ExecutionPolicy Bypass -File tools/package.ps1` publishes the framework-dependent Release build to `dist/` and packages a clean portable `Ember-win-x64.zip` (excluding `.pdb` symbols, bundling `QUICKSTART.txt`, `Create-Desktop-Shortcut.cmd`, and `Create-Shortcut.ps1`; supports `-SkipPublish`, `-Configuration`, and `-OutputZip`).


- UI layout: `MainWindow.xaml` is the shell (rail, header, notice). Each panel is a UserControl in `Views/`. Colors, fonts, icons and densities live in `Theme/Palette.cs`, and styles in `Theme/Theme.xaml`. After adding or renaming named controls in a view, run `python tools/accessors.py`. The Barlow fonts in `Fonts/` are under the SIL Open Font License (`Fonts/OFL.txt`).
- Website: static site source lives in `site/` (self-hosted Barlow fonts, Obsidian Ember assets, interactive PoE 2 Regex Builder & Amulet Anoints tools), deployed to Cloudflare Workers Static Assets at `https://ember.ritzcar.dev` (`ember-site`).

## License

Ember's source code, tests, tools, documentation, bundled data files and artwork are released under the [MIT License](LICENSE).

- The Barlow fonts in `Fonts/` keep their own [SIL Open Font License](Fonts/OFL.txt).
- NuGet dependencies (Markdig, HtmlAgilityPack) are under their own licenses.
- Ember is an unofficial fan project. It is not affiliated with or endorsed by Grinding Gear Games. Path of Exile and its game names, items and data are trademarks or property of Grinding Gear Games.
