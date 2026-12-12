# RP.1.19 Recipe Box Decisions

Decisions taken while building PantryCooks' recipe box (RP.1.19, BR-03): saving a recipe, shelving saves in folders,
and the private note on each, with the save control on the recipe page and on every card. They continue the
numbering of [`rp-1-18-hubs.md`](rp-1-18-hubs.md). The owner approved the route table and the states before
implementation and chose on two questions: where the note lives (PC-219) and what names an entry whose recipe has
gone (PC-218).

Date: 2026-12-12.

| ID | Decision | Status |
| --- | --- | --- |
| PC-217 | A box holds only what its owner could read, and says nothing about anything else | Decided |
| PC-218 | A save remembers the recipe's title, read only once the recipe cannot be | Decided by the owner |
| PC-219 | The note is the save's, so unsaving takes it — and every screen says so first | Decided by the owner |
| PC-220 | Deleting a folder never deletes a save: its saves become unsorted, in the database | Decided |
| PC-221 | Saving is idempotent on (account, recipe), and the unique index is what finally decides | Decided |
| PC-222 | A card's save state is the server's answer, asked for a whole page in one read | Decided |
| PC-223 | The recipe page's save control is a rail card, not a button in the page head | Decided |
| PC-224 | No event: `RecipeSaved` still has no subscriber, so there is none to publish | Decided |
| PC-225 | The note's version is the note's alone: a move does not spend it | Decided (the review's finding) |

```text
Recipes  Api     GET    /api/v1/me/recipe-box?folder=&cursor=&limit=  → { items[] { recipeId, title, available, slug,
                                                                          picture, totalMinutes, difficulty, tested,
                                                                          folderId, folderName, note, savedAt,
                                                                          version }, nextCursor }
                 GET    /api/v1/me/recipe-box/folders                 → { folders[] { id, name, count, version,
                                                                          createdAt, updatedAt }, unsortedCount,
                                                                          savedCount }
                 POST   /api/v1/me/recipe-box/folders                 → 201 folder
                 PUT    /api/v1/me/recipe-box/folders/{folderId}      → 200 folder
                 DELETE /api/v1/me/recipe-box/folders/{folderId}      → 204; its saves become unsorted
                 GET    /api/v1/me/recipe-box/saves?recipes=a,b,c     → { items[] { recipeId, folderId, hasNote,
                                                                          savedAt } }   saved recipes only
                 POST   /api/v1/me/recipe-box/saves                   → 201 entry, or 200 when already saved
                 PUT    /api/v1/me/recipe-box/saves/{recipeId}        → 200 entry (a move)
                 DELETE /api/v1/me/recipe-box/saves/{recipeId}        → 204; the note goes with it
                 GET    /api/v1/me/recipe-box/saves/{recipeId}/note   → { recipeId, text, version, updatedAt }
                 PUT    /api/v1/me/recipe-box/saves/{recipeId}/note   → 200 note; blank clears it
         Domain  Managers/RecipeBox/  RecipeBoxLimits · RecipeBoxFolder · RecipeBoxSave · RecipeBoxModels
                 RecipeBoxFacade → RecipeBoxBusiness → RecipeBoxDataLayer → RecipeBoxRepository
                 RecipeBoxCursor  {savedAt ticks}.{recipeId:N}
                 Data/ProjectedPictures  the picture read the recipe page and the box now share
                 recipes.RecipeBoxFolders  UX_RecipeBoxFolders_Account_Name
                 recipes.RecipeBoxSaves    UX_RecipeBoxSaves_Account_Recipe · two (Account, …, SavedAt, Id) indexes
                 RecipesDbContext  ICurrentCaller, two query filters, RefuseWritesForAnotherAccount  (PC-45's shape)
                 RecipesAccountData  RecipeBoxSaves · RecipeBoxFolders, both Delete
                 20261212194802_RecipeBox                                       no event, no topology
Gateway  recipes-recipe-box  /api/v1/me/recipe-box/{**catch-all}  → recipes, on the account limit
Web      core/recipe-box      RecipeBoxStore: one store for every save toggle on a page
         shared/recipe-box    RecipeNoteComponent: the note in a pc-drawer, shared by both surfaces
         public/recipe        RecipeBoxPanelComponent: the rail card — save, shelve, note, remove
         features/recipe-box  RecipeBoxComponent (library) · RecipeBoxFoldersComponent (drawer)
         /app/recipe-box      the route, and "Recipe box" in the header for a signed-in person
         home · hub · search  [saved] and (saveToggled) on every pc-recipe-card
```

## PC-217 A box holds only what its owner could read

**Decision.** `POST /saves` refuses anything but a published recipe from a public source — exactly the predicate the
public read answers from. A draft, a recipe moderation has hidden, one an editor has retired, an account's imported
or AI-adapted private copy (PC-136) and a recipe id that names nothing all answer the same
`recipes.recipe.not_found`.

The reason is not that saving a draft would be harmful; it is that **the refusals must not differ**. A box that said
"that recipe is not published" for one id and "there is no such recipe" for another would be a way to ask the
library what exists behind it, one id at a time. The same rule gives `recipes.recipe_box_save.not_found` to a recipe
this account has not saved and to one that does not exist, and `recipes.recipe_box_folder.not_found` to another
account's folder (`.claude/rules/tenancy.md`, "Resolution").

A caller with no session, and a service token, get `recipes.recipe_box_save.not_found` as well rather than a
distinct refusal: the box has nothing to say about a box that is not the caller's.

**What it costs.** A cook cannot keep a shelf of their own submissions before moderation publishes them. CM-01's
drafts are an account's own and already listed under "your submissions"; if the two should meet, that is the
submission prompt's decision and not this one's.

## PC-218 A save remembers the recipe's title

**Decision (the owner's).** A save records the recipe's title at the moment it was saved, in
`RecipeBoxSaves.RecipeTitle`, and the box reads it in exactly one circumstance: the recipe can no longer be read. The
entry then stays in the box, named by that title, marked "No longer available", with no link, no picture, no time and
no level — and with its note, which is the account's own and outlives the recipe.

The alternative the owner weighed was storing nothing, which the restriction allows on its face: an unavailable entry
would say only "This recipe is no longer available". A box with five of those is five rows its owner cannot tell
apart, and cannot decide which to remove. The remembered title is the smallest thing that makes the restriction
useful.

The title is **never refreshed from a recipe the account may not read**, so a recipe retitled after it was taken down
keeps the name the cook saved — which is also the name they would recognise. It is never shown to anyone but the
owner: the box has no public read.

**What it costs, and the gap this leaves.** A recipe moderation hides for what its *title* says keeps showing that
title to everyone who had saved it. Nothing today can clear it: `ModerationDecided` does not exist until RP.3.2, and
that is the event a clearing would have to hang from. RP.3.2 should clear or replace the remembered title of a
recipe it hides, and this record is where that is written down. The window is narrow — only people who had already
saved the recipe, and only in their own box — but it is real.

## PC-219 The note is the save's

**Decision (the owner's).** One note per saved recipe, as a column on the save row. Unsaving deletes it. There is no
note for a recipe that is not saved, and no route that writes one.

The alternative was a row of its own, keyed by (account, recipe), outliving the save. It buys a note that survives an
accidental removal, and costs a second concept the box cannot show: a note on a recipe nobody saved appears nowhere,
is reachable only by a route that names its recipe, and is a row an account's deletion has to find separately.
Scoping the note to the save keeps one answer to "what is in my box".

**What it costs, and how it is paid.** Removing a recipe destroys words the cook typed. So **every screen that offers
the removal says so before it does it**: the recipe page's card and the box page's card both ask "Your note on this
recipe goes with it. Remove it anyway?", and the confirming button reads "Remove it and the note". An entry with no
note is removed without a question — there is nothing to lose. The route's own documentation says it in bold, so a
later client cannot be surprised by it.

The note is written from the version it was read at (`recipes.recipe_box_note.stale.conflict`, `reread`), which is
what keeps two tabs from quietly overwriting each other: the drawer shows what the other tab wrote beside what was
typed, and lets the cook decide. The race the version check cannot see — another tab writing between the read and
the save — is caught as `DbUpdateConcurrencyException` and answered with that same code, rather than with the
building blocks' generic `concurrency.stale.conflict`, which would say less about what happened.

## PC-225 The note's version is the note's alone

**Decision, from `@api-contract-checker`'s review.** `RecipeBoxSaves.Version` moves when the note is written and at
no other time. A move, and a re-save onto another folder, touch `UpdatedAt` and leave it.

As first written, every write bumped it. That made a cook with the note drawer open and a folder changed behind it
fail their next note write as stale — over something the note had not done. A version is only useful if it means
"what you are editing has changed", and what this one guards is the note.

A move is therefore last-write-wins, which is right for a single-valued slot one person owns: there is nothing to
merge and nothing to lose. The column stays an EF concurrency token, so a genuine simultaneous write still fails
rather than silently taking one of two answers. `Tests/Recipes/RecipeBoxTests.cs` holds the case: shelve a saved
recipe, then write its note from the version read before the move.

## PC-220 Deleting a folder never deletes a save

**Decision.** `RecipeBoxSaves.FolderId` is an optional foreign key with `ON DELETE SET NULL`. Deleting a folder makes
its saves unsorted, and the database is what does it, so no code path can get it wrong and no sweep is needed. The
drawer says the count it is about to unsort before it asks.

A folder is a shelf and nothing more: it has a name and a count, and holds no copy of anything. A box with no folders
is a complete box, which is why "Unsorted" is a chip beside the folders rather than a folder of its own.

**What keeps a save and a folder in one account** is the query filter rather than the key: a folder is only ever
found through the caller's own filtered read, so a `folderId` from a request that names another account's folder is a
folder that does not exist. A composite key over `(AccountId, FolderId)` would say it in the schema too, but
`SET NULL` cannot null a required column, and the owner key is required.

## PC-221 Saving is idempotent, and the index decides

**Decision.** `UX_RecipeBoxSaves_Account_Recipe` is unique, so a recipe is in a box once or not at all. `POST /saves`
answers 201 the first time and 200 after, keeps the note and the day it was saved, and applies whatever folder the
request named. Two taps on one save button are one save.

The check before the write is not enough on its own: two requests at the same instant both read the recipe as
unsaved, and the index is what decides between them. The loser's `DbUpdateException` is read again and reported as
`AlreadySaved` — the answer it wanted — exactly as a slug collision is reported as `slug_taken` rather than as a
fault (RP.1.2). A folder name collision takes the same shape and answers
`recipes.recipe_box_folder.name_taken.conflict`.

The day it was saved does not move when a recipe is saved again. The box is ordered by it, and a second tap on a
button is not a reason for a recipe to jump to the top of the shelf.

## PC-222 A card's save state is the server's

**Decision.** `pc-recipe-card`'s `saved` is `boolean | null`, and `null` hides the toggle — which the library
already intended. A page asks `GET /saves?recipes=…` **once** for every recipe it is showing, through
`RecipeBoxStore`, and each toggle draws what the last answer said. A toggle's own answer is what sets the new state;
nothing is assumed and then corrected, so a save that was refused leaves the card as it was and the page says why.

One store for the application, so a search result and the recipe page's rail card for the same recipe cannot
disagree, and a second row of cards does not ask about recipes already answered for.

**It is silent on the server.** The store checks the platform: on the SSR host there is no session to ask about
(`.claude/rules/seo-ssr.md`), so it answers `null` for everything and asks nothing. That is what keeps a public
page's server HTML identical for every visitor — which is the condition a shared cache needs — and it is why no
card's toggle is in the rendered HTML at all. It appears when the browser has the answer.

**What it costs.** A signed-in cook sees the toggles appear a moment after the page does. The alternative was
rendering them optimistically and correcting them, which would show a cook their own recipes as unsaved for that
same moment and is the worse of the two.

## PC-223 The recipe page's save control is a rail card

**Decision.** The save, the folder and the note live in a "Recipe box" card at the top of the recipe page's rail,
beside the plan and shopping-list cards — not as a button in the page head.

The page head is server-rendered and the same for everyone. A "Save" button there would either do nothing for a
visitor who is not signed in, or appear after hydration and move the head's actions. The rail already holds the
cards that wait for a session and already has the shape for it: a signed-out visitor is asked to sign in, naming
what for, exactly as `pc-kitchen-panel` does.

A signed-out visitor is therefore *told* the box exists, which a hidden button would not have done.

## PC-224 No event

**Decision.** The box publishes nothing. `RecipeSaved` is in the service catalogue as an event that arrives "with its
first subscriber" (`.claude/rules/services.md`), and it has none: nothing in the system reads what one account has
saved. An event no one consumes is dead code with a topic, a subscription and a snapshot to maintain, and a topic
with no subscription is one the Service Bus emulator refuses outright (PC-18).

So RP.1.19 adds no topology, no contract and no snapshot entry. A recommender, a "saved by N cooks" count or a
notification is the prompt that needs it, and it declares the event with its own subscriber.

## What the implementation differs from, and what it leaves

**Nothing in the prompt was refused or narrowed.** Save, folders, notes and the save controls on the recipe page and
the search cards all shipped, and the save control went onto the home and hub cards as well, since they draw the
same `pc-recipe-card`.

**Beyond what was asked**, and worth knowing:

- The box's two tables are the first `IAccountOwned` rows in the `recipes` schema, so `RecipesDbContext` gained
  `ICurrentCaller`, two query filters and the write guard that refuses a row for another account. That is
  `IdentityDbContext`'s pattern (PC-45) and not an invention; it also means every future account-owned table in this
  service is filtered by construction.
- Recipes' account erasure now takes the box with it, in the same transaction as its answer to Identity (PC-53), and
  it is the one place the box's query filter is stepped around — the handler acts as the service and has no account
  of its own, so the filter would answer nothing and the shelf would outlive its owner. Every row it reads is named
  by the account being erased.
- `Data/ProjectedPictures` is the picture read the recipe page and the box now share, rather than a second copy of
  the same query.
- Both the box and the folders are bounded (10,000 saves, 100 folders, a 2,000-character note, a 60-character folder
  name) so no row and no box is unbounded. These are not rate limits: `[OperationLimit]` and `LimitedOperation` still
  do not exist, as every prompt since RP.0.8 has recorded, and the gateway's `account` policy is what bounds the
  routes today. The two ceilings refuse with `.unprocessable` (422) rather than `limits.*.exhausted` (429), because
  a full box is a state the cook changes by removing something and not an allowance that refills — the review raised
  the question and this is the answer. They are checked before the write, so concurrency can carry a box a few rows
  past its ceiling; at 10,000 that is not worth a lock.
- Neither `POST` sends a `Location`. A folder and a save have no address of their own — a save is read as part of the
  box or as the state of a card — and pointing at the collection would name a resource that is not the one just made.
- The keyset's tie-break is held to SQL Server by a guard of its own
  (`RecipeBoxTests.The_boxs_keyset_is_SQL_Server_SQL_and_its_tie_break_is_the_order_bys_own_comparison`): the
  generated SQL is read for `[r].[RecipeId] <` beside `ORDER BY … [r].[RecipeId] DESC`, so the predicate and the
  order are the same comparison and nothing falls back to the client. A same-tick two-page test covers the tie
  itself. Both came out of the review.

**The review.** `@api-contract-checker` read the routes, the codes, the cursor and the frontend decoders
(UTILIZATION). It found no privacy leak, no cross-account read and no diet, allergen or household field, and no
drift between the decoders and the ServiceModels. Three findings were taken: the note's version (PC-225), the
generic concurrency code on a race (PC-219), and the misleading `Location`. Two were answered rather than changed:
the caps' 422, and `difficulty` being narrowed to the three the server has — which is what `recipe.models.ts`
already does for the recipe page, so diverging here would be the oddity. The empty-list guard it asked for is in
the typed client.

**Known gaps:** the pages were never opened in a browser, so there is no Lighthouse run of the recipe page with the
new rail card and nothing ran against a live AppHost; the cursor's grouped read has never been measured on a box near
its ceiling; a recipe moderation hides keeps its remembered title in the boxes of those who saved it until RP.3.2
clears it (PC-218); the box is not in the data export, which is PC-53's open question and not this prompt's to
answer; and there is no "save to a new folder" in one step — a folder is made in the drawer first.
