# RP.1.18 Category Hub Decisions

Decisions taken while building PantryCooks' category hubs (RP.1.18, BR-02): a crawlable page per cuisine, main
ingredient and occasion, each with its own landing copy and a grid of recipes, plus the browse page that lists them
all. They continue the numbering of [`rp-1-17-home-feed.md`](rp-1-17-home-feed.md). The owner approved the hub
template before implementation and chose on four questions: the URL shape (PC-209), where the copy comes from
(PC-213, PC-214), how a cook gets past the first page (PC-211) and the browse page's place in this prompt (PC-216).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-209 | A hub's address is its kind and the term's key, `/cuisines/italian`, and the kind is the API route's own word | Decided by the owner |
| PC-210 | An ingredient hub is Catalog's **main-ingredient** term, and every hub reads Search's own copy, never the engine | Decided |
| PC-211 | A hub shows 24 recipes and sends a cook into the search it stands for; `occasion` and `mainIngredient` become search facets | Decided by the owner |
| PC-212 | Every hub's figures are one grouped read, held between requests | Decided |
| PC-213 | Each starter term's landing copy is written, and lives in Search until Editorial exists | Decided by the owner; **where it lives is replaced by PC-389** (RP.4.5) |
| PC-214 | A term nobody has written copy for is described by its own library, never by a bare heading | Decided by the owner |
| PC-215 | A hub with no recipes answers 200, says so, and asks not to be indexed | Decided |
| PC-216 | The browse page ships with the hubs, and the pages sitemap is written from the same hub list | Decided by the owner |

```text
Search   Api     GET /api/v1/search/hubs                    → { computedAt, groups[] { kind, heading, lede, hubs[] } }
                 GET /api/v1/search/hubs/{kind}/{key}        → { kind, key, name, heading, lede, paragraphs[], facts,
                                                                 searchQuery, indexable, recipes[], moreInSearch,
                                                                 siblings[] }
                                                              404 search.hub.not_found
                 GET /api/v1/search/recipes?…&mainIngredient=chicken&occasion=weeknight    (RP.1.16's facets, +2)
         Domain  Managers/Hubs/  HubKinds · HubCopy (61 hubs) · HubFactWords · HubModels · HubOptions · HubReadings
                 RecipeHubBusiness → ISearchDataLayer.HubCountsAsync (held) + RecipesWithTermAsync + DocumentSources
                 SearchFacets: MainIngredient, Occasion — termKeys already carried them, so no new index field
                 Search:Hubs  CountsLife 5 min · QuickMinutes 30                            no migration, no event
Web      /browse                 BrowsePageComponent: the three groups, every hub a link with its count
         /cuisines|ingredients|occasions/:key   HubPageComponent: copy, facts, 24 cards, "See all", siblings
         core/seo                collectionPageStructuredData (CollectionPage + ItemList + BreadcrumbList)
         recipe page             a cuisine, a main ingredient and an occasion link to their hubs
         footer                  "Browse"
SSR host /sitemaps/pages.xml → home + /browse + every hub with recipes; 301 for a capitalised hub key
```

## PC-209 A hub's address, and the word for its kind

**Decision.** `/cuisines/italian`, `/ingredients/chicken`, `/occasions/thanksgiving`: a plural noun for the kind and
Catalog's term key, which RP.1.6 already called "what a hub's URL is built from" (PC-128). The kind's name **is** the
URL segment and **is** the segment in `GET /api/v1/search/hubs/cuisines/italian`, so a page builds a hub's address
from the answer and no table of paths exists anywhere.

Each hub has exactly one address. The SSR host already sent a recipe slug in capitals to its lower-case form with a
301 (PC-173); `cleanPublicPath` now does the same for a hub's key, and the server matches the key exactly, so
`/cuisines/Italian` is a redirect and never a second page of the same recipes.

**What it costs.** `/ingredients/` reads as though it were a canonical ingredient, which it is not (PC-210). The
owner chose the shorter word over `/main-ingredients/`; if canonical-ingredient pages ever arrive they need a
namespace of their own.

## PC-210 An ingredient hub is a main-ingredient term, and no hub asks the engine

**Decision, two parts.**

