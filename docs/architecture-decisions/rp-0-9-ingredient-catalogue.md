# RP.0.9 Canonical Ingredient Catalogue Decisions

Decisions taken while creating the Catalog service and its canonical ingredient catalogue (RP.0.9, AD-03, NF-12). They
continue the numbering of [`rp-0-8-data-rights.md`](rp-0-8-data-rights.md). Where the owner chose, the record says so.
The owner approved the design shown before implementation (entity, starter source and licence, lookup rules, routes,
no delete route, the admin pages, the known gaps).

Date: 2026-12-03.

| ID | Decision | Status |
| --- | --- | --- |
| PC-55 | The ingredient, its words per locale, and one ingredient per word | Decided |
| PC-56 | The starter catalogue: PantryCooks' own list, with USDA FoodData Central densities | Decided by the owner |
| PC-57 | The lookup rules: exact words, then fixed English plural rules, never a guess | Decided |
| PC-58 | The catalogue is edited by the `Editor` platform role alone | Decided by the owner |
| PC-59 | No delete: retire, or merge into the ingredient it duplicates | Decided |
| PC-60 | No event yet; `IngredientChanged` and `IngredientsMerged` are designed | Decided |
| PC-61 | An allergen answer always names its source; no answer is "not confirmed" | Decided |
| PC-62 | No record of who edited until the admin audit log | Decided (known gap) |
| PC-63 | Reference vocabularies and units are seeded and read-only; locales are configuration | Decided by the owner (units) |
| PC-64 | The platform roles' names move to BuildingBlocks | Decided |

## PC-55 The ingredient, its words per locale, and one ingredient per word

The Catalog service (schema `catalog`) is created with the add-service skill: Api, Domain, Contracts and Tests; its
context in the MigrationService; `catalog-api` in the AppHost with nothing beyond what every service is given; and two
gateway routes, `/api/v1/catalog/**` (public reads, the `public-read` limit) and `/api/v1/admin/catalog/**` (the
editors', the `account` limit).

An **ingredient** (`catalog.Ingredients`) is platform reference data with no owner key: an id, a **key** (`red-onion`:
lower-case letters, digits and single hyphens, unique, chosen once and never changed — the id the shared schema of
RP.0.10 and other products may use), a state (`active`, `retired`, `merged`), the ingredient it was merged into, a
default aisle, and a version every change moves on. Beside it:

- `IngredientNames` — one per locale: the singular and the plural as an editor wrote them (no plural for a mass noun
  such as flour). A name in `en-US` is required.
- `IngredientSynonyms` — other words, per locale, each with an optional plural, in the editor's order (up to 60 a
  locale).
- `IngredientLookupKeys` — the words the lookup recognises, derived from the names and synonyms on every write, in
  their matching form (PC-57). **The key of this table is the locale and the word**, so one word means one ingredient
  at most and a lookup is never ambiguous. A save that would give a word to a second ingredient is refused with
  `catalog.ingredient.term_taken.conflict`, naming the field and the ingredient that has it; the editor removes the
  word or merges the two. Where two of one ingredient's own words share a form ("zucchini" and its plural
  "zucchini"), the stronger is kept: a name, then its plural, then a synonym.
- `IngredientAllergens`, `IngredientDensities` and `IngredientNutritionReferences` (PC-61, PC-63).

A change replaces the whole ingredient and names the version it was read at; one from an older read is refused with
`catalog.ingredient.stale.conflict` (409, retry `reread`), as preferences do (PC-46). Every list must be sent, even
empty, so an allergen list is never cleared by leaving it out. A write is one `SaveChanges`: the ingredient, its rows
and its words together, a changed row updated in place rather than deleted and added again.

## PC-56 The starter catalogue: PantryCooks' own list, with USDA FoodData Central densities

The owner chose, of three sources shown with their licences:

- **Chosen: a list written for PantryCooks**, 351 ingredients a US kitchen reaches for most, with names, plurals,
  synonyms (courgette for zucchini), aisles and allergen reviews (`tools/catalog-starter/ingredients.mjs`).
  Densities and nutrition links are read from **USDA FoodData Central SR Legacy (April 2018)**, public domain under
  CC0 1.0: `generate.mjs` finds each food by its exact SR Legacy description, takes the first portion measured in a
  cup (then tablespoon, teaspoon, fluid ounce), and records the editor's form of it ("1 cup, chopped = 160 g") with
  the food and portion as its citation. 291 entries are linked to an FDC food and 251 have a density; a description
  that is not exactly a food's stops the generator, so no figure is typed from memory.
