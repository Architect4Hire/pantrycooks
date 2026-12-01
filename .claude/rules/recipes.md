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
  one; the published page stays stable meanwhile (RC-11).
- Syndicated recipes keep the source's canonical URL and attribution.

## Model principles

- Preserve the author's entered titles, ingredient lines, steps and notes; parsed structure enriches them, it never
  replaces the display text.
- An ingredient line stores quantity (rational-friendly), unit id, canonical ingredient id, preparation note, optional
  flag, group and the original text, plus parse confidence. A low-confidence parse is confirmed by a person.
- Ingredient groups and step groups are opt-in; a recipe with one group shows no heading.
- Steps have stable ids, explicit order, optional photo, optional timer and references to the lines they use.
- Times: prep, cook and rest are entered; total is computed, never entered.
- Yield keeps the author's wording, the measured batch and the serving count separately.
- Taxonomy (cuisine, course, meal type, occasion, season, main ingredient, technique, equipment) comes from managed
  terms only; no free-text tags.
- Slugs are unique and stable; a rename keeps the old slug as a redirect.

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
