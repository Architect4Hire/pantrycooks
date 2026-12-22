# RP.5.3 — Merge duplicates across recipes

*Requirement SL-02. Builds on RP.5.2 (SL-01, adding a recipe to a list) and RP.2.2 (CK-02, US and metric).*

Decisions taken while making the same ingredient from several recipes one line on a household's shopping list, its
amounts added up across units. The rule the prompt exists for is that **no amount is ever lost, and incompatible units
stay as separate lines under one name**. They continue the numbering of
[`rp-5-2-add-recipe-to-list.md`](rp-5-2-add-recipe-to-list.md). The owner was shown the merge rules before
implementation and chose on four questions.

Date: 2026-12-22.

| ID | Decision | Status |
| --- | --- | --- |
| PC-421 | A kitchen's arithmetic is a building block, so a list and a recipe page round alike | Decided by the owner |
| PC-422 | A list is merged on every read and stored as it was added | Decided by the owner |
| PC-423 | What may be added up, and what stands alone | Decided |
| PC-424 | A mixed total is said in the system of the earliest line that has one | Decided by the owner |
| PC-425 | A total is rounded once by the kitchen table, and each recipe's own amount stays beside it | Decided by the owner |
| PC-426 | What has been ticked off is never added to what has not; one press ticks or takes off a whole entry | Decided |
| PC-427 | Recipes says when an amount is a plain count, and never shortens one that says more | Decided |
| PC-428 | "Things to buy" counts what the list shows | Decided |
| PC-429 | A check row's status can keep to the row's end; a tick or a removal leaves the focus on the list | Decided |

```text
BuildingBlocks  PantryCooks.BuildingBlocks.Kitchen   Rational · Exact · KitchenUnits · KitchenRounding (kitchen-v2)
                                                    · EnglishCount · KitchenWords       Recipes and Household use it
Recipes         GET /internal/v1/recipes/shopping/{id}   each line gains plainCount and countWord (optional, additive)
Household       household.ShoppingListLines         + ingredientName · plainCount · countWord
                GET  /api/v1/households/{slug}/shopping-lists/{listId}   + items[]: { key, name, entries[] }
                     entry: { key, words, amount, about, checked, from[]: { lineId, amount, recipe } }
                POST …/{listId}/lines/check    { lineIds, checked }   answers the list as it now reads
                POST …/{listId}/lines/remove   { lineIds }            answers the list as it now reads
Web             /app/households/{slug}/shopping-list draws entries; a press sends an entry's line ids
```

## PC-421 One rounding table, shared

**The owner's decision:** Recipes' exact fractions, its unit table, its rounding table and its count wording move into a
new building block, `PantryCooks.BuildingBlocks.Kitchen`, which Recipes and Household both reference.

Adding 2 cups to 250 ml needs the exact size of a cup and a millilitre, and saying the total needs the kitchen table that
turns 723 ml into "720 ml". All of that was inside Recipes' Domain project, which no other service may reference. The
recipe rules already say there is **one** versioned rounding table, so web, SSR and apps agree; a list that rounded its
own way would be a second.

- What moved: `Rational`, `Exact`, the unit sizes (NIST Handbook 44, exact), `KitchenRounding` at `kitchen-v2` with no
  figure changed, `EnglishCount`, and the figure and unit words that were private to Recipes' scaler (`KitchenWords`).
- What stayed in Recipes: `MeasureConversion` (densities, and how Catalog says an ingredient is measured), the scaler,
  and which lines may be scaled. Those are about a recipe, not about arithmetic.
- Recipes' scaling and conversion fixtures pass unchanged, which is the proof nothing moved. The rounding table's own
  tests moved with it to `PantryCooks.BuildingBlocks.Tests`.

The alternatives were a copy of the table in Household, held to Recipes' by a test, and adding up only amounts already
in the same unit, which would not have done the prompt's own example.

## PC-422 Merged on every read

**The owner's decision:** each recipe's lines stay on the list exactly as they were added, and a read works out the
merged list from them. Nothing merged is stored.

- Taking one recipe's lines off later (SL-01) is a delete, with nothing to un-add.
- No amount is ever overwritten, so none can be lost by a merge.
- The answer keeps `lines`, every line as added, and adds `items`, the list as a cook reads it. Both are the server's;
  the page adds nothing up.

