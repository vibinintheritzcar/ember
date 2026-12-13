---
name: Ember
description: A Path of Exile 2 companion overlay styled as printed dispensary labels on dark bottle glass.
colors:
  rail-glass: "#0B1411"
  ground-glass: "#0F1A17"
  raised-glass: "#16241F"
  hover-glass: "#1C2E28"
  field-glass: "#122019"
  seam: "#24362F"
  edge: "#37504A"
  text: "#E7E4DA"
  muted: "#A3B3AC"
  faint: "#83968F"
  paper: "#EADFC8"
  ink: "#1E1A16"
  ink-soft: "#5A5045"
  ink-rule: "#B9AD95"
  amber: "#C98A35"
  amber-tint: "#2E2413"
  oxblood: "#8A2E25"
  warn: "#E58A78"
typography:
  display:
    fontFamily: "Barlow Condensed"
    fontSize: "60px"
    fontWeight: 700
    lineHeight: 1
    fontFeature: "\"tnum\""
  unit:
    fontFamily: "Barlow Condensed"
    fontSize: "20px"
    fontWeight: 700
    fontFeature: "\"c2sc\", \"smcp\""
  headline:
    fontFamily: "Barlow Condensed"
    fontSize: "22px"
    fontWeight: 600
  label-verdict:
    fontFamily: "Barlow Condensed"
    fontSize: "22px"
    fontWeight: 700
  title:
    fontFamily: "Barlow Condensed"
    fontSize: "17px"
    fontWeight: 600
  label:
    fontFamily: "Barlow Condensed"
    fontSize: "15px"
    fontWeight: 500
  body:
    fontFamily: "Barlow"
    fontSize: "14.5px"
    fontWeight: 400
  body-strong:
    fontFamily: "Barlow"
    fontSize: "14.5px"
    fontWeight: 500
  small:
    fontFamily: "Barlow"
    fontSize: "12.5px"
    fontWeight: 400
    lineHeight: "18px"
rounded:
  label: "2px"
  check: "3px"
  control: "4px"
  composer: "5px"
  tile: "6px"
spacing:
  hairline: "1px"
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  panel-x: "20px"
  section: "22px"
  rail: "56px"
components:
  button-secondary:
    backgroundColor: "{colors.raised-glass}"
    textColor: "{colors.text}"
    typography: "{typography.body-strong}"
    rounded: "{rounded.control}"
    padding: "8px 14px"
  button-secondary-hover:
    backgroundColor: "{colors.hover-glass}"
    textColor: "{colors.text}"
  button-primary:
    backgroundColor: "{colors.amber}"
    textColor: "{colors.ink}"
    rounded: "{rounded.control}"
    padding: "8px 14px"
  button-ghost:
    backgroundColor: "transparent"
    textColor: "{colors.muted}"
    padding: "8px"
  button-danger:
    backgroundColor: "transparent"
    textColor: "{colors.warn}"
    rounded: "{rounded.control}"
    padding: "6px 8px"
  button-small:
    backgroundColor: "{colors.raised-glass}"
    textColor: "{colors.text}"
    typography: "{typography.small}"
    rounded: "{rounded.control}"
    padding: "5px 10px"
  input:
    backgroundColor: "{colors.field-glass}"
    textColor: "{colors.text}"
    rounded: "{rounded.control}"
    padding: "6px 8px"
    height: "34px"
  label-card:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.ink}"
    typography: "{typography.label}"
    rounded: "{rounded.label}"
    padding: "6px 16px 10px"
  rail-item:
    backgroundColor: "transparent"
    textColor: "{colors.muted}"
    rounded: "{rounded.tile}"
    width: "56px"
    height: "44px"
  rail-item-active:
    backgroundColor: "{colors.amber-tint}"
    textColor: "{colors.amber}"
  tab:
    backgroundColor: "transparent"
    textColor: "{colors.muted}"
    typography: "{typography.label}"
    padding: "9px 4px"
  tab-active:
    textColor: "{colors.text}"
  question-bubble:
    backgroundColor: "{colors.raised-glass}"
    textColor: "{colors.text}"
    padding: "7px 10px"
