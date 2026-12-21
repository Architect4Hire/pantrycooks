# Community, Moderation and Editorial

User-generated content is the Allrecipes engine; moderation and the test kitchen are what keep it trustworthy.

## User-generated content

- Submissions, reviews, made-it photos, tweaks, Q&A, comments, collections and profiles are authored by an account.
  Nothing user-generated is public until moderation passes it, and anything public can be hidden by moderation.
- One rating per account per recipe, editable; an edit replaces the rating. One helpful vote per account per review.
  Ratings and reviews are **Community's** (CM-03, RP.3.7, `rp-3-7-ratings-reviews.md`): one row per account per
  recipe, which the database enforces, carrying the stars and the words. A star is in the recipe's average from the
  moment it is written — a number has nothing in it for a moderator to judge — and the words reach the public only
  when a person has passed them (PC-322). A refusal takes down the words and leaves the stars. A rating is written
  only for a recipe Community's own copy of Recipes' publications holds as public, so words about nothing never
  reach the queue (PC-327). An edit leaves the words a moderator passed on the page until the new ones are passed
  (PC-325, RC-11's rule); clearing them is the author's own hand and needs no decision.
- A recipe's figures are a count and a sum, and the average is divided from them in one place, rounded once
  (PC-323): a rating moves them with one arithmetic `UPDATE`, so two cooks rating at the same instant cannot lose
  each other's star, and `RatingReconcileSweep` recounts each recipe from its rows nightly and says so when a figure
  had drifted (PC-324). `Community.RecipeRatingChanged.v1` carries the figures to Search, which draws every card's
  stars from them and re-derives nothing. A review carries no name until RP.3.9 builds profiles (PC-329).
- **"I made it" check-ins are Community's** (CM-04, RP.3.8, `rp-3-8-made-it-check-ins.md`): one row per account per
  recipe per **day**, which the database enforces, carrying the day, the note and the Media asset ids of the
  photographs it shows. A check-in is in the recipe's count from the moment it is written — there is nothing in "I
  made this" for a moderator to judge — and its note and its photographs reach the gallery only when a person has
  passed them (PC-336). So a recipe carries **two** figures: `MadeItCount`, every check-in, and
  `MadeItGalleryCount`, the ones the gallery may show; the page says both and neither stands for the other. A refusal
  takes down what was shown and leaves the count. An edit leaves the passed card in the gallery until the new reading
  is passed (PC-341, RC-11's rule), but a photograph its author **removes** goes at once, because taking down your own
  picture is your own hand. Both figures are columns on the ratings' own row, moved by the same arithmetic `UPDATE`
  and recounted by the same nightly pass (PC-340); a made-it publishes **nothing**, because no other service holds
  the figure — the "Most made" sort is the prompt that gives it a consumer (PC-338).
- A check-in shows a picture Media has published as ready, that the caller uploaded, and that was uploaded for a
  review's photograph — all three refused with the same words, because a route that told them apart would say whose
  pictures exist (PC-342, PC-310's rule). Community keeps its own projection of `Media.MediaReady` for them, and a
  tombstone so a picture already in flight when an account was deleted is never projected back (PC-101's rule).
- **A cook's public profile is Community's** (CM-08, RP.3.9, `rp-3-9-public-profiles.md`): one row per account, with
  the handle its page is read at, the name a stranger reads, the sentence under it and a Media asset id for the
  picture. The name is **Community's, not Identity's**: Identity's display name is what the app greets the account by
  and is public nowhere (PC-181), and what the account chose to show strangers is this row — which is the whole of
  what "only what the account chose to make public is shown" means for a name (PC-346). The three are judged
  **together, as one reading**, and until a moderator has passed one there is no public page at all: a profile is the
  one thing here whose every part is user-written, so there is no part of it that may be shown while nobody has read
  it (PC-347). What was passed stays on the page while an edit waits (RC-11's rule, PC-325). The handle is chosen
  once and fixed afterwards, so no link to a cook ever breaks (PC-349), and a handle is taken the moment it is
  chosen, published or not. A profile's picture is a `profile-photo` its owner uploaded, which Community's own
  projection of `Media.MediaReady` holds — the same three refusals in the same words as a check-in's photograph
  (PC-310's rule). An account's deletion **deletes the profile outright**, unlike every other row Community keeps: a
  review and a check-in are content a recipe keeps and they lose whom they name (PC-137's rule), but a profile *is*
  the person (PC-350).
- **A byline is read from a published profile and from nowhere else** (PC-348, which closes PC-329). A review and an
  "I made it" card carry their author's name, and a link to their page, only where that account has a profile a
  moderator has passed; an account with none, one waiting, one refused and one deleted are all as nameless as every
  review was before profiles existed. The byline carries the name and the handle and no picture: `pc-avatar` draws
  initials, and a list of ten reviews does not carry ten pictures' renditions for a 36-pixel circle. A profile page
  shows only public content — recipes still public, reviews whose words were passed, check-ins the gallery shows —
  and a recipe that has left the public takes its reviews and its check-ins off the profile too (PC-333's rule).
- Tweaks are structured (swap, add, change amount, change time) and reference canonical ingredients where possible.
- A remix credits and links its original, always.
- Submissions and reviews are rate-limited per account (`LimitedOperation`).

## Moderation

- The queue lives in **Community** (RP.3.2, AD-02, `rp-3-2-moderation-queue.md`). Other services submit items by
  event (`RecipeSubmitted` from Recipes, media from Media) and act on `ModerationDecided`; only the owning service
  changes its own item's visibility. There is no route that puts something in the queue, so nothing can be queued in
  another account's name. **Community's own reviews** are queued in the transaction that writes the review, and the
  decision is applied there too (RP.3.7, PC-326): the owner of a thing writes its own item and has nobody to tell,
  and a service subscribing to its own topic would leave a window in which a review exists and nothing is queued for
  it.
- One queue for submissions, reviews, check-ins, profiles, photos and comments, with approve, reject and
  request-changes actions. A **check-in** is one item, `made-it`, judging its note and every photograph together in
  one decision, because that is what a moderator reads and because a check-in with a note and no photograph must be
  judged too; `photo` therefore has no producer and awaits a prompt that needs a decision about one picture alone
  (RP.3.8, PC-337). A **report** is not an item of its own: it puts the thing it is about back in front of a
  moderator, so ten reports of one review are one thing to judge with ten reasons on it, and `report` has no producer
  either (RP.3.10, PC-357).
  A refusal and a request for changes are refused without a reason, because the author is shown it; an approval needs
  none (PC-258). Every decision is a person's and is written to the append-only admin audit log in the transaction
  that records it. A refusal takes down **the reading it was taken about**, and only that reading: refusing an edit
  leaves what a moderator passed on the page (RC-11's rule), and refusing the reading the public is reading — which
  only a report brings about — is the takedown (RP.3.10, PC-358).
- An item is one version of one thing — `(service, subject, version)` is unique, which is what makes intake
  idempotent in the database — and is judged once per time it is queued. Changes asked for and sent back put it back
  in the queue and keep every decision ever taken on it (PC-256).
- The queue holds what a row shows — the kind, the title as its author wrote it, who wrote it, when, the state and the
  reason — and no part of the thing itself. Community makes no call to read another service's content; the page links
  to the subject, whose own service answers for it (PC-259). What Community **owns**, it reads in full and draws: a
  **review**'s row shows the words' opening and the detail read carries the whole of them (RP.3.7, PC-328), a
  **profile**'s row shows the name and its detail read carries the handle, the whole of the bio and the picture drawn
  (RP.3.9, PC-351) — a moderator deciding whether a stranger may read this name and see this face has to read and
  see them — and a **check-in**'s row shows the note's opening (or what its pictures are of) while the detail read
  carries the note and every photograph, drawn from Community's own projection — "photos go through moderation" means
  nothing unless the moderator sees them (RP.3.8, PC-339). A long review is scored on its opening, which is recorded rather than
  hidden.
- A decision carries no reason on the wire: a consumer needs to know what was decided, not why
  (`Community.ModerationDecided.v1`, PC-257). The words stay in Community, where a moderator and the author read
  them.
- AI pre-scoring orders and flags the queue; it never publishes or removes anything. RP.3.4 built it (AI-07,
  `rp-3-4-moderation-assist.md`): queueing an item writes `Ai.RunAiTask` to Community's outbox in the item's own
  transaction, the AI service reads the item back from `/internal/v1/moderation/items/{id}` — the title and the kind,
  which is all Community holds — and answers `Ai.ModerationScored` with a spam and a toxicity figure from 0 to 100,
  up to four reasons from a closed list, and one sentence for the moderator. Community stores it beside the item as a
  `ModerationScores` row with the provenance the generated label draws its line from (PC-295, PC-296). **A score
  decides nothing**: the item is `pending` before and after, and the moderators' read orders by it only when asked —
  `sort=risk`, never by default, because a shipped list that reorders itself buries the oldest submissions (PC-298).
  A model that could not be asked, or whose answer the platform does not publish, leaves the score `unavailable`,
  said rather than left blank: an absence must not read as a clean score (PC-297).
- **Duplicates are Community's own comparison, never a model's** (PC-299): the title reduced to case-folded letters
  and digits, matched against what an earlier item from *another* author was reduced to. Deterministic domain code
  (`.claude/rules/ai.md`), kept apart from the score so a moderator can tell what the platform matched from what a
  model thought. A duplicate against the whole recipe library needs candidates from Search or Recipes and waits for
  the prompt that has them.
- Scoring is metered against a configured **platform** account, never the author's: a cook's own allowance does not
  pay for the platform to moderate them, and an author who had spent their month adapting recipes would otherwise
  stop being scored with nothing on any screen to say why (PC-294).
- Hidden content returns 404 publicly and stays visible to its author with the reason: a recipe's at
  `/api/v1/me/moderation/decisions` (RP.3.5), a review's on the review's own read, a check-in's on its own, and a
  profile's on `/api/v1/me/profile` (RP.3.9), because Community holds both the thing and the decision and that is one
  read rather than two (RP.3.7, RP.3.8). A recipe that
  has left the public takes its reviews and its gallery with it, figures included (PC-333).
- **Reporting is Community's** (CM-13, RP.3.10, `rp-3-10-report-block-private-profiles.md`): a member reports a
  review, an "I made it" check-in or a cook — the last by the handle their profile is read at, which is the only
  public name a cook has (PC-348) — at `POST /api/v1/me/reports`, with a category from a closed list and their own
  words. One row per reporter per thing, which the database enforces, so pressing the button again replaces what was
  said and the figure a moderator reads is how many **people** objected. The report reopens the thing's own queue
  item at the reading the public can see (or the reading waiting, where none is public), raises its `ReportCount`,
  and leaves a waiting item where it is in the queue; an item already refused is counted and left, because nothing of
  it is public. The answer is the same whatever moderation has already decided, so the button is never a way to ask
  what the queue holds, and reporting your own content is refused. A report publishes nothing and records nothing in
  the admin audit log (PC-309's rule), and a reported recipe waits for the prompt that gives Recipes a report route
  (PC-356). The allowance is `Community:Reports:MaxReportsADay`, counted from the account's own rows.
- **Blocking is Community's too** (CM-13, RP.3.10): a blocked account sees none of the blocker's content and cannot
  reply to or mention them. The row is directional — `PUT`/`DELETE /api/v1/me/blocks/{handle}`, the blocker's own to
  undo — and mutual in effect: neither cook is shown the other's reviews, gallery cards or profile page, and all of
  them answer the same 404 as a handle nobody has taken. A block **moves no figure** (a recipe's average, its rating
  count and both its made-it counts are facts about the recipe, PC-323, PC-340) and **hides no recipe**, because
  Search and Recipes keep no block — so nobody silences a critic by blocking them (PC-359). It is applied where the
  reader is known: the SSR host renders every public page without a session, which is what keeps that page identical
  for every visitor, so the signed-in recipe page re-reads its reviews and its gallery after it hydrates
  (`.claude/rules/gateway.md`, PC-360).
- A private profile shows nothing beyond the display name (CM-13, RP.3.10): `visibility` on the account's own profile
  write, beside the card rather than part of it, so turning the page off and on again writes no queue item and spends
  no allowance — a moderator judged the name, the sentence and the face, and none of them changed. **Private means
  there is no page**: the handle answers 404 to everybody, its owner included, who reads theirs at
  `/api/v1/me/profile` (`.claude/rules/tenancy.md`, "Resolution"). What a private cook still shows is the display
  name on the reviews and check-ins they made public, **without a link**, which the byline's `linked` says (PC-355).

## Editorial

- Roles: writer, editor, test kitchen, publisher — platform roles, assigned by Identity and read off the gateway's
  user token, and **none implies another** (AD-01, RP.4.1, `.claude/rules/auth.md`): a writer cannot approve their own
  piece, an editor cannot publish one, and a publisher cannot write one. The test kitchen's own work is **a verdict
  on a recipe** rather than a move through the workflow (ED-01, RP.4.2, `rp-4-2-test-kitchen.md`): one row per recipe
  in `editorial.RecipeTests`, recorded and withdrawn by the `TestKitchen` role alone and read by all four roles,
  because an editor placing a recipe in an article wants to know whether the kitchen has cooked it (PC-369). A verdict
  is not a piece of content the desk publishes — it has no page, no URL and no reader of its own — so it has no state
  machine and PC-362's one workflow stays one workflow (PC-368). Which recipe a verdict is about is read from Recipes
  by slug or by id, once, over the one synchronous hop the AppHost declares (PC-370); it reaches Recipes as
  `Editorial.RecipeTested`, and the recipe's own mark is Recipes' to set.
- Workflow: `Draft → InReview → Approved → Scheduled → Published → Archived`, one state machine for **everything the
  desk publishes** — an article, a curated menu, a hub's landing copy, a newsletter issue — so that each kind's own
  prompt adds a body and not a second workflow (RP.4.1, `rp-4-1-editorial-workflow.md`). What the desk records about
  somebody else's page, rather than publishes itself, is not in it: the test kitchen's verdict is a row of its own
  (RP.4.2, PC-368). It is one table,
  `EditorialTransitions`: the route's answer, the Business's refusal, the audit row's action and the desk's buttons all
  read it, and a move it does not hold cannot be taken. A piece's `available` is worked out by the server from that
  table, the caller's roles **and whose piece it is**, so no page reasons about states (PC-363). Only a draft's fields
  may change; an edit to anything further on is a new round, and the one way back is an editor asking for changes.
  `Archived` is terminal: RP.4.1 ships no move out of it.
- Scheduled publishing runs in the **Worker** (`ScheduledPublishSweep`): a schedule is a clock and publishing is a
  write, so a piece goes live because a pass found its instant had come, never because somebody made a request at the
  right minute. A publisher's `publish` and the sweep leave a piece in exactly the same condition, and the instant is
  cleared inside the publishing transaction, so no pass can publish anything twice (PC-364). Scheduling into the past
  is refused rather than published at once — that is a time-zone mistake far more often than a request to go live now.
- Every transition is audited: one append-only row in `editorial.AdminAuditEntries`, naming the account and the role
  it was taken in, written in the transaction that makes the change, so a refused move records nothing (RP.3.1,
  AD-09). The sweep's own publications are recorded as `service:editorial` with no actor, because nobody was asking.
  Only "ask for changes" requires words, and for the same reason a refused submission does (PC-258): its writer reads
  them.
- A piece's writer is the session's account and its kind is set at creation, neither ever a request field. An
  account's deletion clears the writer and keeps the piece, as a recipe keeps its place and loses its byline
  (PC-137's rule); the editor's last words go with the writer they were written to, because there is nobody left to
  read them.
- **An article is its head and the blocks it is built from** (ED-02, RP.4.4,
  `rp-4-4-articles-recipe-cards.md`): `editorial.ArticleBlocks`, one row per block, with a kind from a published
  closed list — `heading`, `paragraph`, `list`, `recipe`, `note`, `product` — and a position renumbered from 0 on every save.
  A save replaces the whole body and an omitted `blocks` leaves it exactly as it is (PC-116's rule); a list's items
  are its text one per line, and the read answers them as items so no page splits anything (PC-383). It is written on
  the article's own page, because a body does not fit a drawer, while its byline and every move stay on the desk —
  one state machine, one place each (PC-385).
- Articles embed **live** recipe cards (title, rating, image read at render), never a stale copy: a `recipe` block
  holds the recipe's **id and nothing else**, so there is no column in the `editorial` schema a copy could live in,
  and every card on a page is read from **Search** in one request when the page renders —
  `GET /api/v1/search/recipes/cards?ids=` — which is the same card the home feed, the search page and every hub draw
  (PC-384). A recipe that has left the public is not in Search's answer, so the page draws no card for it; a Search
  that did not answer costs the cards and not the article.
- A `product` block holds an **affiliate link's id and nothing else**, by the same rule (GR-09, RP.4.6, PC-395): the page
  reads the product, the shop and the address from Commerce when it renders, so a link an editor turns off leaves every
  article at once.
- Curated menus and seasonal hubs are scheduled content; adding a menu to a plan is idempotent.
- Every video publishes with captions.
- **A piece's byline is the contributors the desk credits** (ED-09, RP.4.3, `rp-4-3-bylines-contributors.md`): one
  row per name per piece, in reading order, each naming a contributor's own page — `editorial.EditorialItems` of kind
  `contributor`, whose title is the name, whose slug is the address and whose standfirst is the sentence under it,
  with `editorial.Contributors` beside it for where they come from, their own site, and the account whose byline it is
  where there is one (PC-375, PC-376). A contributor is **Editorial's row and not a cook's profile**, because a
  PantryPress creator can be bylined and has no PantryCooks account at all; neither byline is read from the other.
  A byline is **not** the piece's writer: `WriterAccountId` is who worked on it at the desk, and a byline is whose
  name a reader sees (PC-377).
- **Bylines link to a profile only when it is public**, which here means the desk has published that contributor's
  page: a draft, one in review, one approved and one archived all carry the name with **no link**, and
  `/api/v1/contributors/{slug}` answers them the same 404 as an address nobody has taken. The server says whether a
  name is a link (`linked`), so no page reads a state to decide (PC-378, PC-381). A page becomes public the way
  everything else on this desk does, which is also what stops anybody publishing their own bio: `approve` is refused
  to a piece's own writer. A contributor's page carries no byline of its own — it is what a byline points at — and no
  picture at all, as a cook's byline carries none (PC-348's rule).
- A contributor's page names **the session's account or none**, never an account id from a request, and an account's
  deletion clears the link and keeps the page (`AccountErasure.Anonymize`, PC-379) — unlike a cook's profile, which
  goes with them (PC-350), because the desk wrote this one and answers for it. A kind whose body is its own is made at
  its own route, not the desk's generic create (PC-380).

## Sponsored and affiliate

- Sponsored products, brand recipes and partnerships carry a visible label; sponsored never outranks organic without
  it, and frequency caps are configuration.
- Affiliate links carry disclosure beside them and no account data: Commerce's, drawn by one component
  (`.claude/rules/commerce.md`, "Affiliate links", RP.4.6).
