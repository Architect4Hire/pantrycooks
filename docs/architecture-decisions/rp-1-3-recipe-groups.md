# RP.1.3 Ingredient and Step Group Decisions

Decisions taken while adding the groups a recipe's ingredients and its method are divided into (RP.1.3, RC-03). They
continue the numbering of [`rp-1-2-recipe-core.md`](rp-1-2-recipe-core.md). Where the owner chose, the record says
so. The owner approved the model, the rendering rule and the write seam before implementation, and chose on the two
questions the design could not settle: whether a recipe may have no groups at all, and whether groups are written
through the recipe's own `PUT` or through routes of their own.

Date: 2026-12-05.

| ID | Decision | Status |
| --- | --- | --- |
| PC-109 | Every recipe has at least one group of each kind, unnamed until someone names it | Decided by the owner |
| PC-110 | Groups are written through the recipe's own create and `PUT`, by id | Decided by the owner |
| PC-111 | The server decides whether a heading is drawn; the public read carries `heading`, not `name` | Decided |
| PC-112 | Neither group index is unique, because a reorder is a cycle of updates | Decided |
| PC-113 | An empty or omitted group list means one unnamed group — the one the recipe already had | **Superseded by PC-116** (RP.1.4) |
| PC-114 | An unknown group id is a bad request, not a conflict | Decided |

## PC-109 Every recipe has at least one group of each kind, unnamed until someone names it

`.claude/rules/recipes.md` says ingredient groups and step groups are **opt-in**. That is kept as a fact about the
editor's experience and deliberately not as a fact about the schema: a recipe always has at least one
`RecipeIngredientGroup` and one `RecipeStepGroup`, and an editor opts in by naming one and adding another.

The alternative — zero or more groups — was put to the owner and declined. It would have meant that RP.1.4's steps
and RP.1.8's ingredient lines each need two homes: a grouped one and an ungrouped one. Two homes means two queries,
two write paths, two orderings and two renderings, and a line that has to move between them the moment an editor
adds a heading. One home means a group is always there to belong to, and "a recipe with one group shows no heading"
(PC-111) is the whole of the difference a reader sees.

What it costs: a create writes two rows nobody asked for, the migration backfills one of each kind for every recipe
that already exists, and the public contract promises a non-empty array where an empty one would have been simpler
to produce. All three are paid once.

The backfill uses `NEWID()` rather than the v7 ids the application writes, as Identity's `ExternalAccountId`
backfill does: there is no way to make a v7 id in T-SQL, and a one-off insert of the rows that exist on the day of
the deployment does not change what insert locality these tables see afterwards.

## PC-110 Groups are written through the recipe's own create and `PUT`, by id

`ingredientGroups` and `stepGroups` are fields of `CreateRecipeViewModel` and `SaveRecipeViewModel`, each a list of
`RecipeGroupViewModel(Guid? Id, string? Name)` whose order is the groups' order. Subresource routes
(`POST/PUT/DELETE /api/v1/admin/recipes/{id}/ingredient-groups`) were put to the owner and declined.

A group belongs to the recipe's own aggregate: the recipe's `Version` token already guards every change to it, so
one route means one transaction, one concurrency check and one answer, and the editors' `PUT` stays a complete
replacement of the recipe rather than a replacement of most of it. Subresource routes would have needed their own
version checks against the same row, their own gateway table entries and their own stale answers, and a reorder
would have become a request that can succeed while the save it belongs to fails.