---

# Design System: Ember

## Overview

**Creative North Star: "The Dispensary Over the Dungeon"**

Ember is a narrow overlay that floats on top of Path of Exile 2. Each key readout is a printed paper label pasted onto dark bottle glass. The glass is a green-black ground with a slightly lighter raised step. Panels are divided by 1px hairline seams and nothing casts a shadow. The label is the one light surface in the window. It holds the panel's key figure in heavy condensed numerals, with a double ink rule around it, so a player can read it in under a second mid-map.

Color carries meaning, not decoration. Amber is the glow behind the active thing: the selected rail icon, the selected tab, the focused field and the one primary action. Oxblood and its lighter Warn tone mark warnings and losses, and they always appear beside a drawn icon, so meaning never rests on hue alone. Everything else is glass, text and paper.

Comfortable and compact are one system at two densities. Compact steps each size down by a whole value and removes the roomy layer (secondary hints, prompt suggestions, extra header lines), so each panel leads with its label. The world rejects the genre's gold-on-black gothic ornament and the generic dark SaaS card grid.

**Key Characteristics:**
- Bottle-glass ground in three tonal steps, divided by 1px seams, with no shadows.
- One paper label per readout, with a 1.5px outer and 0.75px inner ink rule 3px apart.
- Barlow Condensed for figures, labels, headings and tabs; Barlow regular for body text.
- Amber only for selection, focus and the single primary action.
- Oxblood/Warn only for warnings and losses, always next to a drawn icon.
- Drawn line icons on a 24-unit grid with one stroke weight (1.8).
- Compact density hides roomy content and keeps the label first.

## Colors

Dark bottle glass, one warm paper, one amber glow and one oxblood stain.

### Primary
- **Amber Glass** (amber): fills the single primary action button. Also used for the 3px rail tick on the active panel, the 2px underline on the active tab, the focus ring and focused field border, the checkbox mark, the slider fill and thumb ring, and the text selection highlight.
- **Amber Smoke** (amber-tint): a dim amber wash behind selected things: the active rail tile, a checked checkbox and the selected dropdown row.

### Secondary
- **Label Paper** (paper): the fill of every label card and of the rail monogram, which is a miniature label. Paper is never text on glass: links are underlined Text (source numbers Muted), emphasis is Text at SemiBold, and inline code sits in Barlow Condensed Medium on a Raised Glass tint.
- **Label Ink** (ink): text and double rules on paper, and the text on the amber primary button.
- **Faded Ink** (ink-soft): row numbers and secondary lines inside labels.
- **Ink Rule** (ink-rule): the soft hairline between rows and lines inside a label.

### Tertiary
- **Oxblood** (oxblood): outlines for destructive buttons, and the down marker for losses drawn on paper.
- **Warn** (warn): the oxblood tone lightened to read on glass. Used for the notice-bar alert icon, the text and trash icon on destructive buttons, and down markers in answers.

### Neutral
- **Rail Glass** (rail-glass): the icon rail, the darkest step.
- **Ground Glass** (ground-glass): the window ground and panel background.
- **Raised Glass** (raised-glass): secondary buttons, question bubbles, table header rows, tooltips and dropdown popups.
- **Hover Glass** (hover-glass): hover fill for buttons, rail tiles and dropdown rows.
- **Field Glass** (field-glass): text inputs, the composer, combo boxes and checkbox wells.
- **Seam** (seam): 1px dividers between rail, header, banners and panels, plus tab baselines and table rules.
- **Edge** (edge): the window border, control borders, the slider track and scrollbar thumbs.
- **Text** (text): primary text on glass.
- **Muted** (muted): hints, secondary lines, idle rail icons and tabs, chevrons, and gain markers in answers.
- **Faint** (faint): placeholders, the search glyph and token-usage lines.

### Named Rules
**The Paper Is For Labels Rule.** Paper is a fill only on labels (and the monogram, which is a label). Never use it as a button, banner, card or panel background. If a second paper surface appears in a view, one of the two is not a label.

