# Pantry, Shopping Lists and Meal Plans

These are household-owned and live in the **Household** service (`.claude/rules/services.md`). They close the loop the recipe page shows: what you have, what
to buy, what to cook this week.

## Pantry

- A `PantryItem` is a canonical ingredient in a location (pantry, fridge, freezer, spice rack, custom) with quantity,
  unit, optional purchase date, best-by date, price and store.
- "Always have" staples never create a need unless marked low.
- Quantities change by **deltas** (added, used, thrown out), so concurrent edits from several members merge without
  loss; a quantity never goes below zero — an over-use empties the item and says so.
- Barcode, receipt, checked-off list lines, delivered orders and "I cooked this" all produce **proposals** the user
  confirms before anything is added or deducted.
- Expiry alerts and low-stock additions fire once per crossing, batched daily.

## Pantry match

- Household keeps a projection of each published recipe version's requirements (canonical ingredient, quantity, unit)
  from Recipes' `RecipeVersionPublished`, and of ingredient densities and aliases from Catalog's events, so a match
  never calls another service.
- Search ranks by pantry by asking Household's internal API for the household's ingredient set (one synchronous hop);
  Search never stores a pantry.

- One server-side service decides, per ingredient line, `Have`, `Low`, `Missing` or `AlwaysHave`, and a recipe's
  `have of need` count. The recipe page chips and banner, search's "Cook from my pantry" ranking and card bar, list
  subtraction and "what can I make?" all read it; none recomputes it.
- Unit-incompatible amounts count as "have, amount unknown", never as enough; unknown amounts are never subtracted.
- Pantry ranking keeps search inside its p95 budget.

## Shopping lists

- A household has several named lists. Lines are canonical ingredients or free text (including non-food items).
- A cook types anything onto a list, and it goes on **as written**, amount and all, never parsed or added up (SL-07,
  RP.5.6, `rp-5-6-typed-items.md`, PC-444). It is an ingredient **only when the cook pressed one** of Catalog's offers
  for those very words; the server takes `ingredientKey` as that choice and never matches words itself (PC-445). A line
  nobody matched stands alone under "Other" (PC-446). A chosen ingredient is checked against Household's own copy of
  Catalog, which keeps each ingredient's name — a merged one is added as its survivor, a retired or unknown one refused
  (PC-447) — and the line sits under it, in its aisle, beside what recipes asked for, in no total (PC-448).
- Adding a recipe lets the user choose lines; each line remembers the recipes it came from, and removing a recipe
  removes only what that recipe added.
- A recipe's lines reach a list **as the cook's page showed them** — the serving count and the system on screen (SL-01,
  RP.5.2, `rp-5-2-add-recipe-to-list.md`, PC-414). The page sends which recipe, its count, its system and which lines;
  Household reads the lines from Recipes' internal shopping read, its one hop, so nothing the browser sends becomes a line.
  A line keeps a name with its amount, in words and in structure, where Recipes gave both, and **its whole words**
  otherwise, so no amount is ever lost (PC-415). Only the lines the author marked optional start unticked (PC-417).
- A household keeps several named lists — the weekly shop, Costco, the party — up to 20, one name each ignoring case, the
  first made the first time anybody asks, under the household's row (SL-05, RP.5.5, `rp-5-5-named-lists.md`, PC-437).
  Anybody in the household makes, renames and deletes one (PC-442); a delete asks first, saying what goes with it
  (PC-440), and a household's last list stays (PC-439). An add carries an idempotency key, so a second press adds
  nothing more; anybody in the household adds, ticks off and takes off, and a line ticked twice keeps its first tick.
- Merging converts units within a dimension and never loses an amount; incompatible units stay separate lines under
  one name (SL-02, RP.5.3, `rp-5-3-merge-duplicates.md`). A list is **merged on every read** from its lines as they were
  added, and nothing merged is stored (PC-422). Lines naming one Catalog ingredient are one item; inside it, volumes add
  up with volumes and weights with weights, US and metric alike, and a plain count with another in the same word —
  anything else, and any line naming no ingredient, stands alone (PC-423). A total is said in the system of the earliest
  line that has one, spoons choosing neither (PC-424), rounded once by the kitchen table with "about" past 10%, and
  every line's own amount and recipe is listed beside it (PC-425). Ticked and unticked lines are never one entry, and
  one press ticks or takes off every line of an entry (PC-426).
- Lines group by aisle, with an aisle order per store; unknown ingredients go to "Other", never hidden (SL-04, RP.5.4,
  `rp-5-4-group-by-aisle.md`). An ingredient's aisle is Catalog's, read from Household's own copy of Catalog's
  ingredients and aisles, kept by `Catalog.IngredientChanged` and filled when the service starts, so a list read asks
  Catalog nothing (PC-430). Anything the copy cannot place is in "Other", which is in every order (PC-432). A household
  keeps named stores, each with its own order; the list remembers which store it is being shopped at, and an aisle a
  store has not placed follows its own in Catalog's order (PC-433). A ticked line stays in its aisle (PC-435).