The id is what makes this work without the churn the gallery accepts (RP.1.2's known gaps). A group named by its id
keeps that row and everything hanging from it; one named without an id is inserted; one the recipe holds that the
list does not name is deleted with its contents. So a rename, a reorder and a deletion from the middle all leave
every surviving group's id alone, which is the property RP.1.4's steps and RP.1.8's lines will reference.

## PC-111 The server decides whether a heading is drawn; the public read carries `heading`, not `name`

A heading separates one group from another. A recipe with a single group has nothing to separate from, so it draws
none — which is `.claude/rules/recipes.md`'s "a recipe with one group shows no heading", read literally, including
when that one group has a name.

The rule is applied in `RecipeMapping.ToHeadings`, on the server, and the public `RecipeGroupServiceModel` carries
`heading`: the words to draw, or null when there are none. The page is given no count to reason about and no rule to
re-implement, so the browser, the SSR render and the apps cannot disagree about it
(`.claude/rules/frontend.md`: the browser renders the server's figures).

The name is not lost when it is not drawn. It stays in the row, the editors' `AdminRecipeGroupServiceModel` carries
`name` — what was typed, whether or not a page would draw it — and the heading comes back the moment a second group
makes one worth drawing, without anybody typing it again. That asymmetry is the point of two models: the public one
answers "what does this page show", the editors' one answers "what is stored".

## PC-112 Neither group index is unique, because a reorder is a cycle of updates

Both tables have a plain `IX_<table>_Recipe_Position` on (`RecipeId`, `Position`) and no unique index at all.

Position cannot be unique in the database. A reorder keeps the same rows and swaps their positions — group A from 1
to 2 while group B is still at 2 — and no order of statements satisfies a unique index while that cycle is in
flight. The alternatives were a two-pass save that shifts every kept row to a temporary position first, which costs
a round trip on every save of every recipe, or deleting and reinserting the rows, which destroys the ids PC-110
exists to keep. What holds the invariant instead is that exactly one method writes positions
(`RecipeRepository.ApplyGroupsAsync`) and always writes them contiguously from 1, under the recipe's `Version`
token, so two editors cannot both write them; the ordering tests are what prove it.

Name is not unique in the database either, and that is a different reason. Two groups of one recipe may not share a
name, and the editor who typed the second one should be told which group and which field — which an index answers
with an exception. It would also answer case-sensitively on SQLite and case-insensitively on SQL Server, so the test
suite and the deployment would disagree about what is allowed. `RecipeGroupRules` checks it with
`OrdinalIgnoreCase`, in the one place every write goes through.

## PC-113 An empty or omitted group list means one unnamed group — the one the recipe already had

> **Superseded by PC-116** (`rp-1-4-recipe-steps.md`, RP.1.4). The owner revisited this before anything went
> inside a group, as the last paragraph of this decision asked. An omitted `ingredientGroups` or `stepGroups` now
> leaves the recipe's grouping, lines and steps exactly as they are, and an explicit empty list is what clears
> them. The reasoning below is kept because it is why the question was left open, not because it is still the rule.

The editors' `PUT` replaces: RP.1.2 decided that an omitted field is a field set to nothing, and the summary, the
hero picture and the gallery all clear by omission. Groups keep that rule rather than inventing a merge rule for one
field, and PC-109 fixes what "nothing" means for them — one unnamed group, because a recipe cannot have none.

Which group is deliberate. `RecipeGroupRules.Check` turns a null or empty list into the explicit one-element list
`[{ id: <the recipe's first group>, name: null }]`, so the row the recipe already had survives with its id and
everything in it, and only the second and later groups go. That matters for the common case this rule really serves:
a client that predates groups, or a screen that never shows them, sends a save with no `ingredientGroups` at all and
must not thereby delete the recipe's ingredients.

Normalising to an explicit list rather than branching also means the write path has one shape: every save applies a
non-empty list of drafts, and there is no "no groups given" case in the repository.

The sharp edge stays, and it is RP.1.2's: a save that names two of a recipe's three groups deletes the third with
its contents, and a save that names none keeps only the first. That is what a replacement means, and the editors'
screen is what has to send the whole set — the same contract the gallery already has, which `PUT` says plainly and
which a reviewed `PATCH` could soften later for every field at once rather than for this one.

**This is the one decision here worth revisiting, and it should be revisited before RP.1.4 and RP.1.8 put anything
inside a group.** A forgotten `ingredientGroups` costs a heading today; it will cost the recipe's ingredients then.
The review below says how easily it is forgotten — Recipes' own test fixture forgot it — and the known gaps say
what the two ways out are.

It was revisited in RP.1.4, and the second of those two ways out is what the owner took (PC-116).

## PC-114 An unknown group id is a bad request, not a conflict

An `id` the request names that is not one of the recipe's own groups answers `recipes.recipe.invalid` (400) under the
path of the group it arrived in — `ingredientGroups[0].id` — and not a conflict.

It reads like a race, and it cannot be one. Anything that deleted or moved that group changed the recipe's row, so
the save would already have been refused as `recipes.recipe.stale.conflict` by the version check that runs before
any content is looked at (RP.1.2). An id that survives that check and still names no group of this recipe is a
caller that made one up or sent another recipe's — a mistake to correct, not a state to re-read. An id on a create
is the same answer for the plainer reason that there is nothing yet for one to identify.

No new error code, therefore: every group refusal is `recipes.recipe.invalid`, carrying the field it is about. What
is new is that Recipes now answers **several** field errors at once, through an `Invalid(errors)` helper of
Catalog's shape (RP.0.9), because both kinds of group are checked together — an editor who mis-typed a heading in
each fixes both in one go rather than one per request.

## Review

`@test-gap-analyzer` ran after implementation, as the prompt asked, and found eleven things. **One was a defect and
is fixed; six were real test gaps and are closed; three are recorded below; one was a misreading.**

**The defect.** A `null` *element* in `ingredientGroups` or `stepGroups` was read as a new unnamed group, because
`Check` reached through it with `group?.Id` and `group?.Name`. So a save sending `[null, { id, name }]` would have
inserted a group and deleted the recipe's own unnamed group with everything in it — the one thing a null cannot
mean is "the group already here". It is now refused under the path of the element (`ingredientGroups[0]`), with a
test that also proves neither of the recipe's groups moved.

**The gap worth more than a test.** The analyser's first finding was that a save which simply **omits** the field
clears the kept group's name and deletes the rest — PC-113's behaviour, but only tested on a recipe whose single
group was already unnamed, so nothing would have caught a change to it. Writing that test found the edge biting in
Recipes' own test fixture: `RecipesHost.RenameAsync` built a `SaveRecipeViewModel` without the group fields, so
every rename in the suite was silently clearing the recipe's grouping. The helper now carries the groups forward by
id, as an editors' screen would, and
`A_save_that_omits_the_field_clears_the_headings_and_keeps_only_the_first_group` pins the behaviour deliberately.
That a reviewed implementation got it wrong in its own fixture, within an hour, is the strongest thing this record
can say about the risk; see the known gaps.

**Six gaps closed**, each with a test: the mixed save (keep one, insert in the middle, delete another) that proves
positions come out 1..n — the whole of what PC-112's non-unique index gives up; a refused group change writing
nothing, not the third group and not the version; a create refused for its slug leaving no group row behind; an
account's erasure leaving a recipe's groups untouched while still making an editor's group save stale (the group
tables' `NotAccountData` listing, asserted rather than stated); a read through a *retired* slug carrying its
headings; and the bounds themselves — 50 groups and a 100-character name, measured after trimming — being allowed
where 51 and 101 are refused. One more was added beside them: the two kinds of group do not share a namespace, so
"For the sauce" may name an ingredient group and a step group of one recipe.

**Recorded, not changed.** Three findings are true and are not this prompt's to answer:

- **The concurrent race answers a different code from the sequential one.** Two editors on one version: the loser's
  save is refused by EF's concurrency token and `ServicePersistence` maps it to `concurrency.stale.conflict`, where
  a sequential stale save is refused by Business's own check as `recipes.recipe.stale.conflict`. Both are
  classified `ProblemRetry.Reread` (checked), so a client reading `retry` is told the right thing either way, and
  the difference is the code string. It is RP.1.2's seam — identical for a title-only save — and the in-memory
  SQLite host cannot interleave two writers, so a test for it belongs with a SQL Server integration fixture.
- **No test executes the migration.** `ServiceTestHost` uses `EnsureCreatedAsync`, so the backfill and the cascade
  foreign keys are not exercised by the unit suite. The cross-service journeys *do* run MigrationService against
  real SQL Server, but against an empty `Recipes` table, so the backfill's `INSERT … SELECT` was verified by hand
  against SQL Server 2025 with three recipes present: three unnamed groups of each kind at position 1, stamped
  `+00:00`. What is genuinely missing — an automated snapshot-to-migration drift check — is missing for every
  service, not only this one.
- **Unicode normalization.** "Béchamel" written NFC and NFD are different names to `OrdinalIgnoreCase`, so a
  recipe can hold both. Catalog's terms have the same property. Deciding that two visually identical headings are
  one name is a product question about every piece of text PantryCooks stores, not about groups.

**The misreading.** The analyser reported that a group's deletion depending on the migration's cascade is untested
and a forward risk for RP.1.4 and RP.1.8. The cascade is declared and in the migration, but there is nothing to
cascade *to* until those prompts: a group holds no child row today, and the test belongs with the first one that
does.

## Known gaps, accepted for now

- ~~**A save that omits the group fields clears the recipe's grouping** (PC-113).~~ **Closed in RP.1.4 by PC-116**,
  which is the second of the two ways out this entry names. The rest of the entry is kept as the record of why.
  This is the known gap that matters
  most, and it is worth more than its place in this list, because it grows: today an omitted
  `ingredientGroups` costs a heading and some empty rows, and once RP.1.8 puts ingredient lines inside those
  groups the same omitted field deletes the recipe's ingredients. The semantics are RP.1.2's `PUT` and the owner
  approved them for groups; the test fixture that got it wrong within the hour (see the review) says plainly how
  easy it is to get wrong. **Worth the owner's decision before RP.1.4 and RP.1.8 put anything in a group**: either
  the editors' route becomes a `PATCH` with an explicit partial-update document for every field at once
  (`.claude/rules/api-contract.md` already describes one), or an omitted group list means "leave the groups alone"
  while an empty one means "clear them", which breaks the `PUT`'s own rule for this field only. Nothing in MVP
  depends on the answer yet, which is why it is recorded rather than taken here.
- **A group holds nothing yet.** The rows exist, they are ordered and named, and there is no ingredient line and no
  step to put in one until RP.1.8 (RC-02) and RP.1.4 (RC-04). That is the prompt order, and it is why "a group's id
  survives a rename, a reorder and a neighbour's deletion" is tested now rather than assumed then.
- **No group heading on any page.** The public read answers `heading`; the recipe page that draws it is RP.1.10's.
- **A published recipe's groups change at once**, exactly as its title and pictures do (PC-108). Renaming a group,
  adding one or deleting one is an edit in place until RC-11's versioning (RP.10.13).
- **No audit of a regrouping.** Who split a recipe's ingredients is a log line, not a row, until the admin audit
  log (RP.3.1) — the same gap RP.1.2 recorded for publishing and renaming.
- **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11, RP.1.1 and RP.1.2 recorded: `LimitedOperation` does not
  exist. The editors' routes sit behind the gateway's `account` limit.
- **50 groups per kind** is a bound chosen to keep a row count finite, not a product rule anybody asked for. No real
  recipe comes near it; the number lives in `RecipeGroupRules` and moves by a change to that constant.
