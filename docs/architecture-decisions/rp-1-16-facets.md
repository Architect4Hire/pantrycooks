# RP.1.16 Search Facet Decisions

Decisions taken while adding facets to the recipe search (RP.1.16, SR-03): time, diet, allergens, cuisine, course,
equipment and difficulty, each value with its count, as `search.html` lays them out. They continue the numbering of
[`rp-1-15-ingredients.md`](rp-1-15-ingredients.md). The owner approved the facet list and the count rules before
implementation and chose on three questions: rating and calories left out and recorded (PC-195), the full tag
freshness — the event, an override's own publication and a sweep for a changed Catalog answer (PC-196, PC-197) — and
one value at a time for cuisine, course and equipment, each a native select (PC-200).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-195 | Seven facets; rating waits for RP.3.7 and calories for RP.10.11, rather than shipping a filter with nothing behind it | Decided by the owner |
| PC-196 | A recipe's diet tags and allergen flags travel on `RecipeVersionPublished`, by a reviewed exception to the event guard | Decided by the owner |
| PC-197 | A changed Catalog answer queues the ingredient, and a sweep publishes its recipes again a page at a time | Decided by the owner |
| PC-198 | Search's copy has a version; a shape that gains a fact is filled from Recipes once more | Decided |
| PC-199 | The taxonomy values a facet offers are held between searches, not read on each | Decided |
| PC-200 | Each facet filters positively; a count drops that facet's own choice and keeps every other filter | Decided by the owner |
| PC-201 | What this prompt leaves to others | Decided |

```text
Recipes   RecipeVersionPublished.v1 + dietTags[], allergenTags[] { key, state }      (optional; the states in effect)
          RecipePublication.ToEvent → RecipeMapping.AdminTags: the page's own computation, the page's own record
          SetTagOverrideAsync → WriteThenStageAsync          an override and its clearing publish the recipe again
          recipes.RecipeTagRefreshes (IngredientId, QueuedAt, ResumeAfterRecipeId)   migration RecipeTagRefreshes
          IngredientProjectionRepository.StageAsync → IngredientStage { Applied, FactsChanged }
          TagRefreshSweep (Api, 2 min then every 5)  → IRecipeTagFacade.SweepTagRefreshesAsync → 100 recipes a page
          GuardTests reviewedReferenceFields: Recipes.RecipeVersionPublished.v1.{DietTags,AllergenTags}

Search    Api     GET /api/v1/search/recipes?…&time=30&diet=vegan&without=milk&cuisine=italian&course=…&equipment=…&difficulty=easy
                  RecipeSearchViewModel (one [FromQuery] shape, every parameter named); SearchFacets, FacetSelections
                  answer + facets[] { facet, label, multiple, values[] { value, label, count, selected } }
                  search.RecipeDocuments + DietTags, AllergenTags, CopyVersion                 migration RecipeFacets
                  TaxonomyFacetValues: the active terms held 30 s, behind the data layer
          index   filterable + termKeys, timeBands, diets, freeOf, difficulty; maxValuesPerFacet 1000
                  DocumentVersion 3 → rebuild "index-v3"; CopyVersion 2 → recipe fill "recipes-v2"
                  one MultiSearchAsync beside the main query: one count query per facet narrowed by
          Load    10% of the mix names facets; library v4 (time bands, diets, free-of, equipment terms)
Web       pc-checkbox + name/value and count/countLabel; showcase
          /search  Filters › Total time, Diet, Leave out allergens, Cuisine, Course, Equipment, Difficulty
                   boxes where values stack, a native select where one answers; a plain GET and "Apply filters"
```

## PC-195 Seven facets, and the two that wait

**Decision.** The prompt names nine facets. Seven ship. **Rating** waits for Community's reviews (RP.3.7, which owns
the aggregate) and **calories** for nutrition per serving (RP.10.11, which computes it): Search holds neither figure,
and neither is a fact any recipe in the index carries.

**Why not ship them empty.** A facet with nothing behind it is a filter that silently matches nothing — a cook picks
"4 stars and up" and the library appears to empty. Offering a control that cannot work is worse than not offering it.
`SearchFacets` is the one place that says which facets exist, so each slots in beside the others without a breaking
change: a new parameter and a new entry in the answer's `facets` list, both additive.

**What is not in the mockup's panel either.** `search.html` also draws "Test-kitchen tested only", "Has video" and
"One pan or pot" under a **More** group. The first is a fact the index already holds (`tested`) and the other two are
not; none is in the prompt's list, so all three wait for the prompt that asks for them.