- Not chosen: Open Food Facts' ingredient taxonomy (ODbL, whose share-alike terms would reach the derived catalogue),
  and Wikidata (CC0, but no aisles or densities and much to curate).

The generated `starter-catalogue.json` is embedded in the Domain. On startup the Api's `StarterCatalogueLoader` loads
it behind the service's start, retrying with backoff while the database cannot be reached. A version loads **once**
(`catalog.StarterImports`), and an entry is added only when no ingredient has its key or any of its words: an editor's
work is never overwritten, and a word an editor gave another ingredient keeps the starter's entry out. Every entry is
held to the editors' own rules (`IngredientRules`), so nothing reaches the catalogue by a path that checks less. Two
instances loading at once: one wins, the other finds it loaded.

## PC-57 The lookup rules: exact words, then fixed English plural rules, never a guess

`GET /api/v1/catalog/ingredients/lookup?q=&locale=` answers what one phrase means:

1. The phrase is put in its **matching form**: compatibility decomposition, every combining mark dropped, lower case,
   apostrophes removed, anything else that is not a letter or digit a space, spaces collapsed. So `JALAPEÑO` is
   `jalapeno`, `half-and-half` is `half and half`, `confectioners' sugar` is `confectioners sugar`.
2. An active ingredient's name or stored plural, or a synonym or its stored plural, with exactly that form.
3. Only when no ingredient has the word: the fixed English plural rules on the last word (‑ies→y, ‑ves→f or fe,
   ‑oes→o, ‑ches/‑shes/‑sses/‑xes/‑zes, ‑s), and only a result that is exactly a known word. The match says
   `inflection`.
4. Otherwise `match` is null. **The catalogue never offers a nearest match**: an unknown ingredient stays unknown, so a
   person — or RP.1.8's low-confidence queue — decides.

A retired ingredient's words stay reserved: they match nothing, and are not inflected onto another. Matching an
ingredient inside a whole line ("2 cups chopped onion") is RP.1.8's parser. `…/suggestions?q=` offers active
ingredients whose words start with what was typed, or have a later word that does: the word itself first, then words
that start with it, then a later word; a name before a synonym; shorter first; one per ingredient; 10 by default, 20 at
most. `…/ingredients/{key}` reads one ingredient with all nine allergens, and a merged ingredient's key answers with
its survivor, naming the key asked for in `redirectedFromKey`.

## PC-58 The catalogue is edited by the `Editor` platform role alone

The owner chose `Editor`, not `Editor` or `PlatformAdmin`: reference data is editorial work, and `auth.md` has no role
imply another. `CatalogAdminController` carries `[Authorize(Roles = "Editor")]` on top of the default user-token
policy, so a visitor is 401 and a signed-in person without the role, a service token, a `Moderator` or a
`PlatformAdmin` is 403. The browser decides nothing: the pages show what the server answers, and say in words that the
page is for catalogue editors when it refuses.

