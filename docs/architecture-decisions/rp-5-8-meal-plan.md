# RP.5.8 — The weekly meal plan

*Requirement MP-01. Builds on RP.5.1 (AC-02, the household and its people), and uses RP.5.2's one hop to Recipes and
RP.5.7's live notices. It is the second thing a household owns and the third place a recipe can be sent to from its own
page.*

Decisions taken while building a household's weekly calendar of breakfast, lunch, dinner and snack. The rule the prompt
exists for is that **the plan belongs to the household**. They continue the numbering of
[`rp-5-7-live-lists.md`](rp-5-7-live-lists.md). The owner was shown the plan model and the UI before implementation and
chose on four questions.

Date: 2026-12-23.

| ID | Decision | Status |
| --- | --- | --- |
| PC-458 | A planned meal keeps the recipe's title and slug, as Recipes answered them when it was planned | Decided by the owner |
| PC-459 | The page names the week; the server refuses anything that is not a Monday within a year | Decided by the owner |
| PC-460 | A planned recipe moves by a control, not by dragging | Decided by the owner |
| PC-461 | A change to the plan reaches the household's open pages, as a change to a list does | Decided by the owner |
| PC-462 | One row per recipe in a meal, unique in it: planning the same dinner twice plans one | Decided |
| PC-463 | Every word of a day and a week is the server's | Decided |
| PC-464 | A recipe is planned from its own page; the plan page shows, moves and takes out | Decided |

```text
Household  GET    /api/v1/households/{slug}/meal-plans/{weekStart}                 the week: 7 days × 4 meals
           POST   /api/v1/households/{slug}/meal-plans/{weekStart}/recipes         { date, meal, recipeId, servings, units }
           PUT    /api/v1/households/{slug}/meal-plans/{weekStart}/recipes/{slotId}  { date, meal }
           DELETE /api/v1/households/{slug}/meal-plans/{weekStart}/recipes/{slotId}
             household.meal_plan.invalid | .not_found | .meal_full.unprocessable
             household.recipe.not_found | household.recipes.unavailable   (the shopping list's own two codes)
           household.MealPlanSlots   Date · Meal · RecipeId · RecipeTitle · RecipeSlug · Servings · Units
                                     Position · AddedAt · AddedByAccountId
             unique (HouseholdId, Date, Meal, RecipeId);  MealPlanLimits.MaxPerMeal = 6, Weeks = 53
           MealPlanFacade → MealPlanBusiness → MealPlanDataLayer  (+ IRecipeShoppingGateway, RP.5.2's hop)
           HouseholdChangeKinds.Plan   a fourth live notice, with no list and no week
           AnalyticsEventNames.RecipePlanned   recipeId + slot; no surface, which the server cannot know
Web        /app/households/{slug}/meal-plan            the Monday the cook is in, at its own address
           /app/households/{slug}/meal-plans/{week}    one week, amber tone, a library of days
           public/recipe/plan-panel.component          "This week's dinners" on the recipe page
```

## PC-458 A planned meal keeps the recipe's title and slug

**The owner's decision:** when a recipe is planned, Household makes its one synchronous hop to Recipes' shopping read
and stores the **title and the slug Recipes answered**, as a shopping-list line does (PC-415). So a planned meal names
something a week later whatever has happened since, and a recipe that is not public — a draft, a hidden one, an
account's own imported or AI-adapted copy — is refused at the door with `household.recipe.not_found`, the same words and
the same code the list answers, because it is the same fact.

The alternative shown was the article's rule (PC-384): keep the recipe's **id and nothing else** and read every card
from Search when the page renders, so the title and the picture are live. It was not taken: an article's writer picks a
recipe from Search itself, while a plan is written by a cook for a week away, and a row whose card Search cannot answer
for would read as "no longer available" in a week a household is cooking from. It also leaves Household unable to tell a
real recipe from an invented id, which is acceptable in a page's body and not in a household's own record.

What it costs, stated: the shopping read answers the recipe's **ingredient lines** too, which planning discards. It is
the route that already exists, the hop the AppHost already declares (`internalCalls`, `(household, recipes)`), and the
one MP-02 will read the same lines from when it builds the week's list; adding a leaner read to Recipes would have made
this a two-service prompt. And a recipe renamed after it was planned keeps the title it was planned under until it is
planned again — its slug is kept for ever as a redirect (PC-98), so the link still leads to it.

## PC-459 The page names the week, and the server refuses everything but a Monday

**The owner's decision:** a week is named by the Monday it starts on, and the **page** chooses which Monday to ask for.
It is the only part of the system that knows what day it is where the cook is standing: the household has no time zone
of its own, and `DateOnly.FromDateTime(clock.UtcNow)` would answer "last week" to a cook in Auckland on a Monday
morning.