## PC-196 The tags travel on the recipe's event

**Decision.** `RecipeVersionPublishedV1` gains two optional fields, `DietTags` and `AllergenTags`, each a list of
`{ key, state }`: every diet and all nine allergens, always, in the state **in effect** — computed from the recipe's
ingredients, or a moderator's override that has not lapsed. Null from a producer that predates them, which a consumer
reads as nothing known.

They are computed by `RecipeMapping.AdminTags`, the same code and the same record the public page is drawn from, so
**the event can never say more than the page does**. Search stores them in its copy and puts two fields in the
document: `diets`, the diet keys whose state is `suitable`, and `freeOf`, the allergen keys whose state is
`does-not-contain`. Nothing else reaches either: a tag that is not confirmed is not in the document, which is how the
prompt's restriction is kept — leaving out an allergen leaves out a recipe that is not confirmed for it, and asking
for a diet leaves out a recipe that is not confirmed for it, by the same rule (PC-149).

**The event guard is narrowed, not loosened.** `EventContract.Differences` refuses any message field whose name
contains "allergen" or "diet", which keeps a *member's* own diets and allergens inside Identity and Household
(`.claude/rules/tenancy.md`). A recipe's tags are a fact about a food, with no account, household or person in them —
platform reference data, as Catalog's own ingredient answers are (PC-155) — so the two fields are named in Recipes'
`reviewedReferenceFields`, field by field, with the reason beside them. They were **not** renamed to slip past the
guard, and every other field with those words in any service's events is still refused.

**Why not compute them in Search.** Search holds each line's canonical ingredient already, so it could ask Catalog
for the answers — but not for a moderator's override, which is Recipes'. Copying RP.1.9's rules into Search would give
two services two readings of whether a recipe is free of milk, and sooner or later they would disagree. One owner, one
answer, published.

## PC-197 A changed Catalog answer queues the ingredient; a sweep publishes its recipes again

**Decision.** A recipe's tags are computed on every read and stored nowhere (PC-149), so three things move them and
only the first used to publish anything:

1. its lines, parses, publication or picture change — already staged an event (PC-178);
2. a moderator **sets or clears an override** — `SetTagOverrideAsync` now stages one too, a clearing included, because
   putting the computed state back is as much a change as taking it away. One recipe, in the override's own
   transaction;
3. **Catalog changes what an ingredient contains or suits** — nothing in any recipe changes, and no event is raised.

For the third, `recipes.RecipeTagRefreshes` holds one row per ingredient whose answers have moved, written by the
projection in the **same transaction** as its own change and only when the answers really differ: a rename or a new
word moves no tag. `TagRefreshSweep` then works through the queue, 100 recipes a page, each page its own transaction
with the place reached written beside the events; a pass that stops resumes there, and a further change clears that
place, because the recipes the pass has already been through carry the answers it started with. A row is deleted when
its pass finishes, so an ingredient is never read again until its answers change once more. The affected recipes are
those with a **trusted-parse** line naming the ingredient **or any duplicate merged into it**, since a merged line is
judged by its survivor's answers.

**Why not fan out in the consumer.** The handler runs in one transaction with its inbox row, and "salt" is a line of
thousands of recipes: one correction would write thousands of events in one transaction. The queue is what makes the
work bounded and resumable without making the consumer slow or unreliable.

**Why this is not a known gap.** Without it, the index goes on saying a recipe is free of milk after Catalog has said
it is not. `.claude/rules/recipes.md` does not allow that staleness, and it is the one kind that could tell a cook
they may go ahead.

## PC-198 Search's copy has a version

**Decision.** `ProjectionShape.CopyVersion` is 2, and `search.RecipeDocuments` carries it. A raised version does two
things: the recipe fill is **named** for it (`BackfillProgress.RecipesFill` → `recipes-v2`), so it runs once more and
reads every published recipe again from Recipes' internal API; and a page of that fill is applied **even though its
revision is the one the row already holds**, because the row is of the older shape.

**Why.** Recipes' events keep the copy current, but only for a recipe that changes. A recipe published a year ago
sends nothing, so its row would hold no tags and answer no diet facet — the facets would read 0 for most of the
library until each recipe happened to be edited. The same reasoning as RP.1.9's `catchesUpOnFacts` in Recipes'
own projection, and the same rule: newer, or the same version into a row that cannot hold what has arrived.

