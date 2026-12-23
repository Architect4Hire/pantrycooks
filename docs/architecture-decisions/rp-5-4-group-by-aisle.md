# RP.5.4 — Group by aisle

*Requirement SL-04. Builds on RP.5.2 (SL-01, adding a recipe to a list) and RP.0.9 (AD-03, the canonical ingredient
manager, which gives an ingredient its aisle).*

Decisions taken while grouping a household's shopping list by aisle, in an order the household can change per store. The
rule the prompt exists for is that **unknown ingredients go to "Other", never hidden**. They continue the numbering of
[`rp-5-3-merge-duplicates.md`](rp-5-3-merge-duplicates.md). The owner was shown the aisle model before implementation and
chose on four questions.

Date: 2026-12-22.

| ID | Decision | Status |
| --- | --- | --- |
| PC-430 | Household keeps its own copy of Catalog's ingredients and aisles | Decided by the owner |
| PC-431 | Catalog says an ingredient's aisle on its event and its internal read, and answers its aisles | Decided |
| PC-432 | Anything the copy cannot place is in "Other", which is always there | Decided |
| PC-433 | A household's own stores, each with an aisle order; the list remembers which | Decided by the owner |
| PC-434 | An aisle is moved up or down by buttons, in a drawer | Decided by the owner |
| PC-435 | A ticked line stays in its aisle | Decided by the owner |
| PC-436 | Until Catalog's aisles are read, an order is not refused as the cook's mistake | Decided |

```text
Catalog    Catalog.IngredientChanged.v1 and IngredientV1   + aisle (optional, additive; null for a merged ingredient)
           GET /internal/v1/catalog/aisles                 every aisle: key · name · position, "other" last
Household  household.CatalogIngredients   id · key · state · mergedIntoId · version · aisleKey   nobody's
           household.CatalogAisles        key · name · position                                   nobody's
           household.Stores               id · householdId · name · version
           household.StoreAisles          storeId · householdId · aisleKey · position
           household.ShoppingLists        + storeId
           catalog-events/household  Catalog.IngredientChanged.v1     and Catalog's two reads when it starts
           GET/POST /api/v1/households/{slug}/stores · PUT/DELETE …/stores/{storeId}
           PUT …/shopping-lists/{listId}/store   { storeId | null }
           GET …/shopping-lists/{listId}         + store · aisles[]; each item + aisle
Web        the list in pc-aisle-groups · "Shopping at" menu · a drawer that orders a store's aisles
```

## PC-430 Household's own copy

**The owner's decision:** Household keeps a copy of each of Catalog's ingredients — its key, its state, what it was
merged into, its version and its aisle — and of Catalog's aisles. A list read asks Catalog nothing.

- `Catalog.IngredientChanged` keeps it, on a new subscription, `catalog-events/household`, filtered to that one event.
  An event is applied only when its version is newer than the one held, so deliveries in any order and the startup read
  meet without either undoing the other. One that cannot be kept is dead-lettered with its reason.
- Catalog's two internal reads fill it when the service starts, as Recipes, Search and Commerce fill theirs, behind
  startup and with backoff. That is a new edge in the AppHost, `(household, catalog)`, and it is never inside a request.
- A merged ingredient is shopped for as its survivor, so its lines go in the survivor's aisle.
- The aisles are read again every hour. **No event announces an aisle**, because Catalog's aisles are its code and change
  with a Catalog release; an ingredient placed in an aisle the copy does not know yet is in "Other" until then.

The alternative was the aisle stamped on each line when it is added. That was simpler, but a line would keep the aisle it
was added with after Catalog moved the ingredient. The pantry match (RP.6) needs this copy anyway.

## PC-431 What Catalog says

Catalog's ingredient event and its internal read carry `aisle`, an aisle's key, appended as an optional field so both
snapshots changed only by addition. It is null where an editor has placed the ingredient nowhere, from an older producer,
and for a merged ingredient, whose survivor's aisle is the one that counts. A new internal route answers every aisle with
its name in the catalogue's default locale and its place in the catalogue's order, "other" last.

## PC-432 "Other" is never hidden

A line goes in "Other" when it names no ingredient, when the copy does not hold its ingredient, when Catalog has not
placed the ingredient, or when the copy does not know the aisle it was placed in. "Other" is in every order, even before
the copy has been filled, when it is the only aisle and everything is in it. A list read answers only the aisles that
have something in them, in the order they are walked, and every item names its aisle.

## PC-433 Stores

**The owner's decision:** a household keeps named stores, each with its own aisle order, and the list remembers which
store it is being shopped at, so everybody in the household reads it in the same order. With no store chosen, the list
is in Catalog's order.

- A store's order names the aisles it places, first to last; every aisle it has not placed follows, in Catalog's order.
  So an aisle Catalog adds later is never missing from any store.
- Anybody in the household may add, reorder, rename or take away a store, as they may the list. A household keeps at
  most 20, each name once, ignoring case.