The alternative was a stored total that every add changed, which a later removal or a tick would have to reverse.

## PC-423 What may be added up

An **item** is every line naming one Catalog ingredient, under the ingredient's name. A line that names none is an item
of its own and is never added to anything, even a line with the same words, because nothing says the two are alike.

Inside an item, an **entry** is what is ticked off. Lines are one entry when they can be added up exactly:

| Kind | Adds up with |
| --- | --- |
| Volume (tsp, tbsp, fl oz, cup, pint, quart, gallon, ml, L) | any other volume, US or metric |
| Weight (oz, lb, g, kg) | any other weight, US or metric |
| A plain count ("3", "2 cloves") | another counting in the same word |
| Anything else | nothing: no amount, an amount in its words, a container of a size |

**Volume never meets weight here.** That needs a density, which a list does not have, so 1 cup and 200 g of flour are two
entries under "Flour". A total too large to work out exactly is not said; its lines are entries of their own.

## PC-424 Which system a total is said in

**The owner's decision:** the system of the earliest line in the entry that has one. A spoon is in both systems (RP.2.2),
so it does not choose: 2 tbsp and then 100 ml of oil is "130 ml".

Adding a recipe never changes how a line already on the list reads. The alternatives were the system with the larger
share, which a big addition could flip, and a US / metric switch on the list page, which would still need a default.

## PC-425 Rounding, and what stays beside a total

**The owner's decision:** a total is rounded once, by the same kitchen table as scaling, and says "about" when the table
moved it more than 10%. 1/8 and 1/16 tsp of pepper is "about 1/4 tsp".

- An entry of one line says its amount exactly as the recipe page did. Only a total is rounded.
- Every entry lists each line it was made of, with that line's own amount and its recipe: "950 ml · Pancakes 480 ml,
  Crepes 2 cups". That is how a rounded total loses nothing a recipe said.

The alternative was always rounding up, so a cook is never short. That is a new direction in the table, a new version,
and a list that disagrees with the page the cook just read.

## PC-426 Ticks

Ticked lines and unticked lines are never one entry. Milk added after the shop is a new line to buy, not a total that
quietly includes what is already in the basket.

An entry is ticked off, put back or taken off with **one** request naming its lines, the ids in its `from`:
`POST …/lines/check` and `POST …/lines/remove`. One statement ticks them together. A line added since the page read the
list is not among the ids, so it is left as it is. Taking off a line somebody else already took off is not a failure,
and ticking lines that are all gone answers `line.not_found`, so the page reads the list again. Both answer the whole
list, merged again, and the page draws that. RP.5.2's one-line routes stay.

## PC-427 Plain counts, and an amount that says more

Two counts can only be added when they count the same thing the same way: 2 cloves and 3 cloves, but not 2 cloves and a
head. Recipes alone knows the words, so its internal shopping read now says, per line, whether the amount is a **plain
count** and in which word, singular: `plainCount`, `countWord`. Both are optional and additive; a line added before this
prompt is not plain, and stands alone rather than being guessed at.

Found while testing that: RP.5.2 reduced "1 (14 oz) can diced tomatoes", as written, to "1 can", because the size is in
the author's words and nowhere in the parse. **That lost an amount.** Recipes now gives an as-written line an amount only
when its words say no more than the figure and the unit. Otherwise the list shows the whole line.

## PC-428 Counting what the list shows

`toBuy` and `ticked`, on a list and on the lists' summary, now count **entries**, as the list reads, not lines. The
drawer's "3 things to buy" is then what the list page shows.

This changes what two existing fields mean. RP.5.2 has not been released, has no client but this repository's own web app,
and was never pushed, so the change is made in place and recorded here rather than as a new version.

## PC-429 The list in a cook's hand

Found by checking the merged list in a browser, at three widths, with a keyboard.

- **The remove button wandered on a phone.** A status that wraps to a line of its own (PC-420) started at the left, so a
  row with one short recipe link had its button beside the link, and a row with several had it at the right edge.
  `pc-check-row` gains `trailing`, for a status that is controls: it keeps to the row's end on a line of its own too. A
  note, such as the recipe page's "(not scaled: …)", reads from the left and does not set it. A library spec measures
  both, and the showcase has a row with it.
