# RP.1.4 Recipe Step Decisions

Decisions taken while adding a recipe's ordered steps with their photographs, their timers and the ingredient lines
they use (RP.1.4, RC-04). They continue the numbering of
[`rp-1-3-recipe-groups.md`](rp-1-3-recipe-groups.md). Where the owner chose, the record says so. The owner approved
the step model, the write seam and the reference rule before implementation, and chose on the three questions the
design could not settle: where the ingredient line row comes from, what an omitted group list means now that a
group holds the recipe's method, and whether one request may create a line and a step that uses it.

Date: 2026-12-05.

| ID | Decision | Status |
| --- | --- | --- |
| PC-115 | The minimal ingredient line row arrives here; RP.1.8 adds the parse columns to it | Decided by the owner |
| PC-116 | An omitted group list leaves the recipe's grouping, lines and steps alone; an empty one clears them | Decided by the owner; replaces PC-113 |
| PC-117 | A step's number runs across the whole method and is the server's, computed and stored nowhere | Decided |
| PC-118 | A reference to a line the save removes is dropped with a warning on the answer; one to a line the recipe never had is refused | Decided |
| PC-119 | An account's erasure takes its photograph off every step that showed it | Decided |
| PC-120 | A step cannot reference a line created in the same request | Decided by the owner |

## PC-115 The minimal ingredient line row arrives here; RP.1.8 adds the parse columns to it

RC-04's steps reference ingredient lines. There was no ingredient line row: RP.1.3 recorded that "the lines inside
them arrive with RP.1.8", and RP.1.8's own scope (RC-02) is the **parser** — quantity, unit, canonical ingredient,
preparation note, optional flag, confidence.

`RecipeIngredientLines` is therefore created here with three columns and nothing else: the group it is in, its
position in that group, and `Text` — the line as its author typed it. RP.1.8 adds its columns to a row that exists.

The alternatives were put to the owner and declined. Shipping steps with no references at all would have left
RP.1.4's own `SCOPE` line and its `RESTRICTION` undelivered and its "verify with tests for references"
undoable — and RP.1.10's recipe page would have drawn a method that cannot say which ingredient a step uses.
Shipping every column `.claude/rules/recipes.md` lists for a line, nullable, the way RP.1.2 shipped
`Recipe.VideoAssetId` ahead of its behaviour, would have avoided a second migration at the cost of six columns no
code reads; one service's own schema has no cross-service coordination cost to a second migration, so the migration
is the cheaper half.

What is genuinely RP.1.8's and is not here: nothing about a line is parsed, normalised, linked to a canonical
ingredient or scored for confidence, and `Text` is not interpreted anywhere. The one thing every version of the
line agrees on is the author's text, which `.claude/rules/recipes.md` requires be preserved whatever a parser later
makes of it, so that is the column the reference hangs off.

## PC-116 An omitted group list leaves the recipe's grouping, lines and steps alone; an empty one clears them

**This replaces PC-113**, which `rp-1-3-recipe-groups.md` recorded as decided but open, with the instruction that it
be revisited "before RP.1.4 and RP.1.8 put anything inside a group". This is that prompt, and the owner revisited
it.

A null or omitted `ingredientGroups` or `stepGroups` on the editors' `PUT` now leaves the recipe's groups, its lines
and its steps exactly as they are. An explicit empty list is the one way to clear them, and clears them back to one
unnamed empty group, because PC-109 means a recipe cannot have none.

Under PC-113 an omitted list meant "one unnamed group — the one the recipe already had", which cost a heading and
some empty rows. With a method inside those groups the same omitted field would delete the recipe's ingredients and
every step of its method, and the save that did it would answer `200`. RP.1.3's review is the evidence that this is
not a hypothetical: Recipes' own test fixture omitted the field and silently cleared the grouping of every recipe it
renamed, within an hour of PC-113 shipping, under review.

It does break the `PUT`'s replace rule for two fields, and that was the owner's trade. The precedent is in the same
model: `Slug` has been "null means keep the current one" since RP.1.2, for the same reason — what an omission
destroys cannot be put back. A rename never frees the old slug again; a dropped group takes the recipe's
ingredients and method with it. Those three fields are now the model's documented exceptions, each changed only
when the request names it, and the two others (the summary, the hero picture, the gallery) still clear by omission
because each of them is one value an editor can type again.

The alternative the owner declined was PC-113's other way out: reshaping the editors' route as a `PATCH` with an
explicit partial-update document for every field at once, which `.claude/rules/api-contract.md` describes. That is
the cleanest answer and a larger change than this prompt — it reshapes the whole admin contract, its snapshot and
every test that saves a recipe — so it stays available rather than taken. If it is taken later, these two
exceptions are what it subsumes.

