# RP.3.7 — Ratings and reviews (CM-03)

Five-star ratings with optional written reviews: one per account per recipe, editable, with the average and the count
on the recipe page and on every search card. The stars are in the average the moment they are written; the words go to
a moderator first.

This is the prompt that gives Community something of its own to moderate. RP.3.2 built the queue for other services'
things; here Community is both the owner of a thing and the judge of it, which is why a review's queue item is written
in the review's own transaction rather than announced and consumed (PC-326). It is also the prompt that gives
`Community.RecipeRatingChanged` its first subscriber, closes the two facet and sort gaps RP.1.13 and RP.1.16 deferred
(PC-330), and puts `aggregateRating` on the recipe page's structured data, which RP.1.10 left out for want of a
service that answered it.

The owner approved the aggregation and the edit rules before implementation and decided four questions
(PC-322, PC-325, PC-329, PC-330).

## The loop, end to end

```text
PUT /api/v1/me/reviews/{recipeId}      stars 1..5 and words, or stars alone — a replace, not a create
   │
   ├─ the recipe must be public         Community's own copy of Recipes' publications (PC-327)
   ├─ the rating row                    one per account per recipe, by a unique index
   ├─ the summary                       RatingSum += new − old, RatingCount += 1 if new, in one UPDATE (PC-323)
   ├─ Community.RecipeRatingChanged     → Search: the stars and count every card draws
   └─ words changed? the queue item      kind=review, subject=community, version=BodyVersion   ┐ one
                                         + Ai.RunAiTask, the platform's allowance (RP.3.4)     ┘ transaction
   ▼
the moderators' queue                   the row shows the words' opening; the detail carries all of them (PC-328)
   │
   ▼
POST …/items/{id}/decisions             approved → PublishedBody = Body, ReviewCount += 1, figures said again
   │                                    refused / changes asked → the words stay unpublished, with the reason
   ▼
GET /api/v1/reviews?recipe=             the public page: the figures and the published words, no names (PC-329)
GET /api/v1/me/reviews/{recipeId}       the author: their stars, their words, where those words are and why

RatingReconcileSweep                    nightly: recount from the rows, correct what drifted, say so (PC-324)
```

## Decisions

### PC-322 — a star counts at once; only the words wait

**The owner's decision.** A rating is in the recipe's average from the moment it is written. Its words are
user-generated content and reach the public only when a person has passed them
(`.claude/rules/community.md`, "Moderation"), which is what `PublishedBody` holds.

**Why.** A one-to-five star has nothing in it for a moderator to judge: there is no claim, no link and no abuse in a
number, so an item queued for one would be a row a moderator could only rubber-stamp. A cook also sees their rating
land, which is the whole of the interaction for most of them. The alternative — everything waits — would have put a
queue item behind every star and made the average lag the queue by however long moderation takes.

**What follows.** A rating with no words is **never queued** (`A_rating_with_no_words_is_never_queued`), and a refusal
takes down the words and leaves the stars: the refusal was about how it was said, not about what the cook thought of
the recipe. Ratings-bombing is therefore bounded by one row per account per recipe and by the gateway's `account`
policy, not by moderation; a prompt that wants more than that needs a design of its own.

### PC-323 — the sum and the count are stored; the average is divided in one place

`RecipeRatingSummaries` keeps `RatingCount` and `RatingSum`. The average is `RatingAverage.Of` — sum over count,
rounded to two decimals, away from zero — worked out on every read and on every event, and **stored nowhere**.

**Why the sum.** The figure a write has to move is the figure that is stored: a rating moves the summary with one
arithmetic statement (`SET RatingSum = RatingSum + delta, RatingCount = RatingCount + 1, Revision = Revision + 1`), so
two cooks rating the same recipe in the same instant cannot each read the same average and write it back over one
another. A stored average would have to be read, recomputed and written, which is the shape of a lost update.

**Why one place.** The page, the card, the event, the sort and the structured data all read the same figure. Community
rounds it once and sends the rounded figure; Search stores it and indexes it and re-derives nothing. A consumer that
divided the count into the sum itself would be a second answer to one question, and the two would disagree on the
first recipe with a repeating decimal.

`The_figures_are_moved_by_the_database_so_a_stale_reading_of_them_loses_no_star` holds the arithmetic to the database
and says in its own comment what it cannot do: the test host is one SQLite connection, so a genuinely parallel race
needs a server database. What it proves is the property that makes the race safe — a mover's own stale reading of the
figures is never what gets written back.

### PC-324 — reconciled nightly, and a correction is said out loud

