# RP.1.6 Recipe Taxonomy Decisions

Decisions taken while giving a recipe its cuisine, course, meal type, occasion, season, main ingredient, technique
and equipment as managed taxonomy terms (RP.1.6, RC-06). They continue the numbering of
[`rp-1-5-recipe-times.md`](rp-1-5-recipe-times.md). The owner approved the taxonomy model and the seed terms before
implementation, and chose on the three questions the design could not settle: how Recipes first learns the terms,
what an omitted taxonomy does on a `PUT`, and whether a retired term is shown to a visitor.

Date: 2026-12-06.

| ID | Decision | Status |
| --- | --- | --- |
| PC-127 | Catalog owns the terms; Recipes projects them from `Catalog.TaxonomyTermChanged.v1` | Decided |
| PC-128 | The starter taxonomy: 112 terms written for PantryCooks, loaded once per version, each with its event | Decided by the owner (the terms) |
| PC-129 | A recipe names its terms by key, per facet, at most ten to a facet; Recipes stores Catalog's term id | Decided |
| PC-130 | Recipes backfills the projection from Catalog's internal read every time it starts | Decided by the owner |
| PC-131 | The `PUT` replaces the terms; a retired term may be kept, never added | Decided by the owner |
| PC-132 | A visitor never sees a retired term; an editor sees it marked | Decided by the owner |
| PC-133 | What this prompt leaves to others | Decided; the terms' changes and a merge are RP.4.5's (PC-391, PC-392) |

## PC-127 Catalog owns the terms; Recipes projects them from `Catalog.TaxonomyTermChanged.v1`

The prompt names one service, Recipes, but `.claude/rules/services.md` gives **taxonomy** to Catalog, and the
prompt that lets editors create, rename, merge and retire terms (RP.4.5, AD-04) is Catalog's. Terms kept in
Recipes would have had to be moved there in RP.4.5, with every reference to them. So the change touches two
services, and the contract between them was named before anything else (`CLAUDE.md`, "Usage"):

```text
Catalog.TaxonomyTermChanged.v1   { termId, facet, key, state, version, names[{ locale, name }] }
catalog-events/recipes           filtered to that one event type, unordered
```

The event carries the whole term as it now stands, so a consumer writes its row from the message alone. `version`
rises with every change to the term and is what the projection orders by (`ProjectionGuard`), which is why the
subscription needs no session: a message that arrives late is simply older. It carries no account, no household and
nothing anyone wrote about themselves — a term is platform reference data.

This is Catalog's first event. PC-60 designed `IngredientChanged` and `IngredientsMerged`; they still wait for their
first subscriber, and `events-v1.json` now holds one event rather than none.

**Catalog:**

```text
catalog.TaxonomyTerms       Id · Facet (40) · Key (60, unique within its facet) · State · Version · CreatedAt · UpdatedAt
catalog.TaxonomyTermNames   (TermId, Locale) · Name (80)
GET /api/v1/catalog/taxonomy?facet=&locale=          anyone; active terms by facet, ordered by name
GET /internal/v1/catalog/taxonomy-terms              service tokens only; every term in every state
```

The eight facets are a closed list in `Catalog.Contracts` (`TaxonomyFacets`), because a facet travels in the event
and is what a consumer files a term under. A key follows the ingredient key's rule (lower-case words joined by single
hyphens), is unique within its facet and never changes: it is what an editor names a term by, and what a hub's URL
(BR-02) will be built from. A key may repeat across facets — `snack` the course and `snack` the meal type are two
terms.

**Recipes:**

```text
recipes.TaxonomyTerms         projection: Id (Catalog's) · Facet · Key · State · Version   (Facet, Key) unique
recipes.TaxonomyTermNames     (TermId, Locale) · Name
recipes.RecipeTaxonomyTerms   (RecipeId, TermId) · Position   recipe side cascades, term side restricts
```

The projection exists for the reason `RecipePictures` does (PC-100): a save is checked against it without putting
Catalog on the editor's write path, and a recipe page draws its terms from the recipe's own answer without a second
call on the render path (`.claude/rules/seo-ssr.md`). A projected term is never deleted, because Catalog never deletes
a term in use (AD-04); the link's restricting foreign key says so in the schema.