**The One Amber Rule.** Amber is reserved for selection, focus and the single primary action of a panel. A panel has at most one amber button. Highlighting, headings, badges and decoration never use amber.

**The Marked Loss Rule.** Oxblood and Warn appear only for warnings, losses and destructive actions, and always next to a drawn icon: the alert triangle, the down triangle or the trash can. Never use color alone.

## Typography

**Display Font:** Barlow Condensed (self-hosted: Medium, SemiBold, Bold)
**Body Font:** Barlow (self-hosted: Regular, Medium, SemiBold)

**Character:** The condensed cut is the printed label: tall bold numerals, all-small-cap units, tight headings. The regular cut is plain reading text. The hierarchy comes from contrast in scale and width, not from color or ornament.

### Hierarchy
- **Display / Figure** (Bold 700, 60px, compact 44px, line height equal to size, tabular numerals): the one key figure on a label, such as level, delta, median price or stash value. Ink on paper only.
- **Unit** (Bold 700, 20px, all small caps): the unit beside a figure (LEVEL, DIVINE, LIFE), bottom-aligned 7px above the baseline and 10px after the figure.
- **Headline** (SemiBold 600, 22px, compact 18px): a panel title such as "Item workbench", "Game context" or "Settings". Sentence case, Text on glass.
- **Label verdict** (Bold 700, 22px): the heading line inside a label, such as an answer's first heading or the item name on Craft. Ink on paper.
- **Title / Section** (SemiBold 600, 17px, 22px above, 4px below): group headings inside a panel, such as "Recent areas", "Holdings" or "Minimum rolls". Sentence case.
- **Label** (Medium 500, 15px): the default text on paper. Also used for workbench tabs on glass. A label's caption line, which names its figure ("MEDIAN ASKING PRICE", "STASH VALUE · LATEST SNAPSHOT"), is set in capitals or all small caps as part of the print.
- **Body** (Regular 400, 14.5px, compact 13.5px): running text. Answer prose uses a 21px line height. Field captions and button text use Medium 500.
- **Small / Hint** (Regular 400, 12.5px, compact 12px, 18px line height): Muted hint and explanation lines, small buttons and the bubble caption.

### Named Rules
**The Sentence Case Group Rule.** Panel titles and section headings are sentence case in condensed SemiBold. Capitals belong only to text printed on a label: captions, numbered steps and units.

**The No Kicker Rule.** No eyebrow kickers: never put a small capitalized category line above a panel title, a section heading or a label. A label's caption sits inside the paper and names the figure beneath it; it is not a kicker.

## Layout

The window is a fixed narrow column: 440 × 720 comfortable, 360 × 520 compact, with a 340 × 460 minimum. It runs topmost over the game. Its opacity is adjustable from 0.45 to 1. The shell is a 56px icon rail (44px compact) on the left and a content column on the right. The content column stacks a header strip (character, then area and league), the active panel, and a notice bar that appears only when there is a notice. Seams separate all of these.

Panels use PanelPad (20/16px horizontal/vertical, compact 12/10). Commit bars dock to the bottom with 12px above them: Cancel on the left as a secondary button, then the amber primary. Vertical rhythm uses multiples of about 4: 4–6px between a caption and its field, 10–12px between blocks, 22px above a section heading. Workbench tabs are a four-column uniform grid. Paired actions use two-column uniform grids with a 4px gutter on each side of the center line, and compare columns are split by a 12px gutter.

**The Whole Cell Rule.** Compact density steps each size down by a whole value (body 14.5→13.5, small 12.5→12, headline 22→18, figure 60→44, rail 56→44, label padding 16/6/16/10→12/4/12/8). It never rescales by a fraction. Anything bound to RoomyVis (hint prose, prompt suggestions, the zone and league lines in the header, the hotkey line) collapses in compact, so the header shrinks to one line and each panel leads with its label.

## Elevation & Depth

