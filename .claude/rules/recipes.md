# Recipe Domain

A published `Recipe` is public content with an author, owned by the **Recipes** service. The recipe library is the product's core asset, so its data is
structured, traceable and stable.

## Sources and states

- `Source`: `Community`, `Editorial`, `PantryPress` (syndicated), `CreatorPantry` (published from it), `Imported`
  (private URL import), `AiAdapted` (private variant). Imported and AI-adapted recipes are account-owned and never
  public, indexed or searchable by others.
- State: `Draft → Submitted → InReview → Published → Hidden | Retired`. Recipes publishes `RecipeSubmitted`; it moves
  the recipe to `Published` or `Hidden` only on Community's `ModerationDecided`, and to `Retired` on an editor's
  command. Every transition is audited and published as an event (`RecipeVersionPublished`, `RecipeHidden`), which
  Search, Household and Community consume.
- `TestKitchen` status is decided in Editorial's workflow; Recipes stores it on Editorial's `RecipeTested` event.
- A published version is immutable. An edit creates a new version that is reviewed before it replaces the published
  one; the published page stays stable meanwhile (RC-11). **Not yet true:** RC-11's versioning is RP.10.13's, and
  until it lands the editors' route edits a published recipe in place and the page changes at once — the owner's
  decision for RP.1.2, because there is no review queue to send an edit to and refusing the edit would leave MVP
  with no way to correct a published page (`rp-1-2-recipe-core.md`, PC-108). A rename is unaffected: a slug is
  expected to change and keeps a redirect.
- Syndicated recipes keep the source's canonical URL and attribution.

## Model principles

- Preserve the author's entered titles, ingredient lines, steps and notes; parsed structure enriches them, it never
  replaces the display text.
- An ingredient line stores quantity (rational-friendly), unit id, canonical ingredient id, preparation note, optional
  flag, group and the original text, plus parse confidence. A low-confidence parse is confirmed by a person.
- Ingredient groups and step groups are opt-in **to the editor**, not to the schema: every recipe has at least one
  group of each kind, unnamed until someone names it, so every line and step has exactly one group to belong to
  (RP.1.3, `rp-1-3-recipe-groups.md`, PC-109). A recipe with one group shows no heading, named or not, and the
  server decides that — the public read carries the `heading` to draw, or null, and the page computes nothing
  (PC-111). A group's id is stable: a rename, a reorder and a neighbour's deletion all leave it alone, which is what
  a step and a line reference (PC-110).
- Steps have stable ids, explicit order, optional photo, optional timer and references to the lines they use.
- Times: prep, cook and rest are entered; total is computed, never entered.
- Yield keeps the author's wording, the measured batch and the serving count separately.
- Taxonomy (cuisine, course, meal type, occasion, season, main ingredient, technique, equipment) comes from managed
  terms only; no free-text tags.
- Slugs are unique and stable; a rename keeps the old slug as a redirect. Every slug a recipe has ever had is a row
  (`RecipeSlugs`), uniqueness is over all of them, and a read by a retired slug answers the recipe with
  `redirectedFromSlug` set, which is what the page turns into a 301 (RP.1.2, `rp-1-2-recipe-core.md`, PC-98, PC-99).
- A picture or a video on a recipe is a **Media asset id** and never a URL. A recipe may name only an asset Media has
  published as ready, which Recipes knows from `Media.MediaReady` into its own projection (PC-100); there is no byte
  of an image and no URL column in the `recipes` schema.

## Scaling and conversion

- Domain code performs arithmetic with rational-friendly values and one versioned rounding table, so web, SSR and apps
  agree. Countable items never become fractions below a sensible minimum ("0.33 eggs" is a defect).
- Unit conversion distinguishes mass, volume, count and temperature; volume↔weight uses the ingredient's density and
  an ingredient with none keeps its unit and says so.
- "To taste", package sizes and pan constraints are review flags, not scaled numbers.

## Diet, allergens, nutrition

- Diet tags and allergen flags are computed from canonical ingredients and recomputed on edit; a moderator override
  carries a reason and is audited.
- An ingredient with unknown allergen status makes the recipe **not confirmed** for that allergen, never "free of" it.
  Excluding an allergen in search also excludes not-confirmed recipes.
- Nutrition records its method and source and is labeled estimated; missing data is shown as missing, never as zero.
- No health or medical claim in any label.

## Community data on a recipe

Ratings, reviews, tweaks, made-its, Q&A and photos reference the recipe and the version they were written against;
see `.claude/rules/community.md`. Aggregates (average rating, made-it count) are maintained incrementally and
reconciled by a job.