`RatingReconcileSweep` (Community's Api, where Recipes keeps `TagRefreshSweep`, because Community has no Worker)
recomputes each recipe's count, sum and published-review count from its own rows, corrects what had drifted, and
publishes the recipe's event again.

A pass is a page of recipes — those read least recently, the never-read first — each in a short transaction of its own,
so a long-neglected table is put right in steps and a failure costs one recipe rather than the pass. A correction is
logged at **warning**: a figure that had drifted is a defect somewhere, and a count of corrections is how anyone would
ever know. A pass that found nothing says nothing and publishes nothing.

Incremental arithmetic is exact inside a transaction. What it is not proof against is a row repaired by hand, a bug in
a later change, or a restore — and the figure it would be wrong about is on every card of that recipe.

### PC-325 — an edit leaves the published words up until the new ones are passed

**The owner's decision.** `PublishedBody` keeps the words a moderator passed while an edit waits, exactly as a
published recipe's page stays stable while a new version is reviewed (RC-11, `.claude/rules/recipes.md`).

**Why.** An edit must not be a way to take approved words down without a decision, and a page must not empty while
somebody is typing. The cost is that an author's own edit is not visible to others until it is passed, which the
panel says in the server's own words ("Your words are with the moderators"). Clearing the words is the author's own
hand and needs no moderator: `None`, nothing published, stars kept.

`BodyVersion` rises only when the text changes, and it is the version the queue item is about, so a decision names the
reading of the words it was made about and a review that has moved on since is left alone — PC-263's rule, applied to
a review (`A_decision_about_words_the_author_has_since_rewritten_changes_nothing`).

### PC-326 — Community queues its own review itself, in the review's transaction

Another service's thing enters the queue by event, and `.claude/rules/community.md` says there is no route that puts
something in it. Community's own review enters in the transaction that writes the review: `ReviewDataLayer` calls
`IModerationRepository.QueueAsync` and writes the `Ai.RunAiTask` command beside it.

**Why not an event.** Community would be subscribing to its own topic — a message to itself, with a broker in the
middle of one service's own transaction, and a window in which a review exists and nothing has been queued for it. The
rule's substance is that *nothing is queued in another account's name*, which a service writing an item about its own
row satisfies: the author is the session's account and the subject is the row just written.

The decision travels the same way back: `ModerationDataLayer.DecideAsync` applies the review's own state in the
transaction that records the decision, rather than publishing `ModerationDecided` and consuming it. Only the service
that owns a thing changes its visibility; for its own reviews, that service is this one.

### PC-327 — a rating is only ever written for a recipe Community holds as public

Community keeps a copy of Recipes' published recipes (`community.Recipes`: the id, the title, the slug and whether it
has left the public), fed by `Recipes.RecipeVersionPublished` and `Recipes.RecipeHidden` on the subscription it
already had, and filled once from Recipes' internal read when the service starts — the same shape Search's own fill
has (PC-179).

**Why.** Without it, anyone could `PUT` words about any GUID at all and put them straight into the moderators' queue.
The alternative, one synchronous hop to Recipes per write, would make rating a recipe fail whenever Recipes is down,
which is what a projection exists to avoid (`.claude/rules/tenancy.md`, "Ownership across services").

A hidden recipe keeps its row, marked `Hidden`, rather than losing it, so a publication already in flight when the
recipe was taken down cannot put it back. The reviews already written stay as they are: the recipe's page is a 404 to
the public, and a recipe put back has its reviews rather than having lost them.

**The cost, recorded:** until the fill has run, a rating for a recipe the copy has not reached answers
`community.review.recipe.not_found`. That is the safe way round — a rating refused is a cook asked to try again, and a
rating accepted for an id nobody can check is words in the moderators' queue about nothing.

### PC-328 — the queue's row shows the opening; the detail carries the whole review

A review has no title, so its first 200 characters, on one line, stand in for one in the queue's row
(`ModerationReviewTitles.Opening`). The moderators' detail read carries the whole of the words, the stars and the
recipe it is about (`ModerationItemDetailServiceModel.Review`).

PC-259 forbids Community reading *another service's* content into the queue. A review is Community's own, so reading
it is a read of its own store and no call at all — and approving words nobody could read would be a rubber stamp.

**The limit, recorded:** RP.3.4's scoring reads the item through `/internal/v1/moderation/items/{id}`, which answers
the title. For a review that title is its opening, so a long review is scored on its first 200 characters. Changing
that means changing the moderation-score capability's input and its prompt version, which belongs to a prompt that
owns that capability rather than this one.

### PC-329 — a review carries no name until profiles exist

**The owner's decision.** A published review is its stars, its words and when they were published. Community holds no
profile until RP.3.9, and the author key on the row is there for the erasure to find it by, not to publish.

The alternative — projecting display names from Identity now — would add an event, a subscription and a projection
this prompt was not asked for, and a name is the first thing RP.3.9 will own. The author sees their own review in
their own panel, which needs no name at all.