The server refuses anything else. `MealPlanWeek.Parse` takes `yyyy-MM-dd` and nothing else and requires it to be its
own week's Monday; a **write** must also be within `MealPlanLimits.Weeks` (53) either side of this one, so a mistyped
year never becomes a row. **Reading is not bounded** — a week planned two years ago is still the household's record and
must still open — which is also why the weeks either side are answered as `null` outside the window: what the page may
walk to is what may be planned into. Both refusals are `household.meal_plan.invalid` on `weekStart`, each saying which
it was ("A week starts on a Monday." / "…, within a year of this one.").

The alternative shown was giving the household an IANA time zone now and working the current week out on the server. It
is the right answer eventually and was not taken here: it widens a plan prompt into a household prompt (a column, a
route and a place on the household's page), and nothing in MVP needs the server to know which week is "now". **The
prompt that exports a plan to a calendar and sends reminders (MP-12, RP.8.12) is where a household's time zone has to
exist**, because a reminder fires at an hour and this one does not.

Today is UTC's in exactly two places, each harmless: the window a week may be planned in, and whether the week's label
says its year. Which day is marked **Today** on the page is the page's own, from the browser's clock.

## PC-460 A planned recipe moves by a control, not by dragging

**The owner's decision:** each planned recipe carries a "Move" control, which opens a drawer to pick a day and a meal.
There is no dragging, which MP-01's own wording asks for.

One path for a pointer and a keyboard, rather than a drag with a second path bolted beside it: WCAG 2.2's "Dragging
Movements" (2.5.7) requires a single-pointer alternative in any case, and this codebase already moves things this way —
an article's blocks move with an up and a down button (RP.4.4), and a store's aisles the same (RP.5.4). Dragging over a
week whose narrow layout is one column, with wet hands, is also the hardest version of the gesture to get right.

**It is a difference from the prompt and is recorded as one.** Dragging, if it is wanted, is its own prompt, over a
model that already has everywhere to put a meal.

## PC-461 A change to the plan reaches the household's open pages

**The owner's decision:** `HouseholdChangeKinds.Plan`, a fourth notice beside `list`, `lists` and `stores` (PC-451).
Two members planning one week at once is exactly the problem RP.5.7 solved for lists, and the plumbing is one constant
and one call from the facade, after the write.

The notice keeps RP.5.7's shape exactly: **no content**, so it says who changed the plan and nothing about what
changed, and the page re-reads the week it has open through the ordinary authorised read. It does not say **which
week** — as it does not say which line — because a page open on another week has nothing to correct. Only a write that
succeeded is announced, a replay is not announced again (PC-452), and a transport that throws costs the notice and
never the write (`HouseholdLive.Quietly`).

The shopping-list page ignores a `plan` notice outright: nothing on it reads the plan, so there is nothing to re-read.

## PC-462 One row per recipe in a meal, and the same dinner twice is one dinner

A row of `MealPlanSlots` is **one recipe in one cell** of the week, not the cell itself: a meal may hold several — a
main and a pudding — up to `MealPlanLimits.MaxPerMeal` (6), and a meal nobody has planned has no row at all, so an
empty week is an empty table.

`(HouseholdId, Date, Meal, RecipeId)` is **unique**, which makes planning the same recipe into the same meal twice
idempotent in the database and not only above it. Pressing again — by the same cook, by another, with no idempotency
key at all — answers the slot that is already there and plans nothing more. With an `Idempotency-Key` it is a replay,
which also announces nothing and records no second funnel event.

The counting that keeps a meal inside its six is done inside a transaction that takes the household's own row first, as
every change that counts something in a household does (RP.5.5), so two cooks planning into one meal cannot both take
its last place.

## PC-463 Every word of a day and a week is the server's

The read answers each day's `date`, its `day` ("Mon"), its `dayName` ("Monday") and its `dateLabel` ("29 December"),
the week's `label` ("29 December – 4 January"), the `weekStart` of the weeks either side, and each meal's `name`
("Dinner") beside the key a request names it by.

A browser formatting `2026-12-28` parses it as midnight UTC and, west of Greenwich, draws the day before; and the page
walking a week forward would be date arithmetic in a browser that does none (`.claude/rules/frontend.md`). So the page
formats nothing and computes one thing only — which Monday it is in, and which day is today, neither of which the
server can know.

## PC-464 A recipe is planned from its own page

The plan page shows the week, moves a meal and takes one out. **Planning happens where the recipe is**: the recipe
page's rail card — the mockup's "This week's dinners", which replaces the `pc-kitchen-panel` placeholder RP.1.10 left —
sends the recipe at the serving count and in the measuring system the page is showing, exactly as the shopping-list
card does (PC-414). The plan page's own head links to search rather than carrying a recipe picker of its own, which
would be a second search surface in the signed-in half.

That is MP-01's "add recipes from anywhere" read as the source pages carrying the action. A recipe picker on the plan
page itself, and a plan generated from goals, are MP-04's (RP.8.7).

## What the card draws

Seven `pc-plan-day` rows, one a day, each showing that day's **dinners** — the mockup's card, which is where
`pc-plan-day` came from. Today's row is marked, and a day with nothing in it reads "Nothing planned". Nothing of it is
in the server's HTML: the server draws the signed-out card for every visitor (`.claude/rules/seo-ssr.md`) and the
household and its week are read in the browser after render. Where the cook is in more than one household, the card
starts on the one this browser last put a recipe in — it **reads** `LastHousehold` and never writes it, because what
that remembers is the shopping list's (RP.5.2).

## The page

`/app/households/{slug}/meal-plan` opens the Monday the cook is in at its own address, as `…/shopping-list` opens the
household's first list at its own (PC-438). A week is seven `pc-topic-card`s in a `ul[pcCardGrid]`, each holding its
four meals as a `ul[pcRuledList]`; today's card is the page's one `featured` card. It is the amber tone, which
`.claude/rules/design-system.md` gives the planning area, declared on the route and set by the frame.

## Account data

`MealPlanSlots` is on Household's account-data list as `AccountErasure.Anonymize`: **the plan stays for the people
still in the household and loses who planned each meal**, exactly as a line on a shopping list does (PC-411's rule). It
goes with the household when the household goes, by the same cascade every household-owned table has.

## Review

`@design-review`, as the prompt asks, which found no blocker and nine things worth fixing. Taken, with a spec where one
could hold it:

- **A list never features its items** (`DESIGN-SYSTEM.md`, "At most one featured card per page"): today's card no
  longer takes `featured`. The day is marked by its own word — "29 December · Today" — and by `aria-current="date"` on
  its list item, so it is never colour alone.
- **The days head their cards at level 3**, under the list shell's own heading, rather than repeating level 2.
- **The week navigation stays where it is.** It was inside `@if (week())`, so the button a cook pressed was unmounted
  under them and focus fell to the body, and a week that failed to load left no way to another week. It is now drawn
  whenever the page knows which week it is on, the week is kept while the next is read, and a week nobody could read
  still offers "This week".
- **Focus follows a moved meal.** The drawer hands focus back to the button that opened it, which a move has drawn
  again in another day; the page now focuses the recipe's Move button where it landed.
- **A re-read that failed is said.** A removal that succeeded while the read after it failed left the recipe on screen
  beside "it is off Monday's dinner". The page now says the week may be behind the household's own plan, with a "Read
  it again".
- **A row with a change on its way is refused**, not only marked `aria-disabled`: `openMove` checks it, as `remove`
  already did.
- **The plan drawer does not close while a plan is in flight**, which would leave the cook with no answer to it.
- **A household whose week could not be read is not switched to**: the card stays on the household whose week it has,
  and nothing may be planned until the cook chooses again — otherwise the drawer named one household and showed
  another's days.
- The nested list of a meal's recipes is `role="list"` and named by its meal; a recipe's slug is encoded in its link;
  and `today` is read again on every re-read, so a page left open past midnight marks the right day.

Not taken, each with its reason:

- **A day card is a `pc-topic-card` in a `ul[pcCardGrid]`.** The review read that as the wrong shell, `pc-plan-day`
  being the library's part for a day. `pc-plan-day` is one row with **one** meal — it is what the recipe page's card
  draws — and a day with four meals and two actions a recipe is not that; a grid of short topic cards is a documented
  shape (`DESIGN-SYSTEM.md`, "A dashboard"). A library part for "a day and its meals" is worth having once a second
  page needs one.
- **An empty week is not a `pc-empty-state`.** The seven days are what a cook plans into and what says the shape of
  the week; replacing them with an empty state would hide it. The muted sentence and the head's "Find a recipe to
  plan" do the same work.
- **The signed-out card while the session is still unknown** is `pc-kitchen-panel`'s own documented behaviour, which
  every personal panel on the recipe page shares (RP.1.10): the server draws the signed-out card for every visitor and
  the browser corrects it. Changing it here alone would make this one panel differ from the three beside it.
- **The move drawer closes without a discard check.** `ConfirmService` is for a draft; two selects the cook can set
  again in a second are what the store drawer's `closeDrawer` already treats this way (RP.5.4), and it guards the one
  thing that matters, closing mid-write.

## Verified

Household's **195** tests (22 new) and the platform's **288**; the web's **720** app specs (21 new) and **626**
library specs; the page contract, `npm run format:check` and `npm run build` (library, app and SSR); and the OpenAPI
snapshot regenerated — three new paths and five new schemas, nothing existing changed.

**Not run:** the live AppHost, as for RP.5.7. So the plan's live notice is exercised by its facade and its recorded
transport rather than by two running instances, and the new routes by their controllers rather than over the gateway.
