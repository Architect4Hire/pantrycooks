# RP.5.5 — Multiple named lists

*Requirement SL-05. Builds on RP.5.2 (SL-01, adding a recipe to a list), and on RP.5.3 and RP.5.4, whose merged items
and store order every list keeps.*

Decisions taken while giving a household several named lists: the weekly shop, Costco, the party. The rule the prompt
exists for is that **deleting a list asks first**. They continue the numbering of
[`rp-5-4-group-by-aisle.md`](rp-5-4-group-by-aisle.md). The owner was shown the list switcher before implementation and
chose on four questions.

Date: 2026-12-22.

| ID | Decision | Status |
| --- | --- | --- |
| PC-437 | A household keeps several named lists, the first made under the household's row | Decided |
| PC-438 | A "List" menu on the list page; each list at its own address | Decided by the owner |
| PC-439 | A household's last list stays | Decided by the owner |
| PC-440 | A delete asks in a drawer that says what goes, counted afresh | Decided by the owner |
| PC-441 | The recipe page's drawer chooses a list, across households | Decided by the owner |
| PC-442 | Anybody in the household makes, renames and deletes a list | Decided |
| PC-443 | A list's menus sit above it, so an empty list is as easy to leave as a full one | Decided |

```text
Household  household.ShoppingLists   the HouseholdId index is no longer unique
           POST   /api/v1/households/{slug}/shopping-lists              { name }   201 a list's summary
           PUT    …/shopping-lists/{listId}                             { name }   200 its summary
           DELETE …/shopping-lists/{listId}                                        204, or 422 for the last
Web        /app/households/{slug}/shopping-lists/{listId}   one list; /shopping-list opens the first at its own address
           the list page's "List" menu: every list · New list… · Rename this list… · Delete this list…
           the recipe page's drawer: "Add to", every list, grouped by household
```

## PC-437 Several lists

A household keeps up to 20 lists, oldest first, each with a name its people chose: at most 60 characters, its runs of
space made one, and **one each, ignoring case**. Each keeps its own lines and its own store (RP.5.4).

RP.5.2 made a household's one list the first time anybody asked, and a unique index on the household kept two people
asking at once to one list. That index cannot stay. The first read now takes **the household's row** before it makes
the first list, as every change to a household does, so the second asker waits and finds it. Making, renaming and
deleting a list take the same row, which is what holds the limit and the names: SQL Server's case-insensitive collation
would hold the names alone, and SQLite's would not.

## PC-438 The switcher

**The owner's decision:** a "List" menu on the list page, beside "Shopping at", names every list; New list…, Rename this
list… and Delete this list… sit below its divider. The page's heading is the list's name.

- Each list is at its own address, so a reload, a link and the back button all say which.
  `/app/households/{slug}/shopping-list`, RP.5.2's address, opens the household's first list and takes its address.
- A list deleted since its address was kept opens the household's first list instead, and says so.
- A new list opens once it is made.

The alternative was a page of lists as cards, each opening its own page: one more press to reach a list.

## PC-439 One always stays

**The owner's decision:** a household's only list cannot be deleted. The menu does not offer it, and the server refuses
it with `household.shopping_list.last.unprocessable`; it can still be renamed. The recipe page's drawer and every link to
the list always have somewhere to go. The alternative let the last list go and made a fresh one on the next read, which
reads as a delete that did not happen.

## PC-440 Asking before a delete

**The owner's decision:** Delete this list… opens a drawer that names the list and says what goes with it ("Costco has 12
things on it, and they go too"), with Keep it and Delete the list. The count is read from the list **as it is when the
drawer opens**, so things somebody else added since the page was read are counted. The alternative asked in place, on
the page, pushing the list down.

A list's lines go with it, in the delete's own transaction.

## PC-441 The recipe page's drawer

**The owner's decision:** the drawer's choice, now "Add to", offers every list in every household the cook is in,
grouped by household when there is more than one. It starts on the list used last on this browser, kept as
`slug/listId`. A household remembered from before named lists, or a list since deleted, starts on that household's first
list. A household whose lists cannot be read is said to be missing, not silently left out. The card says which list it
counts: "4 things to buy on Costco run".

The alternative kept the household choice and always added to that household's first list.

## PC-442 Anybody in the household

Anybody in the household may make, rename and delete a list, as they may add to it, tick it off and choose its store:
a shared list is what a household is for. The drawer says a delete takes the list from everybody, and that it cannot be
undone.

## PC-443 The menus above the list

Found by checking this in a browser: the store menu RP.5.4 added, and the "List" menu this prompt adds, sat inside the
list's ready content, which an empty list replaces with its empty state. **A new list, which is always empty, could not
be left, renamed or deleted from its own page.** Both menus now sit above the list, each beside its label, and a label and
its menu wrap together on a phone.

## Review

`@test-gap-analyzer` read the change for behaviour no test held. Taken:

- **A press's key was kept after the list or the ticks changed.** The server's guard against a repeated press compares
  the whole request, so a press that failed, followed by another list chosen and Add, would have been refused as the
  same key for a different request. A new key is made whenever what would be sent changes (PC-441).
- **The delete drawer counted the list as the page first read it** (PC-440).
- **A remembered list since deleted started on the first household's list** rather than its own household's (PC-441).
- **A household whose lists could not be read vanished from the choice** without a word (PC-441).
- **A make whose answer was lost** would, when tried again, say the cook's own new name was taken. The page now opens the
  list by that name when it is new since the page read the lists.

Declined, each for a reason:

- **Only an owner may delete a list.** Members may do everything else to a list, and the household's own rule is that a
  member adds, ticks off and takes off (PC-442).
- **The recipe page makes a first list in each household it reads.** It always has, since RP.5.2 (PC-418); it now reads
  more households.
- **A guard test that every write to a household's lists takes its row.** Every write is in one data layer, beside the
  ones that do; RP.5.4's stores rest on the same rule.
- **Reading every line of every list to count each list's things.** At most 20 lists of 500 lines, read when the lists
  are listed.

## Verification

- Household **145** tests, with **NamedListTests** and **NamedListApiTests** new. The web's **673** app specs and **626**
  library specs; the page contract passed with no new rule and no new exemption, and the library, the signed-in bundle
  and the SSR build built clean. Household's OpenAPI snapshot adds the three routes and removes nothing.
- **In a browser**, through the built signed-in bundle and the server-rendered recipe page, against the real Household
  API on a throwaway SQL Server 2025 with this prompt's migration applied:
  - the old address opened the first list at its own address, whose menu offered no delete;
  - New list… made "Costco" and opened it, and Rename this list… made it "Costco run";
  - the recipe page's drawer offered every list grouped by household; choosing "Costco run" and adding said "Added 4 to
    Costco run", and the card said "4 things to buy on Costco run";
  - Delete this list… said "Costco run has 4 things on it, and they go too"; Keep it kept it; Delete the list deleted it
    and opened the first list;
  - the deleted list's address opened the first list and said "That list is not here any more".
- Checked in light and dark, at 1280px, 390px and 320px, the drawers included. Nothing was wider than the window and every
  target was at least 44px.

## Known gaps

- **Lines cannot be moved from one list to another.** Nothing asked for it; a cook adds the recipe to the other list.
- **Another member's open page does not follow** a list made, renamed or deleted until it is read again (RP.5.7).
- **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded. A household keeps at most 20 lists.
- **`HouseholdJourneyTests` has never run**, as RP.5.1 recorded.
