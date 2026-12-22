# RP.5.2 — Add a recipe to a list

*Requirement SL-01. Builds on RP.5.1 (AC-02, households) and RP.1.8 (RC-02, the ingredient line parser).*

Decisions taken while putting a recipe's ingredients on a household's shopping list, choosing which. The rule the prompt
exists for is that **lists belong to a household**. They continue the numbering of
[`rp-5-1-households.md`](rp-5-1-households.md). The owner was shown the flow before implementation and chose on four
questions.

Date: 2026-12-21.

| ID | Decision | Status |
| --- | --- | --- |
| PC-414 | The list gets the amounts on screen, read from Recipes when the cook presses Add | Decided by the owner |
| PC-415 | A line keeps a name and an amount, or its whole words when its amount is only in its words | Decided |
| PC-416 | The household is chosen in the drawer, starting on the one used last on this browser | Decided by the owner |
| PC-417 | Only the lines the author marked optional start unticked | Decided by the owner |
| PC-418 | One list to a household for now, made the first time anybody asks | Decided |
| PC-419 | The list page reads, ticks off and takes off; a tick shows at once and the server's answer stays | Decided by the owner |
| PC-420 | A check row's status takes a line of its own when the row is narrow | Decided |

```text
Recipes    GET /internal/v1/recipes/shopping/{id}?servings=&units=     published recipes only; a 404 otherwise
Household  household.ShoppingLists       id · householdId · name                          one to a household
           household.ShoppingListLines   label · amount · quantity · unit · ingredientKey · recipe it came from
                                         · added and ticked, and by whom
           GET  /api/v1/households/{slug}/shopping-lists · /{listId}
           POST …/{listId}/recipes        { recipeId, servings, units, lineIds }  Idempotency-Key optional
           PUT  …/{listId}/lines/{lineId} { checked } · DELETE …/{listId}/lines/{lineId}
Web        the recipe page's "Shopping list" card and its drawer · /app/households/{slug}/shopping-list
```

## PC-414 What the page showed

**The owner's decision:** a cook who scaled the recipe to 6 servings and switched to metric gets those amounts on the list.
The alternative was the recipe as written, which would disagree with the screen the cook had just read.

Recipes owns the arithmetic that scales and converts a line, so Household asks it rather than copying it. The page
sends which recipe, its serving count, its system and which lines. Household reads the lines from Recipes' new internal
route, its one synchronous hop. **Nothing the browser sends becomes a line.**

The alternative was a projection of every published recipe in Household, which the pantry match will need (RP.6). It
was not built here, because it cannot scale. A line that changed between the page's read and the press is refused, with
`household.recipe.changed.conflict`.

## PC-415 What a line keeps

- Where Recipes gave **an amount and a name**, the line is the name with the amount beside it: "960 ml · Milk". The
  amount is also kept in structure, with its unit and Catalog's ingredient, for the merge that comes next (RP.5.3).
- Where the amount is **only in the line's words**, the line is the whole of the words. That covers a pinch, "1 cup plus
  2 tbsp", "to taste", and a line Recipes left unscaled or is still waiting for a person. A name alone would lose an
  amount the page showed.
- Each line remembers the recipe it came from, which the list links to.

## PC-416 Which household

**The owner's decision:** a "List for" choice in the drawer, shown only to somebody in more than one household. It starts
on the household this browser used last, kept in the browser by its random address only.

The alternatives were a default household kept by Household, and always the personal one.

## PC-417 What starts ticked

**The owner's decision:** everything except the lines the author marked optional. The cook unticks what they already
have.

The page now reads whether a line is optional, from the parse the server trusts.

## PC-418 One list, made when needed

A household has one list, "Shopping list", until named lists arrive (RP.5.5). It is made the first time anybody in the
household asks for its lists, and a unique index makes that safe however many ask at once.

- Adding a recipe again adds it again, because merging is RP.5.3's. The card says how many of this recipe's lines are
  already on the list.
- A press carries an idempotency key made when the drawer opens, so a second press or a retry adds nothing more.
- A list holds 500 lines. An add that would pass that adds none.

## PC-419 The list page

**The owner's decision:** read, tick off, take off. Grouping by aisle, typed items and live updates have their own prompts.

Anybody in the household may do all three. A tick shows at once and is put back if the server refuses it. Two people
ticking one line leave it ticked once, at the first tick.

## PC-420 A check row in a narrow column

Found while checking this prompt in a browser, and older than it. `pc-check-row` never let its status shrink. So in the
recipe page's narrow ingredient column, a line Recipes left unscaled, with its "(not scaled: …)" note, was squeezed to
one letter a line.

