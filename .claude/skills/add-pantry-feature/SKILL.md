---
name: add-pantry-feature
description: Implement pantry inventory, pantry match, shopping lists, meal plans, real-time household sync, or grocery hand-off behavior.
---

# Add a Pantry, List or Plan Feature

Read `.claude/rules/pantry.md`, `.claude/rules/tenancy.md` and, for anything that reaches a store,
`.claude/rules/commerce.md`.

1. Confirm the data is household-owned and the route is `/api/v1/households/{householdSlug}/...`; use
   `add-household-entity` for new tables.
2. Reuse the pantry-match service for anything that asks "do we have it?". Never recompute a match in a controller,
   a component or a prompt.
3. Model quantity changes as deltas; never let a quantity go below zero; make list-building and plan-to-list
   idempotent.
4. Anything automatic (barcode, receipt, delivered order, "I cooked this", low stock) produces a proposal the user
   confirms.
5. Publish changes to the household's real-time channel only; define the conflict rule for concurrent edits and the
   offline merge.
6. Treat a member's allergens as hard constraints wherever plans or suggestions are produced; check them in code.
7. Send a grocery partner only what one order needs, through the grocery gateway.
8. Add tests: two households, concurrent edits from two members, offline merge, idempotent rebuild, unit-incompatible
   matches, and the 2 s sync budget.
9. Run `@household-isolation-auditor` and `@test-gap-analyzer`.