Ember is flat. Depth comes from three tonal steps of glass (rail, ground, raised) and 1px seams, never from shadows. The paper label stands out by value contrast and its double rule, not by lift. Popups (dropdown lists, tooltips) use Raised Glass with a 1px Edge border and no shadow. The only translucency is the whole-window opacity over the game.

**The Seam Not Shadow Rule.** To separate two regions, use a 1px Seam or a step in glass tone. Never use a drop shadow, glow or blur.

## Shapes

Corners are small and nearly square: 2px on labels and the monogram, 3px on checkbox wells, 4px on buttons, fields and combo boxes, 5px on the composer and the focus ring, and 6px on rail tiles. The label's double rule is its signature: a 1.5px ink border, then a 0.75px inner rule inset 3px. Icons are drawn line outlines on a 24-unit grid with round caps and joins at a stroke of 1.8. They are sized 18px by default, 14–16px inside small controls and 12px as trend markers. Trend markers are filled-outline triangles: up for gains, down for losses.

## Components

### Buttons
- **Shape:** gently squared (4px), 1px border, Medium 500 text, hand cursor.
- **Secondary (default):** Raised Glass fill, Edge border, Text, padding 8px 14px. On hover the fill moves to Hover Glass and the border to Muted. Pressed is 80% opacity, disabled 40%.
- **Primary:** Amber Glass fill and border, Ink text, SemiBold. 88% opacity on hover. One per panel, usually the right-hand member of the bottom commit bar or the panel's main action (Save, Reprice and save snapshot, Search PoE 2 trade, Send).
- **Ghost:** transparent with Muted text, 8px padding. Used for icon-only controls: the header close button and remove-item-B.
- **Small:** 5px 10px padding at the small size. Used for auxiliary actions (Add key, Attach item, Screenshot, Browse).
- **Danger:** transparent fill, 1px Oxblood outline, Warn text with a 14px trash icon, padding 6px 8px. Always set apart by 14px of leading space from neighboring controls.
- **Prompt:** a left-aligned secondary button (padding 10px 14px, Regular weight) for suggested questions. Roomy only.
- **Focus:** a 1.5px Amber ring, 3px outside the control, 5px radius.

### Labels (signature component)
- **Structure:** a Paper fill, a 1.5px Ink border at 2px radius, and a 0.75px inner Ink rule inset 3px. LabelPad inside. Content is Barlow Condensed Medium 15px in Ink. A label never takes focus.
- **Figure label:** a caption line naming the figure, then a Figure with its Unit, then Line rows for context. Used by Context (level), Compare (A minus B), Trade (median asking price) and Stash (stash value).
- **Verdict label:** a single Bold 22px line. An answer's first h1–h3 is promoted onto a paper label, and the Craft page's item name works the same way.
- **Row:** a numbered row with a 30px Faded Ink number column and an Ink Rule underneath. Use it only for a true sequence, such as the three welcome steps; the last row of a sequence drops its rule.
- **Line:** an unnumbered row with an Ink Rule above, for facts that are not a sequence.
- **Marked lines:** delta rows carry a 12px drawn triangle. Up is Ink and down is Oxblood on paper; on glass, up is Muted and down is Warn.

### Inputs / Fields
- **Style:** Field Glass fill, 1px Edge border, 4px radius, 34px minimum height, 8px 6px padding. The caret is Paper and selection is Amber.
- **Focus:** the border turns Amber. Combo boxes draw a 1.5px Amber ring while keyboard focus is inside.
- **Disabled:** 45% opacity.
- **Composer:** Field Glass at 5px radius, holding the multiline question box and a 36px square amber Send button that becomes a Stop icon while streaming. The placeholder is Faint.
- **Checkbox:** an 18px Field Glass well at 3px radius with a 1.5px Edge border. When checked, it fills with Amber Smoke, takes an Amber border and shows a 2px Amber check.
- **Slider:** a 3px Edge track, an Amber fill up to the value, and a 14px Ground Glass thumb with a 2px Amber ring.