The status now takes a line of its own when the row has no room for it. The list page needs the same for its recipe
link and its remove button. A library spec measures it.

## Review

`@test-gap-analyzer` read the change for behaviour no test held. Taken:

- **A switch of household could add to the one being left.** The drawer let "Add" run while the new household's list was
  still being read, so the old list's id went with the new slug. The drawer now forgets the list the moment the choice
  changes, refuses to add until the new one arrives, and ignores an answer for a household no longer chosen. Specs cover
  both.
- **The list page kept the first household's lines when the route moved to another**, because it read the slug once. It
  now reads again whenever the route's slug changes.
- **Nothing ran the routes over HTTP.** `ShoppingListApiTests` now does: the replay header on a second add, a 404 from all
  five routes for somebody outside the household, the 409 that asks for a reread, the 400 for a refused count, and the 503
  when Recipes does not answer.
- **Nothing ran the gateway.** `RecipeGatewayTests` puts it in front of a stub handler: the address it asks, the mapping,
  each status Recipes may answer, an answer that is not the contract, a timeout, and a caller who gave up, which is not
  told Recipes is down.
- **The 500-line cap had no test at its edge.** One list reaches exactly 500, and the next add is refused. A single add of
  more than 200 lines is refused too.
- **A refused count named a field the drawer does not have**, so the drawer could not put it anywhere. It is now a
  sentence about the request.
- **Taking off a line somebody else had already taken off said it failed.** Only that line's own not-found is success; any
  other 404, such as the list's, is still an error.
- **Nothing kept Recipes' types out of Household's domain.** `GatewayBoundaryTests` fails on any file under Business,
  Facade, Data or Managers that names `PantryCooks.Recipes.Contracts`.
- **A browser without `crypto.randomUUID`** (one not served over HTTPS) had no idempotency key. It now falls back to
  `getRandomValues`, with a spec.
- Recipes' internal read is now tested through its typed client, and a draft is never answered.

Declined, each for a reason:

- **Concurrency on SQL Server** (two first reads making two lists, two adds racing the cap, two ticks). The unique index,
  the household row's lock and "the first tick stands" are what hold these, and SQLite cannot show a race. This joins the
  journey tests RP.5.1 recorded as never run.
- **An idempotency key reused with a different body.** That path is `IIdempotentCommandExecutor`'s and tested there.
- **A recipe the cook may read but the public may not** (imported, AI-adapted). Recipes' internal read answers published
  recipes only, and its own test holds that. Household never sees one.
- **The words a parse sets aside, such as "finely chopped",** are left off a line that has a name and an amount. That is
  on purpose, and the reason is in a comment in `ShoppingListBusiness`. A list says what to buy, not how to prepare it.
- **A spec that the recipe page passes its servings and units to the panel.** The browser check above covers it, and a
  spec would only restate the template.
- **An end-to-end journey.** That waits, with RP.5.1's, for a machine that runs the AppHost.

## Verification

- Household **92** tests, Recipes **939**, Platform **279**; the web's **648** app specs and **625** library specs. The page
  contract passed with no new rule and no new exemption, and both bundles built clean.
- **In a browser**, through the built SSR recipe page, against the real Household API on a throwaway SQL Server 2025, with
  stand-ins for Recipes and the gateway:
  - a recipe was scaled to 8 servings and shown in metric, and its drawer offered "960 ml milk", with only the optional
    chives unticked;
  - the list got "960 ml · Milk" and "1 cup plus 2 tbsp all-purpose flour" as written;
  - a line was ticked off and another taken off;
  - with a second household, the drawer asked which list, and the page remembered the choice on its next load.
- Checked in light and dark, at 1280px, 390px and 320px. Nothing was wider than the window, and every target this prompt
  added is at least 44px.

## Known gaps

- **`HouseholdJourneyTests` has never run**, as RP.5.1 recorded, and nothing here runs against a real Recipes. The
  stand-in answered the internal read in the shape the contract and Recipes' own tests give it.
- **The "US / Metric" buttons on the recipe page are 38px tall**, short of the 44px rule. That was so before this prompt
  (`pc-segmented`).
- **A list's lines are not merged** (RP.5.3), grouped by aisle (RP.5.4), typed in (RP.5.6) or live between devices
  (RP.5.7). Another member sees a change on their next read.
- **Who added a line and who ticked it are kept and shown nowhere.** Showing them is SL-06's (RP.5.7).
- **A line's recipe title and slug are copied when it is added.** A recipe renamed afterwards keeps its old title on the
  list, and its old slug still redirects.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