- **A tick took the keyboard's focus away.** The box is disabled while its change is on its way, which drops the focus to
  the page; RP.5.2's one-line tick did the same. The page now puts it back on the same row, which a tick does not move,
  and after a removal on the row that took the removed one's place.
- **A long recipe name was cut mid-letter**, because its link was a flex box, where an ellipsis does not apply. It is an
  inline block now and ends in "…"; its accessible name is the whole title.
- Taking off a total says it went for every recipe: "Egg is off the list, for all 2 recipes."

## Review

`@test-gap-analyzer` read the change for behaviour no test held. Taken:

- **A size after the unit was still lost.** The as-written check looked only at what followed the figure, so "1 can
  (14 oz) diced tomatoes" became "1 can"; and a scaled line whose size was in the rest of its words, rather than its
  measure, went the same way. Both now give the line no amount of its own, and the whole line is shown. Tested as
  written and scaled, with the size on either side of the unit.
- **Taking off a total did not say other recipes' lines went with it.** The notice now does (PC-429).
- **The drawer's summary was not pinned to entries over HTTP.** It is now.
- **Lines added before RP.5.3**, with no name and no plain count of their own: a fixture case shows measures still add up
  and counts stand alone.

Declined, each for a reason:

- **"2 large eggs" and "1 medium egg" add up to 3 eggs.** The list names an ingredient, and words describing the thing
  rather than its amount were already left to the recipe in RP.5.2 (PC-415). Each recipe's own line is a link beside the
  total. Recorded as a known gap.
- **`toBuy` changed meaning without a new version.** Decided and recorded as PC-428.
- **A tick does not move what was added since.** By design (PC-426): the page draws the server's answer, which shows the
  new line apart.
- **A fixture pinning ticked and unticked amounts apart.** One already does: "What has been bought is not added to what
  has not".

## Verification

- **Merge fixtures:** 20 cases in `PantryCooks.Household.Tests/Households/Fixtures/shopping-list-merge.json`, each the lines
  on a list and what it must say, with three properties over all of them: every line is in exactly one entry with its own
  amount, keys are unique and stable, and amounts too large to add exactly stand alone.
- Household **121** tests, Recipes **887**, BuildingBlocks **271**, Platform **279**; the web's **649** app specs and
  **626** library specs. Recipes is 52 fewer than RP.5.2 left it, because the rounding table's 54 cases moved to the
  building block's tests with it, and two new shopping-read tests arrived. The page contract passed with no new rule
  and no new exemption, and the library, the signed-in bundle and the SSR build all built clean.
- Both OpenAPI snapshots were regenerated and read: Recipes adds `plainCount` and `countWord`; Household adds the two
  routes, the item models and `items`. Nothing was removed.
- **In a browser**, through the built signed-in bundle, against the real Household API on a throwaway SQL Server 2025
  with this prompt's migration applied, and a stand-in Recipes answering three recipes:
  - 2 cups and 250 ml of milk read "3 cups"; 2 and 3 eggs "5"; 1 cup and 200 g of flour two lines under one name; 6
    cloves and a head of garlic apart; 1/8 and 1/16 tsp of pepper "about 1/4 tsp"; and "1 (14 oz) can chickpeas" whole.
  - Each total listed its recipes with their own amounts.
  - Space ticked and put back the merged milk with the focus kept, and Enter on "Remove Egg" took both recipes' eggs and
    left the focus on the next row.
- Checked in light and dark, at 1280px, 390px and 320px. Nothing was wider than the window and every target was at
  least 44px. The only errors were the stand-in gateway's 404 for Identity's consent policy, which it does not serve.

## Known gaps

- **Describing words are not kept apart:** "2 large eggs" and "1 medium egg" are "3" eggs, with each recipe's line beside
  the total.
- **`HouseholdJourneyTests` has never run**, as RP.5.1 recorded, and nothing here runs against a real Recipes.
- **Volume and weight of one ingredient are not added up.** A density would do it; Recipes has densities, Household has
  none. A projection of Catalog's densities would bring it, when the pantry match (RP.6) needs them anyway.
- **Ticked lines are not merged into the line to buy**, by design (PC-426). A cook who wants one line puts the tick back.
- **Lines a cook types in** (RP.5.6) name no ingredient, so they will not merge with a recipe's until that prompt decides
  whether they may.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded. The two new routes take at most 500 ids.
