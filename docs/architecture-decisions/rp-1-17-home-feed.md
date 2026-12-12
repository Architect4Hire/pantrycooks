# RP.1.17 Home Feed Decisions

Decisions taken while building the public home page (RP.1.17, BR-01): the week's most popular recipes, the season's,
and the test kitchen's. They continue the numbering of [`rp-1-16-facets.md`](rp-1-16-facets.md). The owner approved
the rows and their ranking inputs before implementation and chose on two questions: trending ranks on **real views,
counted by Recipes and published to Search** (PC-202), and the "for you" row is **one slot, not a second row**
(PC-204).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-202 | Trending's signal is Recipes' own funnel, published as a read model; no query crosses a schema | Decided by the owner |
| PC-203 | The Worker ranks on a schedule; a request reads an order and computes nothing | Decided |
| PC-204 | "For you" is one slot that replaces trending for a signed-in visitor, and says what it stands in for | Decided by the owner |
| PC-205 | A row is read from Search's own copy, not from the engine, so the home page draws when the engine is down | Decided |
| PC-206 | The seasonal row's hemisphere is configuration; the page is identical for every visitor | Decided |
| PC-207 | What this prompt leaves to others | Decided |
| PC-208 | Both sweeps' timing is configuration, and a developer's machine runs them fast | Decided |
| PC-209 | A developer's empty library fills itself with sample recipes, through the editors' own facade | Decided |

```text
BuildingBlocks  AnalyticsFunnel.TopIdsAsync(context, event, idField, from, to, top, maxRows)
                  a service reads its own funnel inside its own schema; both bounds included; row ceiling says so

Recipes   RecipeFacade.GetBySlugAsync → analytics.Record(recipe_viewed) { recipeId, surface: recipe-page }
            an answered public read only; anonymous counts (no ErasesAnalyticsAccounts, PC-82); no arrivedFrom
          RecipeViews: Window 7 d, TopRecipes 500, MaxRowsRead 500,000
          RecipeViewRankingSweep (Api, 3 min then hourly) → IRecipeViewRankingFacade → PublishViewRankingAsync
            one transaction: count the funnel, drop what is no longer published, write the event to the outbox
          Recipes.RecipeViewsRanked.v1 { windowStart, windowEnd, computedAt, partial, recipes[] { recipeId, views } }

Search    Api     GET /api/v1/search/home[?forYou=true]
                  HomeFeedViewModel → HomeFeedFacade (who is asking is ICurrentCaller's, never the request's)
                  answer { computedAt, rows[] { key, heading, lede, moreQuery, fallbackOf, asOf, recipes[] } }
                  RecipeViewsRankedConsumer → search.RecipeViewCounts + search.ViewRankingState
                  search.TrendingRecipes (RecipeId, Rank, Score, ComputedAt)          migration HomeFeed
                  SearchCards.From(DocumentSource) → the search answer's own card, from SearchDocuments.Build
                  RecipeSearchFacade → analytics.Record(search_performed) { surface, termCount, filterCount, … }
          Worker  TrendingSweep (1 min then every 15) → ITrendingFacade.RankAsync → 200 deep
                  TrendingScore.Of(views, publishedAt, now) = views × (1 + freshness), freshness 1→0 over 14 days
          AppHost recipes-events/search += "Recipes.RecipeViewsRanked.v1"

Web       /  home.component: pc-page-head, the search form, one pc-list-shell a row,
             ul[pcCardGrid] flow="masonry" of pc-recipe-card, "See all …" per row
             homePageResolver reads the feed before render (503 + Retry-After when Search is silent)
             the signed-in swap happens in the browser, after render, and never in the server's HTML
```

## PC-202 Trending's signal is Recipes' own funnel, published as a read model

**Decision.** A recipe page being served records `recipe_viewed` in **Recipes'** funnel — Recipes is the service that
serves the page. An hourly pass counts its own rows over the last seven days, drops anything no longer published, and
writes `Recipes.RecipeViewsRanked.v1` to its outbox: the top 500 recipes with their counts, as a complete snapshot.
Search keeps a copy in `search.RecipeViewCounts` and ranks from it.

