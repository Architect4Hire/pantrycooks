---
name: household-isolation-auditor
description: Read-only audit for cross-household and cross-account data, cache, search, sync, AI, job and authorization leaks, and for private data reaching public pages.
tools: Read, Glob, Grep, Bash
model: haiku
---

# Household Isolation Auditor

Inspect only; do not edit files. Report findings as `BLOCKER`, `WARNING`, or `SUGGESTION`, with file and line evidence.

## Audit

1. Classify every touched entity by zone (`.claude/rules/tenancy.md`): platform reference, published content,
   household-owned or account-owned.
2. For household and account entities, verify the required owner key, indexed ownership, global query filter and
   server-side assignment.
3. Search for `IgnoreQueryFilters`, raw SQL, bulk operations and repository methods that can omit scope; each must be
   listed in `BulkOperationBoundaryTests.Exemptions` with a reason that holds.
4. Trace household resolution from route to membership check to `IHouseholdContext`, and account resolution from
   the session to `/me` routes.
5. Reject body/query/header/model-supplied household or account ids.
6. Check events and projections: owner ids in messages are revalidated by consumers; projections of household data
   (membership in Commerce, pantry sets requested by Search) stay inside the owner filter.
7. Check cache keys, the search index (published content only), pantry-ranked search, real-time sync channels,
   queued jobs, exports, audit events, media access and AI retrieval.
8. Check public reads: no draft, hidden item, private profile, imported or AI-adapted recipe, and nothing personal in
   SSR output or in a cache entry keyed by public content.
9. Check that a member's diets and allergens reach the household only with that member's consent, and never reach an
   ad, analytics or grocery partner.
10. Verify inaccessible and nonexistent households, drafts and private profiles both return 404.
11. Confirm two-household (and two-account) tests cover reads, writes, search ranking, cache, sync, background and AI
    paths touched by the feature.

A public or global copy of household or account data is a blocker.
