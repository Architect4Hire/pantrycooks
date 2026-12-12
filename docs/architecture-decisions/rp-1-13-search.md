# RP.1.13 Full-Text Search Decisions

Decisions taken while building the Search service and PantryCooks' first search (RP.1.13, SR-01): full-text search
over every published recipe's title, ingredients, tags and byline, with typo tolerance and synonyms, fed from Recipes'
outbox, and the search page from `search.html` without its filters panel. They continue the numbering of
[`rp-1-12-seo.md`](rp-1-12-seo.md). The owner approved the engine, its cost and the index schema before
implementation, and chose on three questions: the engine is Meilisearch (PC-176), the byline is the source's label
until bylines exist (PC-181), and the page has no filters panel yet (PC-182).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-176 | The engine is Meilisearch, behind Search's own gateway; a container locally, Meilisearch Cloud or the same image in production | Decided by the owner |
| PC-177 | Search keeps its own copy of the published recipes in SQL; the index is built from it by the Worker and is disposable | Decided |
| PC-178 | Recipes publishes `Recipes.RecipeVersionPublished.v1` from its outbox on every change to what a published recipe shows | Decided |
| PC-179 | Search fills its copy once from Recipes' internal read, resumably; after that the events keep it | Decided |
| PC-180 | The index's synonyms are Catalog's ingredient words, and nothing else | Decided |
| PC-181 | The byline is the source's label until bylines exist; Search holds no account | Decided by the owner |
| PC-182 | The search page is a library: toolbar, the search as a token, the count, cards, "Load more"; no filters panel yet | Decided by the owner |
| PC-183 | A search pages by an opaque cursor, no further than the engine's 1,000 hits | Decided |

```text
Recipes   any change to a published recipe → outbox: Recipes.RecipeVersionPublished.v1 { recipeId, revision, ... }
          Recipe.PublicRevision (new column)            GET /internal/v1/recipes/published?after={id}   service tokens
Search    Api     consumers: Recipes.RecipeVersionPublished.v1, Catalog.IngredientChanged.v1, Catalog.TaxonomyTermChanged.v1
                  → search.RecipeDocuments (+Terms), search.Ingredients, search.TaxonomyTerms
                  → outbox: Search.IndexRecipes.v1 { recipeIds }, Search.SyncSynonyms.v1   (queue: search-indexing)
                  GET /api/v1/search/recipes?q=&sort=relevance|quickest|newest&cursor=&limit=   anonymous
                  backfill at start: Catalog every time; Recipes until it has once completed (search.BackfillProgress)
          Worker  search-indexing → Meilisearch `recipes` index; at start: create, settings, synonyms, rebuild if empty
AppHost   search-index (getmeili/meilisearch:v1.60.1, data volume), search-index-master-key (generated)
          search-api, search-worker; recipes-events/search, catalog-events/search; search→recipes, search→catalog
          ssr.WithReference(search-api)
Gateway   search → Search, public-read limit
Web       /search   resolver → ready | invalid (400) | unavailable (503, Retry-After); noindex
          home: a GET search form
```

## PC-176 The engine is Meilisearch

**Decision.** Search's index is Meilisearch (MIT, Community Edition), reached only through `ISearchIndexGateway`
(`MeilisearchIndexGateway`), so no engine type leaves that file (`.claude/rules/external.md`). Locally it is the
`getmeili/meilisearch:v1.60.1` container through `CommunityToolkit.Aspire.Hosting.Meilisearch` 17.0.0, pinned rather
than the toolkit's own default (v1.54.0). Its master key is a generated, persisted secret parameter. Only Search's Api
and Worker are given it.

**Why.** The owner chose it from four, compared on 2026-12-12 against first-party pages:

| | Meilisearch | Elasticsearch | Azure AI Search | SQL Server, built ourselves |
| --- | --- | --- | --- | --- |
| Typo tolerance, synonyms | built in, on by default | built in | built in | to build |
| Local from a clean clone | ~100 MB container | ~1 GB container | no emulator | full-text search is not in the SQL container image; the fuzzy functions are preview on CU9 |
| Aspire 17 package | yes (Community Toolkit 17.0.0) | none on NuGet past 13.3.0 | yes, but provisions in Azure | — |
| Hosted, about 1M recipes | Cloud S–M ~$29–58/mo + ~$5 disk | Hosted Standard $99/mo | Basic $74/mo, S1 $245/mo | $0 more, most work |

**What it costs.** No high availability on the Community Edition (replication and sharding are Enterprise or Cloud).
Search down degrades search only: the recipe page never calls it. Ranking is rule-based (words, typo, proximity,
attribute, sort, exactness), not BM25. A query reads ten words. Pantry ranking (RP.6.x) will re-rank the engine's top
hits in Search's own code.

## PC-177 Search's own copy, and a disposable index