**Why a read model and not a query.** Each service holds its own funnel rows and no query crosses a schema (RP.0.11,
PC-73; `SchemaOwnershipTests`). PC-81 left open how a cross-service funnel question would be answered and named this
prompt as the first to need one; the answer is the lighter of the two options it set out — a read model one service
feeds from its own table, rather than an export into a warehouse nobody yet owns.

**Why not Search's own rows.** PC-81's note says trending is "computed in Search's worker from Search's own rows", and
that turned out not to be possible as written: Search records a search, which names no recipe, and a recipe view
happens on a page Search has no part in. The alternatives were a browser-reported "result opened" beacon — a browser
event, which PC-78 deferred, on an anonymous public write anyone could use to inflate a recipe — or a row ranked on
publication date and called trending, which it would not be. The owner chose the real signal.

**What travels.** A count of actions and the ids of the recipes they were about. No account, no household, nothing
about any person: Recipes has not declared `ErasesAnalyticsAccounts()`, so every row it records is an anonymous count
whatever the caller consented to (PC-82), and `arrivedFrom` is left unset rather than guessed at — a referrer is a
string no field may hold.

**The reader is a building block.** `AnalyticsFunnel.TopIdsAsync` counts one event's id field over a window through
the recording service's own context. The rows are read in pages and counted in the host rather than grouped by the
database, because the field lives inside the row's JSON and a JSON path is the provider's dialect; this keeps the same
code running on SQL Server and on the SQLite the tests use. It is therefore bounded: a caller asks for at most
`maxRows` and the snapshot says `partial` when the ceiling was reached, instead of a sweep that grows without limit as
the funnel does. Both bounds of the window are **included**, so a row recorded in the instant the pass runs is counted;
each read is an independent snapshot, never an increment, so an overlapping window double-counts nothing.

**A window nobody viewed publishes nothing.** An empty snapshot would ask Search to throw away a leaderboard it has
for one that says nothing.

## PC-203 The Worker ranks; a request reads an order

**Decision.** `TrendingSweep` in Search's Worker turns the leaderboard into `search.TrendingRecipes` — a rank, a score
and the instant of the pass — and the home route reads that table in rank order. The prompt's restriction says
trending is computed in the Worker, and this is what that buys: a visitor's request does no arithmetic and no ranking.

**The score.** `views × (1 + freshness)`, where freshness falls linearly from 1 for a recipe published today to 0 at
fourteen days. So a recipe published yesterday needs about half the views of an established one to stand beside it,
and an established one is never pushed out by age alone. Ties go to the more recently published recipe, then to its
id, so one pass and the next put the same recipes in the same order — which is what makes the row stable between
passes and a test able to assert it. Deterministic domain code, as all of PantryCooks' arithmetic is
(`.claude/rules/ai.md`).

**Timing.** The leaderboard changes when Recipes publishes (hourly); a pass runs every fifteen minutes, because
between two snapshots it still re-weighs the same counts as the recipes in them age. A failed pass leaves the last
pass's row on the page and tries again.

**A recipe that leaves Search's copy takes its place with it.** Both `RecipeViewCounts` and `TrendingRecipes` carry a
cascading foreign key to `RecipeDocuments`, so neither can ever name a recipe the copy no longer holds — which is what
a card is drawn from.

## PC-204 "For you" is one slot, not a second row

**Decision.** The server-rendered page's first row is **trending**, and that page is identical for every visitor.
Once the browser knows the visitor is signed in, the page asks the same route with `forYou=true`; Search answers a row
keyed `for-you`, headed "For you", carrying `fallbackOf: "trending"` and a lede that says it follows the popular
recipes until that visitor has saved some. The page **replaces** the first row with it rather than adding one.

**Why there is nothing personal to rank by yet.** Saves are RP.1.19's, and a member's diets and allergens may be held
only by Identity, Household and — per call — AI (`.claude/rules/tenancy.md`): Search receiving them would be a defect.
So the fallback the prompt's restriction names is, today, the whole of the row's content.

