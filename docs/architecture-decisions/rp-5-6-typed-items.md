# RP.5.6 — Free-text and non-food items

*Requirement SL-07. Builds on RP.5.2 (SL-01, adding a recipe to a list), and on RP.5.3 and RP.5.4, whose merged items
and aisles a typed line joins.*

Decisions taken while letting a cook type anything onto a list: paper towels, dish soap, two packs of napkins. The rule
the prompt exists for is that **free text is matched to an ingredient only when the user accepts the match**. They
continue the numbering of [`rp-5-5-named-lists.md`](rp-5-5-named-lists.md). The owner was shown the add field before
implementation and chose on three questions.

Date: 2026-12-23.

| ID | Decision | Status |
| --- | --- | --- |
| PC-444 | What a cook types goes on as written, amount and all, and is never parsed | Decided by the owner |
| PC-445 | A match is a button the cook presses; Add and Enter add the words alone | Decided by the owner |
| PC-446 | A typed line nobody matched stands alone under "Other" | Decided by the owner |
| PC-447 | Household's copy of Catalog keeps each ingredient's name, and checks the cook's choice against it | Decided |
| PC-448 | A matched line keeps its words beside the ingredient, and adds up with nothing | Decided |
| PC-449 | The offered ingredients are Catalog's own suggestions, read by the browser | Decided |

```text
Household  household.CatalogIngredients   + Name (the default locale's singular), filled by event and by the backfill
           POST …/shopping-lists/{listId}/lines   { text, ingredientKey? }   201 { added, list }   Idempotency-Key optional
                household.shopping_list.ingredient_unknown.unprocessable   the choice is not one the list can name
Web        the list page: "Add to the list", a field and Add, and under it "Add as Milk" for each of Catalog's offers
```

## PC-444 Kept as written

**The owner's decision:** one field, written as people write lists. "2 packs of paper towels" goes on as those words,
trimmed and with each run of space made one, at most 200 characters. Nothing is parsed out of them: reading an amount is
Recipes' parser (RP.1.8), and Household has no copy of it. So a typed amount is never added up with anything, and the
list never claims to know how much a typed line asks for.

The alternative was a second "How much" field. It would still have been words, because only a parse makes an amount
something a total can use, and it would have been one more field on a phone in a shop.

## PC-445 Accepting a match

**The owner's decision:** once the cook pauses, Catalog's ingredients that the words begin appear under the field as
buttons, "Add as Milk", under the sentence "Or add it as an ingredient, in its aisle beside what recipes ask for". At
most three are offered.

- **Pressing one is the acceptance.** It is the only way a typed line becomes an ingredient.
- **Add, and Enter, add the words alone**, however exactly they name an ingredient. "milk" typed and added is the word
  milk, under "Other".
- **An offer belongs to the words it was made for.** The buttons go the moment the words change, and a press on one
  offered for other words sends nothing. Found by `@test-gap-analyzer`: before, a cook who typed "milk", saw "Add as Milk",
  and changed the words to "bread" before the next answer could add bread as milk. Spacing is not a change, so "milk " is
  still offered Milk.
- The server never matches anything. It takes `ingredientKey` only as the cook's choice, and the words are never
  compared with it.

The alternative was a type-ahead like the search page's. The library's combobox selects an option whose text the cook
has typed exactly, which would match without an explicit choice: the one thing the prompt forbids.

## PC-446 "Other"

**The owner's decision:** a line nobody matched is its own item, under "Other", which RP.5.4 put on every list and in
every store's order. Catalog has no aisle for paper towels or dish soap, and adding one is a Catalog change outside this
prompt's service. A household that wants them elsewhere moves "Other" in its store's order.

## PC-447 The ingredient's name, from Household's copy

A matched line is listed under the ingredient's name, and that name must be the server's, never the browser's. So
Household's copy of Catalog's ingredients (RP.5.4) now keeps each one's **name in the default locale**, singular, from
`Catalog.IngredientChanged`'s `names` and from the internal read. Catalog's contract already carried it, so Catalog is
unchanged.

- A copy kept before this prompt has no names. The startup backfill fills a missing name from a read of the **same**
  version, and changes nothing else, so an older delivery still cannot move an aisle or a state back. The backfill
  retries with backoff until Catalog answers.
