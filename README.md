# Ember · Path of Exile 2 desktop companion

Open [Ember.exe](dist/Ember.exe) on Windows with the .NET 10 Desktop Runtime. Keep the files in dist together. Use windowed or borderless mode. Drag the header or the **E** mark to move the panel and resize from its edges.

The icon rail on the left switches panels: Chat, Item workbench, Stash value, Chat history, Game context, My build and Settings. **Ctrl+1** to **Ctrl+7** select them from the keyboard, and **Tab** moves between controls. The two icons at the foot of the rail minimize Ember or send it to the Windows tray. Left-click the tray icon to restore, or right-click and select **Exit Ember** to quit.

## Quick start

1. Open **Settings** (gear icon) and save an [OpenRouter key](https://openrouter.ai/keys). The dropdown shows free and paid models, with a **Vision only** filter. The bundled catalog works offline and refreshes from OpenRouter without sending a key. The default [free router](https://openrouter.ai/openrouter/free) can select different providers.
2. Open **My build** (person icon). Auto follows the latest English level-up entry. Pin a detected character or enter a name and select **Add character**. Enter skills, equipment, passives and goals manually. Save applies all edited profiles. Selecting a different character clears current chat and attachments. Saved chats remain accessible under their original profile.
3. Use **Game context** (pin icon) to review the last logged class, level, location, inferred campaign act, session counts and six recent areas. Preview shows base messages, including the system prompt, recent exchanges and draft. Live references are added on send. The screenshot thumbnail identifies an image that will be sent once.
4. **Enter** sends and **Shift+Enter** adds a line break. Stop cancels and restores your question. Open **Settings** to adjust tone and reply length. Answers stream, then render as Markdown. Right-click an answer to copy it. Select numbered references to open the retrieved pages.
5. **+** in the header starts a new conversation. Use **Chat history** (clock icon) to search previous questions and answers for the active character, resume a conversation or delete it. History totals reflect the matching saved conversations. Per-answer tokens and cost in USD come from OpenRouter when available. Approximate values use the model catalog and text length. Missing image costs are marked unavailable. Failed, cancelled and unsaved requests can still count toward provider billing.

## Overlay controls

| Default | Action |
| --- | --- |
| Alt+Q | Show or hide the overlay. Drag the floating button to move it. Click it to restore the panel. |
| Alt+P | Toggle click-through. Opening the panel from the tray also restores mouse input. |
| Alt+S | With the game focused, attach a screenshot of the game client. |
| Alt+D | With an item under the cursor in the focused game, copy it with Ctrl+Alt+C and open local analysis. |
| Escape | Return from the current panel or minimize chat. |

Change shortcut letters, compact layout (a narrower panel with secondary hints hidden), opacity and the floating button in **Settings**. Each shortcut requires a different letter. Capture and item shortcuts are registered only when a matching game window is in the foreground. Item copying replaces clipboard contents. No request to the model is sent by either shortcut.

## Item workbench

Press **Alt+D** over an item in the focused game or open the **Item workbench** (wrench icon). The hotkey copies English advanced item text once and replaces clipboard contents. To paste manually use **Ctrl+Alt+C** in PoE 2. Plain **Ctrl+C** also works, but some modifiers will be missing tier or range information.

### Compare

1. Copy the item you currently wear and choose **Paste item A** and **Save A as equipped**. Rings have a second slot. Saving a slot replaces the previous local copy. It never equips an item in game.
2. Hover a candidate and press **Alt+D**. Ember fills B from the active character’s matching saved slot. Use **Use B** to choose a different saved item, or paste B directly. Update saved slots after changing equipment. Slots use the copied English item class. This does not access private character data.
3. Differences show A minus B for matching single-value rolls and listed defenses. Listed hit DPS uses average displayed damage times attacks per second. It excludes critical strikes, reload time, skills and passive effects. A higher number is not always better.
4. The game’s advanced tier takes precedence. With reference lookup enabled, PoE2DB supplies normal affix families for supported item classes. Only unambiguous numeric matches are inferred. T1 denotes the highest normal bracket. Special bases, hybrid, quality-scaled or exceptional rolls may be unmatched.

### Craft

Inspect known affixes, possible additions at the item level and stop conditions. The suggested families depend on which sides are open. Check the game for base-specific restrictions. The AI button prepares a draft using these checks. You choose whether to send it. No game currency is spent automatically.

### Trade

- Choose the correct league. Adjust base, rarity, minimum item level, online status, currency, price ceiling and supported explicit stat minimums. Defaults use 80% of the displayed roll, rounded down. Click **Search PoE 2 trade** to open the generated query in your browser. If asked to sign in, reopen the search after signing in. No credentials or session cookies are read by the app.
- For rares, paste at least three comparable asking prices such as **5 ex, 8 ex, 12 ex** or paste complete English item blocks with **~price** or **~b/o** notes. Full blocks are checked against base, rarity, level, stat thresholds and price cap locally. Plain prices must already be comparable. Use a single league. Mixed units use current poe.ninja rates. The estimate shows the median, middle 50%, sample count and time. It represents listing asks, not completed sales. Small samples are flagged.
- Use **Check price on poe.ninja** for supported unique and currency listings. Check exact variants and rolls before trading.

### Stash

The [official stash API](https://www.pathofexile.com/developer/docs/reference) is restricted to PoE 1. This tracker uses copies, imports and optional screenshot review. It never moves items. Select the league in Trade. Stash data belongs to that league across profiles.

- Add the copied item with its stack quantity. Optionally enter a fixed per-item value in Divine Orbs. An existing rare estimate is converted to a fixed value when added. Replace a fixed entry to update the estimate.
- Expand **Import currency stacks** and enter lines such as **12 Exalted Orb** or **3 Divine Orb**. Adding stacks is cumulative. Use +, − or × to correct quantities.
- **Reprice and save snapshot** refreshes supported currencies and unique items using the market cache. The most listed matching uncorrupted unique variant is used as an approximation. Unmatched lines are excluded and counted. The latest value, change since the preceding snapshot and 30 recent snapshots are shown. Hover a snapshot to see its original quantities.
- For screenshot import, attach an image first. In Trade or Stash, use the explicit **Send screenshot to AI** button. This sends the image to the chosen vision provider and may cost credits. Check the suggested rows before calculating or adding them. If the model cannot identify icons, use text input. The image is detached on success.
- Local gear, stash snapshots and recorded price bands are stored as JSON under %LOCALAPPDATA%\\EmberPoE2\\Inventory. Saved gear used as B is included with attached items in subsequent questions, even if the separate build notes are disabled. Detach the item before sending if needed.

## Screenshots and references

- **Attach item** attaches a copied item. Click its label to detach both items. The Context panel lists attachments.
- **Screenshot** (under the chat box or in the workbench) accepts PNG, JPEG and BMP. Use this when Windows capture cannot read a rendered frame. Hover the attachment for a preview. Remove private information before sending. Images are converted to JPEG, limited to 1920 pixels on the longer side, and detached after a successful answer.
- Automatic reference lookup matches known game terms locally and fetches relevant [PoE 2 Wiki](https://www.poe2wiki.net/), [PoE2DB](https://poe2db.tw/us/) and market data. It selects excerpts from the patch version linked on PoE2DB. Coverage depends on indexing, site availability and matching terms. New hotfixes can lag. Check the dates and linked sources for important decisions. References are cached in memory for up to 30 minutes and market data for up to five minutes.

## Privacy

Settings control sharing of class, level, location and lookup terms. My build controls build sharing. The app checks the last 4 MiB of logs/Client.txt every four seconds. Turn off both log fields to stop reading it. Session counts use area loads and level-ups for the last recorded client process. Visits span characters and do not establish quest completion. The last known character may be stale after switching before a level-up.

During lookup, reference sites receive requests for matched game pages, topics and league data. Explicit price checks work independently of automatic lookup. OpenRouter and its selected provider receive your submitted question, up to six previous exchanges, enabled context, reference excerpts, attached items and any selected screenshot. Existing answers can mention earlier context. Use + to clear it. The app does not automatically include the local profile name.

The key and saved conversation files are encrypted for your Windows account. Settings and build notes are plain JSON under %LOCALAPPDATA%\EmberPoE2. Clear the key and save to remove it. Turning off history stops saving new replies. Existing saved files remain until deleted. Raw screenshot files are never written to chat history. Answers may describe their contents.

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


- UI layout: `MainWindow.xaml` is the shell (rail, header, notice). Each panel is a UserControl in `Views/`. Colors, fonts, icons and densities live in `Theme/Palette.cs`, and styles in `Theme/Theme.xaml`. After adding or renaming named controls in a view, run `python tools/accessors.py`. The Barlow fonts in `Fonts/` are under the SIL Open Font License (`Fonts/OFL.txt`).