### Navigation
- **Rail:** Rail Glass with a Seam on its right edge. At the top is the paper monogram "E", which doubles as the drag handle. Below it are seven 18px panel icons in 38px tiles at 6px radius, with Minimize at the foot. An idle icon is Muted; on hover the tile is Hover Glass and the icon is Text. The active icon is Amber on an Amber Smoke tile, with a 3 × 24px Amber tick on the rail's leading edge. Ctrl+1 to Ctrl+7 switch panels.
- **Tabs:** condensed 15px text over a 1px Seam baseline. Idle is Muted, hover is Text, and the active tab is Text with a 2px Amber underline.
- **Header:** player line (SemiBold 15px), then the zone and league lines in Muted (roomy only), with a ghost close button. It doubles as a drag handle.
- **Notice bar:** a Seam above it, a 16px Warn alert icon and small Text.

### Chat
- **Question bubble:** a small Muted caption ("You · item"), then the question in Raised Glass with a 1px Seam border and 7px 10px padding.
- **Answer:** borderless body text at BodySize with a 21px line height. The first heading becomes a verdict label at VerdictSize. Tables have a Raised Glass header row with Muted SemiBold headers, Seam rules and CellSize cells. Signed list lines get trend markers instead of bullets. Numbered source links are Muted, and a Faint SmallSize token-usage line closes the answer.

### Implementation notes
- Palette.cs is the single source for colors, fonts, icons and densities. XAML reads them through x:Static, and density keys through DynamicResource. Sizes set in code bind to a density key with `Theme.Sized(element, key)` (BodySize, SmallSize, SectionSize, CellSize, VerdictSize); never hardcode a font size at runtime. Every drawn stroke, chevrons included, is 1.8.
- Panel scroll areas use the `Overlay` ScrollViewer style: an 8px bar (4px thumb) rendered in the panel's right padding, so content keeps one right edge whether a panel scrolls or not.
- Separators are a single spaced middle dot (" · "). Dates use `Theme.Stamp` ("Dec 13, 2:42 AM"); recent moments use `Theme.Ago` ("5 min ago"). Costs read "$0.0012".
- Hotkey mentions are built from the saved letters (`KeyCopy`); Ctrl+Alt+C is the game's own copy and is the only fixed key named.
- Every label leads with a caption naming the subject (item title and base in caps) and, where one exists, a figure: Compare delta, Craft open affixes, Trade median, Stash value, Context level.
- Empty panels say what is missing and offer one way forward (Go to Compare); controls with nothing to act on are hidden, not disabled. Busy states may disable.
- Numeric table columns are right-aligned with tabular figures.
- After changing any x:Name in Views, run `python tools/accessors.py` to regenerate Views/Accessors.g.cs.

## Do's and Don'ts

### Do:
- **Do** put each panel's key fact on one paper label, as a condensed Bold Figure with an all-small-caps Unit.
- **Do** keep amber to selection, focus and one primary action per panel.
- **Do** pair every Oxblood or Warn use with a drawn icon (alert, down triangle or trash).
- **Do** use numbered label rows only for true sequences; use unnumbered Lines for everything else.
- **Do** set panel titles and section headings in sentence-case Barlow Condensed SemiBold.
- **Do** bind sizes to the density resources (BodySize, SmallSize, HeadSize, FigureSize, RailSize, PanelPad, LabelPad) and mark secondary prose RoomyVis, so compact stays a glance form.
- **Do** separate regions with 1px Seams and glass tone steps.
- **Do** draw new icons on the 24-unit grid at a stroke of 1.8, added to Icon.Paths.

### Don't:
- **Don't** use Paper as a fill for anything that is not a label.
- **Don't** add a second amber button, amber headings or amber decoration.
- **Don't** signal a warning or loss with color alone.
- **Don't** number rows that are not a sequence.
- **Don't** put eyebrow kickers above titles, sections or labels.
- **Don't** use drop shadows, glows, gradients or blur.
- **Don't** bring back gold-on-black gothic ornament or a generic dark card grid.
- **Don't** use emoji or font glyphs as icons.