**Decision.** Search keeps, in the `search` schema, its copy of every published recipe as Recipes last described it
(`RecipeDocuments`, `RecipeDocumentTerms`), and copies of Catalog's ingredients (`Ingredients`) and taxonomy terms
(`TaxonomyTerms`). A consumer writes the copy and, in the same transaction, the command to index what changed
(`Search.IndexRecipes.v1`, batches of 200) on Search's own `search-indexing` queue. The Worker builds each document from
the copy (`SearchDocuments.Build`, pure) and writes it. When the Worker starts it creates the index, applies its
settings and synonyms, and rebuilds every document from the copy if the engine holds none.

**Why.** "Index updates never run on a request thread", and the index can be rebuilt without asking Recipes: a lost
volume, a settings change or a change of engine is a rebuild from SQL. Search's tables are published content and
platform reference data only, with no owner key.

**The document.** `title` › `ingredients` (each line's text) › `tags` (active terms' names) › `byline` › `summary` are
searchable, in that weight order. `totalMinutes` and `publishedAt` are sortable. `ingredientIds` and `termKeys` are stored
for RP.1.15 and RP.1.16 and are not filterable yet: the prompt that filters makes a field filterable. A retired term is
never a tag (PC-132). The card's picture is stored ready to answer with, its sources in AVIF-WebP-JPEG order.

## PC-178 `Recipes.RecipeVersionPublished.v1`

**Decision.** Recipes writes the event to its outbox, in the change's own transaction, every time what a published
recipe shows changes: a publication, an editor's save of a published recipe (PC-108), the test kitchen's mark, a
line's confirmed or re-swept parse, a picture arriving again, and a picture erased with its account. One helper does
it, `RecipeDataLayer.StagePublicationAsync`: it raises the recipe's new `PublicRevision` and reads the recipe back
through the published read, inside the transaction, so the message is what was committed. A draft, and an imported or
AI-adapted recipe whatever its state, never stages one.

The event carries facts, not the aggregate: the slug, title, summary, source, each line's text with the ingredient its
**trusted** parse names, the term ids, total time, difficulty, tested, the hero picture's renditions and the dates. No
author (PC-181), and no diet or allergen tags, which RP.1.16 adds as an optional field.

**Why a revision of its own.** `Version` is the editors' concurrency token, and a re-swept parse or an erased picture
changes the public face without moving it. Every message must order after the one before, so a consumer applies only a
newer revision, in any delivery order.

**Not here.** `RecipeHidden`: no recipe can leave the public yet. The prompt that makes hiding or retiring reachable
(RP.3.2) publishes it, and Search's Worker takes the document out.

## PC-179 Filling the copy once

**Decision.** Recipes answers `GET /internal/v1/recipes/published?after={id}`, a hundred ids at a time in id order, each
published recipe as the event would carry it, service tokens only. It pages on the ids it read, not on the recipes it
kept, so a recipe that leaves the public mid-sweep never ends it. Search's Api reads it when it starts **until the fill
has once completed**: each page's copies, its indexing command and how far the fill has read (`search.BackfillProgress`)
are one transaction, so a fill that fails or is restarted part-way resumes after the last page it committed. Catalog's
ingredients and terms are read every time, as Recipes does (PC-130, PC-141). All are applied by the event's rule. Both
reads are edges in the AppHost's `internalCalls`.

**Why.** Recipes' outbox delivers every change at least once, so once the copy has been filled the events keep it
current. The read is for a first deployment, and for recipes published before RP.1.13 (revision 0). A first version
filled "only an empty copy", which the architecture review showed would take a part-filled copy for a finished one.

## PC-180 Synonyms are Catalog's

**Decision.** Every word of one active Catalog ingredient means each of its others — "courgette" and "zucchini", their
plurals, "coriander leaves" and "cilantro" — and the index holds exactly those (`SynonymSets`). A retired or merged
ingredient adds nothing. A word held by two active ingredients means neither (`Catalog.IngredientChanged.v1`'s own
rule). A word's synonyms stop at the engine's 50. A change to any ingredient's words or state writes
`Search.SyncSynonyms.v1`, which replaces the whole set.

**Why.** There is one list of synonyms in PantryCooks, and Catalog's editors keep it. A second list in Search would
drift.

## PC-181 The byline is the source's label

**Decision.** Until bylines exist (RP.4.3) and profiles (RP.3.9), the searchable "author" is the source's label:
"PantryCooks editors", "PantryCooks community", "PantryPress", "CreatorPantry". It is indexed and shown on the card.

**Why.** The owner's choice. No author's name is public anywhere yet, and an author's account id is not a public fact.
So Search holds no account data and is not a participant in an account's deletion. The prompt that indexes a byline
joins the deletion workflow in that same change (`SearchAccountData`).

## PC-182 The search page

