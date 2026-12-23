# RP.5.10 — The week's list from the plan

*Requirement MP-02. Builds on RP.5.8 (MP-01, the weekly plan) and RP.5.3 (SL-02, a list's amounts added up), and reads
RP.5.9's marks by not finding anything in a meal nobody is cooking.*

Decisions taken while turning a week's plan into shopping-list lines. The rule the prompt exists for is that **doing it
twice does not double the list**. They continue the numbering of
[`rp-5-9-meal-markers.md`](rp-5-9-meal-markers.md). The owner was shown the build rule before implementation and chose
on four questions.

Date: 2026-12-23.

| ID | Decision | Status |
| --- | --- | --- |
| PC-471 | One read of Recipes per planned recipe, a few at a time, rather than a batch read added to Recipes | Decided by the owner |
| PC-472 | A line remembers the planned meal it was built from, and that is what a second build sees | Decided by the owner |
| PC-473 | A line the cook took off comes back on the next build | Decided by the owner |
| PC-474 | The plan page gets the button, which the prompt's own rules did not ask for | Decided by the owner |
| PC-475 | The build is the plan's rule and the list's answer: two Businesses, each with its own question | Decided |
| PC-476 | A recipe that could not be read is left out and named, and the rest still reaches the list | Decided |

```text
Household  POST /api/v1/households/{slug}/meal-plans/{weekStart}/shopping-list   { listId }
             Idempotency-Key optional        → 201 { added, alreadyThere, recipes, warnings, list }
             household.meal_plan.invalid                    on weekStart or listId
             household.shopping_list.not_found              a list this household does not have
             household.shopping_list.full.unprocessable     more than the list holds; nothing written
             household.meal_plan.recipes_unavailable        not one recipe could be read; nothing written
           household.ShoppingListLines.PlanSlotId   the planned meal a line was built from
             unique (HouseholdId, ListId, PlanSlotId, RecipeLineId) where both are set
           MealPlanLimits.MaxRecipesInOneBuild = 40
           Managers/ShoppingLists/ShoppingListLines.From   one answer to "what the list keeps of a recipe line"
           MealPlanBusiness → IShoppingListBusiness.GetAsync   the list as a cook reads it
Web        features/households/meal-plan.component   "Build the shopping list", and which list in a drawer
```

## The build rule

For the week the route names, in order:

1. **Every recipe planned in it**, in day and meal order. A meal marked *eating out* or *skipped* holds no recipes at
   all (PC-469), so nothing is bought for it and no rule here says so.
2. **Each recipe's lines, read from Recipes** at the serving count and in the measuring system it was planned at — the
   `Servings` and `Units` RP.5.8 stored for exactly this.
3. **The lines whose author did not mark them optional**, which is what a recipe's own page ticks by default (PC-417).
4. **Only the lines a build has not already put there for that planned meal** (PC-472).
5. Written as RP.5.2 writes a line, so **RP.5.3 adds them up on read**: two dinners of one recipe become one "Stock ·
   960 ml" with both recipes beside it, in its aisle (RP.5.4).

**Nothing comes off for what the pantry holds.** That is SL-03's (RP.6.6), as this prompt's own scope says.

## PC-471 One read per planned recipe, a few at a time

**The owner's decision:** the gateway RP.5.2 already uses, called once per planned recipe, four at a time, each with
its own timeout and resilience policy.

It is a **fan-out of one hop, not a chain of them**: `.claude/rules/services.md` forbids a request making a second hop
*after* the first answers, which is what a chain is; a dozen calls to one service are still one hop deep. The cost is
stated plainly: a dozen requests from one press, and a recipe that did not answer left out of the build (PC-476).

The alternative shown was adding a batch read to Recipes — `/internal/v1/recipes/shopping?ids=…` — so a week is one
call, all of it or none of it. It is better engineering and was not taken here: it makes a plan prompt a two-service
prompt, for a route only this build would use. It is the first thing to reach for if a week's build ever reads slowly.

Four at a time rather than all at once, because a dozen requests in flight from one press is a burst on one service,
and a cook waits for the slowest of each batch rather than for all of them in turn.

## PC-472 A line remembers the planned meal it came from

**The owner's decision:** `ShoppingListLine.PlanSlotId` — which planned meal a line was built from, null for a line a
cook added from a recipe's page or typed — with a **unique index** on `(HouseholdId, ListId, PlanSlotId, RecipeLineId)`
where both are set.

So the restriction is a property of the data: a second build finds its lines already there and adds nothing, in the
database and not only in the code above it. The skipping is done **inside the transaction that writes**, under the
household's row lock, so two presses at once cannot both find the list empty of them.

It also keeps the other half right: **a recipe planned for Monday and for Thursday buys for both**, because those are
two planned meals. The alternative shown — identity by the recipe's line alone, needing no column — would have made a
week that cooks one recipe twice buy one lot of its ingredients, which is wrong at the shop. The other alternative, a
record of each build, would have made the week all-or-nothing: planning one more dinner and pressing again would add
nothing.

An `Idempotency-Key` sits above all this and is still accepted, because a retry of the same press should answer the
same figures rather than a second build's.

## PC-473 A line taken off comes back

**The owner's decision:** the build adds what the plan asks for and is not on the list, so a line the cook removed
returns on the next build.

No extra state, and the rule stays one sentence a cook can predict. What makes it livable is that **ticking a line off
keeps it on the list**, so the ordinary act of shopping does not invite it back; only removing it outright does. The
alternative — remembering every removed line so no build brings it back — is a tombstone per line and a rule nothing on
screen could explain.

## PC-474 The page gets the button

**The owner's decision:** the endpoint **and** one "Build the shopping list" action on the plan page, which picks which
list in a drawer and says what the build came to.

This goes beyond the rules the prompt names — it names `backend.md`, `api-contract.md` and the `add-endpoint` skill,
and not the frontend rules, unlike RP.5.8 and RP.5.9 — and is **recorded as a difference**. MP-02 has no later prompt,
so the alternative was an action nobody could take.

The page says only the server's own figures: "Added 7 things from 3 recipes; the rest was on the list already."

## PC-475 The plan's rule, the list's answer

`MealPlanBusiness` owns the build rule — which recipes, at what count, which lines, and what is already there — and
asks `ShoppingListBusiness` for **the list as a cook reads it**, because its entries merged across recipes, its aisles
in the store's order and who added each line are that Business's one answer to that question (RP.5.3, RP.5.4, RP.5.7).
The pair is recorded in `.claude/rules/backend.md` with its reason, as every such pair is.

For the same reason, "what a list keeps of one recipe line" (PC-415) moved out of `ShoppingListBusiness` into
`Managers/ShoppingLists/ShoppingListLines`: a cook's own add and a week's build now read the same code, rather than two
copies of it whose second would be the one somebody shopped from (PC-304's rule).

## PC-476 A recipe that could not be read is left out and named

A build is many reads, so some may fail where others do not. One that fails is **left out, named in `warnings`, and
nothing is written for it** — and because the build is idempotent by PC-472, pressing again once Recipes answers picks
up exactly what was missed and nothing else.

A week **none** of whose recipes could be read is `household.meal_plan.recipes_unavailable` with nothing written: a
build that silently added nothing would read as a plan with nothing in it.

A week with nothing planned builds nothing and is **not** a refusal: it is an answer, with `recipes: 0`.

## Bounds

`MealPlanLimits.MaxRecipesInOneBuild` is 40 — more than any week a household cooks, and a bound on the reads one press
makes of Recipes. The list's own 500-line cap refuses a build **whole**, because the lines are read first and written
once: a half-filled list from a build that stopped in the middle would be worse than one that did not run.

## Verified

Household's **225** tests (10 new) and the platform's **288**; the web's **730** app specs (3 new) and **626** library
specs; the page contract, `npm run format:check` and `npm run build`; and the OpenAPI snapshot regenerated — one new
path and two new schemas, nothing existing changed.

**Not run:** the live AppHost, as for RP.5.7 through RP.5.9 — so the fan-out is exercised against the test host's
gateway rather than a running Recipes, and the unique index that backs the idempotency is a fact about the migration
rather than something the SQLite suite can race.