A facet or a state a later Catalog adds is kept and offered nowhere. A state Recipes has not been taught (RP.4.5's
`merged`, say) is treated as one a recipe may not be given and a visitor is not shown, which is the safe reading of
a word it does not know (`.claude/rules/messaging.md`, "Versioning").

## PC-128 The starter taxonomy: 112 terms written for PantryCooks, loaded once per version, each with its event

The owner approved this list, written for PantryCooks rather than taken from a source with its own licence:

| Facet | Terms |
| --- | --- |
| cuisine (24) | american, british, cajun-creole, caribbean, chinese, eastern-european, filipino, french, german, greek, indian, irish, italian, japanese, korean, latin-american, mediterranean, mexican, middle-eastern, north-african, southern, spanish, thai, vietnamese |
| course (9) | appetizer, soup, salad, main-dish, side-dish, bread, dessert, drink, sauce-condiment |
| meal-type (5) | breakfast, brunch, lunch, dinner, snack |
| occasion (18) | weeknight, meal-prep, entertaining, potluck, picnic, game-day, birthday, date-night, christmas, thanksgiving, easter, hanukkah, passover, lunar-new-year, ramadan, diwali, fourth-of-july, halloween |
| season (4) | spring, summer, fall, winter |
| main-ingredient (19) | chicken, turkey, beef, pork, lamb, fish, shellfish, eggs, tofu-tempeh, beans-legumes, pasta, rice, grains, potatoes, vegetables, mushrooms, cheese, fruit, chocolate |
| technique (17) | baking, roasting, grilling, broiling, pan-frying, deep-frying, air-frying, sauteing, stir-frying, braising, stewing, slow-cooking, pressure-cooking, steaming, poaching, smoking, no-cook |
| equipment (16) | slow-cooker, pressure-cooker, air-fryer, dutch-oven, cast-iron-skillet, sheet-pan, stand-mixer, food-processor, blender, grill, wok, baking-dish, loaf-pan, muffin-tin, springform-pan, sous-vide-circulator |

No brand names. A **main ingredient is a label to browse by, never a canonical ingredient**: nothing about
allergens, diets or a pantry is decided from it, and "shellfish" here says what a dish is mostly made of, not what it
is free of.

It is code (`Managers/Taxonomy/StarterTaxonomy.cs`) and loads the way the starter catalogue does (PC-56): behind
startup, by the same `StarterCatalogueLoader`, once per version (`catalog.StarterImports`, `taxonomy-2026.12.1`). A
term is added only when its facet has no term with its key, so an editor's work in RP.4.5 is never overwritten. Each
term is held to the rule every term is (`TaxonomyBusiness.Problem`), and a test holds the whole list to it.

**Each term is born with its event**: the terms, one `TaxonomyTermChanged` per term and the import record are one
`SaveChanges`. A load that fails writes none of the three, and two instances loading at once are decided by the
import record's key. A migration's seed data was not used, because it cannot write the outbox and would overwrite
RP.4.5's edits on the next migration that touched it.

## PC-129 A recipe names its terms by key, per facet, at most ten to a facet; Recipes stores Catalog's term id

```text
POST/PUT /api/v1/admin/recipes   taxonomy { cuisines[], courses[], mealTypes[], occasions[], seasons[],
                                            mainIngredients[], techniques[], equipment[] }      — keys
GET  /api/v1/recipes/{slug}      taxonomy { cuisines: [{ key, name }], … }        every facet a list, never null
GET  /api/v1/admin/recipes/{id}  taxonomy { cuisines: [{ key, name, retired }], … }
```

An editor sends **keys** because they are what never change when a term is renamed, and what a person reads. Recipes
stores **Catalog's term id**, because identifiers that cross services are opaque ids (`.claude/rules/services.md`),
and reads the key and the name from the projection, so a rename in Catalog reaches every recipe without a save.

Each facet's list is ranked: the first cuisine named is the one the recipe is most, and `Position` keeps that order.
A save that reorders keeps each term's row and moves its place.