The migration defaults both tag columns to `[]` rather than to an empty string, so a row written before them reads as
nothing known — no diet suited, no allergen confirmed absent — which is the safe answer and the same one an
unanswered tag gives. `DocumentVersion` is 3 for the document's own new fields, and the Worker rebuilds the index from
the copy once, resumably, by RP.1.15's rule (PC-192). Whichever of the two runs first, the other follows: fewer
answers for a while, never a wrong one.

## PC-199 The taxonomy values are held between searches

**Decision.** Every search needs the active cuisine, course and equipment terms twice — to say which values a request
may name, and to put a word beside each count. They are a few hundred rows that change when an editor changes a term.
`TaxonomyFacetValues`, one per service, holds a reading for 30 seconds behind the data layer, which is where a
cache-first workflow belongs (`.claude/rules/backend.md`); one reader takes the reading and the rest wait for it
rather than each making the same query.

**Why.** It is the hottest route in the product and the budget is 300 ms at p95. The first run of the load harness
found the cost directly: a database read per search under 20 requests a second, which the harness' in-memory SQLite
answered with "database is locked". Production SQL Server would have served it, and would have served it a million
times for an answer that is the same every time.

**What it costs.** Thirty seconds of staleness on top of the lag the projection already has: a term an editor has just
retired may be offered for that long. It is the same kind of lag as the term's own event, and the recipes it describes
are re-indexed by that event, so the panel catches up with the library.

## PC-200 Positive filters, and counts that drop their own choice

**Decision.** **Every facet filters positively** — a recipe must carry the value. That is what makes the restriction
safe: leaving out an allergen is asking for the recipes Recipes has confirmed are free of it, so a recipe that is not
confirmed, and a document written before these fields existed, simply does not answer. RP.1.15's `EXISTS` guard is
needed only for the exclusions it added.

A diet and an allergen **stack**: "vegan and gluten-free" means both, and "no milk, no wheat" means neither, because
every one of those is something a cook cannot eat. A time band, a cuisine, a course, a piece of equipment and a
difficulty each answer one question, so a search may name one value of each; more is refused. A value the facet does
not offer is **refused** (`search.query.invalid` on that facet), not quietly ignored: a cook who follows a stale link
is told the filter is not a filter, rather than shown an answer that looks narrowed and is not. A retired term is
never offered, so a search cannot start using one.

**The count rule.** A facet's counts are computed with **every other active filter in force** and **that facet's own
choice set aside**, so the number beside a value a cook has not picked is what picking it would give, and the number
beside the one they did pick stays on the page. A facet with no choice is counted by the main query itself; each
facet with a choice costs one more engine query, with its own clause dropped — all of them in **one**
`MultiSearchAsync` beside the main search, so the cost is one extra round trip whatever their number. Every value
Search knows is answered, with **0** where the engine returned none: the engine omits an empty value, and a missing
count would leave the page to work something out. 0 is an answer, and it is what tells a cook a filter is not worth
picking.

