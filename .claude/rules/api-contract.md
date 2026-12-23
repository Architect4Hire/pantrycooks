# API Contract

All product routes are versioned from the first endpoint: `/api/v1/...`.

## Ownership

Every route belongs to exactly one service, and its URL prefix says which (`.claude/rules/gateway.md` has the route
table). A route never straddles two services. Internal service-to-service routes are `/internal/v1/...`, exist only
where `.claude/rules/services.md` allows a synchronous read, and are versioned and snapshotted like public ones.

## Resource conventions

- Public content: `/api/v1/recipes/...`, `/api/v1/articles/{slug}` (RP.4.4, an article and the blocks it is built
  from, each embedded recipe by its id alone), `/api/v1/profiles/...` (RP.3.9, a cook's profile
  and one page of each of its sections), `/api/v1/contributors/{slug}` (RP.4.3, a contributor's page on the editorial
  desk, which a byline links to only while the desk has published it), `/api/v1/search/...` (RP.4.4's
  `…/recipes/cards?ids=` among them, which a page that already knows its recipes reads its cards from),
  `/api/v1/ads/slots` (RP.4.7, a page's ad slots), `/api/v1/affiliates/...` (RP.4.6, the affiliate links for what a recipe uses, or by id for an article).
- Household data: `/api/v1/households` (the caller's own, RP.5.1) and `/api/v1/households/{householdSlug}/...` (its people
  and invitations, pantry, lists, `meal-plans/{weekStart}` — one week of the plan, named by the Monday it starts on,
  MP-01, RP.5.8 — grocery). A member is named by a member id, never an account id.
- Account data: `/api/v1/me/...` (recipe box, notes, preferences, notifications, submissions, saved searches,
  reports and blocks).
- Moderation, CMS and admin: `/api/v1/admin/...`, role-gated; machine operations: `/api/v1/ops/...`.
- Use nouns for resources and explicit action resources only when CRUD semantics are insufficient.
- `POST` creates, `PUT` replaces when genuinely supported, `PATCH` applies an explicit partial-update document, and
  `DELETE` follows documented retention behavior.
- Long-running operations (an upload's rendering, receipt scan, AI adaptation, plan generation, import) return
  `202 Accepted` with an operation resource.
- Retryable commands — send to cart, build list from plan, submit, purchase — accept an idempotency key.

## Shapes

- Input uses ViewModels; output uses ServiceModels.
- Quantities travel as structured values (amount, unit id, display text), never as a pre-formatted string the client
  must parse. Scaling and unit conversion are the server's; the client renders.
- Use ISO 8601 UTC timestamps, plus the household's time zone where a plan or reminder depends on local days.
- Paginated collections use a stable cursor for large or changing datasets (search, reviews, feeds).
- Errors use `ProblemDetails` plus a stable machine-readable error code and correlation id.
- A write that succeeded but cost the caller something says so in `warnings` on its own answer — `{ path, message }`,
  the path being the request field it is about, as a field error's is, and empty on a read. A warning is a fact
  about one write and never about the record, so the next read answers none. There are three today: a step reference
  dropped because the line it named is going (`.claude/rules/recipes.md`, PC-118), and a meal's eating-out or skip mark
  cleared because a recipe was planned into it (`.claude/rules/pantry.md`, MP-13, RP.5.9, PC-467), and a recipe a
  week's list could not be built from, left out so the rest of the week still reaches the list (MP-02, RP.5.10,
  PC-476).
- Every problem also carries `retry` — `none`, `reread`, `same` or `later` — set centrally by
  `ProblemResults.RetryFor`, never by a controller. A new `.conflict` code goes into `ProblemResults.RereadCodes` or
  `SameRequestCodes`, or onto `ProblemCatalogTests.ReviewedStateConflicts`, and that test fails until it does.
- Problem bodies never carry exception text, provider bodies, connection strings, storage paths, SQL, or anything
  that tells an inaccessible record from a missing one. `ProblemFamilyWireTests` asserts this per family.
- Concurrency-sensitive updates use row versions/ETags or an equivalent explicit check.
- Public responses never carry another account's private data, a household id, or a diet/allergen preference.

## Compatibility

Adding optional fields is usually compatible. Renaming/removing fields, changing meaning, changing nullability,
narrowing accepted values, or changing ordering/pagination semantics is breaking. Add a new API version or migration
path rather than quietly changing a shipped contract — the mobile apps (v1) cannot be updated in step with the API.

Each service's reviewed document at `src/Services/<Name>/PantryCooks.<Name>.Tests/Api/Snapshots/openapi-v1.json` is
part of the contract, beside its `events-v1.json` (`.claude/rules/messaging.md`):
`OpenApiContractTests` fails on any shape change until the snapshot is regenerated with `UPDATE_OPENAPI_SNAPSHOT=1`,
and that diff is what tells a reviewer whether the change was additive. Regenerate it in the same change that alters
the shape, and read the diff before committing it.

The shared recipe and ingredient schema consumed by PantryPress and CreatorPantry (PF-04) is versioned separately;
a breaking change there is a new major version, published beside the old one. It is JSON Schema in
`src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/schemas/v<major>/`, packed as `PantryCooks.Schema`.
`FamilySchemaVersionTests` refuses a change to a released version (`FamilySchema/Released/<version>/`), a break
inside a major, and an addition that does not move the minor; freeze a release with `RELEASE_FAMILY_SCHEMA=1`
(`docs/architecture-decisions/rp-0-10-shared-schema.md`).

## Examples

```text
GET  /api/v1/recipes/{slug}
GET  /api/v1/search/recipes?q=chicken&exclude=mushrooms&diet=gluten-free
GET  /api/v1/households/{householdSlug}/pantry/matches?recipe={recipeId}
POST /api/v1/households/{householdSlug}/shopping-lists/{listId}/recipes
POST /api/v1/households/{householdSlug}/meal-plans/{weekStart}/shopping-list
POST /api/v1/households/{householdSlug}/grocery/carts
POST /api/v1/me/recipe-box/saves
POST /api/v1/me/submissions
GET  /api/v1/me/operations/{operationId}
```