The normalisation PC-113 valued is kept where it can be: an empty list still becomes the explicit one-element list
`[{ id: <the recipe's first group>, name: null, contents: [] }]`, so a clearing save has one shape. What is new is
that `RecipeContent.IngredientGroups` and `.StepGroups` are **nullable**, and null means the repository does not
read those rows and does not write them.

One consequence is worth naming: a save that removes an ingredient line while saying nothing about the steps still
drops the references to it, because the reference rows cannot survive the line (PC-118). The steps themselves are
untouched; what they use changes.

## PC-117 A step's number runs across the whole method and is the server's, computed and stored nowhere

`RecipeStep.Position` is the step's place **within its group**. The number a cook reads is 1 to n across the
**whole** method, running on through every group heading — "For the sauce" 1, 2; "To assemble" 3, 4 — and it is
computed in `RecipeMapping.Numbered` and carried on the public and the editors' step model as `number`.

Two things follow from that, and both are the point. It is **not stored**, because it is not a fact about the step:
it is a fact about where the step sits, and a reorder, a group's deletion or a step moving between groups changes
it without touching the step at all — a stored number would be a column every one of those writes has to remember
to rewrite. And it is **the server's**, for the reason the heading is (PC-111): the browser does no domain
arithmetic (`.claude/rules/frontend.md`), and a number computed in the browser, again in the SSR render and again
in each app is three chances for a cook following step 7 on a phone and step 7 read aloud by an app to be looking
at different steps.

Running the numbers on rather than restarting them at each heading is how recipes are written and how a cook refers
to them. A group heading in a method is a signpost, not a new beginning.

## PC-118 A reference to a line the save removes is dropped with a warning on the answer; one to a line the recipe never had is refused

RP.1.4's `RESTRICTION` is that "a reference to a removed ingredient line is dropped with a warning, never left
dangling". There are three cases and they get three answers.

A reference naming a line **this save keeps** is written. A reference naming a line **the recipe has and this save
removes** is dropped, the save succeeds, and the answer says what it cost. A reference naming a line **the recipe
never had** — another recipe's, or an invented id — is refused with `recipes.recipe.invalid` under that step's own
path, by PC-114's reasoning: anything that really deleted that line would have changed the recipe's row, so the
save would already have been refused as `recipes.recipe.stale.conflict` before any content was looked at. An id
that survives the version check and still names nothing is a caller's mistake, not a race.

Dropping rather than refusing is the right half of that for the case the restriction is about. Refusing would make
deleting an ingredient impossible until every step that mentions it has been edited first, which is not what an
editor deleting a line means; keeping the reference is the dangling row the restriction forbids.

**The warning channel is new.** There was no server-side warning convention anywhere in PantryCooks: a facade
either succeeded or returned an `OperationError`. `AdminRecipeServiceModel` now carries
`warnings: [{ path, message }]`, empty on a read and on a write that cost nothing. The path is the request field it
is about — `stepGroups[1].steps[0].ingredientLineIds` when the step was sent, `ingredientGroups` when it was not —
so it is the same shape a field error has and a form can show it beside the control that caused it
(`pc-field`'s warning, `pc-validation-summary`'s `warning` severity). A warning is a fact about one write, not
about the recipe, so a later read answers none.

**"Never dangling" is a property of the schema as well.** The line's side of
`RecipeStepIngredientLines`' foreign key cascades in the database, so a line's deletion takes every reference to it
whatever code does or forgets. The step's side is `NO ACTION` with EF's `ClientCascade`, and that asymmetry is
forced: two cascading paths into one table are what SQL Server refuses, and the line's is the one the restriction
needs. The application deletes both sides explicitly anyway — a removed line's references before the line, and a
removed step's references with the step — so the rule holds on every database the suite runs on and does not
depend on which rows happen to be tracked. The cascade is the floor under that, not the mechanism.

For the same reason a line and a step hang from their **group** and not from the recipe: the group already cascades
from the recipe, so `Recipes → RecipeIngredientGroups → RecipeIngredientLines → RecipeStepIngredientLines` is one
chain rather than two paths. `RecipeId` on a line and on a step is a denormalised indexed column with no foreign
key of its own, as `Recipe.Slug` is denormalised from `RecipeSlugs`.

## PC-119 An account's erasure takes its photograph off every step that showed it

