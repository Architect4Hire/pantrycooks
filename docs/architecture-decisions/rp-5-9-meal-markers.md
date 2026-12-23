# RP.5.9 — Eating out and skipped

*Requirement MP-13. Builds on RP.5.8 (MP-01, the weekly plan), and is read by MP-02 (RP.5.10), which builds the week's
shopping list and must buy nothing for a meal nobody is cooking.*

Decisions taken while marking a meal as one the household is not cooking. The rule the prompt exists for is that **a
marked slot adds nothing to a list**. They continue the numbering of
[`rp-5-8-meal-plan.md`](rp-5-8-meal-plan.md). The owner was shown the markers before implementation and chose on four
questions.

Date: 2026-12-23.

| ID | Decision | Status |
| --- | --- | --- |
| PC-465 | A mark is its own row per cell, not a slot with no recipe | Decided by the owner |
| PC-466 | Marking a meal a recipe is planned for is refused, and the recipe is left alone | Decided by the owner |
| PC-467 | Planning a recipe into a marked meal clears the mark, and the answer says so | Decided by the owner |
| PC-468 | A menu on each meal with nothing planned in it | Decided by the owner |
| PC-469 | A marked meal holds no recipes, which is what the restriction rests on | Decided |
| PC-470 | Nothing of a mark reaches the funnel | Decided |

```text
Household  PUT /api/v1/households/{slug}/meal-plans/{weekStart}/markers   { date, meal, marker }
             marker: "eating-out" | "skipped" | null (clears)   → the week as it now reads
             household.meal_plan.meal_planned.unprocessable     a recipe is planned for that meal
             household.meal_plan.invalid                        on weekStart, date, meal or marker
           household.MealPlanMarkers   Date · Meal · Marker · MarkedAt · MarkedByAccountId
             unique (HouseholdId, Date, Meal) — one mark to a cell
           GET …/{weekStart}   each meal gains marker, markerName, markedBy; the week gains marked
           POST …/recipes      its answer gains warnings: the mark planning it cleared
           HouseholdChangeKinds.Plan   the notice RP.5.8 already built; no new kind
Web        features/households/meal-plan.component   a pc-menu-select per unplanned meal
           public/recipe/plan-panel.component        a marked dinner reads as what it is
```

## PC-465 A mark is its own row

**The owner's decision:** `household.MealPlanMarkers`, one row per cell of the week, unique on
`(HouseholdId, Date, Meal)`.

A mark is a fact about a **cell** — a day and a meal — where a `MealPlanSlot` is a recipe in one, and a cell has no row
of its own until something is said about it. So `MealPlanSlots` keeps its meaning, "every row names a recipe", and
nothing on it becomes nullable for a mark's sake.

The alternative shown was one table for the whole plan, with `RecipeId`, `RecipeTitle` and `RecipeSlug` nullable and a
`Marker` column beside them: one query draws a week instead of two. It was not taken because every read, and every
later prompt, would then have to tell two kinds of row apart — and the first of them, RP.5.10, is the one that must not
get it wrong.

The unique index is what makes marking twice mark once, in the database and not only above it: the write replaces the
mark that is there.

## PC-466 Marking a meal a recipe is planned for is refused

**The owner's decision:** `household.meal_plan.meal_planned.unprocessable` — "Something is planned for that meal. Take
it out first, and then say you are not cooking it." Nothing a cook planned is destroyed by a mark.

The alternatives shown were clearing the meal's recipes after the page had asked, and letting a meal hold both. The
first makes a mis-tap on a phone lose a dinner, with a confirm as the only thing in the way. The second is what
PC-469 is about.

The page does not offer a mark on a meal that has recipes in it at all, so the refusal is reached only when another
member planned one in the moment between the read and the press — which is exactly when a cook should be told rather
than have their plan overwritten. The page says the server's words and reads the week again, so the menu then shows
what is really there.

## PC-467 Planning into a marked meal clears the mark

**The owner's decision:** planning a recipe into a meal marked "Eating out" says plainly that the plan changed, so the
mark goes — in the same transaction as the write — and the answer's `warnings` says which mark it was and where.

It is deliberately asymmetric with PC-466: a mark is one press to set again, a planned recipe is not. The asymmetry is
what keeps the ordinary case — "we are cooking after all" — to one step, and it is why the recipe page's "Add to plan"
drawer never has to explain a refusal it could not fix from there.

A **move** into a marked meal clears it the same way, by the same code in the same transaction.

This is the second warning in PantryCooks, after a dropped step reference (PC-118), and `.claude/rules/api-contract.md`
now names both. `PlannedServiceModel` gained a required `warnings` array: additive on an answer, since the server always
sends it, and the only consumer so far is this product's own page.

## PC-468 A menu on each meal with nothing planned in it

**The owner's decision:** each meal with no recipes in it carries one `pc-menu-select` showing its state — "Nothing
planned", "Eating out", "Skipped" — so marking is two presses and the week reads its own state at a glance. A meal that
holds recipes carries none, which is PC-466 drawn.

The alternative shown was one action per day card opening a drawer of the day's four meals: seven controls instead of
twenty-eight, and a quieter week, but three presses and the day's state hidden behind a press. Directness won.

