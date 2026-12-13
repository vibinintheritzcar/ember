---
name: Ember
description: A Path of Exile 2 desktop overlay styled as a sleek Obsidian Ember HUD — dark neutral obsidian surfaces, warm burnished ember accents, and crisp progressive disclosure.
colors:
  rail: "#0B0D10"
  ground: "#0F1216"
  raised: "#161B22"
  hover: "#1E2530"
  field: "#12161C"
  seam: "#1F2630"
  edge: "#2B3442"
  text: "#F2F4F8"
  muted: "#96A0B0"
  faint: "#636E7E"
  amber: "#E88B38"
  amber-tint: "#281D13"
  gain: "#4CC38A"
  warn: "#F06A6A"
  warn-tint: "#261518"
---

# Design System: Obsidian Ember

## Overview

Ember is a sleek, dark native Windows overlay floating over Path of Exile 2. Instead of bright light cards or dense spreadsheet tables, every surface belongs to one cohesive dark obsidian-slate hierarchy (`#0B0D10` rail → `#0F1216` ground → `#161B22` elevated cards → `#1E2530` hover), accented by warm burnished **Ember** (`#E88B38`), crisp **Emerald** (`#4CC38A`) for gains/upgrades, and **Coral** (`#F06A6A` on `#261518` tint) for severe warnings.

## Key Characteristics
- **Unified dark obsidian surfaces**: zero bright/beige light blocks; elevated cards use `#161B22` with 1 px `#2B3442` borders and `10px` corner radius (`8px` on pills/controls, `6px` on inputs/buttons).
- **Custom brand artwork**: faceted obsidian-and-gold Ember emblem (`Assets/ember-emblem.jpg`) in the rail and welcome hero, paired with a subtle matte obsidian-amber atmospheric backdrop (`Assets/ember-banner.jpg`) in the header and welcome card.
- **Calm progressive disclosure**: single-row header, segmented pill tabs for the workbench, secondary details (session stats, AI context preview, equipped gear, modifier explanations) tucked into expanders or tooltips so every view scans in under a second.
- **Typography**: Barlow (Regular/Medium/SemiBold) for clean reading and UI chrome; Barlow Condensed Bold (`36px` comfortable / `28px` compact) strictly for tabular display figures.
- **One Amber rule**: Ember `#E88B38` marks selection, keyboard focus, and the single primary action per panel.
- **Marked Loss rule**: Coral `#F06A6A` always pairs with a drawn icon (`alert`, `down`, or `trash`), never color alone.
- **Tabular right-aligned figures**: all prices, percentages, and counts use tabular numerals aligned to a clean right edge.
- **Compact & Comfortable densities**: `440 × 720` comfortable and `360 × 520` compact (`Theme.Density`), collapsing `RoomyVis` hints and sparklines in compact mode.
