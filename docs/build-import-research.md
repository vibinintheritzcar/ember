# Build import research (preliminary)

**Status:** research only; no build-import code is added in the session-continuity batch. This note records what is verified, what is unknown, and a safe implementation order.

## Current Ember model

`BuildData` holds free text: `Skills`, `Equipment`, `Passives`, `Goals`, `GuideUrl`, a `Checklist` and a `Tracker` (resistances/Spirit). It is deliberately a notes model, not a simulator. `BuildImporter` currently handles:

- plain Mobalytics/Maxroll-style snippets split by section headings;
- copied PoE 2 item blocks;
- PoB-style Base64 + zlib XML export codes.

The current PoB decoder extracts enabled `<Skill>/<Gem nameSpec>` groups, `<Item>` summaries, `Build` class/ascendancy/level, `<Spec>` titles and `<Notes>` goals. It does **not** resolve passive-tree node IDs, map gem metadata to display names beyond the XML's own `nameSpec`, or import the official `.build` format.

## Formats worth supporting

### 1. Official GGG Build Planner `.build` files

Verified from the official developer docs (`pathofexile.com/developer/docs/game`, Build Planner section):

- Build Planner watches `Documents/My Games/Path of Exile 2/BuildPlanner` for `*.build` JSON files.
- `Build` version 1 is explicitly **experimental**.
- Fields include `name`, `author`, `link`, `description`, `ascendancy`, `passives`, `skills`, `inventory_slots`.
- Passives are IDs or objects with `id`, `level_interval`, `weapon_set`, `additional_text`.
- Skills are IDs or objects with `id`, `level_interval`, `additional_text`, `support_skills`.
- Support skills use the same ID/level interval shape.
- Items/slots are documented separately; the full slot schema was not captured in the public snippet read during this audit and must be re-read before implementation.
- The game expects a single `Build` object per file.

**What this means:** the file is readable JSON and safe to parse locally. However, the IDs are data-table IDs (`strength89`, `Metadata/Items/Gems/...`), not player-facing names. Mapping them to useful notes requires a **versioned mapping table** (passive nodes, gem names, item metadata). Without that, an import can only show IDs/counts and a link to the official planner. Full passive-tree import is a data-pipeline project, not just a parser.

### 2. Path of Building XML export code

PoB export codes are Base64-encoded zlib-compressed XML. The existing Ember decoder already handles the useful human-readable parts:

- `Build` class/ascendancy/level;
- `Skill/Gem @nameSpec` groups;
- `Item` text blocks;
- `Notes` lines (suggested goals);
- `Spec` titles.

What is missing:
- passive node IDs are not resolved to names/stats (tree data required);
- level intervals and weapon-set variants are not surfaced;
- item mods are summarized as text, not mapped to Ember's tracker/compare model;
- PoB data can be stale or from a different game version;
- `pobb.in`/URL fetching would send the URL to a third party and must be documented/privacy-gated (the current roadmap M14 already flags this).

### 3. Plain snippets and copied items

Already supported. Best low-risk default for Mobalytics/Maxroll users. It is text extraction, not a guaranteed build schema; headings vary by site and author.

## Mapping to Ember

| Imported data | Ember target | Fidelity |
|---|---|---|
| Class/ascendancy/level | `Passives` header or `Goals` | High (text) |
| Skill gem names + support groups | `Skills` lines | High for PoB `nameSpec`; medium for official IDs without a mapping |
| Item text | `Equipment` summaries and attached compare | High for PoB XML/item text; official slots need schema |
| Passive node list | `Passives` count/IDs or a link | Low without tree data; do not pretend names |
| Notes/leveling guide | `Goals`, checklist suggestions | High (text) |
| Resistances/Spirit | Tracker only if explicitly present | Low; never guess |
| Build guide URL | `GuideUrl` | High |

## Practical options and effort

| Option | Value | Effort | Risk |
|---|---|---|---|
| A. Harden PoB/plain import: better section detection, level intervals, skill groups, item preview, invalid-input error instead of raw base64 in Goals | High | 1–2 days | Low |
| B. Official `.build` import v1: metadata + skills + item names using a small validated mapping; passives as count/IDs + planner link; preview before apply | Medium–high | 3–5 days + mapping data | Medium (experimental schema, missing mapping) |
| C. Full official passive-tree import with names/stats and planner display | High but out of overlay scope | 2–4 weeks + ongoing data pipeline | High (patch freshness, tree data licensing/update) |
| D. Fetch pobb.in / poe.ninja build URLs | Convenience | 1–2 days | Privacy (URL leaves PC), rate limits, format drift |

**Recommendation:** do **A** first, then **B** only after re-reading the full official schema and obtaining real `.build` samples. Do not claim `.build` compatibility or full passive-tree support until sample files from the current game version round-trip. Defer **C/D** until the data pipeline is proven.

## Validation plan for the next batch

1. Re-read the official Build Planner docs in full, including `BuildInventorySlot` and markup.
2. Collect 3–5 real `.build` files for different classes/ascendancies, plus PoB exports and Mobalytics/Maxroll snippets (with permission/privacy).
3. Add sample files to `tests/fixtures` (no personal names; or redact).
4. Parse with strict limits: file size, JSON depth, unknown fields tolerated, no path execution.
5. Show a preview of what will be imported and what cannot be mapped; never overwrite notes without confirmation.
6. Round-trip test: parse → map → display; compare counts/names against the source.
7. Version-badge the mapping data and refuse/warn on unsupported versions.
8. Document exactly what is imported, what is only a link, and what is missing.

## Open questions

- Which official `.build` fields are stable vs experimental in 1.0.x?
- Do official skill/passive IDs have a stable public mapping with a compatible license?
- Does the game rewrite `.build` files (normalization) in a way that loses unknown fields?
- Should Ember ever write `.build` files, or only read them? Writing could be a strong differentiator but risks corrupting a file the game watches.
- How should imported builds interact with the per-character tracker/checklist without inventing values?
- What is the privacy story for build URLs and PoB codes? Local parsing is easy; remote code/link fetching needs explicit consent and README updates.

## Non-goals for the first build-import batch

- Full DPS/defence simulation.
- Passive-tree editing.
- Automatic gear equipping or game actions.
- Claiming exact compatibility with every PoB fork or build site.