- The cook's choice is checked against the copy: a **merged** ingredient is added as its survivor, as an aisle is read.
  A **retired** one, one the copy does not hold yet, and one whose name it has not been told are refused with
  `household.shopping_list.ingredient_unknown.unprocessable`. The page says so under the field and keeps the words, so
  Add puts them on as written.

## PC-448 Beside the ingredient, never added up

A matched line carries the ingredient and **no amount**, so RP.5.3's merge lists it under that ingredient, in its aisle,
as an entry of its own beside what recipes asked for. It is never folded into a recipe's total. The words the cook typed
are kept, and an entry says them where they are more than the name: "whole milk, the big one" under Milk says so, and
"MILK" under Milk says nothing more.

## PC-449 Where the offers come from

The browser asks Catalog's own public suggestion route, `GET /api/v1/catalog/ingredients/suggestions`, which the search
page's ingredient field already reads. Household gains no route of its own and makes no call to Catalog in a request: the
one thing it must know, whether the choice is a live ingredient and what it is called, is in its own copy.

## The rest

- **Anybody in the household** types onto a list, as anybody adds a recipe. The add takes an optional `Idempotency-Key`,
  so a second press adds nothing more. The guard compares the words as they are kept, so the same words spaced
  differently are the same press.
- A list still holds at most 500 lines; a typed line is one of them.
- The funnel records `list_lines_added` with `origin: manual` and a count of one. What was typed is never recorded
  (`.claude/rules/analytics.md`).
- The field is above the list, beside the menus RP.5.5 moved there, so an empty list takes its first thing here too, and
  its empty state now says "Type something above".
- `pressKey`, the press's idempotency key, moved from the recipe page's panel to `core/household/press-key.ts`, because
  the list page uses it too.

## Review

`@test-gap-analyzer` read the change for behaviour no test held. Taken:

- **A stale offer could be accepted for other words** (PC-445). The worst finding: it broke the prompt's one rule.
- **The repeated-press guard compared the words as sent**, so the same words spaced differently under one key were
  refused rather than recognised.
- **Enter with ingredients offered** now has a spec that it adds the words alone.

Declined, each for a reason:

- **A test that names fill once Catalog comes back after a failed start.** The backfill retries with backoff until it
  succeeds (RP.5.4), and the same-version fill is tested.
- **A Catalog rename after a typed add.** Lines naming one ingredient are one item whatever name each kept, and the item
  is named by the earliest line, as recipe lines have been since RP.5.3.
- **Two devices adding at the 500th line at once.** The limit is checked by the same data-layer write that RP.5.2's recipe
  adds use.
- **The press key's fallback without `randomUUID`.** The recipe panel's spec already holds it to 32 hexadecimal
  characters.

## Verification

- Household **158** tests, with **TypedItemTests** (twelve) and **TypedItemApiTests** new. The web's **682** app specs and
  **626** library specs; the page contract passed with no new rule and no new exemption, and the library, the signed-in
  bundle and the SSR build built clean. Household's OpenAPI snapshot adds the route and removes nothing.
- **In a browser**, through the built signed-in bundle, against the real Household API on a throwaway SQL Server 2025 with
  this prompt's migration applied, and stand-ins for Recipes, Catalog and the gateway:
  - an empty list showed the field; "2 packs of paper towels" and Enter put it under Other, said so, and left the field
    empty with the focus in it; "Dish soap" and Add put it beside;
  - "milk" offered "Add as Milk"; changing the words took the offer away at once; pressing it said "Added milk, as Milk."
    and put it under Dairy and eggs;
  - adding a recipe with milk from the recipe page put the recipe's milk under the same item;
  - a typed line ticked off.
- Checked in light and dark, at 1280px, 390px and 320px. Nothing was wider than the window and every target was at least
  44px.

## Known gaps

- **No aisle picker for a typed line.** Non-food has no aisle in Catalog; "Other" is placed by a store's order.
- **A typed amount is words.** A typed "1 l milk" accepted as Milk sits beside a recipe's 480 ml, never in its total.
- **Another member's open page does not follow** a typed add until it is read again (RP.5.7).
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- **`HouseholdJourneyTests` has never run**, as RP.5.1 recorded.