**An ingredient hub is Catalog's `main-ingredient` facet**, not a canonical ingredient.
`.claude/rules/recipes.md` says a main ingredient is "a label to browse by, never a canonical ingredient: nothing
about allergens or a pantry is decided from it" — which is exactly what a browse hub is. All three kinds are then one
mechanism (a taxonomy term, Search's copy of it, `termKeys` in the index), a finite curated list that someone can
write copy for, and a page that never implies a recipe really contains the thing. A hub per canonical ingredient
would be thousands of pages, each thin, none with copy of its own, and each inviting the reading that a hub is a
statement about ingredients. The ingredients a recipe **has** stay `include` and `exclude` (RP.1.15).

**Every hub read is of Search's own copy, and the search engine is never asked.** The home feed made this choice for
its rows (PC-205); it matters more here. These are the pages crawlers come back to, and an index outage that turned
all 61 of them into 503s would cost more than a search box that cannot answer for a minute. A hub's figures are a
grouped count over `search.RecipeDocumentTerms` and its cards are `RecipesWithTermAsync` — the same read the seasonal
home row uses, most-read then most recently published — built into the same card shape a search answers with
(`SearchCards.From`), so a hub's card and a search's card can never disagree. A test holds the hub and the directory
to answering while the engine refuses.

## PC-211 Twenty-four recipes, then the search the hub stands for

**Decision.** A hub shows the first **24** recipes and then links to `/search?cuisine=italian` — "See all 142 Italian
recipes" — where paging, sorting and the whole filters panel already live. A hub has no pager of its own.

**Why.** One indexable URL per hub and no `?cursor=` pages of it, so there is nothing to mark `noindex` and no second
list of the same recipes to keep in step. A hub is a landing page: copy, figures, a shelf of cards, and a way into
the tool that does the rest.

**What it needed.** `occasion` and `mainIngredient` had to become search facets, or two of the three kinds would have
had no search to send a cook to. They were nearly free: RP.1.16's `termKeys` index field already carries every
taxonomy facet as `facet:key` (PC-200 said so in as many words), so the change is two entries in `SearchFacets`, two
query parameters and two more selects in the panel the page draws from the server's answer. No index field, no
document version, no migration. It is additive on the wire, and the search page needed no template change at all.

**What this is not.** It is not RP.1.16's facet list reopened: PC-195 kept rating and calories out because Search
holds neither figure. These two it holds already.

## PC-212 Every hub's figures are one grouped read, held between requests

**Decision.** `HubCounts`, one per service, holds one reading of every active cuisine, main-ingredient and occasion
term with its recipe count, its tested count, its quick count and when its recipes last changed, for
`Search:Hubs:CountsLife` — five minutes by default. The read itself is one grouped query over the recipes' terms by
`IX_RecipeDocumentTerms_Term`, behind the data layer, exactly as RP.1.16's taxonomy values are (PC-199).

**Why.** Every hub needs the figures twice — its own and its siblings' — and so do the browse page and the sitemap, so
a crawler walking 61 hubs would otherwise pay for 61 counts over the whole library. One reading answers all of them.

**A reading in hand is served while the next is taken**, after the reviews. Only a request that finds nothing held
waits for the read; the rest answer from the reading they have. That is what keeps one slow scan from becoming a
queue of slow hub pages, and what stops a request that gives up from cancelling the read every later request is
waiting on. A **failed** read is remembered too, with a 15-second backoff, so a database that is refusing is not
asked for the same grouped scan once per request; a reading in hand goes on being served meanwhile.

**What it costs.** A recipe published in the last five minutes is not yet in a **sibling's** count or in the browse
page's. It is in the hub's own figures and in its grid at once: the cards are read on every request, and where the
held count and the cards disagree **the cards win**, so a hub whose first recipe was published a moment ago never
reads "No Italian recipes yet" over a card of one (the review). `QuickMinutes` is 30, the shortest of RP.1.16's time
bands, so "under 30 min" means the same thing on a hub and in the filters panel.

## PC-213 The copy is written, hub by hub, and Search holds it for now

**Decision.** Every one of Catalog's 61 starter cuisine, main-ingredient and occasion terms has a lede and a
paragraph written for it in `HubCopy` — what the cuisine is built on, what the ingredient is good for, what the
occasion asks of a cook. `HubTests` fails if the count ever drops.

**Why in Search.** The service catalogue gives Editorial "hub copy", and Editorial does not exist. The alternative was
to wait, which means shipping hubs with no copy and breaking the prompt's one restriction. These are Search's own
words, as the bylines (PC-181), the facet labels and the home feed's row headings already are, and RP.10.x moves them
into Editorial's CMS when there is one — at which point the hub answer's shape does not change, only where the words
come from.

**What the copy may not say.** Nothing in it is a claim. A cuisine and a main ingredient are labels; an occasion is a
reason to cook. The religious and cultural occasions say in their own words that the tag is a label and not a
certification — "nothing here confirms that a recipe is kosher for Passover", and the same for halal during Ramadan —
because a hub that implied otherwise would be the kind of suitability claim `.claude/rules/ai.md` and
`recipes.md` refuse anywhere else. No brand names, no health, no nutrition, no allergen conclusion, and no mention of
a feature that does not exist yet.

## PC-214 A term with no written copy is described by its own library

**Decision.** `HubFactWords` composes a hub's words from the figures the server has just counted — "1,204 published
recipes in the PantryCooks library carry the cuisine Nordic, the most-read of them first. 112 of them have been
through our test kitchen." A hub with no recipes says that instead.

**Why.** RP.4.5 lets editors add terms, and Catalog may ship more; a hub cannot wait for someone to write a
paragraph, and a heading over a bare grid is what the restriction refuses. Composed words are particular to the hub
and cannot go stale, because they are counted on the read.

**Why it is the floor and not the design.** Composed copy is formulaic across hubs, and formulaic copy is thin copy.
Written copy wins wherever it exists, and the guard test keeps the starter taxonomy written for.

## PC-215 A hub with no recipes is a 200 that asks not to be indexed

**Decision.** A hub for a term Catalog offers but nothing carries answers **200** with its copy, an empty state that
says recipes appear as soon as one is tagged, no sibling links, `noindex`, no structured data, and no entry in the
sitemap. The server decides it and says so in `indexable`; the page draws what it is told.

**Why not 404.** The category exists — an editor can tag a recipe with it tomorrow — and a 404 would be a lie about
the taxonomy. **Why not index it.** There is nothing on it but its own paragraph, and a crawl budget spent on 20 empty
hubs is a crawl budget not spent on recipes. The siblings are left off for the same reason a sitemap leaves it out: a
page we have asked crawlers to leave is not a page to link them to.

**The browse page lists it and does not link it** (the review): a cook sees that the category exists and is waiting
for its first recipe, and a crawler is given nothing to follow to a page we have asked it to leave. The hub's own
siblings leave it out for the same reason.

A retired term is different: it is a 404, because a retired term is offered nowhere a visitor can see (PC-132).

## PC-216 The browse page ships with the hubs, and the sitemap reads the same list

**Decision.** `/browse` lists all three kinds with every hub and its count, and it is in this prompt rather than a
later one. The hub template needs a breadcrumb parent, the footer needs a way in, and a crawler needs one page that
reaches all 61 hubs; the hub-list route it reads was needed for the sitemap anyway.

**The sitemap.** `/sitemaps/pages.xml` is now the home page, the browse page and every hub that has recipes, each
with its `lastmod` — the last change among its recipes, which is what tells a crawler the hub is worth fetching
again. The SSR host reads it from `GET /api/v1/search/hubs`, the same answer the browse page reads, kept for the same
ten minutes as Recipes' sitemap answers.

**Why not `/api/v1/sitemaps/hubs`.** PC-169's convention is one sitemap route per content type, and it earns its keep
where the content is paged by the thousand. The hubs are 61 rows that a page already asks for; a second route
answering the same list in a different shape would be two things to keep in step. A Search that does not answer makes
`pages.xml` a 503 with `Retry-After`, as Recipes' silence does for the recipe files: an incomplete sitemap would tell
a crawler the categories are gone.

**One hub the host cannot use is left out, not a reason to refuse the file** (the review). A kind this host serves no
page for — a fourth kind a later Search adds — or a key no address can carry is skipped, and the rest of the file is
written; only a body that is not a hub list at all is a 503. Refusing the whole file over one unusable row would
have taken the home page out of the sitemap for as long as Search kept answering it.

**The sitemap keeps a decoder of its own**, looser than the browse page's: it reads only what a URL and a `lastmod`
need, so a hub missing a field the sitemap never writes — a name, a heading — cannot cost the file. Sharing the
page's decoder would have made the sitemap refuse an answer the browse page would happily draw.

## Review

`design-review` and `seo-performance-reviewer` both read the change. Neither found a blocker in the code;
**eleven items were taken**, each with a spec where one applies:

- **The pages sitemap no longer refuses itself over one hub.** `decodeSitemapHubs` returned null for the whole answer
  if any single hub failed a check, which would have made `pages.xml` a 503 — losing the home page's own URL — for as
  long as Search kept answering it. It now skips the hub and writes the rest (PC-216).
- **The hub's figures and its cards can no longer disagree.** The cards are read on every request even when the held
  count says the hub is empty, and the hub's recipe count is the larger of the two, so the page cannot read "No
  Italian recipes yet" over a card (PC-212).
- **The held reading serves while the next is taken, and a failed read backs off** (PC-212), so a slow or refusing
  database cannot turn into a queue of hub pages each starting its own grouped scan. The reading and its instant are
  one immutable value, swapped in one assignment.
- **"See all" against "Narrow" is the server's decision**, not a comparison in the browser: the answer carries
  `moreInSearch`, how many of the hub's recipes are only in the search.
- **The written copy no longer counts our own library in prose.** Forty-seven sentences said things like "most of
  these recipes are done in under twenty minutes" or "the quickest loaf in this library" — claims about a collection
  that changes, on indexable pages. Each is now a statement about the food or the occasion. Five more said recipes
  were "tagged by our community and editors"; an editor names and manages the terms (RP.4.5), so the copy says
  editors.
- **The browse page lists a hub with no recipes without linking it** (PC-215).
- **A group's sentence sits above its list shell**, so a kind with no hubs yet still says what it is.
- **No heading over copy that is not there**: the "About …" heading is drawn only when the answer carries paragraphs.
- **The siblings nav's id is built from the hub**, so the id the server wrote and the id the browser builds are the
  same one, rather than a module counter's.
- **"See every category" is a 44px target**, as the hub links beside it are.
- **Smaller things**: the recipe page's terms track by key rather than by their words and draw their separator once;
  a hub's grid no longer carries an `aria-label` repeating the region it sits in; `siblingsHeading` answers "Other
  categories" for a kind it has not been taught rather than borrowing another kind's word; the breadcrumb comment in
  `structured-data.ts` said a trail the page does not pass.

**Three were declined, with the reason:**

- **A shared constant for `Retry-After`.** Both resolvers import `UNAVAILABLE_RETRY_AFTER_SECONDS` from the recipe
  page's resolver, as the home page's already does. Moving it is a cleanup across three pages that this prompt did
  not otherwise touch.
- **Reusing the browse page's decoder for the sitemap.** Recorded in PC-216: the sitemap must not refuse a file over
  a field it never writes.
- **The shared sitemap cache clearing every entry when it fills.** 512 entries against a few dozen paths; noted
  rather than redesigned.

## Verification

- Search: **167 tests**, 134 passing and 33 the relevance fixtures skipped without an engine; **19 of them new** for
  the directory, one hub, its figures, its written and composed copy, its siblings, the six ways there is no such
  hub, the engine being down, the held figures and what lags with them, how many recipes are only in the search, the
  sitemap's `lastmod`, the written-copy guard and the two new search facets.
- OpenAPI snapshot regenerated and read: **additive only** — two paths, five schemas, two query parameters, 300
  inserted lines and nothing removed. No event changed, so `events-v1.json` is untouched. No migration: the hubs are
  reads of tables RP.1.13 and RP.1.16 already built.
- Web: `npm run build` is clean (library, browser app and SSR); `npm test` passes with the page contract under **no
  new exemption**, **622 library** and **263 app** specs — 40 of them new for the hub and browse pages, their
  resolvers, the API service, the hub words, the pages sitemap and the hub key's 301. Prettier and `dotnet format`
  are clean on everything this prompt touched.
- **Two platform tests that were already failing at RP.1.17's commit are fixed**, both defects in the tests rather
  than in the code they guard, confirmed against a clean worktree before touching them:
  `ApplicationModelTests` held Search's subscription on Recipes' topic to one event after RP.1.17 gave it two, and
  `ConfigurationHygieneTests`' credential pattern let its `[^"]*` spans cross line ends, so it matched a stretch of
  `SearchIndexGateway.cs` between two unrelated quotes that happened to hold the word "token" and a colon. The
  pattern is now line-bounded, which was checked both ways: the suite passes, and a key planted in a configuration
  file still fails it. Platform tests: **199 pass**.

## Known gaps

- **The pages were never opened in a browser**, so there is no Lighthouse run, no 200%-zoom pass and no check of the
  two themes against a live build; the specs and the page contract are what hold them.
- **The structured data was not run through Google's Rich Results test**, which `.claude/rules/seo-ssr.md` asks for
  in the change that alters a page's JSON-LD.
- **Nothing ran against a live AppHost**: the hub routes were exercised through Search's own host on SQLite, not
  through the gateway with SQL Server and the real engine.
- **A hub's figures lag by up to five minutes** (PC-212), and a recipe published in that window is in the grid but
  not in the count beside it.
- **The copy is one locale's** and sits in Search's assembly: changing a paragraph is a deploy until Editorial owns
  it (PC-213).
- **A hidden or retired recipe would still reach a hub**, as it would reach the search: Search's copy has no removal
  path until it consumes `RecipeHidden` (RP.3.2), and Recipes has no route that hides or retires one, so nothing can
  be in that state today. The hub adds three surfaces that inherit it — the cards, the counts and the sitemap's
  `lastmod` — and the public-read test `.claude/rules/tenancy.md` asks for cannot be written until there is a way to
  hide a recipe. RP.3.2 owes both the consumer and that test (the review).
- **The hub's figures cost one grouped scan of the recipes' terms every five minutes**, and that scan has never been
  measured at library scale. A million-recipe reading is the figure to take before trusting the five minutes.
- **A hub cannot be cached at the edge** while a public page carries a per-response CSP nonce
  (`.claude/rules/gateway.md`), so every hub render is one Search read and one SSR render. The caching prompt's
  hash-based policy is what changes that.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded; the gateway's public-read limit applies.
- **The home page does not link the hubs** — only the footer, the recipe page's tags and `/browse` do. A row of
  categories on the home feed is RP.10.23's or a later prompt's.