A step may show a Media asset, by id, exactly as the recipe's hero picture and gallery do (PC-100) — so a step
joins what PC-101's erasure has to reach. `ErasePicturesAsync` now nulls `RecipeSteps.PictureAssetId` for every
erased asset and touches the recipes that showed one, so the step keeps its words and loses its picture rather
than pointing at bytes Media has deleted, and an editor holding the old version is told to read the recipe again.

`RecipeSteps` is still `NotAccountData` on `RecipesAccountData.Tables`, for the reason the `Recipes` row itself is:
a deletion edits these rows, but that is the picture's erasure reaching the step, not the step being an account's.
`RecipeIngredientLines` and `RecipeStepIngredientLines` are `NotAccountData` outright — an ingredient and two ids.

## PC-120 A step cannot reference a line created in the same request

A new line has no id until it is written, so a step sent in the same request has nothing to name. A reference may
therefore name only a line the recipe already has and this save keeps; creating a line and referencing it takes two
saves.

The two alternatives were put to the owner and declined. Letting the caller generate the new line's id would make
one request enough and would reverse PC-114's "an id on a create is refused" for this one field. Request-local
keys — a caller-chosen key on a new line, referenced by key or by id — would be fully expressive at the cost of two
parallel reference vocabularies in the contract and in every validation path.

Nothing in MVP pays for it: the editors' routes have no screen yet, and a screen that saves after each edit never
notices. A screen that edits a whole recipe and saves once would, which is why it is in the known gaps.

## Review

`@test-gap-analyzer` ran after implementation, as the prompt asked, and found eleven things. **One was a defect and
is fixed; seven were real test gaps and are closed; three are recorded below.**

**The defect.** `RecipeGroupRules.References` checked a step's `ingredientLineIds` for duplicates against the
references it had **kept**, not against every id named. A dropped reference is never added to that list, so a line
the same save removes, named twice in one step, was counted as two dropped references and the save succeeded with a
warning reading "2 step references…" — where the identical mistake about a line the save keeps is refused. The two
halves of PC-118's boundary disagreed. It now checks against every id named, before the kept-or-removed branch,
with a test that the answer is the same refusal either way.

**Seven gaps closed**, each with a test:

- **PC-116's own rule was pinned only by group id.** Both the old and the new omission tests asserted the groups
  and said nothing about their contents, so a regression that emptied the rows under a kept group would have passed
  them — the single most important rule in this prompt, tested by its weakest assertion.
  `A_save_that_omits_both_group_fields_keeps_every_line_step_and_reference` now asserts the line rows, the step
  rows and the reference rows, and `One_field_may_be_sent_while_the_other_is_left_alone` does it one field at a
  time.
- **The distinction was untested on the wire.** Absent and `[]` are the same C# value only if the deserialiser
  makes an absent property null, which no test showed.
  `An_absent_group_field_and_an_empty_one_are_told_apart_on_the_wire` saves over HTTP both ways.
- **A line or a step moved out of a group the same save deletes.** A group cascades to its contents in the
  database, so this only works if EF writes the row's move before its old group's deletion; if it ordered them the
  other way a valid save would answer `409` with the row gone. It does order them correctly, and
  `A_line_and_a_step_move_out_of_groups_the_same_save_deletes` is what shows it rather than reasoning about it.
- **Deleting a step with references, which is the one path nothing but the application protects.** The reference
  table's foreign key to the step is `NO ACTION`, so a missing line of code is a `547` rather than an orphan.
  `Deleting_a_step_group_takes_its_steps_and_their_references` covers it in the suite, and the recipe journey now
  deletes a step group holding a referenced step **against real SQL Server**, which is the only place that
  constraint exists.
- **Another recipe's line id or step id.** Refused by `CheckOwnedId`, and had it not been, the repository's
  `existingLines.Single` would have thrown a `500`. Covered for both kinds, with the other recipe asserted
  untouched; an id on a create is covered for both kinds too, and a create that references a line it creates
  (PC-120 on the one route with no existing line at all).
- **Step deletion had no test at all**, and `stepGroups: []` was only ever reached through the ingredient side.
  Both are covered, along with a reorder within a group that keeps every id in both kinds, an empty group in the
  middle of a numbered method, and `MaxLinesPerStep`.
- **One erased picture in four places across two recipes** — hero, gallery and a step of each — with both recipes'
  versions moving, and a step refused `picture_not_ready` when it tries to name that asset again.