- Real-time sync reaches every member's devices in under 2 s with who-added attribution; two members checking one
  line leave it checked once; offline edits merge on reconnect. It is **one hub**, `/hubs/household/{householdSlug}`
  (SL-06, NF-05, RP.5.7, `rp-5-7-live-lists.md`), which enters its household as a route does and names its group from
  the household it entered, never from the slug a client sent (PC-450). **A notice carries no content** — the kind of
  change, which list, and who by the name they chose in that household — and the page re-reads through its ordinary
  authorised reads, so what is on a list is checked in one place (PC-451); an open connection's membership is checked
  again every `Realtime:RecheckSeconds` and closed the moment it has gone, because a notice names a member (PC-456),
  and an upgrade is opened only by a page the gateway served (PC-457). Only a write that succeeded is announced, a
  replay is not announced again, and an announcement that throws or stalls costs the notice and never the write
  (PC-452). Every line says who put it on the list, by that name and never an account id, and loses it when they leave
  (PC-453). A tick is first-wins in one arithmetic `UPDATE`, a removal beats a tick, notices arriving together are
  gathered rather than replaced, and a page draws only the newest read it asked for (PC-454). **Not yet true:**
  reconnecting re-reads, which is the merge, but there is no offline write queue; that is its own prompt (PC-455).

## Meal plans

- A weekly plan with breakfast, lunch, dinner and snack slots. **Eating-out and skip markers add nothing to a list**
  (MP-13, RP.5.9, `rp-5-9-meal-markers.md`), which holds because a marked meal holds no recipes: a mark is its own row
  per cell (PC-465), marking a meal a recipe is planned for is refused and the recipe left alone (PC-466), and planning
  or moving one into a marked meal clears the mark and says so in the answer's `warnings` (PC-467). So a meal nobody is
  cooking has nothing in it to buy for, rather than the list builder having a rule to remember (PC-469). The two marks
  are `eating-out` and `skipped`, set at `PUT …/meal-plans/{weekStart}/markers` and cleared by sending none; the page
  offers a menu on each meal with nothing planned in it (PC-468), and nothing of a mark reaches the funnel (PC-470).
- A week is named by the **Monday** it starts on, and the **page** chooses which (MP-01, RP.5.8,
  `rp-5-8-meal-plan.md`, PC-459): it is the only part that knows what day it is where the cook is standing, because a
  household has no time zone of its own. The server refuses anything that is not that week's Monday, or is more than a
  year either side of this one, on `weekStart`; a household's time zone is the calendar export's to add (MP-12). Every
  word of a day and a week — "Mon", "Monday", "29 December", the week's label, each meal's name — is the server's, and
  the page formats no date (PC-463).
- A planned meal is one recipe in one cell, with the **title and slug Recipes answered** when it was planned (PC-458),
  as a list line keeps them (PC-415): a recipe that is not public is refused at the door, with the words a list uses. A
  meal holds several recipes, up to six, and `(household, date, meal, recipe)` is unique, so planning one dinner twice
  plans one (PC-462). A recipe is planned **from its own page**, at the count and in the system that page was showing;
  the plan page shows the week, moves a meal by a control rather than a drag (PC-460), and takes one out (PC-464).
- A change to the plan reaches the household's open pages as a change to a list does (PC-461): `plan`, a fourth notice
  of RP.5.7's, carrying no content and not even which week, so a page re-reads the week it has open.
- Building the week's list is **idempotent** (MP-02, RP.5.10, `rp-5-10-build-list-from-plan.md`): one action at
  `POST …/meal-plans/{weekStart}/shopping-list` puts every recipe planned in the week on one of the household's lists —
  each one's lines as Recipes works them out at the count and in the system it was planned at, the lines its author did
  not mark optional (PC-417's default). A line remembers **the planned meal it was built from**, with a unique index on
  it, and a build adds only what is not there for that meal (PC-472): so pressing twice adds nothing, and a recipe
  planned for two meals buys for both. A line the cook took off comes back on the next build; a ticked one does not
  (PC-473). A meal nobody is cooking contributes nothing, because it holds no recipes (PC-469). Each planned recipe is
  one read of Recipes, four at a time — a fan-out of Household's one hop, never a chain (PC-471) — and one that could
  not be read is left out and named in `warnings`, with nothing written for it, so pressing again picks up exactly that
  (PC-476). Two limits of keying on the meal are recorded and pinned (PC-477): a planned meal taken out and planned
  again is a new meal, so its first build's lines stay on the list beside the new ones, and a line a cook added from a
  recipe's own page has no planned meal, so a build adds the plan's copy beside it. **Nothing is subtracted for the
  pantry yet:** that is SL-03's (RP.6.6).
- Generated plans and swaps use existing recipes only; every member's allergens are hard constraints checked by code;
  the user accepts a plan before anything reaches a list.
- Calendar feeds use secret, revocable links. A public plan template shows recipes only, never household details.