The three taxonomy facets share one index field, `termKeys`, whose values are `facet:key`, so a cuisine never answers
a course and a facet added later (RP.1.18's hubs) needs no new field. `maxValuesPerFacet` is raised to 1,000, because
the engine's default of 100 is fewer than the 112 terms the starter taxonomy alone puts in that one field, and a
cuisine's count could have been left out of the answer for want of room.

**On the page**, the shape of a group comes from the server's `multiple`: a facet whose values stack is a column of
`pc-checkbox`es, each with its count; one that answers a question is a native `<select>` in `pc-select-field`, its
first option the "any" answer and each other carrying its count in its words — the owner's choice for cuisine, course
and equipment, and the same shape for time and difficulty. The panel is a plain `GET` form with the rest of the
search as hidden fields and an "Apply filters" button, so it narrows the results with no script at all; with script,
changing any control narrows them at once. What is on also shows above the results as removable `pc-token-chip`s.

## Verification

- Search: **116 tests pass**, 33 of them the relevance fixtures (`relevance-v1.json`, version 3: ten new facet
  queries, their expected recipes and their counts, including a facet counted without its own choice and a retired
  term that is never offered), against a real `getmeili/meilisearch:v1.60.1`. Recipes: **622 pass**, nine of them new
  for the tags on the event, the override's own publication and the refresh sweep.
- OpenAPI and event snapshots regenerated and read on both services: additive. Every query parameter is named with
  `[FromQuery(Name = …)]`, so the document still says `q`, not `Q` — binding is case-insensitive either way, but the
  document is part of the contract.
- Both migrations were generated and read; neither was run against SQL Server by hand (RP.1.15's was). Search's
  defaults the two tag columns to `[]`.
- Web: `npm run build` is clean; `npm test` passes under the page contract with no new exemption, **622 library** and
  **205 app** specs; Prettier and `dotnet format` are clean on everything this prompt touched.
- The page was looked at in a browser at 1440 and 393 wide, in light and dark, and at 200% zoom, served from this
  build against a stub of Search's answer. The panel folds to "Filters, 6 on" on a phone, no control is under 44px,
  and a counted box's accessible name reads "Gluten-free 182 recipes".

### The budget run did not pass, and the facets are not why

The run is beside this record (`rp-1-16-facets/search-load-local.*`), library v4, a million recipes:

| Stage | Rate | Requests | Errors | p50 | p95 | p99 |
| --- | --- | --- | --- | --- | --- | --- |
| steady (gated) | 20/s | 6,000 | **382 (6.37%)** | 27.1 ms | **198.5 ms** | 352.5 ms |
| headroom | 50/s | 3,000 | 2,217 | 23.3 ms | 224.2 ms | 1,191.0 ms |

It **failed its gate**: p95 held under the 300 ms budget, but at most 0.1% of requests may fail and 6.37% did, every
one of them the index not answering within the gateway's two-second ceiling.

**The machine was not quiet.** The owner's `aspire run` was up through the run — SQL Server, two MSSQL containers for
the Service Bus emulator, ClamAV, Redis, blob storage, Mailpit and a second Meilisearch — at a load average of 12 to
27 on twelve cores.

Two controlled measurements say the facets are not the cost:

- **By kind**, the searches that *name* a facet were among the fastest in the gated stage: p95 **88.7 ms**, against
  280.5 ms for several words, 230.5 ms for two words and 576.8 ms for a deep page — none of which names a facet.
- **The same mix straight at the engine at 20/s, with and without the counts**: 0.57% errors, p50 8 ms, p95 49 ms
  without; **0.91% errors, p50 13 ms, p95 34 ms with**. On an idle engine a count costs 1 ms at p50 and 20–40 ms at
  p95, and `maxValuesPerFacet` at 1,000, 200 or 100 makes no measurable difference.

So the counts add a millisecond or two per search, and the 6.37% is this machine's contention. **The figure to trust
is the scheduled job's** (`.github/workflows/search-load.yml`), which runs on a quiet 4-core runner; this prompt has
not produced a passing budget run, and that is recorded as a known gap rather than explained away.

## PC-201 What this prompt leaves to others

- **Rating and calorie facets** (PC-195): RP.3.7 and RP.10.11.
- **The mockup's More group** — tested only, has video, one pan — and its "Save this search", which is SR-04 (RP.6.5).
- **The pantry switch** at the top of the panel, which is pantry ranking's (RP.6.x).
- **Hubs** (RP.1.18, BR-02) read these facets through the same route; `termKeys` already carries every taxonomy facet.
- **A moderator screen** for tag overrides, and moving RP.1.9's record into RP.3.1's admin audit log.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.

## Known gaps

- **No passing budget run.** The gate failed on its error rate on a machine running the owner's whole AppHost; the
  evidence above says the facets are not the cause, but a clean run on a quiet machine has not been made. The next
  scheduled run is the calibration.
- **Neither migration was run against SQL Server by hand**, unlike RP.1.15's.
- **A select's accessible name carries its value**: `pc-select-field` wraps the select in its label, so "Cuisine" may
  read as "Cuisine, Italian (7)". It predates this prompt — RP.1.13's sort select has it too — and the fix belongs to
  the library's label wiring.
- **A single-control facet is named twice**: the group's legend and the select's own hidden label say the same word.
- **The tokens above the results are script-only.** With JavaScript off the panel's own controls are how a filter
  comes off, as they already were for the ingredients.
- **A count is a bare figure** beside its label for a sighted reader; the noun is said only to a screen reader.
- **Indexing a million recipes took 3.7 minutes**, against RP.1.15's 4.3 to 4.9: the facet fields are small beside the
  ingredient phrases.
- **Not run against a live AppHost** with the new Recipes, Search, Worker and both migrations together.