There is no route to grant a role yet (that is the user-management prompt's); the end-to-end journey grants it in
Identity's tables, as a test fixture.

## PC-59 No delete: retire, or merge into the ingredient it duplicates

RP.0.9's restriction is "never hard-deleted while referenced; merge instead". Catalog cannot see which recipes,
pantries or lists refer to an ingredient — they are other services' — so it cannot know when one is unreferenced.
There is therefore **no delete route at all**:

- **Retire** (`POST …/{id}/retire`, `…/reinstate`): lookups and suggestions stop offering it; its words stay reserved;
  reading it by key or id still works, so a record that points at it keeps it.
- **Merge** (`POST …/{id}/merge`, naming both versions): the source answers as the target from then on. The target
  keeps its own names, aisle, density and links; the source's names and synonyms become the target's synonyms (each
  word once, the same lookup rows handed over so no word leaves the catalogue); and whatever the target lacks — an
  allergen answer, a density, an aisle, a nutrition link — is taken from the source with its source and citation.
  **Two that disagree about an allergen are not merged** (`catalog.ingredient.merge_allergens.conflict`): an editor
  settles which is right first. Anything merged into the source earlier is re-pointed at the target, so a merge is
  never a chain. An ingredient is not merged into itself, a stranger, or a retired or merged one
  (`catalog.ingredient.merge.invalid`); a retired one may be merged into an active one; a merged one is not changed
  again (`catalog.ingredient.merged.conflict`).

## PC-60 No event yet; `IngredientChanged` and `IngredientsMerged` are designed

The emulator refuses a topic with no subscriber (PC-18), and no service consumes Catalog yet. When the first does
(Recipes' parser, Household's pantry match), Catalog declares `catalog-events` with that subscription and writes, in
the same transaction as the change:

- `Catalog.IngredientChanged.v1` — the ingredient's id, key, state, version and default aisle; its words by locale;
  its density in grams per millilitre; its allergen statuses. Never an account.
- `Catalog.IngredientsMerged.v1` — the source's and the target's ids and keys, and the target's version.

A consumer that starts after the catalogue exists backfills from a new internal read added by the same prompt. Until
then `events-v1.json` is empty and `EventContractTests` holds it so. Identity keeps its own allergen and diet keys
until it subscribes; the keys are already Catalog's (PC-63).

*Later:* Catalog's first event is not either of these but `Catalog.TaxonomyTermChanged.v1`, which Recipes projects,
with the internal backfill read this section describes (RP.1.6, `rp-1-6-recipe-taxonomy.md`, PC-127, PC-130).
`Catalog.IngredientChanged.v1` follows in RP.1.8 for Recipes' ingredient line parser, narrowed to the ingredient's
identity, names and words in matching form, with a paged internal read; allergens, density and aisle wait for their
first consumer, and `IngredientsMerged` stays unbuilt because a merged ingredient's event names its survivor
(`rp-1-8-ingredient-parser.md`, PC-141). The matching form itself moved to BuildingBlocks (PC-140).

## PC-61 An allergen answer always names its source; no answer is "not confirmed"

`IngredientAllergens` holds, per ingredient and major allergen, `contains` or `does-not-contain`, its **source** —
`regulatory-list` (the food is, or is made from, an allergen FD&C Act §201(qq) names) or `editor-review` — and a
**citation** of what it rests on. A flag without all three is refused, field by field, and so is "does not contain"
sourced to the regulatory list: the law names what a food is made from, never what it is free of. **There is no row for an
allergen nobody has answered**, and the public read says it is `not-confirmed`; nothing ever reads that as "free of"
(`.claude/rules/recipes.md`).

The starter catalogue's review (`tools/catalog-starter/README.md`): a single-ingredient whole food is "does not contain"
for each of the nine it is not made from, citing the review and saying cross-contact is not assessed; a packaged or
mixed food, and any food the review was unsure of (oats, pine nuts, coconut, molluscs, refined oils), records only what
it certainly contains and leaves the rest not confirmed. Soy sauce, for one, is "contains soybeans" and nothing else:
wheat depends on the brand.


*Later:* an ingredient is answered for vegetarian, vegan and gluten-free the same way — suitable or not, from an
editor's review, with a citation; no answer is not confirmed — and an answer that says less than the allergens is
refused (RP.1.9, `rp-1-9-diet-allergen-tags.md`, PC-153).

## PC-62 No record of who edited until the admin audit log

AD-09's append-only admin audit log is RP.3.1. Recording here who made each catalogue change would put an account id
in the `catalog` schema, which is account data the deletion workflow (PC-53) and the export would then have to cover.
The catalogue therefore records when an ingredient changed and its version, not who changed it; RP.3.1 adds the audit
for every service. Every table is on `CatalogAccountData.Tables` as holding no account data, and the guard fails the
day one gains an account key. Catalog writes no account-keyed outbox or idempotency rows, so it does not join the
deletion workflow yet.

## PC-63 Reference vocabularies and units are seeded and read-only; locales are configuration

Aisles (13, `other` among them for RP.5.4), the nine major allergens, the eight diets, the measurement units and the
nutrition sources are `CatalogVocabulary`, seeded into `catalog.Aisles`, `Allergens`, `Diets`, `MeasurementUnits` and
`NutritionSources` so an ingredient's aisle, allergen, density unit and nutrition source are foreign keys. **The
allergen and diet keys are Identity's preference keys exactly** (PC-41), and a test holds both lists to them. The
words are served from the vocabulary at `GET /api/v1/catalog/reference` until RP.4.5 makes the terms editable.

The owner chose to include the **units** now, read-only: g, kg, oz, lb, ml, l, tsp, tbsp, fl oz, cup, pint, quart,
gallon and each, with each one's dimension, system and exact size in grams or millilitres (the US customary units as
NIST Handbook 44 defines them). A density is entered as grams for an amount of a volume unit, and the server works out
grams per millilitre, refusing a figure outside 0.01–5 g/ml. Conversion itself is RP.2.2's.

**Locale-ready (NF-12):** every name, plural, synonym and term label is keyed by locale. `Catalog:Locales` names the
locales served (`en-US` alone at launch); the options validator refuses one the vocabularies have no words for, and a
list without `en-US`. A lookup or read in a locale not served is refused on its `locale` field.

