---
name: add-community-feature
description: Implement user-generated content (submissions, reviews, tweaks, made-its, Q&A, comments, profiles, follows, collections), moderation, or editorial workflow.
---

# Add a Community or Editorial Feature

Read `.claude/rules/community.md` and `.claude/rules/tenancy.md` first.

1. Name the author, the zone (account-owned until published) and the recipe or article version the content refers to.
2. Route every new kind of content through the moderation queue; nothing is public before a person approves it, and
   anything public can be hidden with a reason.
3. Enforce one-per-account rules (rating, helpful vote, daily made-it) in Business with a unique index behind them.
4. Maintain aggregates (average rating, counts) incrementally and add the reconciling job.
5. Respect blocking and private profiles in every read, feed, mention and notification.
6. Rate-limit creation with `[OperationLimit]`.
7. For editorial work, model the workflow states and roles explicitly, schedule through the Worker, and audit every
   transition.
8. Label sponsored content and keep affiliate disclosure beside the link.
9. Add tests for moderation transitions, visibility of hidden and private content, one-per-account rules, blocking,
   aggregate reconciliation and two-account isolation of drafts.
10. Run `@architecture-reviewer`, and `@design-review` for UI.