One more was added beside them, and it closes a gap RP.1.3 recorded as missing for **every** service:
`MigrationTests.The_migrations_match_the_model` asserts `HasPendingModelChanges` is false against the design-time
SQL Server context, following Identity's `ExternalAccountIdMigrationTests`. The rest of the suite runs on SQLite
through `EnsureCreatedAsync`, which builds the schema from the model and never reads a migration — so until now a
model change nobody generated a migration for passed every test here and failed on a deployment.

**Recorded, not changed.** Three findings are true and are not this prompt's to answer:

- **Two editors saving at the same version.** On SQL Server the loser is refused by EF's concurrency token and
  `ServicePersistence` maps it to `concurrency.stale.conflict`, where a sequential stale save is refused by
  Business as `recipes.recipe.stale.conflict`; both are classified `reread`, so a client reading `retry` is told
  the right thing either way. This is RP.1.2's seam and RP.1.3 recorded it already: the in-memory SQLite host
  cannot interleave two writers, so the test belongs with a SQL Server integration fixture. The same applies to an
  editor's save racing the erasure's own `Touch`.
- **The delete actions themselves are not asserted.** The journey proves the **behaviour** that depends on them —
  a referenced step deleted without a `547`, a line deleted taking its references — which is the better test. A
  `sys.foreign_keys` query asserting `CASCADE`, `CASCADE`, `NO_ACTION` would pin the mechanism rather than the
  outcome, and belongs with whatever first needs to read a deployed schema.
- **There is no `CHECK` constraint** on `TimerSeconds`, `Position` or `Text`. The application enforces all three in
  one place. Whether this schema wants database-level checks is a question about every table in PantryCooks, not
  about these three columns.

## Known gaps, accepted for now

- **A line and a step cannot be created and referenced in one request** (PC-120). Harmless until there is an
  editors' screen that batches a whole recipe into one save; the two ways out are in that decision.
- **Nothing about a line is parsed.** `Text` is the author's words and no code reads them: no quantity, no unit, no
  canonical ingredient, no confidence, and therefore no scaling, no pantry match and no shopping list yet. That is
  RP.1.8 (RC-02), which adds its columns to this row.
- **A step's timer is a number, not a schedule.** `timerSeconds` is bounded to one second to twenty-four hours, and
  a longer rest — "leave the dough overnight" — is prose in the step's own text. The bound is a constant in
  `RecipeStepLimits` and moves by a change to it. There is no timer **service**: `pc-timer-button` is the library's
  and the thing that counts is the page's, which is CK-03's (RP.11.x).
- **No step is drawn anywhere.** The public read answers the method, numbered, with its pictures and references;
  the recipe page that draws it is RP.1.10's, and cook mode is CK-03's.
- **A recipe row is not deleted by anything**, and if a route ever deletes one, the two independent cascade chains
  into `RecipeStepIngredientLines`' two parents are not ordered against each other by SQL Server. A recipe is
  retired, never deleted (`.claude/rules/recipes.md`), so there is nothing to order today; the prompt that adds a
  deletion deletes the reference rows itself.
- **A published recipe's method changes at once**, exactly as its title, pictures and groups do (PC-108). Editing a
  step, adding one or deleting one is an edit in place until RC-11's versioning (RP.10.13).
- **No audit of an edit to the method.** Who changed a step is a log line, not a row, until the admin audit log
  (RP.3.1) — the same gap RP.1.2 and RP.1.3 recorded.
- **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11, RP.1.1, RP.1.2 and RP.1.3 recorded:
  `LimitedOperation` does not exist. The editors' routes sit behind the gateway's `account` limit.
- **200 lines and 200 steps per recipe, 40 lines per step** are bounds chosen to keep a row count finite, not
  product rules anybody asked for. They live in `RecipeStepLimits`.
- **The warning channel has one user and no client.** `warnings` is answered by one write for one reason (PC-118).
  Its shape is also not uniform: when the steps are sent it is one warning per affected step, at that step's path;
  when they are not it is one aggregate warning at `ingredientGroups` carrying the count, because naming steps the
  request never mentioned would be stranger. Both are pinned by tests. If a second kind of warning arrives,
  whether warnings belong on every write's answer or in a shape of their own is worth deciding then rather than
  now.
- **Two editors saving one recipe at once is untested**, as it was after RP.1.2 and RP.1.3: the SQLite host cannot
  interleave two writers, and the concurrent race answers `concurrency.stale.conflict` where the sequential one
  answers `recipes.recipe.stale.conflict` (both `reread`). It wants a SQL Server integration fixture, which no
  prompt has built.
- **No `CHECK` constraint** backs `TimerSeconds`, `Position` or `Text`; the application is the only thing that
  enforces them. Whether this schema wants database-level checks is a question about every table in PantryCooks.
