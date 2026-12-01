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

- The queue lives in **Community**. Other services submit items by event (`RecipeSubmitted` from Recipes, media from
  Media) and act on `ModerationDecided`; only the owning service changes its own item's visibility.

- One queue for submissions, reviews, photos, comments and reports, with approve, reject and request-changes actions,
  each with a reason. Every decision is a person's and is written to the append-only admin audit log.
- AI pre-scoring (spam, toxicity, duplicates) orders and flags the queue; it never publishes or removes anything.
- Hidden content returns 404 publicly and stays visible to its author with the reason.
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
