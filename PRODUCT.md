# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows

Native Windows desktop overlay (WPF, .NET 10). It is not a web app, and there is no browser surface.

## Users

The developer and a few friends who play Path of Exile 2 on Windows. They use Ember both ways, about equally:
- quick glances mid-map, where the overlay must not cover the action;
- longer sessions in town or the hideout for trading, crafting, gear comparison and build planning.

## Product Purpose

Ember is a PoE 2 companion overlay that sits on top of the game. It brings together:
- item tools: compare, craft checks, trade search, price estimates, stash value;
- game context from the client log: character, level, area, act;
- an AI helper that runs only when asked, with a chat window for deeper questions.

Success: a player gets an answer about an item, a price or their build without alt-tabbing, and a glance during play costs no more than a second.

## Positioning

A full overlay toolset in the vein of established PoE overlays, plus an AI helper that knows the player's logged character, saved build, attached items and live wiki/PoE2DB/poe.ninja excerpts. The AI helper is bring-your-own-key: the user supplies an OpenRouter key and picks the model. Every non-AI tool works without a key.

## Operating Context

- Runs topmost over PoE 2 in windowed or borderless mode. It can be made click-through, hidden to the tray or shown as a floating button.
- Driven by Alt+letter hotkeys:
  - toggle the overlay;
  - attach a screenshot;
  - copy the hovered item with Ctrl+Alt+C and analyze it;
  - toggle click-through.
- Reads `logs/Client.txt` every four seconds.
- Over-game opacity is adjustable, and there is a compact layout option.

## Capabilities and Constraints

- Panels:
  - chat with streamed Markdown answers and numbered references;
  - chat history;
  - item workbench (Compare, Craft, Trade, Stash);
  - game context inspector;
  - character build editor;
  - settings.
- Shipped additions:
  - hotkey price check with a cursor card;
  - currency rates with trends;
  - campaign guide;
  - saved searches;
  - waystone warnings;
  - unique roll grading;
  - price history;
  - session recap and local upgrade verdict.
- Never acts in the game: it equips, moves and spends nothing, and reads no credentials or cookies. AI requests are sent only by an explicit user action. Screenshots are never written to history.
- Must stay light on CPU and RAM. Fetch on demand and cache.
- Terminology follows PoE 2 usage: Exile, league, item class, affix tier, Divine/Exalted Orb, waystone, Client.txt.

## Brand Commitments

None binding. The name Ember and the current visuals (gold diamond mark, ember/fire motifs, Barlow headings) may all change.

## Evidence on Hand

- `README.md` (the user manual)
- old screenshots under `obj/*.png` (untracked working material)
- `Ember.ico`

There are no testimonials, user counts or press, and future work must not invent any.

## Product Principles

1. A glance during play is the main use case. Anything shown over combat must read in under a second and cover as little as possible.
2. Tools first, AI on demand. Core tools never depend on a key or a model.
3. Show what is shared. The user can always see what goes to the AI and to outside sites.
4. Light footprint. No background work beyond the log read.

## Accessibility & Inclusion

- Readable at a glance over busy game art: high contrast and generous text size for key figures.
- Full keyboard use: every panel and action is reachable and operable without a mouse, with visible focus.
