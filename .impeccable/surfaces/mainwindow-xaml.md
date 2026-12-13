---
version: 1
slug: "mainwindow-xaml"
primary_target: "MainWindow.xaml"
related_targets: []
---

# Ember overlay shell (MainWindow and its panel views)

Scope: the whole overlay window in Operate mode. Players glance at it mid-map and work in it in town. Task: read item, price, character and area facts at a glance; deeper work happens in the workbench, chat, build and settings panels. Constraints: native WPF controls only, keyboard reachable with visible focus, readable over busy game art, light footprint, works without an AI key.

Approved comp: .impeccable/mocks/decision/assigned.png (user-generated from the session prompt, chosen as the rolled direction in the decision round; code-led, so it is the critique reference). The comp shows the Milestone 2 price-check panel; Milestone 1 applies the world to existing panels.

## Direction contract
THESIS: Ember is a dispensary over the dungeon. Every key readout is a printed label pasted on dark bottle glass. It refuses the category's gold-on-black gothic ornament and the generic dark SaaS card grid.
OWN-WORLD: The ground is deep bottle-glass green-black, with panels one step lighter, divided by 1px hairline seams and no shadows. Amber glass marks only selection, focus and the primary action. Oxblood marks only warnings and negative values, always beside an icon or arrow. Warm label paper with dark ink and a double-rule border is the single light surface. Type is Barlow: condensed caps and bold condensed figures on labels, the regular cut for body. Icons are drawn line icons in one stroke weight.
STORY: The player sees who and where they are in the header and the answer in the label, then acts with one amber primary button. The chat input is always one step away.
FIRST VIEWPORT: On the left is a 56px icon rail: monogram, then panel icons, with the selected one in an amber tint and a leading tick. A header strip shows character, area and league with a close control. The main area is the active panel, where the label card holds the panel's key figure at display size. At the bottom sit the chat input and a hotkey hint line. Compact mode is the glance form: the rail stays, the header shrinks to one line, and suggestions and secondary hints drop away, so each panel leads with its label. On the Milestone 2 price-check panel, compact shows only the label.
FORM: Apothecary label world, candidate 7 of 7 on my grounded list, assigned by the roll and chosen by the user (seed:0b3bfcc97b5e872b). Raises: scale contrast only (from Variable Font Specimen); whole-cell grid reflow (from Crouwel); isolated destructive actions (from Dark Developer Console); amber reserved for the one active thing (from Orienteering Map).
FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