Refused under `recipes.recipe.invalid`, each under the path of the key it is about (`taxonomy.cuisines[1]`), and
answered with every other problem in the content at once:

- a key that is not one — `Italian`, `italian food`, blank, null — checked before anything is looked up, and never
  repeated back longer than 40 characters;
- a key named twice in one facet, at its second place;
- more than ten in one facet, on the facet (`taxonomy.cuisines`);
- a key that is not a term of **that** facet in the projection — including one whose event has not arrived yet,
  which Recipes cannot tell apart from one that does not exist, and says the one thing it knows;
- a retired term the recipe does not already have (PC-131).

No new error code and no new route, continuing PC-110 and PC-114.

## PC-130 Recipes backfills the projection from Catalog's internal read every time it starts

The owner chose a backfill in this prompt rather than relying on the event alone. Every term is born with its event
(PC-128), so with a perfect broker the event would be enough. The emulator is not one: a message dispatched to it
and lost before Recipes reads it would leave a term Recipes never hears of, and an editor refused a cuisine that
Catalog offers, until someone noticed.

So when Recipes starts, `TaxonomyBackfill` reads every term from `GET /internal/v1/catalog/taxonomy-terms` and
applies each by the event's own rule — only when its version is newer than the projection's. A delivery and the
backfill carrying the same version meet without either undoing the other, in either order. The backfill is one
`SaveChanges`, all or nothing. It runs behind startup and retries with backoff while Catalog cannot be reached: Recipes
starts without waiting for Catalog, which it never waits for (`.claude/rules/aspire.md`).

This is **the first synchronous call one PantryCooks service makes of another**, so it used the building blocks
RP.0.3 built and nobody had yet: `AddServiceIdentity` (Recipes' credential at the gateway's token endpoint),
`AddInternalServiceClient<CatalogInternalClient>` (service discovery, a `token_use=service` token for Catalog's
audience, the standard resilience policy and a five-second ceiling), and the AppHost's `internalCalls` edge
`(recipes, catalog)`, which is both the service reference and the gateway's permission to mint that token. The typed
client is in `Catalog.Contracts`; Recipes calls it only from `Gateways/Catalog/CatalogTaxonomyGateway.cs`.

It is one hop, made by the service for itself and never inside anyone's request, so the one-hop rule and the
"never chain" rule are both kept trivially.

## PC-131 The `PUT` replaces the terms; a retired term may be kept, never added

The owner chose PC-126's rule over PC-116's: a `PUT` replaces, so an omitted `taxonomy`, or a facet left out of it,
clears those terms. They are not PC-116's exceptions because a term can be chosen again — with one exception the
owner accepted: a **retired** term that a save drops cannot be added back, because a retired term is not offered.

A recipe that has a term when Catalog retires it keeps it while its saves send it back. Without that, retiring a
cuisine would make every recipe that has it impossible to save until an editor removed it, which is not what an
editor fixing a typo in the title means.

## PC-132 A visitor never sees a retired term; an editor sees it marked

The public read leaves out every term that is not `active`: a term that is no longer offered is one a visitor can no
longer browse by, and a chip that leads nowhere is worse than none. The editors' read shows it with
`retired: true`, so the editor knows why it is not on the page and can decide whether to drop it.

## PC-133 What this prompt leaves to others

- **No schema.org markup.** `recipeCuisine`, `recipeCategory` and `keywords` belong to RP.1.12 (NF-06), with the rest
  of the recipe's JSON-LD.
- **The family schema (PF-04) has no taxonomy fields.** Adding them is a new minor version of a released schema,
  which `FamilySchemaVersionTests` governs; that is the prompt that next needs them, not this one.
- **Recipes publishes nothing new.** Search will want a recipe's terms for its facets (SR-03); they travel on
  `RecipeVersionPublished` when Search subscribes to it.