The menu is named for the meal it is about ("What is happening for Monday's dinner"), because twenty-eight menus
reading "What is happening" would name nothing; `pc-menu-select` adds its current answer to that name itself. The
marks' words are the server's, as every other word of the plan is (PC-463) — the page's menu holds the same three
labels only so the control can draw before an answer arrives.

## PC-469 A marked meal holds no recipes

This is what the prompt's restriction rests on. Because marking a planned meal is refused (PC-466) and planning into a
marked one clears the mark (PC-467), **no path leaves a meal both marked and planned**: a marked meal has nothing in it
to buy for.

So "a marked slot adds nothing to a list" is a fact about the data rather than a rule RP.5.10 has to remember. The
alternative — a marker that only tells the list builder to skip a meal — would have made the restriction a rule in a
service that does not exist yet, which is the kind of rule that is kept until it is not.

Both halves are tested, and so is the week's answer: no meal of it is ever both marked and holding recipes.

## PC-470 Nothing of a mark reaches the funnel

`AnalyticsCatalogue` has no event for a mark and gains none. A mark is not a step in the funnel — nothing is decided,
bought or made by it — and the surface it was set from is something only the browser knows, which the server does not
take its word for (`.claude/rules/analytics.md`). `recipe_planned` still records a recipe reaching a slot, mark or no
mark.

## What a cook sees

On the plan page, a meal's row reads `DINNER  [ Eating out ▾ ]`, with the name of whoever said so beside it, and the
week's own line says both figures — "2 meals planned this week, 1 you are not cooking". On the recipe page's card, a
dinner the household is not cooking reads "Eating out" with the note "Not cooking", instead of reading as a day nobody
has planned.

A mark reaches the household's other open pages on RP.5.7's connection, as every other change to the plan does: the
`plan` notice RP.5.8 added, with no new kind and no content on the wire.

## Account data

`MealPlanMarkers` is on Household's account-data list as `AccountErasure.Anonymize`: the mark stays for the people
still in the household and loses who made it, as a planned meal and a line on a list do. It goes with the household by
the same cascade.

## Review

`@test-gap-analyzer`, as the prompt asks. It read every write path and found the invariant of PC-469 sound — every
write that puts a recipe in a cell and every write that marks one runs under the household's row lock and checks or
clears the cell inside that transaction — and it found **one real defect**, which is fixed:

- **A move that cleared a mark said nothing.** `MoveAsync` dropped the data layer's answer, and the week it returned had
  nowhere to say it: this record's own claim that "a move clears it the same way" was half true, the clearing being
  right and the saying so missing, and the test asserted only the state. The move now answers **the same shape as a
  plan** — the slot where it landed, the week, and what the move cost — because a plan and a move are the same fact
  about the plan; the page says the mark that went, and the test asserts it.

Taken with it:

- **The clear was unlocked.** `ClearMarkAsync` read which mark was there and then deleted it in two statements with no
  transaction and no lock, so a mark written between them was lost. It now runs under the household's row, as marking
  does.
- **Three writes could draw a stale week.** `mark`, `saveMove` and `remove` drew whatever the server answered, without
  the read-sequence guard `load` and `readWeek` use, so a mark answered after the cook had walked to another week was
  drawn under the new week's heading. All three now check that the answer is the newest asked for *and* for the week
  the address names.
- **A second menu choice while the first was saving vanished.** The page kept the guard and said nothing, so the menu
  showed an answer the server had not been given. It now says "Just a moment — Monday's dinner is still saving."
- Seven tests for gaps that were real: the invariant through a **sequence of sixty mixed writes** checked against the
  rows themselves, a mark counting in its own week and not the next, a mark kept as this service writes it whatever
  case it arrived in, clearing outside the week or of a meal nobody eats clearing nothing, another household's clear
  leaving this one's mark, a clear announcing the live notice as a mark does, and a replayed plan answering the same
  warning while writing nothing more. The erasure test now also proves the **other** member's mark keeps its name.

Not taken, with reasons:

- **A concurrency test of marking against planning.** The analysis is right that the household tests run on SQLite,
  which serialises writes, so no test there can show the lock is needed — deleting `LockAsync` would fail nothing. A
  real race needs SQL Server, which means `tests/PantryCooks.EndToEnd` and Docker. It is recorded here as a known gap,
  beside the live AppHost.
- **Proving the cascade when a household closes.** The same: SQLite never enables foreign keys in this host, so the
  marks and slots going with a closed household is a fact about the migration rather than something a test here can
  show. It is the same gap RP.5.8's slots have.
- **Requiring the `marker` key.** A body with no `marker` clears the mark, as a body with no `storeId` chooses no store
  (RP.5.4). It is the house pattern for "null means none", and the page always sends the key explicitly. A test now
  records that this is what a missing key does.

## Verified

Household's **215** tests (20 new) and the platform's **288**; the web's **728** app specs (8 new) and **626** library
specs; the page contract, `npm run format:check` and `npm run build`; and the OpenAPI snapshot regenerated — one new
path, two new schemas, the marker fields on a meal, `marked` on a week, `warnings` on a plan's answer, and the move's
answer now that shape too.

**Not run:** the live AppHost, as for RP.5.7 and RP.5.8.
