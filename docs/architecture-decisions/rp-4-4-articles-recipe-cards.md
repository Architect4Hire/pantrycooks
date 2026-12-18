# RP.4.4 — Articles with embedded recipe cards

*Requirement ED-02. Builds on RP.4.1 (AD-01, the editorial workflow) and RP.1.12 (NF-06, the public pages' SEO).*

Decisions taken while giving an article a body: the blocks the desk builds one out of, the page a reader reads, and
the one rule the prompt exists for — **an embedded card shows the recipe's live title, rating and image, never a
stale copy**. They continue the numbering of [`rp-4-3-bylines-contributors.md`](rp-4-3-bylines-contributors.md). The
owner was shown the block set and the page before implementation and chose on four questions.

Date: 2026-12-18.

| ID | Decision | Status |
| --- | --- | --- |
| PC-382 | Five block kinds, one table, one template | Decided by the owner |
| PC-383 | A block's own shape is the kind's, and a list's items are its text one per line | Decided |
| PC-384 | A recipe block holds the recipe's id alone, and Search answers every card in one read | Decided by the owner |
| PC-385 | The article's page writes its head and body; the desk keeps its byline and its moves | Decided |
| PC-386 | Editorial answers the articles' part of the sitemap, and an unlisted file is better than a dead one | Decided by the owner |
| PC-387 | An article has no picture of its own, so its `Article` data carries none | Decided by the owner |
| PC-388 | Nothing is published: an article's page and its sitemap are both read from Editorial | Decided |

```text
Editorial  editorial.ArticleBlocks   (id PK · itemId · kind · position · text? · ordered? · recipeId?)
           GET  /api/v1/admin/cms/articles/{id}      (desk roles)
           PUT  /api/v1/admin/cms/articles/{id}      (writer's own | editor)  { version, title, slug?, summary?, blocks? }
           GET  /api/v1/articles/{slug}              anonymous · published articles only
           GET  /api/v1/sitemaps/articles            anonymous · every published article

Search     GET  /api/v1/search/recipes/cards?ids=    anonymous · the cards, in the order asked for

Gateway    /api/v1/articles → editorial (public-read) · /api/v1/sitemaps/articles → editorial (public-read)

Web        /articles/:slug — the public page, server-rendered, Article JSON-LD
           /app/admin/cms/articles/:id — one article's head and body
           /sitemaps/articles.xml, named in /sitemap.xml
```

## PC-382 Five block kinds, one table, one template

**The owner's decision.** `heading`, `paragraph`, `list`, `recipe`, `note` — the five that cover what ED-02 names: a
guide and a technique explainer need headings, prose and a tip box; a roundup needs a list and cards.

The alternative shown was three (`heading`, `paragraph`, `recipe`), which is the minimum that makes a guide with
cards in it. It was rejected for a reason worth keeping: with no list and no aside, writers put dashes and "Tip:" into
paragraphs, so the markup a crawler reads is poorer *and* a later prompt has to migrate the prose back out of them.

**One table**, `editorial.ArticleBlocks`, with a kind and the columns the kinds between them need. A table per kind
would be five tables for one body and five joins for one read. Each later kind — a pull quote, a video (ED-03,
RP.10.17), a comparison table — is one more value in `ArticleBlockKinds` and one more branch in one template, not a
second body.

**Published vocabulary**, as `EditorialKinds` and `EditorialStates` are: the public read answers a block's kind in
these words and the page draws each from the server's word rather than from whichever field happens to be filled in.

## PC-383 A block's own shape is the kind's

Every field a kind does not use is **null** in the answer, and the save refuses a block that cannot be drawn: a
heading or a paragraph with no words, a list with no items, a recipe card with no recipe. A page that had to guess
from a blank would guess differently from the next page.

**A list's items are its text, one per line**, in one `nvarchar` column, and the read answers them as an array. The
alternative — a row per item — is a second table and a second order to keep, for something a writer types into one
textarea. The column's ceiling is the items' own, with room for the newlines, so "50 items of 300 characters" is one
number in two places rather than two guesses.

**A save replaces the whole body** and renumbers it from 0. The order is part of the body, so a save that kept one
block and moved another would renumber them anyway — the same reasoning as a byline's (PC-377). An **omitted**
`blocks` leaves the body exactly as it is, and an explicit empty list is what empties an article (PC-116's rule): an
omission must not destroy what cannot be put back, and a save about the standfirst must not empty the article.

A refused block refuses the **whole** save, so the title that travelled with it is not written either. The field
names the block and the part of it — `blocks[2].items` — so the editor's own form shows the refusal beside what was
typed.

## PC-384 A recipe block holds the id alone, and Search answers every card

**The owner's decision, and the prompt's restriction made structural.** A `recipe` block has one column of its own,
`RecipeId`. There is deliberately **no column** for a title, a rating or a picture — so "never a stale copy" is not a
rule somebody has to remember, it is a shape that cannot hold one.

The card is read from **Search**, in one request for the whole article, when the page renders:
`GET /api/v1/search/recipes/cards?ids=…`. Search already holds every published recipe's card — title, slug, picture,
rating, rating count, Tested, time, difficulty — kept current from Recipes' `RecipeVersionPublished` and Community's
`RecipeRatingChanged`, and it is what the home feed, the search page and every hub draw. So a recipe looks the same
wherever it appears, and the route is a thin addition over `DocumentSourcesAsync` and `SearchCards.From`, which the
home feed already used.

The alternative shown was Recipes for the title and the picture plus Community for the rating, as the recipe page
does for one recipe. That is **two reads per recipe rather than one per article** — an eight-card roundup is sixteen
reads — and it gives no Tested badge and no time unless the page asks for far more of each recipe than a card needs.

**What follows, and it is the behaviour a public page needs.** A recipe Search's copy does not hold — never
published, or hidden since — is not in the answer at all, so the page draws **no card** for it rather than a card for
something nobody may read. The ids are answered in the order they were asked for, and a page matches each card to its
block by id, not by position, because the answer may be shorter than the ask.

**Read from the copy, never the engine.** The cards come out of Search's own tables, which are the store of record,
so an article's cards are drawn while the index is being rebuilt (PC-176).

**A value that is not an id is refused** rather than skipped: a caller that mistyped one would otherwise be shown a
page with a card quietly missing from it. And the route is bounded at 50 recipes, with an article bounded under it at
40, so an article whose cards could not be read in one go cannot be saved in the first place.

**No validation that the id is a recipe, on save.** The desk's editor picks from Search's own search, so the id is a
recipe by construction; one synchronous hop per block would break the one-hop rule
(`.claude/rules/services.md`), and the page already does the right thing with a card it cannot read.

## PC-385 The article's page writes its head and body; the desk keeps its byline and its moves

An article gets a **page of its own** (`/app/admin/cms/articles/:id`), which is what RP.4.1 meant by "the page that a
body needs arrives with the body": a body of twenty blocks does not fit a drawer.

It writes the head **and** the body in one save, because a writer retitles while writing and two screens for one
piece's words would be two places to look. The desk's drawer therefore stops offering an article's fields and links
to the page instead, exactly as it does for a contributor (PC-380) — **one place for each job**.

What stays on the desk is the **byline** and every **move**: there is one state machine and one place a byline is set
(PC-363, PC-377), and a second of either would be a second answer to one question. The article's page says where each
is, rather than hiding it.

**One answer to what a save does.** The version's check, the draft-only rule and the slug's uniqueness are the desk's
own save's: `IEditorialItemDataLayer.SaveAsync` now takes the kind's body as work to do **inside its transaction**, so
a body cannot be written without them and there is no second copy of the thirty lines that settle a race.

## PC-386 Editorial answers the articles' sitemap

**The owner's decision.** `GET /api/v1/sitemaps/articles` answers every published article, the SSR host writes
`/sitemaps/articles.xml` from it, and `/sitemap.xml` names it beside the pages' and the recipes' files.

**Why here and not later.** The prompt names RP.1.12, recipes already have a sitemap, and an article is the content
type editorial SEO exists for — shipping the one crawlable editorial page and leaving it out of the one file crawlers
read would have been the odd choice. Each owning service answers its own part, as the rule says, so the SSR host
learns about articles from Editorial and about hubs from Search and knows about neither itself.

**One file, not an index.** The desk publishes articles, not a million of them. The read is bounded at 5,000 and a
desk that ever reaches it gets paging in the prompt that notices, as Recipes' own sitemap has.

**An unlisted file beats a dead one.** The index names `articles.xml` only when Editorial answered *and* there is
something in it: a site with no articles has no empty file, and an Editorial that was unreachable loses the file its
place in the index rather than sending a crawler to a URL this host would then answer 503 for. Asked for directly,
`/sitemaps/articles.xml` is a 503 with `Retry-After` — never an empty sitemap, which would say the articles are gone.

An article the desk has archived is not in Editorial's answer at all, so a sitemap lists published, visible content
only without the SSR host filtering anything.

## PC-387 An article has no picture of its own

**The owner's decision.** No `image` block and no lead picture, so `Article.image` is empty and a shared link carries
no picture.

**The cost, stated rather than discovered.** Google's Article rich result wants an image, and an article without one
is weaker in search and on social than one with. What it buys: this prompt does not also do the Media work RP.4.3
deferred — a new purpose, Editorial's first `MediaReady` projection, a new `media-events` subscription, the uploader
check and a tombstone — which would roughly double a change that already ships a body, an editor and a public page.
The prompt that lands it unblocks a contributor's picture in the same change.

An article is not pictureless on screen: its recipe cards carry the recipes' own pictures, which is the page's own
answer to the question.

## PC-388 Nothing is published

`Editorial.ArticlePublished` is still not declared. RP.4.1 parked it here on the understanding that an article's page
would need it; it does not. The page is read from Editorial, the sitemap is read from Editorial, and no other service
holds anything about an article — so the event would have no subscriber, and a topic's events are declared with the
consumer that reads them (PC-18).

The prompt that gives articles a subscriber declares it then: searching articles, a newsletter that lists them, or a
hub that places them.

## What was built

- `editorial.ArticleBlocks`, one migration with one table and one index; `ArticleBlockKinds` in Editorial's Contracts.
- `ArticleBusiness`, `ArticleDataLayer`, `ArticleRepository`, `IArticleDeskFacade` and `IArticlePageFacade`;
  `IEditorialItemDataLayer.SaveAsync` gained the body hook.
- `GET /api/v1/search/recipes/cards`, Search's thin read over its own copy, with `SearchLimits.MaxCards`.
- The gateway's `/api/v1/articles` and `/api/v1/sitemaps/articles`, both on the public-read limit.
- `/articles/:slug` — the public page, with `Article` JSON-LD whose authors are RP.4.3's byline — and
  `/app/admin/cms/articles/:id`, the article's own head and body with a block editor.
- `/sitemaps/articles.xml` and its place in `/sitemap.xml`; `cleanPublicPath` lower-cases an article's address.

## What the reviewer found

`@design-review` (the prompt's own `UTILIZATION`) read both pages against the design system and the page contract and
ranked fourteen findings with five suggestions. **Two were blockers**, both mine, and both are now fixed with a test
that fails without them:

- **PC-385 was not true when the record first claimed it.** The desk's drawer still drew an article's title, address
  and standfirst: the edit that was meant to send them to the article's own page never landed, and I did not go back
  for it. It is there now — `isArticle()` beside `isContributor()`, a notice pointing at the article's page, and no
  head form — with a spec that asserts the drawer has no `#cms-title` for an article. **What the fix taught me**: the
  byline *is* set in the drawer, so an article still needs a Save there, and it now says what it saves — "Save the
  byline" — rather than "Save the draft", which would have been a button claiming to save words it does not hold.
- **A conflict threw away everything the writer had typed.** On `retry: reread` the article's page called `load()`,
  which refills every field from the server — so a writer whose article moved under them lost the blocks they had
  just written. It now reads the piece's state and version again and **leaves the words alone**
  (`keeps every typed block when the server says to read the article again`), which is what
  `.claude/rules/frontend.md` asks for.

Eleven more were real and are fixed. The desk's page had **no loading state** (now `pc-skeleton` in a region with
`aria-busy`); the recipe picker turned a **failed search into "nothing found"**, searched on every keystroke and could
let an older answer overwrite a newer one (now a 250 ms pause, newest-wins, and a notice when the search itself
failed, with a Cancel); `minus`/`plus` stood in for **up and down** (now `chevron-up`/`chevron-down`, added to
`PcIconComponent`, the showcase and the rules' icon list); **focus was lost** after a move or a removal because `@for`
tracked a block's position (now a key of the page's own, focus following the moved block, and a polite line saying
"Paragraph 2 moved to 3 of 5"); an `aria-disabled` move button **still ran its handler**, so a dead press dismissed an
open picker or a field's refusal; the degraded line for a recipe block said "could not be read just now" about a
recipe that is **permanently** off the public; the public page **silently dropped every card** when Search did not
answer (now said in a notice, so an article does not read as one the desk wrote without them); each recipe block had
**its own grid**, so a roundup was a column of half-width cards (consecutive recipe blocks now share one grid); an
editorial aside was a `pc-notice`, which **reads as a system message** (now an `<aside>` holding a `pc-card`); the
article's blocks had no **`overflow-wrap`**, so a long URL could push the page sideways; and the public page sized its
own stack instead of `--pc-page-stack`.

Three suggestions are taken: the block's hint moved onto the field the writer types into, the list's limits are in its
hint, and the "Saved" notice is cleared by the first edit. Two are **not** done, with the reason: a confirm before
removing a block that holds words wants `ConfirmService`, which this workspace does not have (RP.4.1 recorded the same
gap for the desk's drawer), and a navigation warning for unsaved blocks wants a `canDeactivate` guard — no page in
this workspace has one, and a bare `window.confirm` is not something the design system would draw. Both are in the
known gaps below rather than invented here.

## Verification

- `dotnet run --project src/Services/Editorial/PantryCooks.Editorial.Tests` — 195 tests (up from 165): what an
  article may be built from, what a refused save leaves behind, the public read's one 404 for every state that is not
  published, the byline on the page, and the sitemap.
- `dotnet run --project src/Services/Search/PantryCooks.Search.Tests` — the cards read: the order asked for, a
  recipe the copy does not hold, a duplicate id, a value that is not an id, the ceiling, and the engine being down.
- `dotnet run --project tests/PantryCooks.Platform.Tests` — 246, with the gateway's two new routes.
- `npm test` in `src/web/` — 536 app specs (up from 508) and 624 library specs, the page contract clean with no new
  exemption; `npm run build` and `npm run format:check` clean.

## What differs from what the prompt asked

- **No picture of its own** (PC-387), which the owner chose.
- **The desk's drawer stopped editing an article's head** (PC-385), which the prompt does not mention: with the
  article's own page writing the head, leaving the drawer's copy would have been two places to retitle one piece.
- **Search gained a route** (PC-384). Every other line of this change is Editorial's or the web's; this one is the
  cheapest way to answer "the recipe's live title, rating and image" in one read.
- **No `[OperationLimit]` and no idempotency key**, as every prompt since RP.0.8 has recorded. An article is the
  desk's own work behind four audited platform roles, and a replace is idempotent by shape.

## Known gaps

- **No picture** (PC-387), so no `og:image` and no `Article.image`.
- **No articles in search**, no articles on a hub, and no article cards anywhere: nothing lists articles but the
  sitemap, so an article is found by a link or by a crawler. The prompt that indexes them declares
  `Editorial.ArticlePublished` (PC-388).
- **A block cannot be moved more than one place at a time**, and there is no drag: "move up" and "move down" are what
  the editor has. A long article is reordered a step at a time.
- **Removing a block that holds words does not ask first**, and leaving the page with unsaved blocks gives no warning.
  Both want parts this workspace does not have — `ConfirmService` and a `canDeactivate` the design system would draw —
  and inventing either here would be a parallel mechanism. Unsaved work does survive a refused save, which is the case
  that bit in review.
- **An address cannot be changed once the article is published**, because only a draft's fields may change and RP.4.1
  ships no redirect (PC-366). A published article's URL is fixed until the prompt that gives a piece a redirect.
- **The articles sitemap is one file of at most 5,000** (PC-386).
- **No live run.** Docker was not available on this machine, so the AppHost never started: the new
  `EditorialJourneyTests` journey — a recipe published, its card in Search's copy, an article built out of blocks
  around it, published, and read with its card and its sitemap entry — compiles and has never executed, no page was
  opened in a browser, and no Lighthouse figures were taken for the article page.
