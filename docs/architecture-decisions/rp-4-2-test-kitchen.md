# RP.4.2 — Test-kitchen tested recipes

*Requirement ED-01. Builds on RP.4.1 (AD-01, the editorial workflow) and RP.1.7 (RC-10, a recipe's provenance).*

Decisions taken while giving PantryCooks' own test kitchen a desk: the "Test-kitchen tested" badge, the date it was
marked and the tester's notes, recorded by the `TestKitchen` role and shown on the recipe's own page. They continue
the numbering of [`rp-4-1-editorial-workflow.md`](rp-4-1-editorial-workflow.md). The owner was shown the badge and the
notes before implementation and chose on three questions.

Date: 2026-12-17.

| ID | Decision | Status |
| --- | --- | --- |
| PC-368 | A verdict is a record of its own in Editorial, with no workflow of its own | Decided by the owner |
| PC-369 | Only the test kitchen records a verdict; the whole desk reads it | Decided |
| PC-370 | The desk reads which recipe a slug names from Recipes, once, and copies its title for its own list | Decided by the owner |
| PC-371 | The date is the server's, set once per spell of being tested | Decided |
| PC-372 | A withdrawal keeps the row, and the revision is what orders two verdicts; revision 0 is this service's own mark | Decided |
| PC-373 | The notes are public, on the recipe's page, and Recipes keeps them | Decided by the owner |
| PC-374 | Recipes' interim route is retired, and Recipes records the mark as the service | Decided |

```text
Editorial  editorial.RecipeTests (recipeId PK · recipeTitle · recipeSlug · testedAt? · notes? · tester? · version)
           GET  /api/v1/admin/cms/recipe-tests            (desk roles)   ?state=tested|withdrawn
           GET  /api/v1/admin/cms/recipe-tests/{recipeId} (desk roles)
           GET  /api/v1/admin/cms/recipe-tests/recipes/{slug} (desk roles)  → one hop to Recipes
           PUT  /api/v1/admin/cms/recipe-tests/{recipeId} { version, notes }   TestKitchen only
           DELETE …/{recipeId}?version=                                        TestKitchen only
           Editorial.RecipeTested.v1 { recipeId, revision, testedAt?, notes? } → recipes
           editorial.recipe-test.recorded · editorial.recipe-test.withdrawn    (admin audit)

Recipes    + TesterNotes nvarchar(2000) NULL · TestRevision bigint NOT NULL DEFAULT 0
           GET /internal/v1/recipes/test-kitchen/{recipeId}   ·   …/slugs/{slug}     (service tokens)
           consumes Editorial.RecipeTested.v1 → the mark, the date, the notes; restages the publication
           retired: PUT /api/v1/admin/recipes/{id}/test-kitchen                      (PC-138)

Web        /app/admin/cms/test-kitchen — the verdicts as a library, a recipe and its notes in a drawer
           the recipe page: "Tested · 4 December 2026", and a "From our test kitchen" card
```

## PC-368 A verdict is a record of its own in Editorial, with no workflow of its own

RP.4.1 named the `TestKitchen` role, gave it no transition, and said RP.4.2 would. The owner was shown two ways to
give it one and chose the first:

- **a record of its own** — `editorial.RecipeTests`, written and withdrawn by the `TestKitchen` role, each write
  audited and published; or
- **a new kind on the desk** — a `test-note` item moving through RP.4.1's one table, with the transition table made
  kind-aware and `Slug` made nullable.

A verdict is **not content the desk publishes**. It has no page, no URL, no standfirst and no reader of its own: it is
a fact about somebody else's page. Putting it through `Draft → InReview → Approved → Scheduled → Published` would have
meant an editor approving and a publisher publishing what the kitchen found — so the mark would not have been the test
kitchen's, against this prompt's own restriction — and it would have required a nullable slug on a shipped table whose
whole point is that a piece is read at one.

So PC-362's "one row and one workflow for everything the desk publishes" stands untouched: `EditorialTransitions` and
`EditorialKinds` are exactly as RP.4.1 left them. What the fourth role has instead of a transition is **work of its
own**, which is what RP.4.1 actually lacked.

The row is **keyed by the recipe**, so "one verdict per recipe" is the database's rule and recording twice writes one
row. Its state is read off its date — `tested` when there is one, `withdrawn` when there is not — and the server
answers that word, so no page works it out.

## PC-369 Only the test kitchen records a verdict; the whole desk reads it

`[Authorize(Roles = DeskPolicy)]` on the controller and the `TestKitchen` role in the Business: the four editorial
roles open the reads, as they open the rest of the desk (PC-367), and `Record` and `Withdraw` are the fourth role's
alone. No role implies another (`.claude/rules/auth.md`), so a writer, an editor and a publisher each get 403 on a
write — which a test asserts for each of the three.

Reading is the whole desk's because an editor placing a recipe in an article wants to know whether we have cooked it.
Every read carries `editable`, worked out by the server from the caller's own roles, so no page reasons about them.

The notes are **not** a reason on the audit row. Only an action that takes words records them (PC-367), and a verdict
takes none: the notes belong to the verdict, where a cook reads them, and an append-only log an account's erasure
cannot clear a sentence from is no place for a paragraph of someone's writing.

## PC-370 The desk reads which recipe a slug names from Recipes, once, and copies its title for its own list

Editorial holds no recipes. The owner chose **one synchronous hop** over a desk that knows only ids:

- `GET /internal/v1/recipes/test-kitchen/slugs/{slug}` answers the recipe a tester typed the address of — current slug
  or retired, so an address copied before a rename still finds it (PC-98) — and `…/{recipeId}` answers by id when a
  verdict is recorded. Both answer a recipe **in any state**, because the kitchen cooks a recipe before it is
  published as well as after, and for a **public source only**: an account's own imported or AI-adapted copy is 404
  here, exactly as it is to an editor, and a recipe nobody has looks the same (PC-136).
- The edge is declared in the AppHost's `internalCalls` (`editorial → recipes`), which is what lets the gateway mint
  Editorial a token for Recipes' audience. It is `.claude/rules/services.md`'s one hop: made when a member of the desk
  asks, never on the desk's own list, and never a second hop.
- Recipes being unreachable is said — `editorial.recipe-test.recipes.unavailable`, a 503 with `retry: later` — rather
  than becoming a 500 or a verdict about a recipe nobody could name. Nothing is written.

The subject read also carries **`markedAt`**: the mark Recipes already holds, which is not the same as a verdict of
this desk's. RP.1.7's interim route and the development library both left marks with nothing behind them, and a desk
that showed such a recipe as untested would tell a tester the opposite of what every reader sees. The drawer says so,
and recording a verdict replaces it.

The recipe's **title and slug are copied onto the verdict** for the desk's own list, and read for nothing else: the
recipe page reads its title from Recipes, which owns it. A renamed recipe therefore shows its old title on this desk
until the kitchen touches the verdict again — a stale label on a staff list, not a wrong fact on a public page.

**Only an editorial recipe is tested** (ED-01). Editorial refuses anything else with
`editorial.recipe-test.not_testable.unprocessable` — `unprocessable` because a source never changes, so waiting
answers the same — and Recipes refuses it again when the verdict arrives. The second check is the one that counts: an
id in a message is trusted only because the producer's outbox wrote it, and is still checked against what the owner
holds (`.claude/rules/messaging.md`). The first exists so a tester is told, rather than left looking at a verdict
nothing ever acted on.

## PC-371 The date is the server's, set once per spell of being tested

`testedAt` is the clock's when a recipe becomes tested, and no request field: a tester cannot say when the kitchen
cooked it. Rewriting the notes of a standing verdict **does not move it** — the date is when the recipe became tested,
and rewriting a sentence does not unsay that — and a verdict recorded again after a withdrawal starts a new one.

A tester who wants to record a test done last month is not served by this, which is the cost of the simpler rule. The
prompt that gives the kitchen a date of its own can add one; nothing here has to change for it to.

## PC-372 A withdrawal keeps the row, and the revision is what orders two verdicts

A withdrawal clears the date and the notes and **keeps the row**, with its `Version` raised. Deleting it would restart
that number, and Recipes orders two verdicts about one recipe by exactly it.

`Editorial.RecipeTested.v1` carries that `revision`, and Recipes applies a verdict only when it is newer than the one
in effect (`recipes.Recipes.TestRevision`). A withdrawal and a fresh test delivered out of order would otherwise leave
a badge down that the kitchen has put back up, or up that it has taken down — the staleness a revision exists to
prevent. A test drives exactly that: the later verdict applied first, the earlier withdrawal then ignored.

One event for both answers, with a null `testedAt` for a withdrawal: a second event type would ask every consumer to
learn two shapes for one fact.

Recipes writes the revision **even when nothing a reader sees changes** — a withdrawal of a mark that was never on,
the same notes written again — because without it a later-delivered older verdict would be applied. But it audits
nothing and publishes nothing in that case: a revision moving is not something that happened to the recipe, and a
consumer told a badge changed that did not would be a lie in a projection. `TestKitchenApplication.Unchanged` says
that happened, apart from `NothingToDo`, so a log tells "written, nothing changed" from "older than what is in
effect".

**What changed is decided inside the write's own transaction**, from the row the write itself loads, and not from the
Business's read above it. Two verdicts about one recipe can be delivered at once: a withdrawal at revision 3 and a
re-test at revision 4, read before 3 committed, would otherwise have the re-test conclude that nothing changed — and
leave the recipe's page saying tested while Search, the hubs and the home feed kept the mark off until the next
publication, with no audit row for the re-test. So the repository answers `TestKitchenWrite`, and the data layer
records and restages only on it; what to record is still the Business's, carried down as a function of what the row
turned out to say. It is the same class of defect PC-364 fixed for the workflow, found by this prompt's own review.

**Revision 0 means a mark this service set itself**, which every verdict from Editorial supersedes because Editorial's
numbering starts at 1. The development sample library marks two recipes tested (RP.1.17) and there is no route to do
it with, so it goes through `SeedTestedAsync` — the one caller — at revision 0. Writing those at revision 1 would have
made Editorial's **first real verdict about a seeded recipe** no newer than the seeder's and silently dropped it: the
desk would have answered 200 with new notes and the page would have gone on showing the seeder's. Found by this
prompt's own review; `ApplyAsync` still refuses a *message* whose revision is below 1, so a producer that sent 0 is a
poison message rather than an unconditional write.

## PC-373 The notes are public, on the recipe's page, and Recipes keeps them

The owner chose the notes public. A badge whose reasoning nobody can read is worth less than one with the kitchen's
own paragraph under it, and "test kitchen notes" are what a cook actually wants from a tested recipe.

So the public read carries `testKitchen { tested, testedAt, notes }`, and Recipes keeps the notes in its own schema,
written only by the consumer. The alternative — the recipe page asking Editorial for them — would be a second
synchronous read on the one page whose budget is tightest (`.claude/rules/seo-ssr.md`), for a sentence that changes
about once in a recipe's life.

The notes are drawn **only where the mark is**: a withdrawal clears both, and the mapping answers null for the notes
whenever the date is null, so a note without a mark cannot reach a page even if a row held one. On the page they are
cooking advice and are held to the same rule as every other label — never a claim that a dish is safe, suits a diet or
is free of an allergen (`.claude/rules/recipes.md`), which the field's own documentation and the drawer's hint both
say.

The badge carries the date **in its own words** — "Tested · 4 December 2026" — rather than beside it, so the mark is
never a colour and a glyph alone.

## PC-374 Recipes' interim route is retired, and Recipes records the mark as the service

`PUT /api/v1/admin/recipes/{id}/test-kitchen` is gone, as PC-138 said it would be: the `TestKitchenViewModel`, the
facade and Business operations behind it, and `recipes.recipe.not_testable.unprocessable`, which had no other
producer. Recipes' OpenAPI snapshot therefore loses one path and one schema, which is the diff a reviewer reads. It
was an admin route only PantryCooks' own screens called, and no screen called it — there has never been an admin
recipe page in the web — so nothing breaks.

The `TestKitchen` role still **reads** the editors' recipe routes: the recipe a tester is about to cook is read there.

The two audit actions stay declared and keep a producer: `recipes.recipe.test-kitchen-set` and
`-cleared` are now recorded by the consumer, as the service (`service:recipes`), exactly as Recipes records a
moderator's decision about its own recipe (RP.3.2). Who tested it is named in Editorial's log, under
`editorial.recipe-test.recorded`. An administrator asking `/api/v1/admin/recipes/audit` for a recipe's history still
sees that it became tested; asking `/api/v1/admin/editorial/audit` sees who said so.

The development sample library marks its two tested recipes through the same facade the consumer calls, there being no
route to call, and one of them now carries notes so a developer's library shows what the card looks like.

## What this prompt leaves to others

- **Nothing scans the kitchen's words.** A note claiming a dish is safe for an allergy, or gluten-free, is refused by
  no code — `AiClaimScanner` covers what a model wrote (`.claude/rules/ai.md`), and no human prose on this platform is
  scanned: not a moderator's override reason, not a review, not a step. Holding staff prose to a scanner is a policy
  decision and a prompt of its own; what this change does is say the rule in the field's documentation and in the
  drawer's hint, where the person writing reads it.
- **A date the kitchen chooses** (PC-371): a verdict recorded for a test done last month.
- **A verdict on a recipe whose title has changed** shows the old title on the desk until the kitchen touches it
  (PC-370). A projection of Recipes' publications would fix it and is not worth a subscription for a staff list.
- **The badge in search, the hubs and the home feed** already follows, because applying a verdict restages the
  recipe's publication; the notes do not travel on that event, having no consumer (PC-18).
- **A sitemap, an article's embedded card or a profile** showing the notes: none of those pages exists yet in a form
  that reads them.
- **`[OperationLimit]`**, as every prompt since RP.0.8 has recorded: `LimitedOperation` does not exist, so the
  kitchen's routes carry no rate limit of their own beyond the gateway's account policy.