### PC-330 — Top rated and the rating facet ship here

**The owner's decision**, closing what PC-195 and PC-201 assigned to this prompt. `SearchSorts.TopRated` orders by
`rating:desc` then `ratingCount:desc`, so one five-star rating does not outrank a hundred of them, and an unrated
recipe's 0 puts it last. The `rating` facet filters on `ratingBands` — 4, 3 and 2 stars **and up** — counted like the
time bands.

A band is a **floor**: 3.9 is in "3 stars and up" and not in "4 stars and up", because it is not four stars. A recipe
nobody has rated is in no band at all: its average is null, which is neither good nor bad but unrated, and a cook who
asks for four stars and up is not shown it.

The document's shape rises to 4, so the Worker rebuilds every document from Search's copy: a document written before
these fields carries none, and no rating message would ever write one for a recipe whose figures have not moved since.

### PC-331 — the recipe page reads Community after Recipes, not beside it

`.claude/rules/seo-ssr.md` asks for the owning services' reads in parallel. Community keys a recipe's reviews on the
recipe's **id**, which only Recipes' answer carries, so this one read waits for it. Its own timeout (1.5s, inside the
recipe's 3s) and its own failure: a Community that did not answer renders a placeholder where the reviews are and the
page is still a page, because the recipe is the page's one required read.

The alternative would be a read by slug, which would put Recipes' slug-to-recipe mapping — redirects and all — in a
second service. Recorded as the cost it is: a slow Community adds to the page's time to first byte rather than
overlapping with it.

### PC-332 — the funnel row names nobody

`review_submitted` was already declared (RP.0.11), with `rating` as a count and `hasText` as a flag. Community records
it from the facade on a successful write only. The row is **anonymous**: Community has not declared
`ErasesAnalyticsAccounts()`, so it records anonymous counts whatever the caller consented to (PC-82), and declaring it
is a change for the prompt that wants the account on the row and will erase it.

There is no text kind in the catalogue, so the words cannot be recorded however the call is written
(`A_rating_is_counted_in_the_funnel_without_its_words`).

### PC-333 — a recipe that has left the public takes its reviews with it

The public read answers nothing at all — no figures, no words — for a recipe Community's copy holds as `Hidden`.
Hidden content returns 404 publicly (`.claude/rules/community.md`); the recipe's own page is a 404, and its reviews
are not a way round that.

**Found by `@test-gap-analyzer`**, which is where it was: the write path checked `Hidden` from the first and the read
path did not, so an anonymous `GET /api/v1/reviews?recipe=` for a recipe moderation had just hidden still served its
published words and its average. Nothing is deleted — a recipe published again has its reviews rather than having
lost them (`A_hidden_recipe_answers_no_reviews_and_no_figures_to_the_public` proves both halves).

### PC-334 — an erasure takes the words nobody passed and keeps the ones they did

An account's deletion clears the author from every rating and keeps the row, so a recipe's average does not move
because a person left (PC-137's rule). It also takes that account's **unpublished** words — `Body`, the moderator's
reason, and the state they were in — as an unpublished community draft goes with its author (PC-308's rule): words
nobody has passed are words nobody may ever read, and a review whose author is gone is one nobody can fix or publish.
The words a moderator did pass stay, without a byline, because they are public content and the page they are on
outlives its author.

**Also found by `@test-gap-analyzer`.** The queue's row keeps the opening of the words it was about, as it keeps a
recipe's title: that is RP.3.2's own reviewed decision (`ModerationItems` is `Anonymize`), and a decision nobody can
read is not an audit.

### PC-335 — one review is one question in the queue

When an author rewrites or clears their words, the item **still waiting** on the older reading is taken out of the
queue (`WithdrawPendingReviewAsync`). A decided item is never removed (PC-256); a pending one has no decisions by
definition, so nothing of what moderation did is lost.

**Also found by `@test-gap-analyzer`**, as the silent no-op it was: before this, a moderator could be shown two rows
for one review and approve the stale one, which recorded a decision and an audit row and published nothing. The guard
underneath it — a decision held to the reading of the words it was made about — stays, for the race where a decision
is already in flight (`A_decision_about_words_the_author_has_since_rewritten_publishes_nothing`).

## What was built

```text
Community   community.RecipeReviews          one per account per recipe · unique (RecipeId, AuthorAccountId)
            community.RecipeRatingSummaries  RatingCount · RatingSum · ReviewCount · Revision · ReconciledAt
            community.Recipes                the copy a rating is allowed against
            community.Backfills              how far the fill has read
            GET  /api/v1/reviews?recipe=     anonymous · the figures and a page of published reviews
            GET  /api/v1/me/reviews/{id}     the account's own, with its state and the moderator's reason
            PUT  /api/v1/me/reviews/{id}     replaces it; words go to the queue
            Community.RecipeRatingChanged.v1 → Search
            RatingReconcileSweep · CommunityBackfill   Api/Hosting
Search      search.RecipeRatings             the copy every card's stars are drawn from
            document v4 · rating · ratingCount · ratingBands · sort=top-rated · facet=rating
Gateway     /api/v1/reviews → community (public-read) · /api/v1/me/reviews → community (account)
AppHost     community-events → search · ssr.WithReference(community.Api) · (community, recipes) internal edge
            recipes-events/community now filtered to Submitted, VersionPublished and Hidden
Web         pc-recipe-reviews (the public card) · pc-your-rating-panel (hydrated, personal)
            aggregateRating in the recipe JSON-LD · stars and counts on search, home and hub cards
            Top rated in the sort select · the rating facet draws itself from the server's facet list
```

Nothing new in the library: `pc-rating` (read-out and radio input) and `pc-recipe-card`'s `rating`/`ratingCount`
inputs were built in RP.0.4 and had nothing to draw until now.

## What differs from what the prompt asked

- **Reviews are rows on the rating, not a thing of their own.** The prompt says "5-star ratings with optional written
  reviews", and `review_submitted`'s own fields (`rating`, `hasText`, `hasPhoto`) assume one record. One row per
  account per recipe is what makes "one per account per recipe, editable" a property of the database.
- **The moderators' detail read gained the review itself** (PC-328), which the prompt does not mention and
  "reviews pass moderation first" cannot work without.
- **Community gained a copy of the published recipes** (PC-327), which the prompt does not mention either; it is what
  keeps words about nothing out of the queue.
- **The Top-rated sort and the rating facet** are in scope by the owner's decision (PC-330), not by this prompt's own
  scope line.
- **No `[OperationLimit]`**: `LimitedOperation` does not exist yet, as every prompt since RP.0.8 has recorded. The
  restriction's per-account limit is `Community:Reviews:MaxReviewsADay`, counted from the account's own queue rows.
- **No idempotency key** on the `PUT`: it is a replace, so sending it twice leaves the same state and a lost answer
  costs nothing.

## Known gaps

- **No helpful votes, no review photos, no star distribution** (RP.3.8 and their own prompts), and **no way to delete
  a rating** — clearing the words is the author's, the stars stay.
- **A long review is scored on its first 200 characters** (PC-328).
- **A rating refused while Community's copy catches up** (PC-327).
- **The reviews read is serial, not parallel** (PC-331).
- **The data export does not carry an account's ratings or its words.** `RecipeReviews` is listed
  `NotExportedBecause = ExportPending`, which is the same open question RP.3.2 left (PC-53): how a second service's
  part reaches Identity's archive is the prompt that joins the export's. The deletion does not wait for it.
- **Two races nothing here can test.** The test host is one SQLite connection, so neither is reachable: two
  word-changing writes from one account at the daily ceiling can both pass the allowance (it is read, then the queue
  row is written, under read-committed), and a reconciliation pass writing absolute figures can overwrite a rating
  that moved between its read and its write. Both need a server database — Testcontainers or the EndToEnd suite — and
  both are one account racing itself or one recipe in the few milliseconds of a pass.
- **The page cursor's tie-break is the queue's own pattern**, `Id.CompareTo` beside an `ORDER BY` on the same column
  (RP.3.2's cursor does the same). Two reviews published in the same instant are ordered by the database and sought
  by it; no test pins the two orderings together, and SQLite cannot show a disagreement that only SQL Server's
  `uniqueidentifier` ordering could produce.
- **No live run**: the AppHost was not started, so the loop from a browser through the emulator — a rating, its queue
  item, a decision, the event, Search's document — has never executed end to end. Every test is against the test
  hosts, the fake engine and the fake publication read.

## What the reviewer found

`@test-gap-analyzer` (the prompt's own) read the whole change and ranked twelve gaps. **Three were defects, not gaps**,
and each is fixed above with a test that fails without it: a hidden recipe's reviews served publicly (PC-333), an
erasure that kept a person's unpublished words (PC-334), and a stale pending queue item a moderator could decide to no
effect (PC-335). Six more are closed by tests this change now carries: the hide-then-rate guard in Search, a
duplicate rating delivery, the copy's duplicate, older-revision and poison deliveries, the rounding boundaries, a
summary row rebuilt where it is missing, and the four review routes over HTTP (anonymous read, a service token
refused, the stars' bounds, an account's own read). Three are recorded above as gaps rather than closed, each because
the test host cannot reach them. One of its notes was about a test's own honesty — a name that claimed a race it
could not run — and that test is renamed and says in its comment what it proves and what it does not.