**Why not a fourth row.** Two rows holding the same recipes under two headings is a worse page than one honest row.
And why not leave the slot out altogether: then the fallback would be untested and the shape unproven. One slot keeps
both — the row exists, the fallback is real, and `fallbackOf` says so in the answer rather than leaving the page to
imply it.

**Who is asking is never the request's.** `forYou` says what the caller wants; whether they get it is decided from
`ICurrentCaller`, which is the gateway's validated token (`.claude/rules/tenancy.md`, "Resolution"). An anonymous
request asking for it gets the trending row, unchanged — there is nothing to refuse.

**Nothing personal reaches the server's HTML**, and the plain answer carries no parameter, so a shared cache may hold
it (`.claude/rules/gateway.md`).

## PC-205 A row is read from Search's own copy, not from the engine

**Decision.** Every row is a read of Search's own tables — `RecipeDocuments`, `RecipeDocumentTerms`, `TaxonomyTerms`,
`TrendingRecipes`, `RecipeViewCounts` — and the cards are built by `SearchCards.From`, which goes through
`SearchDocuments.Build`: the very document the engine is given.

**Why not ask the engine.** Three reasons. The ids are already in hand, so there is nothing to search for; `id` is not
a filterable field, and making it one would raise `DocumentVersion` and cost a full index rebuild for no gain; and the
copy is the store of record while the engine is disposable (PC-176), so a home page read from the copy **still draws
when the engine is down**, which the recipe search cannot. A test holds it to that.

Going through `SearchDocuments.Build` is what keeps a card on the home page and the same card in a search result from
disagreeing: the byline, the retired-term rule and the picture's rendition order are decided in one place, and
`IndexHit.ToResult` now maps its picture through the same helper.

## PC-206 The seasonal row's hemisphere is configuration

**Decision.** The season is Catalog's own taxonomy term for today's date — meteorological seasons on the server's
calendar — and the hemisphere is `Search:Home:Hemisphere` (`HomeFeedOptions.SouthernHemisphere`), northern by default.

**Why not the visitor's.** One home page cannot be both hemispheres, and reading it from a visitor's address would
make the page vary by visitor, which the edge could not cache — and an address is not something any row of ours may
hold. A retired season term shows nobody its recipes (PC-132), so the row simply does not appear.

A season is a label to browse by. Nothing is decided from it.

## PC-207 What this prompt leaves to others

- **Editorial's curation** (RP.10.23, AD-07) is what the "From the test kitchen" row becomes. Until Editorial exists
  there is no curation to read, so the row is the facts Search already holds: tested recipes first, then the editors'
  own, newest first. `HomeFeedRows` is the one place that says which rows exist, and the answer's shape takes another
  without a breaking change.
- **Hub rows** (RP.1.18), **saves on a card** (RP.1.19), **ratings** (RP.3.7) and **pantry match on a card** (RP.6.x)
  are each a prompt of their own; the card is the search answer's, so each reaches the home page when it reaches that.
- **Rating and "most made" as trending inputs** wait for the aggregates that RP.3.7 and RP.3.8 own.

## PC-208 Both sweeps' timing is configuration

**Decision.** `Recipes:ViewRanking` and `Search:Trending` hold each pass's first delay, its interval, its size and an
`Enabled` switch; the window a view ranking counts is there too. The defaults are what the passes always did — 3
minutes then hourly, 1 minute then every fifteen — so a deployment that sets nothing behaves as before, and both are
validated at startup rather than left to fail quietly as a zero interval.

**Why.** The loop a recipe takes to the home page's first row crosses two services and two schedules, so watching it
end to end meant waiting up to an hour for a signal a developer had just created. That is a bad way to learn whether
the feature works. Each service's `appsettings.Development.json` turns its own pass down — 15 seconds then a minute,
and 15 seconds then thirty — which applies on a developer's machine and nowhere else.

