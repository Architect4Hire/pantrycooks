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
- One queue for submissions, reviews, photos, comments and reports, with approve, reject and request-changes actions.
  A refusal and a request for changes are refused without a reason, because the author is shown it; an approval needs
  none (PC-258). Every decision is a person's and is written to the append-only admin audit log in the transaction
  that records it.
- An item is one version of one thing — `(service, subject, version)` is unique, which is what makes intake
  idempotent in the database — and is judged once per time it is queued. Changes asked for and sent back put it back
  in the queue and keep every decision ever taken on it (PC-256).
- The queue holds what a row shows — the kind, the title as its author wrote it, who wrote it, when, the state and the
  reason — and no part of the thing itself. Community makes no call to read another service's content; the page links
  to the subject, whose own service answers for it (PC-259). A **review** is Community's own, so its row shows the
  words' opening and the moderators' detail read carries the whole of them, which is a read of its own store and no
  call at all (RP.3.7, PC-328); a long review is scored on that opening, which is recorded rather than hidden.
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
  `/api/v1/me/moderation/decisions` (RP.3.5), a review's on the review's own read, because Community holds both the
  review and the decision and that is one read rather than two (RP.3.7).
- Blocking: a blocked account sees none of the blocker's content and cannot reply to or mention them.
- A private profile shows nothing beyond the display name.

## Editorial

- Roles: writer, editor, test kitchen, publisher. Workflow: `Draft → InReview → Approved → Scheduled → Published →
  Archived`. Scheduled publishing runs in the Worker; every transition is audited.
- Articles embed **live** recipe cards (title, rating, image read at render), never a stale copy.
- Curated menus and seasonal hubs are scheduled content; adding a menu to a plan is idempotent.
- Every video publishes with captions.
- Bylines link to a profile only when it is public.

## Sponsored and affiliate

- Sponsored products, brand recipes and partnerships carry a visible label; sponsored never outranks organic without
  it, and frequency caps are configuration.
- Affiliate links carry disclosure beside them and no account data.
