---
name: add-household-entity
description: Add a household-owned or account-owned entity with EF configuration, isolation, service boundaries, migration, and two-owner tests.
---

# Add a Household or Account Entity

1. Classify the entity by zone (`.claude/rules/tenancy.md`). Shared vocabulary is platform reference; published
   recipes and reviews are published content; pantry, lists, plans and grocery choices are household-owned; recipe
   box, notes, drafts, imports, AI variants and preferences are account-owned.
2. Put it in the owning service's `Domain` project and schema; never in a schema another service owns. Add the
   required owner key (`HouseholdId` or `AccountId`), timestamps, a concurrency token for edited data, and the
   matching owned-entity interface.
3. Configure required ownership, an indexed foreign key, owner-relative unique indexes, lengths, delete behavior and
   the global query filter.
4. Set ownership from `IHouseholdContext` or the session's account; exclude it from create/update ViewModels and
   mapping.
5. Add repository methods that use stable ids and let the query filter enforce scope.
6. Add DataLayer, Business, Facade, ServiceModel, validator and mapper changes through the standard seam.
7. For data members edit at once (pantry quantities, list lines), model changes as deltas or with explicit conflict
   rules, and publish them to the household's real-time channel only.
8. Generate the EF migration for that service's `DbContext` only; review it but do not hand-edit routine generated code. Account erasure lists the new
   table, or `AccountErasureCoverageTests` fails.
9. Add tests with the same public id or natural key in two households (or two accounts): cross-owner read, update,
   delete, search ranking, cache, sync and unknown-owner behavior.
10. Run `@household-isolation-auditor`.

Do not scope platform vocabulary to a household. Do not make pantry, lists, plans, notes or private recipes public.
