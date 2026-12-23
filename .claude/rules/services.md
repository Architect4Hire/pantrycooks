# Services

PantryCooks is a set of independently deployable services, one per bounded context, composed by one Aspire AppHost
in one repository. A service owns its data, its API, its events and its tests. Services never share a `DbContext`, a
table or a domain assembly.

## Service catalog

| Service | Schema | Owns | Publishes (examples) |
|---|---|---|---|
| **Identity** | `identity` | accounts, ASP.NET Identity, platform roles, preferences (diets, allergens, units), consent, data-rights orchestration | `AccountDeletionRequested` (RP.1.1), `AccountRegistered` (RP.5.1, Household); `AccountPreferencesChanged` with its first subscriber |
| **Catalog** | `catalog` | ingredients, aliases, units, conversions, densities, aisles, taxonomy and its editors' changes, with the landing copy of the hubs its terms have (AD-04, RP.4.5), diets, allergens, nutrition source data | `TaxonomyTermChanged` (RP.1.6), `IngredientChanged` (RP.1.8), `AccountDataErased` (RP.3.1); `IngredientsMerged` with its first subscriber |
| **Recipes** | `recipes` | recipes, versions, ingredient lines and parsing, diet/allergen tags, scaling and conversion, nutrition, the test kitchen's mark as Editorial last said it (RP.4.2), submissions and drafts, recipe box, notes, personal edits, imports, AI variants, PantryPress/CreatorPantry intake | `AccountDataErased` (RP.1.2), `RecipeVersionPublished` (RP.1.13, Search; its optional `authorAccountId` since RP.3.9, which Community keeps so a cook's profile can list their recipes), `RecipeViewsRanked` (RP.1.17, Search), `RecipeHidden` (RP.3.2, Search), `RecipeSubmitted` (RP.3.2, Community), commands on `ai-requests` (RP.3.6); `RecipeSaved` with its first subscriber |
| **Search** | `search` | the search index (Meilisearch, built from Search's own copy of the published recipes, RP.1.13), queries and facets (the rating facet and the Top-rated sort from Community's figures, RP.3.7), saved searches and alerts, recommendations, trending and the home feed (RP.1.17), the category hubs (RP.1.18; their words are Catalog's, PC-389), the cards for a named set of recipes, which an article's embedded cards are read from (ED-02, RP.4.4) | commands on `search-indexing` (RP.1.13); `SavedSearchMatched` with its first subscriber |
| **Community** | `community` | ratings and reviews with each recipe's figures (RP.3.7), "I made it" check-ins with their galleries and a projection of Media's ready review and profile pictures (RP.3.8, RP.3.9), public profiles and the bylines read from them (RP.3.9) with whether each has a public page (RP.3.10), tweaks, Q&A, comments, follows, collections, badges, members' reports of content and cooks and the blocks between them (RP.3.10), the moderation queue and its AI scores (RP.3.4), a projection of Recipes' published recipes with their authors | `ModerationDecided` (RP.3.2, Recipes), `AccountDataErased` (RP.3.2), `RecipeRatingChanged` (RP.3.7, Search), commands on `ai-requests` (RP.3.4, RP.3.8); `ReviewPublished`, `ProfileVisibilityChanged` with their first subscribers |
| **Editorial** | `editorial` | the CMS workflow every kind of editorial content moves through (AD-01, RP.4.1), articles, the test kitchen's verdict on a recipe with its date and notes (ED-01, RP.4.2), the contributors whose names go under a piece's title and the bylines that name them (ED-09, RP.4.3), the blocks each article is built from with the recipes it embeds (ED-02, RP.4.4) and the affiliate links it names (RP.4.6), each by id alone, curated menus, seasonal hubs, hub copy, newsletter content | `AccountDataErased` (RP.4.1), `RecipeTested` (RP.4.2, Recipes); `ArticlePublished`, `MenuPublished` with their first subscribers — RP.4.4 publishes none, because an article's page and the articles' sitemap are both read from Editorial itself |
| **Household** | `household` | households, their members and the invitations into them (AC-02, RP.5.1), household profile, pantry, pantry match, shopping lists, the household's stores and their aisle orders with a copy of Catalog's ingredients, their names and the aisles (SL-04, RP.5.4; SL-07, RP.5.6), the weekly meal plan each day's meals are written into, with the meals the household is not cooking (MP-01, RP.5.8; MP-13, RP.5.9), the one real-time hub a household's pages connect to (SL-06, RP.5.7), calendar feeds | `AccountDataErased` (RP.5.1); `HouseholdMembershipChanged`, `PantryChanged`, `ShoppingListChanged`, `MealPlanChanged` with their first subscribers |
| **Commerce** | `commerce` | affiliate links for equipment and ingredients, with a projection of Catalog's equipment terms and ingredients they are for (GR-09, RP.4.6); the display-ad slots a page carries (MN-01, RP.4.7); grocery partners and connections, product matching, cart hand-off, sponsored placements, premium (Stripe), entitlements, revenue reporting | `AccountDataErased` (RP.4.6); `CartHandedOff`, `OrderDelivered`, `EntitlementChanged` with their first subscribers |
| **AI** | `ai` | the AI gateway, prompt templates, the envelope that fences untrusted text, the guardrails every capability uses, metering and allowance, every AI task (assistant, adaptation, summaries, receipt extraction, plan re-rank, moderation scoring, submission assist, query parsing) | `AccountDataErased` (RP.3.3), `ModerationScored` (RP.3.4, Community), `AiTaskFailed` (RP.3.4, Community and Recipes), `RecipeTagsProposed`, `RecipeLineParsesProposed`, `RecipeNutritionEstimated` (RP.3.6, Recipes); `AiTaskCompleted` with its first subscriber |
| **Media** | `media` | uploads, scanning, metadata stripping, renditions, video transcoding, CDN references | `AccountDataErased` (RP.1.1), `MediaReady` (RP.1.2, Recipes; RP.3.8 and RP.3.9, Community); `MediaRejected` with its first subscriber |
| **Notifications** | `notifications` | the notification center, push, email, newsletter sending, per-type settings | `NotificationDelivered` |

Edge and hosts outside the catalog: `PantryCooks.Gateway` (YARP BFF), `PantryCooks.Web` (signed-in app),
`PantryCooks.Ssr` (public pages), `PantryCooks.MigrationService`.

A new service, or moving a capability between services, needs a decision record. Splitting an existing service is a
decision record too.

## Repository layout

```text
src/
├── AppHost/PantryCooks.AppHost/
├── ServiceDefaults/PantryCooks.ServiceDefaults/
├── BuildingBlocks/
│   ├── PantryCooks.BuildingBlocks/            # results, problems, paging, time, idempotency, admin audit, auth token validation
│   ├── PantryCooks.BuildingBlocks.Kitchen/    # exact amounts, unit sizes, the one rounding table and count words (RP.5.3)
│   ├── PantryCooks.BuildingBlocks.Mail/       # the mail server and one SMTP delivery, for the services that send email (RP.5.1)
│   ├── PantryCooks.BuildingBlocks.Persistence/# schema-aware DbContext base, outbox and inbox tables, query filters
│   └── PantryCooks.BuildingBlocks.Messaging/  # Service Bus publisher, consumer host, outbox dispatcher, envelope
├── Services/<Name>/
│   ├── PantryCooks.<Name>.Api/                # Program.cs, controllers, internal endpoints, event consumers
│   ├── PantryCooks.<Name>.Domain/             # Facade/Business/Data/Managers, <Name>DbContext, migrations
│   ├── PantryCooks.<Name>.Contracts/          # integration events, internal API ServiceModels, typed internal client
│   ├── PantryCooks.<Name>.Worker/             # only where long-running work needs its own host (AI, Media, Search, Notifications, and Editorial's scheduled publishing, RP.4.1)
│   ├── PantryCooks.<Name>.Load/               # only where a budget is load-tested on a schedule (Search, RP.1.14); not *.Tests
│   └── PantryCooks.<Name>.Tests/
├── Gateway/PantryCooks.Gateway/
├── Web/PantryCooks.Web/
├── Ssr/PantryCooks.Ssr/
├── MigrationService/PantryCooks.MigrationService/
└── web/                                       # Angular workspace (unchanged)
tests/
└── PantryCooks.EndToEnd/                      # Aspire DistributedApplicationTestingBuilder journeys across services
```

## Boundaries

- A service references **only** BuildingBlocks and other services' `*.Contracts` assemblies. A reference from one
  service to another's `Api`, `Domain` or `Worker` is a defect (`ServiceBoundaryTests`).
- `*.Contracts` holds integration events, internal API request/response models and a typed client — never entities,
  repositories, validators or business rules.
- Inside a service the request seam is unchanged (`.claude/rules/backend.md`). A service may have internal modules;
  module traffic inside a service is facade to facade.
- The MigrationService is the only host that references every service's `Domain` assembly, and only to run
  migrations.

## Data ownership (schema per service, one database)

- One SQL Server database; **each service owns exactly one schema** named in the catalog. Its `DbContext` sets
  `HasDefaultSchema("<schema>")` and keeps its migration history in `<schema>.__EFMigrationsHistory`.
- No foreign key, join, view, synonym, stored procedure or query crosses a schema. A service that needs another's data
  calls its internal API or keeps a **projection** in its own schema fed by events.
- In deployment each service connects with its own database user granted rights on its own schema only. Locally the
  rule is enforced by `SchemaOwnershipTests`: every entity of a service maps to that service's schema, and no SQL
  text names another schema.
- Identifiers that cross services are opaque ids (`RecipeId`, `IngredientId`, `HouseholdId`, `AccountId`), never
  navigation properties.

## Communication

- **Events first.** State changes other services care about are published as integration events through the
  service's outbox to Azure Service Bus (`.claude/rules/messaging.md`). Consumers keep the projections they need.
- **Synchronous calls only for reads a request cannot wait on**, through the owner's internal API
  (`/internal/v1/...`) with service discovery, a typed client from its `*.Contracts`, a timeout, and a resilience
  policy. Examples: Search asking Household for a household's pantry ingredient set while ranking; the AI service
  reading a recipe for the kitchen assistant; Recipes reading every taxonomy term (RP.1.6, the first such call) and
  every canonical ingredient, a page at a time (RP.1.8), from Catalog when it starts, to backfill the projections
  their events keep; Search reading the same from Catalog, and Recipes' published recipes while its copy is empty
  (RP.1.13, PC-179); Household reading a recipe's lines as the cook's page showed them, when a cook adds them to a shopping list
(SL-01, RP.5.2, PC-414), the same read for the title and slug of a recipe planned into a meal (MP-01, RP.5.8, PC-458),
and that read once per planned recipe — four at a time, a fan-out of the one hop and never a chain — when a week's plan
is built into a list (MP-02, RP.5.10, PC-471); Household reading Catalog's aisles and ingredients when it starts, for the aisle a shopping list
  puts each line in (SL-04, RP.5.4, PC-430); Commerce reading Catalog's equipment and ingredients when it starts, for what
  an affiliate link is for (RP.4.6); Community reading Recipes' published recipes when it starts, to fill the copy a rating is
  allowed against (RP.3.7, PC-327); Editorial reading which recipe a slug names, for the test kitchen's desk, when a
  member of it looks one up or records a verdict (RP.4.2, PC-370); the AI service reading the queued item it was asked to score from Community (RP.3.4) and the member's own draft it
  was asked to read over from Recipes (RP.3.6) — each made by its Worker, after a hold is taken and before a model is
  asked anything, and the only hop that run makes. Each is an
  edge in the AppHost's `internalCalls`, which is what lets the gateway mint the caller a token for the callee; where
  the caller is a Worker, that host is given the callee's reference too, because discovery has to reach the host that
  actually calls.
- **No synchronous chains.** A request may make at most one synchronous hop to another service; a call that needs a
  second hop is redesigned as a projection or an event.
- **Commands** that must be done by another service exactly once (an AI task, a media rendition, an email) go on
  that service's queue, not through HTTP.
- Multi-service workflows (account deletion, submission → moderation → publication, purchase → entitlement) are
  choreographed by events; each step is idempotent and every service reports its outcome by event. A workflow that
  needs a coordinator gets a decision record and a saga owned by one service.

## Consistency

- Across services the system is eventually consistent. A UI that depends on another service's result shows a pending
  state (a submission "In review", a purchase "Confirming…") rather than assuming completion.
- Projections record the source event's version or timestamp and ignore anything older.
- A service never edits another service's projection of its own data; it publishes and the consumer updates.

## Operation

- Every service has health checks, OpenTelemetry through ServiceDefaults, and its own OpenAPI snapshot.
- A service starts with its dependencies unavailable and reports degraded rather than crashing; a consumer that
  cannot reach Service Bus retries with backoff.
- Each service is deployable on its own; a change that requires two services to deploy in lockstep is a contract
  defect (`.claude/rules/messaging.md`, Versioning).
