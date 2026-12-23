# Household Tenancy

PantryCooks has four data zones, and every one of them is owned by exactly one service (`.claude/rules/services.md`);
a zone is enforced by the service that owns the data. Identity authenticates the person; `HouseholdMembership` authorizes what they may
do with a household's private data; published content is public and owned by its author.

## Data zones

| Zone | Key | Examples | Who reads it |
|---|---|---|---|
| **Platform reference** | none | `Ingredient`, `IngredientAlias`, `MeasurementUnit`, `MeasurementConversion`, `Cuisine`, `DietaryTag`, `Allergen`, `CookingTechnique`, `EquipmentType`, `FoodCategory`, `Aisle`, taxonomy terms | everyone |
| **Published content** | `AuthorAccountId` (+ editorial ownership) | published `Recipe`, `RecipeVersion`, `EditorialItem` (nothing of it public until a publisher has published it, RP.4.1 — a contributor's page included, which is why a byline to one that is not published carries no link, RP.4.3 — with an article's own blocks hanging off it, RP.4.4), `Article`, `RecipeReview` (its stars at once, its words once moderation has passed them, RP.3.7), `RecipeMadeIt` (its count at once, its note and photographs once moderation has passed them, RP.3.8), public `Collection`, public `PlanTemplate`, `CommunityProfile` (nothing of it until moderation has passed a reading of the name, the bio and the picture together, RP.3.9) | everyone, once published and not hidden by moderation |
| **Household-owned** | `HouseholdId` | `PantryItem`, `ShoppingList`, `ShoppingListLine`, `Store` and `StoreAisle` (RP.5.4), `MealPlan`, `MealPlanSlot`, `MealPlanMarker` (a meal the household is not cooking, MP-13, RP.5.9), `HouseholdProfile`, `HouseholdMember` preferences, `GroceryConnection`, product choices | members of that household only |
| **Account-owned** | `AccountId` | `RecipeBoxSave`, `RecipeBoxFolder`, `RecipeSubmission`, `ContentReport` and `AccountBlock` (CM-13, RP.3.10), private notes and personal edits, imported recipes, AI-adapted variants, drafts and submissions before publication, preferences, consent, notification settings, saved searches | that account only |

Do not duplicate reference facts per household. Do not make household or account data public for convenience. A
draft or a submission is account-owned until moderation publishes it; publication is a state change audited by
moderation, not a copy into a public table.

## Ownership across services

- **Household** owns households and membership. Services that hold household-owned data of their own (Commerce's
  grocery connections and product choices) keep a **membership projection** from `HouseholdMembershipChanged` and
  authorize against it; they never call Household to ask "is this a member?" on every request.
- **Identity** owns accounts and preferences. A member's diets and allergens may be held only by **Identity** (the
  account's own), **Household** (shared with consent) and, per call, **AI** (never stored). Any other service that
  receives them is a defect. What a *food* is made from and which diets it suits is not a member's data: Catalog
  publishes an ingredient's allergen and diet answers as platform reference data (RP.1.9, PC-155), named field by field
  in its event guard's reviewed exceptions, and Recipes computes a recipe's tags from them.