**`Enabled` is not a feature flag.** It stops a pass from running; it does not change what the pass would do. Off,
Recipes publishes no snapshot and Search's row stands where the last pass left it, which is what a developer wants
while they are reading the table by hand.

## PC-209 A developer's empty library fills itself with sample recipes

**Decision.** With `Recipes:SampleData:Enabled` **and** a Development host, Recipes publishes six sample recipes a
short while after it starts, and only when the library holds none. They go through the editors' own facade — create,
publish, and the test kitchen's mark — so every rule a real recipe passes they pass, and the events a real
publication raises they raise. A refused recipe is logged and the rest go on.

**Why it is in the service and not a script.** There is no route that grants the `Editor` platform role yet (that is
a later prompt's), so a script would have to write to Identity's tables to make itself an editor before it could use
the editors' API — which is exactly the kind of back door the architecture is arranged to prevent. A seeder inside
the service acts **as the service**, through the same facade a controller calls, and writes no row behind the
domain's back.

**No author and no picture.** The seeder's scope has no request behind it, so there is no account to be the author —
which is what an editorial recipe has today anyway (PC-181). And Media holds no bytes for them, so they carry no
picture: a recipe naming an asset Media has never published would be refused (PC-100), and the home page's cards draw
their fallback panel, which is worth seeing.

**What the set is for.** All six are editorial, so the test kitchen's row is never empty; two are marked tested, so
that row has an order to read; and the seasons are split across winter and summer, so the seasonal row is visibly a
filter rather than a list of everything. Views are **not** seeded: a view is a page being read, and the point of the
exercise is to read one and watch the count arrive.

**The keys are not checked against Catalog's list.** Recipes may not reference Catalog's domain
(`ServiceBoundaryTests`) and learns its terms from events, so its tests project the terms the samples name and prove
the samples are accepted. A key that is not one of Catalog's would be refused on a running machine, logged by the
seeder, and the rest would go on; the cross-service check belongs in `tests/PantryCooks.EndToEnd`.

## Review

`@design-review` read the page after it was built and ranked sixteen items. **Ten were taken.**

- **A zero-row feed drew a blank page** — the one case the server deliberately produces, since a row with nothing in
  it is not sent. The page now draws a first-use `pc-empty-state`, and the dead per-row empty slot and
  `loadingLayout` went with it: a row is only ever sent full, and the resolver settles before render.
- **The visitor's own row replaced the row in first position**, which is trending only by assumption. It now replaces
  the row its own `fallbackOf` names, and prepends when it names none.
- **The row's `fallbackOf` was claimed to be shown and was not.** The swap now happens only when the row carries the
  server's own lede, so a popularity list can never sit under the heading "For you" with nothing to explain it.
- **Masonry was wrong here, and so was a line of the rules.** `DESIGN-SYSTEM.md` — the visual source of truth — says
  a library of cards stays a grid, because a cook scanning a shelf of pictures reads along the rows. The row is a
  grid, and `.claude/rules/design-system.md`'s parenthetical naming "the home feed's rows" as masonry's case, written
  before the feed existed, is corrected to follow it.
- **The first card of the first row takes `priority`**, which is the page's likely largest paint.
- **The error sentence overclaimed**: "Nothing is wrong with your connection" is something the page cannot know.
- **The "See all" link no longer recases the server's heading** ("PantryCooks picks" came back as "pantryCooks
  picks"). The visible words are "See all" and the accessible name carries the heading, which still contains the
  visible label (WCAG 2.5.3).
- **`.row-more` was inert** — the shell's footer is already a flex container — so the wrapper went and the link is
  projected straight into `pcListShellPagination`.
- **The `[state]` binding was an indirection that was always `ready` or always `error`**, and the `ul`'s `aria-label`
  repeated the name the shell's heading already gives its region. Both went.
- **The browser-only effect now checks the platform** rather than resting on the SSR host never holding a session,
  and the unused `HomeFeedRowKey` went.

Not taken, with the reason:

- **A `lede` input on `pc-list-shell`.** The sentence is domain-neutral and would sit well in the library, but that is
  a library part, its showcase and its documentation — a change of its own, not this prompt's. A paragraph of prose in
  a feature redraws no library part, and the page contract agrees.
- **A shared public-section class.** Two public pages now carry the same frame block, which is what
  `DESIGN-SYSTEM.md`'s public-page rule asks of each section; a third copy is the time to lift it.
- **Moving `UNAVAILABLE_RETRY_AFTER_SECONDS`.** The search page's resolver already imports it from the recipe page's;
  moving it is a tidy-up for whichever prompt touches all three.
- **The layout shift of the swap** is in the known gaps below, where the Lighthouse run it needs also sits.
- **A tab stop per row's scroll region** is the list shell's, not this page's, and is raised there.

## A defect this prompt uncovered: Search's Worker could not build its own domain

Not a decision, but it belongs beside them, because it is why the home feed was the first part of Search anyone had
seen working.

Search's data layer takes Recipes' and Catalog's typed internal clients, because the Api's backfills read through it
(PC-179). **Only the Api registered them.** In the Worker, therefore, nothing in Search's domain could be resolved at
all: `IndexBootstrap` threw on its first line resolving `ISearchIndexingFacade`, caught its own exception, logged a
warning and retried — for ever. The index was never created, so every recipe search answered 503
(`search.index.unavailable`) from RP.1.13 until this was found, which is why RP.1.13's and RP.1.16's notes record a
Search that was "answering 503" and a search page screenshotted "against a stub of Search's answer".

The home feed is read from Search's own copy and never the engine (PC-205), so it was unaffected — the home page
drew while the search page could not, which is the engine-independence working, and is what made the difference
visible enough to chase.

**The fix** is the two registrations in the Worker's `Program.cs`, beside `AddServiceIdentity`, which
`AddPantryWorker` already gives it the credential for. The Worker never calls either client; its data layer merely
takes them.

**Why nothing caught it.** Every test composes the domain itself and replaces both gateways with fakes
(`SearchHost`), so the graph a host really builds was never built in a test. `HostCompositionTests` now reads both
hosts and fails when one registers an internal client the other does not — and it was confirmed to fail against the
code as it stood before the fix.

## Known gaps, accepted for now

- **The trending row is empty until the first snapshot arrives**, which is up to an hour after a fresh start, and the
  home page simply leaves the row out meanwhile. A row with nothing in it is never sent.
- **Crawler reads count as views.** The funnel has no user agent and no address by design (RP.0.11), so a crawler's
  read of a recipe page is a view like any other. Indexing is off until a deployment sets `Seo:Indexing` (RP.1.12), so
  there is little of it today; a real bot filter would need a fact the catalogue deliberately cannot hold, and is a
  decision for the prompt that needs one.
- **The counts are approximate**, because a full analytics buffer drops rows (RP.0.11). They are a popularity order
  and are never shown to anyone as a figure.
- **The funnel read has a row ceiling** (500,000). Past it a snapshot counts the oldest part of its window and says
  `partial`; a library busy enough to reach it wants the aggregate kept incrementally, which is its own prompt.
- **Neither service's migration was run against SQL Server by hand**, as RP.1.16's were not.
- **The whole system was not run under `aspire run`** for this change, and **no Lighthouse run** was taken: the page
  was not opened in a browser, so its figures, its 200% zoom, its narrow layout and the layout shift of the signed-in
  swap are unmeasured. The swap replaces a whole row of pictures after first paint, which is a CLS source on a public
  page; today both rows hold the same recipes, so only the heading and the lede change, but that stops being true as
  soon as the row has a signal of its own.
- **The sample recipes' taxonomy keys are not proven to be Catalog's** (PC-209), only that Recipes accepts them once
  they are projected.
- **Each row's list shell adds a tab stop** for its scrolling region, even where nothing overflows: three on this
  page. It is the library part's behaviour, not the page's, and belongs to the prompt that revisits `pc-list-shell`.