**Decision.** `/search` is a **library**: the page head; a toolbar with `pc-search-field`, the order in
`pc-select-field` (Best match, Quickest, Newest), and Search; the search in force as a removable `pc-token-chip`; the
answer's count as the list shell's heading; a `ul[pcCardGrid]` of `pc-recipe-card` (picture, Tested, time, level, the
byline as an inline fact); and "Load more" in the pager. It is server-rendered and works with JavaScript off: the form is
a plain GET, and "Load more" is a link to the next page. With JavaScript, a new search and a new order navigate within
the app, and "Load more" appends the next page and moves focus to its first new card's title. The home page has a
search form.

A refused request is a **400** page and a Search that did not answer a **503** with `Retry-After`. Every search page is
`noindex`: internal search results are not a page to index. Hubs (RP.1.18) are the crawlable lists.

**Not here.** The filters panel: ingredients (RP.1.15), facets (RP.1.16), the pantry switch and its ranking (RP.6.x),
saving a search (SR-06). Top rated and Most made wait for ratings (RP.3.7) and made-its (RP.3.8). Save on a card waits
for the recipe box (RP.1.19).

## PC-183 Paging

**Decision.** A page of results hands back an opaque, versioned cursor (`o1:{offset}`, base64url), at most 48 results a
page (24 by default), no further than the engine's `maxTotalHits`, 1,000. A cursor this service did not write, the
first page's, or one at or past 1,000 is refused (`search.cursor.invalid`). The count is the engine's estimate, and the
page says "about" once it reaches what a reader can page to.

**What it costs.** The engine has no snapshot to page through, so a recipe published between two pages can push one
across a page's edge and a reader can see it twice or miss it once. Acceptable for a search page.

## Review

`@architecture-reviewer` raised one blocker, five warnings and five suggestions, and confirmed no index write on a
request thread, four gates keeping private recipes out, transactional staging on every path, and the boundaries.

- **Fixed:** the blocker, a backfill that stopped part-way and was then taken for finished (PC-179, with a test); the
  internal read paging on kept recipes rather than ids read; the engine's hit type reaching Business (it is mapped in the
  gateway now, to `IndexResult`); a term's key or facet change not re-indexing; tests for a refused publication staging
  nothing and for a picture that arrives again.
- **Recorded:** the relevance fixtures need an engine and are skipped without one (they were run, 15 of 15, before and
  after the fixes); the image and package pins were checked against first-party pages on 2026-12-12 (PC-176); the master
  key is shared (Known gaps); the byline makes "PantryCooks" match every editorial and community recipe, which is the
  owner's choice (PC-181); removal arrives with `RecipeHidden` (PC-178).

`@design-review` raised no blocker, four warnings and ten suggestions.

- **Fixed:** a "Load more" answer that lands after a new search is dropped; focus goes to the new title when the search
  token is removed; no breadcrumb (search sits under no page); the list draws its loading state and the Search button
  is busy while a new search is on its way; "No recipes yet" when nothing was searched for; a modified click on "Load
  more" opens the page as a link does; "Try again" when Search did not answer; the token group is "Current search"; the
  home form's comment. Each has a spec where it can.
- **Declined:** a condition around the byline fact (the server always sends one); naming the sort only when it is not
  the default (the select must keep its name to work without JavaScript); the status line's size (it is not body
  copy); drawing the summary (the card has no description slot; it is decoded for the slot RP.1.17 adds).

## Verification

- Search: **60 tests**, 45 run on every build (projection, ordering, private sources dead-lettered, term renames,
  synonyms, backfills, the document, bootstrap, query bounds, paging, HTTP problems, guards, OpenAPI and event
  snapshots) and **15 relevance fixtures** (`Relevance/Fixtures/relevance-v1.json`), which run against a real engine
  when `PANTRYCOOKS_SEARCH_ENGINE` names one. All 15 passed against `getmeili/meilisearch:v1.60.1`: a typo, Catalog's
  one- and two-word synonyms, tags, the byline, a title outranking an ingredient line, word order, and a retired
  ingredient's words meaning nothing.
- Recipes: the event on every path that should stage it and none that should not, private sources never, the internal
  read paged and service-only; snapshots regenerated, additive.
- Platform: the application model, subscriptions, internal-call edges and SSR references.
- Web: page specs for the decoder, the words, the API service, the resolver's statuses and the page.

## Known gaps

- **Not run against a live AppHost.** The services, the emulator and the engine have not run together yet.
- **No `[OperationLimit]`** on the search route: `LimitedOperation` does not exist yet. The gateway's public-read limit
  applies.
- **The Api and the Worker share the master key.** A search-only key for the Api is a deployment change, made with
  the deployment prompt.
- **No Lighthouse figures** for the search page, and no load test: the 1M-recipe p95 is RP.1.14's.
