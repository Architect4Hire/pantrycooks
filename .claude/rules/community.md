# Community, Moderation and Editorial

User-generated content is the Allrecipes engine; moderation and the test kitchen are what keep it trustworthy.

## User-generated content

- Submissions, reviews, made-it photos, tweaks, Q&A, comments, collections and profiles are authored by an account.
  Nothing user-generated is public until moderation passes it, and anything public can be hidden by moderation.
- One rating per account per recipe, editable; an edit replaces the rating. One helpful vote per account per review.
- Tweaks are structured (swap, add, change amount, change time) and reference canonical ingredients where possible.
- A remix credits and links its original, always.
- Submissions and reviews are rate-limited per account (`LimitedOperation`).

## Moderation

- The queue lives in **Community** (RP.3.2, AD-02, `rp-3-2-moderation-queue.md`). Other services submit items by
  event (`RecipeSubmitted` from Recipes, media from Media) and act on `ModerationDecided`; only the owning service
  changes its own item's visibility. There is no route that puts something in the queue, so nothing can be queued in
  another account's name.
- One queue for submissions, reviews, photos, comments and reports, with approve, reject and request-changes actions.
  A refusal and a request for changes are refused without a reason, because the author is shown it; an approval needs
  none (PC-258). Every decision is a person's and is written to the append-only admin audit log in the transaction
  that records it.
- An item is one version of one thing — `(service, subject, version)` is unique, which is what makes intake
  idempotent in the database — and is judged once per time it is queued. Changes asked for and sent back put it back
  in the queue and keep every decision ever taken on it (PC-256).
- The queue holds what a row shows — the kind, the title as its author wrote it, who wrote it, when, the state and the
  reason — and no part of the thing itself. Community makes no call to read another service's content; the page links
  to the subject, whose own service answers for it (PC-259).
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
- Hidden content returns 404 publicly and stays visible to its author with the reason. **Not yet true:** the author's
  own view of a refused or returned submission arrives with the submission form (CM-01, RP.3.5); the reason is
  recorded and readable by moderators now.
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