- **No `[OperationLimit]`**, the same gap every prompt since RP.0.8 has recorded.
- **No editor screen.** RP.1.2–RP.1.5 shipped no recipe editor either; the routes are what RP.1.10 (RC-12) builds on.
- **Only a term's creation publishes today.** The contract says "created, or changed", and RP.4.5 owes the rest:
  every rename, retirement or other change to a term raises its `Version` by one and writes
  `TaxonomyTermChanged` in the same transaction, or Recipes' projection — and every recipe page — keeps the old
  term until Recipes next restarts. A merge needs its own event, because a projection that only learns the source is
  `merged` cannot rewrite the recipes that name it.

## Review

`@service-boundary-auditor` found no blocker. **One warning was a defect and is fixed:** a term that cannot be kept
(an empty facet, key or state, version 0, a bad name) was completed and logged, so the dead-letter monitoring
`.claude/rules/messaging.md` relies on would never have seen it. The consumer now dead-letters it with its reason;
Business answers `TermApplication.Unprojectable`, and the consumer, which owns the transport, throws. The backfill
still skips such a term with an error, because it has no queue to dead-letter to. Its suggestion that only a term's
creation publishes today is recorded under PC-133 as RP.4.5's to finish. It confirmed the references, the schemas,
the same-transaction outbox, the inbox, the version guard, the one hop, the internal route's tokens, the topology
and the gateway route, which `/api/v1/catalog/**` already covers.

`@test-gap-analyzer` found thirteen things. **Six are closed:**

- the same dead-letter defect, whose test had pinned the wrong behaviour and now asserts `DeadLettered`;
- a term with no name in the default locale was projected and would have been drawn as its bare key — it is now
  refused like any other unprojectable term, and tested;
- nothing held Recipes' eight facets to Catalog's list, so a facet Catalog adds would have been silently dropped; a
  test now holds the rules, the request model and both read models to `TaxonomyFacets.All`, in order;
- the Gateway's mapping of Catalog's JSON was only ever exercised through a stand-in; it is now read from the
  payload Catalog writes, unknown field included;
- Catalog's rollback test accepted any exception; it now requires the save's `DbUpdateException` and checks the
  first term of the failed batch is absent;
- a taxonomy of the wrong JSON shape over HTTP is now shown to be a 400 naming the field, never a 500.

**Recorded rather than changed** (Known gaps below): a save racing a retirement, the backfill racing a delivery of a
new term, the two hosted retry loops, a publish that does not re-check a draft's terms, a projected row conflicting
on its key, and Recipes accepting a one-character key Catalog never issues (it is refused as "not on the list").

## Known gaps

- **The recipe journey was extended but not run in this session**: it needs Docker and `aspire run` stopped, and
  `aspire run` was live. It now reads Catalog's starter cuisines through the gateway, creates the recipe with four
  terms — waiting out the 400 on the taxonomy alone until Catalog's terms reach Recipes by the event or the backfill,
  whichever is first — reads them back by key and name, and reads them cleared after the rename's `PUT`.
- **No `CHECK` constraint** on a term's state or a link's position, the question about every table that RP.1.4 and
  RP.1.5 recorded.
- **A save racing a retirement.** A term's offer is checked against the projection before the save's transaction, so a
  retirement applied between the check and the write lets a recipe gain a term that was just retired. The cost is
  bounded by PC-132 — a visitor never sees it, and the editor sees it marked — and it is the same check-then-write
  window RP.1.2's picture check has. Closing it means reading the projection inside the save's transaction.
- **The backfill racing a delivery of a new term.** If an event inserts a term between the backfill's read and its
  one save, the save fails on the key and rolls back whole; the hosted loop retries, and the guard then skips that
  term. Reasoned, not tested: SQLite on one connection cannot interleave the two.
- **The hosted loops are not tested themselves** — `TaxonomyBackfill`'s retry and `StarterCatalogueLoader`'s, as
  RP.0.9 left the latter. Both are tested through the facades they call.
- **Publishing does not re-check a draft's terms**; a term retired since the save stays on the recipe and is hidden
  from visitors (PC-132).
- **A projected row conflicting on (facet, key) under another id** would fail every backfill. Catalog never reuses a
  key, so it would mean a defect upstream; the failure is loud (logged, retried), not partial.