## PC-64 The platform roles' names move to BuildingBlocks

Catalog has to name `Editor` and may not reference Identity's Domain. `PlatformRoleNames` (BuildingBlocks.Auth) holds
the four names the gateway's tokens carry; Identity's `PlatformRoles` takes its names from it and keeps its seeded ids.
`TestGatewayTokens.UserWithRoles` mints a user token carrying roles, as the gateway does for a session that holds them.

## Smaller decisions

- **The pages** are `/app/admin/catalog/ingredients` (a library: head with "New ingredient", toolbar with search and
  state chips, cards in `ul[pcCardGrid]`, "Load more") and `/app/admin/catalog/ingredients/{new|id}` (a settings page:
  one card holding the form — key on create, name and plural, synonyms, aisle, density, the nine allergens each with
  answer, source and citation, the FDC id — under one Save; then a topic card to merge, in a `pc-drawer` with a
  `pc-combobox` over the suggestions route, and last a topic card to retire or reinstate). They sit in
  `AccountFrameComponent` until there is a signed-in shell. A merged ingredient's page shows what it answers as, with
  no form.
- **The editors' list** is in key order, a page of 50 (up to 100) after an opaque cursor; its search matches the start
  of any word or part of the key.
- **The design-time factory** is in the Domain, so `dotnet ef migrations add` takes the Domain as its startup project
  for Catalog: the Api does not reference `Microsoft.EntityFrameworkCore.Design`.

## Review

`@architecture-reviewer` read the change after it was built and found no blocker. Applied:

- **A merge could leave a word behind.** When the merged ingredient's synonym repeated its own name and carried the
  plural the name lacked ("chive", then "Chive" / "chives"), the plural stayed with an ingredient no lookup offers.
  The plural now comes across as a word of its own, and the repository removes any word of the merged ingredient the
  survivor's draft did not take, so none is ever stranded. `MergeTests.Every_word_of_the_merged_ingredient_…` holds
  it, and failed with the fix taken out.
- **"Does not contain" may not cite the regulatory list.** The law says what a food is made from, never that it is
  free of an allergen, so absence must rest on an editor's review (PC-61); the rule refuses the pair on `source`.
- **Synonyms are updated in place** by their place in the list, as PC-55 says, rather than deleted and added again.
- **Suggestions are ranked in SQL before the cut** to 200 candidates, by the order Business ranks in, so an exact word
  is never dropped behind 200 that sort ahead of it.

Declined, with the reason:

- **Move the version and state gating, the merge re-pointing and the starter's "an editor's work wins" check from the
  repository up to Business.** Each is a check made inside the write's own `SaveChanges`, so it holds under a race; a
  read in Business followed by a write could be overtaken between the two. Identity's preferences repository makes its
  stale check the same way (PC-46). Business still decides every rule (what is valid, what a merge takes, whether two
  disagree about an allergen); the repository refuses a write whose premise moved.
- **Make create idempotent.** A retried create answers `catalog.ingredient.key_taken.conflict`, which an editor reads
  as "it is there": the key is the editor's own, chosen for the purpose, so a replay cannot create a second one.
- **Ask before clearing a "contains" answer.** `ConfirmService` does not exist yet (below).

## Known gaps, accepted for now

- **The end-to-end journey grants the Editor role by writing to Identity's `AccountRoles` table.** There is no route
  to grant a role until the user-management prompt (AD-06), and no service does this: it is the test fixture standing
  in for that route. It goes when the route exists.
- **The two races inside one repository call are tested through the sequential paths, not end to end**, as RP.0.7
  recorded for preferences: a stale version, a taken key and a taken word are each tested, but not a concurrency
  exception thrown between the check and the write.

- **No audit of catalogue edits** (PC-62) until RP.3.1.
- **One density per ingredient.** Sifted against packed flour, chopped against whole onion, and a weight per item
  ("one egg is 50 g") are RP.2.2's to add if conversion needs them.
- **No in-app "discard changes?" question.** `ConfirmService` does not exist yet, as RP.0.7 recorded; the editor warns
  on reload or close and says "Unsaved changes" beside Save, and the merge drawer closes without asking (it holds only
  a choice, nothing typed).
- **Identity keeps its own allergen and diet lists** until it subscribes to Catalog's events (PC-60).
- **No lookup cache.** Each lookup is one indexed read of `IngredientLookupKeys` (two when the plural rules run); a
  cache waits for a measured need.
- **The migration was applied by the end-to-end run's MigrationService on SQL Server 2025**; the service's own tests run
  on SQLite, which has no schemas.