- Account deletion is a choreographed workflow: Identity publishes `AccountDeletionRequested`, every service that holds
  account or household data erases it and publishes `AccountDataErased`, and Identity completes the deletion when all
  have answered — every service on `AccountDeletionParticipants.All`, which is in code, not configuration. A new
  service that stores account data joins this workflow in the same change: a handler, its own answer, and its name on
  that list (built in RP.1.1 with Media, `rp-1-1-photo-pipeline.md`, PC-92; joined by Recipes in RP.1.2 for its
  projection of an account's photographs, `rp-1-2-recipe-core.md`, PC-101, widened in RP.1.19 to erase that
  account's recipe box with it, `rp-1-19-recipe-box.md`, and again in RP.3.5 to take the account's unpublished
  community drafts and every record of its having sent one, `rp-3-5-recipe-submission.md`, PC-308, and in RP.3.6 to
  take every record of its having asked for one to be read over, `rp-3-6-submission-assist.md`, PC-317; joined by Catalog in RP.3.1, whose admin audit log is
  the first thing Catalog has ever held about anyone, `rp-3-1-admin-audit-log.md`, PC-251, and by Community in
  RP.3.2, whose moderation queue names who submitted each item and who decided about it,
  `rp-3-2-moderation-queue.md`, PC-260, widened in RP.3.7 to clear the author from every rating it wrote while
  keeping the row and the recipe's average, `rp-3-7-ratings-reviews.md`, and again in RP.3.8 to keep every check-in
  without its author, take a note nobody passed, and delete the photographs Media deletes the bytes of,
  `rp-3-8-made-it-check-ins.md`, PC-345, and again in RP.3.9 to **delete** that account's public profile outright and
  clear it from whose recipes its copy of the publications says they are, `rp-3-9-public-profiles.md`, PC-350 — the
  one row Community deletes rather than anonymises, because a profile *is* the person, and every byline of theirs is
  read from it — and again in RP.3.10 to take every report it sent and every block naming it, on either side,
  `rp-3-10-report-block-private-profiles.md`; by the AI service in RP.3.3, the first service all of whose data is one
  account's own and is therefore all deleted, `rp-3-3-ai-gateway.md`, PC-282; and by Editorial in RP.4.1, whose every
  piece of content names the writer who wrote it, `rp-4-1-editorial-workflow.md`, PC-362, widened in RP.4.2 to clear
  the tester from every verdict the test kitchen recorded while keeping what it found, because a verdict deleted with
  its tester would take a badge off a published recipe, `rp-4-2-test-kitchen.md`, and again in RP.4.3 to clear the
  account from every contributor's page that named it as its own byline while keeping the page — the desk wrote,
  passed and published that page and answers for it, which is the opposite of a cook's own profile and is stated with
  its cost in the account-data list, `rp-4-3-bylines-contributors.md`, PC-379; and by Commerce in RP.4.6, whose admin
  audit log names who changed each affiliate link, `rp-4-6-affiliate-links.md`, PC-400; and by Household in RP.5.1, which deletes the account's personal household, its
  place in every shared one and every invitation it made, keeps a shared household for the people still in it, and passes
  one it owned to whoever has been there longest, `rp-5-1-households.md`, PC-411). A service holding **published** content
  of an account's keeps an author key for the erasure to find it by and does **not** implement `IAccountOwned`,
  whose query filter would hide that content from every anonymous read (PC-88). Where the content outlives its
  author, the erasure clears the key and keeps the row — `AccountErasure.Anonymize` — as Recipes does for a recipe's
  author (RP.1.7, `rp-1-7-recipe-provenance.md`, PC-137).

## Resolution

- Household routes: `/api/v1/households/{householdSlug}/...`. Resolve the household server-side, confirm active
  membership, then create an immutable request-scoped `IHouseholdContext`.
- Account routes: `/api/v1/me/...`. The account comes from the authenticated session only.
- Public routes: `/api/v1/recipes/...`, `/api/v1/articles/...`, `/api/v1/profiles/...`. Anonymous where the content is
  public; never return a draft, a hidden item or a private profile.
- Never accept `HouseholdId` or `AccountId` from a body, query string, client-controlled header, AI tool argument,
  or background-job payload without revalidation.
- A household is **entered** (AC-02, RP.5.1, `rp-5-1-households.md`, PC-408). `[HouseholdRoute]` on a controller calls
  `IHouseholdAccessFacade.EnterAsync` with the route's slug before the body is read, and sets the request's
  `IHouseholdContext` once; a consumer or a job enters one the same way. A route that names a household without it fails
  `HouseholdRouteTests`, and a second household in one request is refused. Before one is entered a request sees its own
  memberships and nothing else. A slug is random and never made from the household's name.
- Unknown households and households the caller is not a member of both return 404. A private or blocked profile
  returns 404 to anyone who may not see it.
- Every account has a personal household created with the account — on `Identity.AccountRegistered`, or by the first read
  for an account that has none (PC-413). It is that account's alone: nobody is invited into it and nobody leaves it
  (PC-407). Shared households are created explicitly.

## Persistence

