---
name: Ember
description: A Path of Exile 2 desktop overlay and companion site styled as Obsidian Ember — unified dark obsidian surfaces, warm burnished ember accents, and crisp progressive disclosure.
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
typography:
  display:
    fontFamily: "Barlow Condensed, Barlow, sans-serif"
    fontSize: "2.25rem"
    fontWeight: 700
    lineHeight: 1.05
    letterSpacing: "-0.02em"
  headline:
    fontFamily: "Barlow Condensed, Barlow, sans-serif"
    fontSize: "1.5rem"
    fontWeight: 700
    lineHeight: 1.12
    letterSpacing: "-0.015em"
  title:
    fontFamily: "Barlow, system-ui, sans-serif"
    fontSize: "1.05rem"
    fontWeight: 600
    lineHeight: 1.3
  body:
    fontFamily: "Barlow, system-ui, sans-serif"
    fontSize: "0.95rem"
    fontWeight: 400
    lineHeight: 1.5
  label:
    fontFamily: "Barlow, system-ui, sans-serif"
    fontSize: "0.78rem"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "0.04em"
rounded:
  control: "6px"
  pill: "8px"
  card: "10px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  xl: "24px"
components:
  button-primary:
    backgroundColor: "{colors.amber}"
    textColor: "{colors.rail}"
    rounded: "{rounded.control}"
    padding: "8px 16px"
  button-secondary:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
    padding: "8px 16px"
  card:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.text}"
    rounded: "{rounded.card}"
    padding: "16px"
  input:
    backgroundColor: "{colors.field}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
    padding: "8px 12px"
  pill-active:
    backgroundColor: "{colors.amber-tint}"
    textColor: "{colors.amber}"
    rounded: "{rounded.pill}"
    padding: "6px 12px"
---

# Design System: Obsidian Ember

## Overview

**Creative North Star: "Obsidian Ember HUD"**

Ember is a dark native Windows overlay floating over Path of Exile 2, paired with its static companion site. Instead of clashing light cards or dense spreadsheet tables, every surface belongs to one cohesive dark obsidian-slate hierarchy (`rail` → `ground` → `raised` → `hover`), accented by warm burnished **Ember** (`amber`), crisp **Emerald** (`gain`) for upgrades and safe states, and **Coral** (`warn` on `warn-tint`) for severe hazards.

Brand identity centers on the faceted obsidian-and-gold Ember emblem (`Assets/ember-emblem.jpg`) and matte obsidian-amber atmospheric backdrop (`Assets/ember-banner.jpg`), with calm progressive disclosure so every view scans in under a second.

**Key Characteristics:**
- Unified dark obsidian surfaces with 1 px hairline borders and zero bright/beige cards.
- Custom faceted obsidian-and-gold emblem and matte atmospheric header backdrop.
- Calm progressive disclosure via single-row headers, segmented pill tabs, and expanders.
- Tabular, right-aligned numeric figures across prices, percentages, and counts.
- Two overlay densities: comfortable (`440 × 720`) and compact (`360 × 520`).

## Colors

Dark neutral obsidian surfaces carry 90%+ of the viewport so game art and semantic signals read immediately.

### Primary
- **Ember Amber** (`amber` / `amber-tint`): Selection, keyboard focus rings, active rail/tab state, and the single primary action per panel.

### Secondary
- **Emerald Gain** (`gain`): Upgrades, positive deltas, high rolls, and verified safe states.

### Tertiary
- **Coral Warning** (`warn` / `warn-tint`): Waystone hazards, stat losses, and destructive actions.

### Neutral
- **Obsidian Hierarchy** (`rail`, `ground`, `raised`, `hover`, `field`): Layered dark slate grounds for rail, canvas, elevated cards, hover states, and inputs.
- **Hairlines** (`seam`, `edge`): 1 px structural dividers and card/control borders.
- **Ink** (`text`, `muted`, `faint`): High-contrast primary copy, secondary labels, and subtle metadata.