- A save carries the version the page read. A store changed since is refused with `household.store.changed.conflict`,
  which asks for a reread, and the drawer shows the order the other person saved.
- A save that leaves the order out keeps it, so a rename never loses one; an empty order clears it.
- Taking a store away takes its order, and a list being shopped at it goes back to Catalog's order, in one transaction.
- Choosing a store, and taking one away, take the household's row first, so a store cannot go between the check and the
  write.

The alternatives were orders kept in each person's browser, which nobody else in the household would see, and one order
per household, which is not "per store".

## PC-434 Moving an aisle

**The owner's decision:** move-up and move-down buttons in a drawer, 44px each and named for the aisle ("Move Produce
up"). After a move the focus stays on the button pressed, or on its partner once the aisle reaches an end and that button
is disabled, and a status line says where it went ("Produce moved to 2 of 13."). The drawer saves the name and the order
together. The alternative was drag and drop as well, a second way to do the same thing that the library has no support
for.

## PC-435 Ticks

**The owner's decision:** a ticked line stays in its aisle, struck through, so nothing moves under a cook's finger and a
keyboard user keeps their place. The alternative gathered ticked lines under "Ticked off" at the end.

## PC-436 Before Catalog's aisles are read

While the startup read is still retrying, the copy holds no aisles. A store's order cannot be checked then, and it would
be wrong to tell the cook they named an aisle badly, so an order is answered with `household.aisles.unavailable` (503,
retry later) and nothing is changed. A rename with no order saves. The page offers no new store until the aisles are
there to order.

## Review

`@test-gap-analyzer` read the change for behaviour no test held. Taken:

- **Catalog's aisles were read once, at startup.** An aisle added later would never have reached Household, so its
  ingredients would have stayed in "Other" and no store could have named it. They are now read again every hour, and a
  test adds an aisle and sees an ingredient move into it (PC-430).
- **Before the first read, the store editor refused every aisle as the cook's mistake.** It now answers
  `household.aisles.unavailable`, a rename still saves, and the page offers no new store until there are aisles to order
  (PC-436).
- **Choosing a store could race taking it away**, and the write would have failed on the foreign key. Choosing now takes
  the household's row first, as taking a store away does (PC-433).
- **A rename that left the order out wiped it.** An omitted order is now kept and an empty one clears it, both tested
  (PC-433).
- **A page of Catalog with one ingredient that cannot be kept** is now tested: the rest is kept and the bad one is
  logged.

Declined, each for a reason:

- **A bad ingredient in the startup read is logged, not dead-lettered.** It is not a message; Recipes', Search's and
  Commerce's copies treat it the same way, and the next event for that ingredient puts it right.
- **No signal to other members** when a store is chosen, reordered or taken away. Live updates are RP.5.7's.
- **The drawer shows the other person's order after a conflict.** That is the point of a reread, and the notice says why.

## Verification

- Household **139** tests, Catalog **349**, Platform **279**, and the other consumers of Catalog's ingredient contract
  unchanged: Recipes **887**, Search **202**, Commerce **72**. The web's **658** app specs and **626** library specs; the
  page contract passed with no new rule and no new exemption, and the library, the signed-in bundle and the SSR build
  built clean.
- Catalog's event snapshot and both services' OpenAPI snapshots were regenerated and read: Catalog adds `aisle` and the
  aisle route; Household adds the store routes, the choose-store route, `store` and `aisles` on a list and `aisle` on an
  item. Nothing was removed.
- **In a browser**, through the built signed-in bundle, against the real Household API on a throwaway SQL Server 2025
  with this prompt's migration applied, and a stand-in answering Catalog's two internal reads and Recipes' shopping
  read:
  - the startup read filled the copy (13 aisles, 7 ingredients), and three recipes' lines read in five aisles in
    Catalog's order, a can of chickpeas whole in its own;
  - "New store…" opened the drawer, Enter on "Move Dairy and eggs up" twice moved it to the top with the focus passing
    to "down" at the end, and the status line said where it went;
  - saving made the store, ordered it and chose it, and the list read in that order; "No particular store" put it back;
  - taking the store away asked first, in place, and the list went back to Catalog's order;
  - a shared household with a store chosen for its list was closed by its last member, and SQL Server deleted it,
    which the store's `NoAction` keys allow.
- Checked in light and dark, at 1280px, 390px and 320px, the drawer included. Nothing was wider than the window and every
  target was at least 44px.

## Known gaps

- **Another member's open list does not follow** a store chosen, reordered or taken away until it is read again. Live
  updates are SL-06's (RP.5.7).
- **An aisle Catalog adds** is known to Household within an hour, not at once; until then its ingredients are in
  "Other".
- **Stores are the household's own words**, not a grocery partner's (RP.8), and nothing joins the two yet.
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded. A household keeps at most 20 stores.
- **`HouseholdJourneyTests` has never run**, as RP.5.1 recorded.