- Every household entity implements `IHouseholdOwned` (`BuildingBlocks.Persistence`) and has a required indexed
  `HouseholdId`, and its context refuses to save a row for a household the request has not entered. `HouseholdDbContext` is
  the reference (RP.5.1). Every account entity has a required indexed `AccountId`. Both get a global EF Core query filter from the request
  context.
- An account-owned entity implements `IAccountOwned` (`BuildingBlocks.Persistence`). Its context takes
  `ICurrentCaller` and filters on the caller's account (no account, no rows), and refuses to save an added or changed
  owned row for any other account. `IdentityDbContext` is the reference (`rp-0-7-preferences.md`, PC-45).
- Include the owner key in alternate keys and unique indexes when uniqueness is owner-relative.
- Set ownership server-side on creation. Reject attempts to change ownership by update mapping.
- Published content is read through repositories that filter on publication state and moderation visibility; a
  public query that can return a draft or hidden row is a defect.
- Every admin and moderator action a service takes is one row of the admin audit log it maps in its own schema
  (`AdminAuditEntries`, RP.3.1, AD-09): append-only at the database, and an account's deletion clears the actor and
  keeps the action (`AccountErasure.Anonymize`). A service that records its first action joins the deletion workflow
  in that same change.
- Every table a service's context maps is on its account-data list (`AccountDataTable`, RP.0.8): what an account's
  deletion does to it and what the data export carries, column by column. `AccountDataCoverage` in the service's guard
  tests fails on a table left off, on account data listed as none, and on a column neither exported nor withheld with
  a reason. Identity's `IdentityAccountData` is the reference (`rp-0-8-data-rights.md`, PC-52).
- An erasure and the requests in flight beside it must see one another. With read-committed snapshot on, which is Azure
  SQL's default, a read does not wait for a transaction that has not committed, so a tombstone is checked, and an account's
  rows are found, with an update that changes nothing (RP.5.1). SQLite cannot show the difference.
- `IgnoreQueryFilters()` is prohibited except in documented migration, erasure, platform-maintenance, moderation
  or **background queue-claim** paths. A queue claim returns identifiers only and the worker resolves and validates
  the household or account through the ordinary path before reading anything else. Every such file is listed in
  `BulkOperationBoundaryTests.Exemptions`.
  An **invitation token** is the one other: its holder is not in the household yet, so the hash of 256 random bits admits
  them to that one row (RP.5.1, PC-409).
- Background jobs resolve and validate their household or account before invoking a facade.

## Authorization

Household roles are `Member` and `Owner`, and a household has exactly one owner (RP.5.1, PC-411). Only the owner invites,
removes members, renames the household or hands it over, and they hand it over before they leave; the last person out
closes it. A member who asks for one of those gets a 403, since they already know the household is there. Members know one
another by a name each chose there, never by an account id or an email address (PC-410), and only the owner is told who has
been invited. An invitation is the owner's to make: one person, once, for a week, with only its token's hash kept
(PC-409). A member's diets and allergens are shared with the household only with that member's consent.

Platform roles are `Moderator`, `Writer`, `Editor`, `TestKitchen`, `Publisher` and `PlatformAdmin` (the last two of
the desk's four arrived with AD-01, RP.4.1). None of them implies household membership, and none may read a
household's private data without a separately audited support policy.

- Route-level access uses membership-aware and role-aware policies.
- Resource-level rules stay in Business because they often need data (author of a review, owner of a list).
- A facade coordinates validation, policy evaluation and caching but never bypasses Business authorization.

## Caching, search and AI

- Cache keys start with the owning service: `<service>:household:{householdId}:`, `<service>:account:{accountId}:`.
  A service never reads another service's cache keys.
- Public content keys carry neither, and must never hold a value computed from private data (a pantry match is
  never cached under a public recipe key).
- The search index holds published content only. Pantry ranking joins the household's pantry at query time, on
  the server, inside the household filter.
- AI retrieval uses only public content and the caller's own household or account data; plugins get the context
  from the caller, never from the model.

## Required tests

Every household feature has a test, in the owning service, with Household A and Household B, and every account feature a test with Account
A and Account B, proving that list, detail, mutation, search ranking, cache, real-time sync, background processing
and AI retrieval cannot cross the boundary. Every public read has a test that a draft, a hidden item and a private
profile are not returned. A single-owner test is not isolation coverage.