**The One Amber Rule.** Ember amber marks only selection, keyboard focus, and the single primary action per panel.
**The Marked Loss Rule.** Coral warnings always pair with a drawn icon (`alert`, `down`, or `trash`), never color alone.

## Typography

**Display Font:** Barlow Condensed (Bold 700, SemiBold 600, Medium 500)
**Body Font:** Barlow (Regular 400, Medium 500, SemiBold 600)

**Character:** Compact, tabular display figures for rapid mid-map price and stat scanning paired with clean geometric sans-serif UI chrome.

### Hierarchy
- **Display** (700, 36 px comfortable / 28 px compact, 1.05 line-height): Key price figures, A−B stat deltas, and hero headlines.
- **Headline** (700, 24 px, 1.12 line-height): Panel titles and section headings.
- **Title** (600, 16–17 px, 1.3 line-height): Card titles and sub-headers.
- **Body** (400, 14–15 px, 1.5 line-height): Item modifiers, chat answers, and explanatory copy (65–75ch max measure on web).
- **Label** (600, 12–13 px, 0.04em tracking, uppercase): Metadata headers and tabular column headings.

**The Tabular Figures Rule.** All prices, percentages, counts, and character counters use tabular numerals aligned to a clean right edge.

## Layout

The Windows overlay uses a 56 px left icon rail (`rail`) paired with a single-row header and one active panel (`ground`). Comfortable mode runs at `440 × 720`; compact mode (`360 × 520`) collapses secondary hints and sparklines while keeping the primary readout visible. The companion site uses a centered `1140px` container with responsive breakpoints at `960px` and `600px`.

## Elevation & Depth

Surfaces rely on tonal layering (`rail` → `ground` → `raised` → `hover`) separated by 1 px `seam` and `edge` borders rather than heavy drop shadows.

**The Flat-By-Default Rule.** Cards declare elevation once via tonal step and 1 px `edge` border; never stack wide soft shadows under bordered cards.

## Shapes

Controlled, sharp-leaning corners: `10px` on elevated cards (`card`), `8px` on segmented pills and chips (`pill`), and `6px` on buttons, inputs, and keycaps (`control`). Icons are drawn on a 24-unit grid with a consistent `1.8` stroke weight and rounded caps.

## Components

### Buttons
- **Shape:** Subtle rounded control (`6px`).
- **Primary:** Solid `amber` background with `rail` dark ink, reserved for one primary action per view.
- **Secondary / Ghost:** `raised` fill with 1 px `edge` border (secondary) or transparent with `seam` border (ghost), shifting to `hover` on pointer hover and `2px solid amber` on keyboard focus.

### Cards / Containers
- **Corner Style:** `10px` radius (`card`).
- **Background:** `raised` surface with 1 px `edge` border and `16px` internal padding.
- **Warning Variant:** `warn-tint` wash with coral border and drawn alert icon.

### Inputs / Fields
- **Style:** `field` background, 1 px `edge` border, `6px` radius, `muted`/`faint` placeholders.
- **Focus:** `2px solid amber` outline (`2px` offset) or amber border highlight.

### Segmented Pills & Chips
- **Style:** `rail` track with `seam` border (`8px` radius); active pill or selected chip switches to `amber-tint` fill and `amber` text/border.

### Navigation
- **Overlay:** Vertical `56px` icon rail with amber-tinted active slot (`Ctrl+1`–`Ctrl+7`).
- **Web:** Single hairline topbar (`rail`) with emblem wordmark, anchor links, and primary Download CTA.

## Do's and Don'ts

### Do:
- **Do** keep all surfaces within the dark obsidian hierarchy and reserve `amber` for selection, focus, and the single primary action.
- **Do** pair every `warn` coral state with a drawn 24-unit SVG icon (`1.8` stroke).
- **Do** right-align numeric columns with tabular figures and verify both comfortable (440 px) and compact (360 px) densities.

### Don't:
- **Don't** introduce bright/beige light cards or clashing surfaces.
- **Don't** use gradient text, emoji icon stand-ins, or wide drop shadows under 1 px bordered cards.
- **Don't** place kickers or eyebrows above headings.
