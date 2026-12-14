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

<!-- impeccable:design-map -->
Name: Ember
Colors: primary: amber #E88B38; secondary: gain #4CC38A; tertiary: warn #F06A6A; neutral: rail #0B0D10; primary: amber-tint #281D13; tertiary: warn-tint #261518; neutral: ground #0F1216 (+8 more in the sidecar)
Fonts: Barlow Condensed (display, headline); Barlow (title, body, label)
Spacing: xs 4px, sm 8px, md 12px, lg 16px, xl 24px
Radius: control 6px, pill 8px, card 10px
North Star: "Obsidian Ember HUD"
Rules:
- The One Amber Rule. Ember amber marks only selection, keyboard focus, and the single primary action per panel.
- The Marked Loss Rule. Coral warnings always pair with a drawn icon (`alert`, `down`, or `trash`), never color alone.
- The Tabular Figures Rule. All prices, percentages, counts, and character counters use tabular numerals aligned to a clean right edge.
- The Flat-By-Default Rule. Cards declare elevation once via tonal step and 1 px `edge` border; never stack wide soft shadows under bordered cards.
Don't:
- Don't introduce bright/beige light cards or clashing surfaces.
- Don't use gradient text, emoji icon stand-ins, or wide drop shadows under 1 px bordered cards.
- Don't place kickers or eyebrows above headings.
Do:
- Do keep all surfaces within the dark obsidian hierarchy and reserve `amber` for selection, focus, and the single primary action.
- Do pair every `warn` coral state with a drawn 24-unit SVG icon (`1.8` stroke).
- Do right-align numeric columns with tabular figures and verify both comfortable (440 px) and compact (360 px) densities.
Map: Assets/ember-emblem.jpg
Map: Assets/ember-banner.jpg
Full: .impeccable/design-full.md (read a section when you need its detail)
