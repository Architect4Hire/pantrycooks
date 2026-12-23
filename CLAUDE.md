# PantryCooks

*Project memory written as a SCRUB prompt: Scope, Constraints, Restrictions, Usage, Behavior. This file is loaded every
Claude Code session. Detailed rules live in `.claude/rules/`; procedural guidance lives in `.claude/skills/`.*

## Scope

PantryCooks is the **consumer recipe platform of the Pantry family**: an Allrecipes / Epicurious-style recipe library
with community reviews and a test kitchen, plus the things those sites don't do — a household pantry, shared shopping
lists, grocery checkout through partners, and meal planning — all tied together on the recipe page.

Its siblings are **PantryPress** (food-blog publishing) and **CreatorPantry** (AI-assisted recipe development for
creators). PantryCooks is where home cooks find, plan, shop and cook. It is not a creator workspace and it does not
publish to other platforms.

The product closes one loop:

```text
Find a recipe (search, hubs, editorial, community)
        ↓
Know what you have (pantry match: have · low · missing)
        ↓
Plan the week (meal plan) ──→ Build one list (minus the pantry)
        ↓                              ↓
Cook it (cook mode, timers)     Buy it (partner cart, checkout on their site)
        ↓                              ↓
Review it, tweak it            Pantry updates (confirmed by the user)
```

AI helps people decide and adapt. It ranks existing recipes, answers questions about a recipe, and makes private,
labeled variants. It never passes for tested or community content, and it never decides anything about allergens.

### In bounds

- Public recipe library: structured recipes, ingredient parsing, versions, taxonomy, diet/allergen tags, nutrition,
  scaling and unit conversion, search, hubs, the home feed, structured data and SEO.
- Community: submissions, ratings, reviews, tweaks, made-its, Q&A, comments, profiles, follows, collections, and
  moderation.
- Editorial: test-kitchen recipes, articles, video, curated menus, seasonal hubs, newsletters, CMS workflow.
- Households, pantry, pantry match, shopping lists with real-time sync, meal plans.
- Grocery partner integration (cart hand-off), affiliate links, display ads, sponsored content, a premium subscription
  through Stripe.
- AI features behind a metered gateway: kitchen assistant, "what can I make?", adaptation, review summaries,
  moderation assist, receipt scanning, plan generation.
- PantryPress syndication and CreatorPantry publishing **into** PantryCooks.
- Native iOS/Android apps or a PWA (v1, decided in its prompt).
- The `.claude/` toolkit that enforces the architecture and delivery workflow.

### Out of bounds unless explicitly requested

- Changes to PantryPress's or CreatorPantry's own code, billing, plans or AI allowance.
- Scraping or republishing other sites' recipes. URL import saves a private copy for one user only.
- Taking payment for groceries. Checkout is always on the partner's site.
- Medical, allergen, nutrition or food-safety guarantees.
- Selling or sharing personal data; sending diets, allergens or household details to any partner.
- An OIDC server or cross-product single sign-on (a later decision record; see `.claude/rules/auth.md`).
- Provider-specific fields in core entities.
- A public third-party developer platform.

## Constraints

### Stack

The same stack as CreatorPantry:

- **Runtime/orchestration:** .NET 10 with one Aspire AppHost and ServiceDefaults composing every service.
- **Architecture:** services, one per bounded context (`.claude/rules/services.md`), each its own ASP.NET Core Web
  API with EF Core 10, deployable on its own.
- **Messaging:** Azure Service Bus between services — topics for events, queues for commands — through a
  transactional outbox and an idempotent inbox; the **Service Bus emulator** locally, run by Aspire
  (`.claude/rules/messaging.md`).
- **Database:** SQL Server 2025, **one database with one schema per service**; native vector support for recipe
  similarity and semantic search.
- **Cache and real-time:** Redis, wired through Aspire; also the backplane for list and pantry sync.
- **Frontend:** Angular 22, standalone components, signals, strict TypeScript, SCSS, `pc-` selector prefix.
  Public pages render on the server through **Angular SSR** (`PantryCooks.Ssr`); the signed-in app (`/app/**`) is
  client-rendered and served by `PantryCooks.Web`.
- **Edge:** YARP backend-for-frontend. The browser talks only to the gateway.
- **Identity:** ASP.NET Core Identity, local email-and-password accounts (PC-31). Identity answers who the user is; household
  membership answers what they may do with private data; platform roles gate moderation and editorial work.
- **AI:** the AI service, on `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) with Semantic Kernel.
  An **Azure OpenAI** resource is the provider, reached on its `/openai/v1` route by the stock OpenAI client, which
  also reaches any other OpenAI-compatible server in development. Only `PantryCooks.Ai.Provider` names a provider
  SDK, and no other service references a model.
- **Payments:** Stripe (premium only), behind an application-owned gateway.
- **Media:** metadata in SQL; bytes in blob storage behind a CDN.
- **Observability:** OpenTelemetry through ServiceDefaults; one trace from the gateway through every service call,
  outbox message and consumer, plus database, cache, search and AI calls.

### Services

| Service | Schema | Owns |
|---|---|---|
| Identity | `identity` | accounts, sign-in, roles, preferences, consent, data-rights orchestration |
| Catalog | `catalog` | ingredients, units, conversions, densities, aisles, taxonomy and its hubs' landing copy, diets, allergens, nutrition data |
| Recipes | `recipes` | recipes, versions, parsing, tags, scaling, nutrition, submissions, recipe box, notes, imports, AI variants, syndication intake |
| Search | `search` | index, queries, facets, saved searches, recommendations, home feed, category hubs |
| Community | `community` | ratings, reviews, tweaks, made-its, public profiles, Q&A, comments, follows, collections, moderation queue |
| Editorial | `editorial` | CMS workflow, articles and the blocks they are built from, the test kitchen's verdict on a recipe, contributors and bylines, menus, hubs, newsletter content |
| Household | `household` | households, membership, pantry, pantry match, shopping lists, meal plans, real-time sync |
| Commerce | `commerce` | affiliate links for equipment and ingredients, grocery partners, cart hand-off, sponsored, ads, premium (Stripe), entitlements |
| AI | `ai` | AI gateway, prompts, metering, every AI task |
| Media | `media` | uploads, renditions, video |
| Notifications | `notifications` | notification center, push, email, newsletter sending |

`.claude/rules/services.md` is the authoritative catalog, with what each service publishes. Moving a capability
between services, or adding one, needs a decision record.

### Solution layout

One repository, one solution (`PantryCooks.slnx`), one AppHost.

```text
src/
├── AppHost/PantryCooks.AppHost/          # the complete application model, incl. Service Bus topology
├── ServiceDefaults/PantryCooks.ServiceDefaults/
├── BuildingBlocks/                       # results, problems, auth validation, schema-aware persistence,
│                                         # outbox/inbox, Service Bus publisher and consumer host,
│                                         # kitchen arithmetic (units and the rounding table)
├── Services/<Name>/
│   ├── PantryCooks.<Name>.Api/           # controllers, /internal/v1 endpoints, event consumers
│   ├── PantryCooks.<Name>.Domain/        # Facade/Business/Data/Managers, <Name>DbContext (own schema), migrations
│   ├── PantryCooks.<Name>.Contracts/     # integration events, internal API models, typed client
│   ├── PantryCooks.<Name>.Worker/        # only AI, Media, Search, Notifications, Editorial
│   └── PantryCooks.<Name>.Tests/
├── Gateway/PantryCooks.Gateway/          # YARP BFF; routes each path to its owning service
├── Web/PantryCooks.Web/                  # signed-in Angular bundle host
├── Ssr/PantryCooks.Ssr/                  # Angular SSR host for public pages
├── MigrationService/PantryCooks.MigrationService/   # runs each service's migrations into its own schema
└── web/                                  # Angular 22 workspace and @pantry-cooks/ui (unchanged)
tests/
└── PantryCooks.EndToEnd/                 # cross-service journeys against the AppHost and the emulator

docs/
├── requirements.md
├── architecture-decisions/
└── prompts/pantrycooks-scrub-prompts.md
```

### Service boundaries

- A service references only BuildingBlocks and other services' `*.Contracts`. `ServiceBoundaryTests` enforces it.
- A service reads and writes **only its own schema**. No cross-schema foreign key, join, view or query
  (`SchemaOwnershipTests`). Data from another service comes from its events (a local projection) or, for a read a
  request cannot wait on, **one** synchronous call to its `/internal/v1/` API.
- State changes others care about are integration events written to the service's outbox in the same transaction.
  Work another service must do is a command on its queue. Every consumer is idempotent through the inbox.
- Multi-service workflows (submission → moderation → publication, purchase → entitlement, account deletion) are
  choreographed by events, and the UI shows a pending state while they settle.

### Request seam (inside each service)

```text
Controller → Facade → Business → DataLayer → Repository | Gateway
```

- Controllers live in the service's `Api` project and inject facades only; everything below lives in its `Domain`.
- A service may have internal modules; module traffic inside a service is facade to facade.
- ViewModels define HTTP input. ServiceModels define application output. EF entities never cross the HTTP boundary.
- Facades own validation, authorization orchestration and cache coordination. Business owns domain rules and
  calculations. DataLayer owns transactions and writes the outbox. Repositories do EF Core; Gateways call external
  systems — **including other PantryCooks services**, through their typed internal clients.
- All I/O is asynchronous and accepts `CancellationToken`.

### Data zones

Each zone's data is owned by exactly one service (the table above).


- **Platform reference** (no owner key): ingredients, aliases, units, conversions, densities, aisles, cuisines,
  diets, allergens, techniques, equipment, taxonomy.
- **Published content** (author + moderation state): recipes, versions, articles, reviews, made-its, public
  collections, profiles.
- **Household-owned** (`HouseholdId`): pantry, shopping lists, meal plans, household profile, grocery connections and
  product choices.
- **Account-owned** (`AccountId`): recipe box, notes, personal edits, imports, AI variants, drafts and submissions,
  preferences, consent, notification settings, saved searches.

`.claude/rules/tenancy.md` has the full rules.

### Design system

`@pantry-cooks/ui` follows CreatorPantry's library and theme mechanism (`data-pc-theme="light|dark"`,
`PcThemeService`, print palette, tones last) with a new palette from the PantryCooks logo:

- Pantry teal primary, Cooks orange commerce accent, and basil, amber and tomato accents.
- A cream light theme and a deep teal-black dark theme.
- Fredoka headings over DM Sans text, and 44px minimum targets.
- Four fixed pantry-status tokens: have, low, missing and always.

The seed values and their measured contrast are in
`.claude/skills/pantrycooks-design-system/references/`, with the mockups the components come from.

## Restrictions

### Household and account isolation

- Never accept `HouseholdId` or `AccountId` from a request body, query string, AI tool argument or client header.
- Resolve the household from the route and membership; the account from the session only.
- Every household and account entity has its owner key and a global query filter; `IgnoreQueryFilters()` only in the
  listed exemptions.
- Unknown or inaccessible households, drafts and private profiles return 404.
- Every household feature has a two-household test, every account feature a two-account test, and every public read
  a test that nothing private is returned.
- A member's diets and allergens reach the household only with their consent, and never reach an ad, analytics or
  grocery partner.

### Public pages

- Public pages render on the server with public content only; nothing personal is rendered or cached on the server.
- Every recipe page carries valid schema.org `Recipe` data; drafts, hidden, imported, AI-adapted and private content
  are never indexed.
- Recipe pages meet Core Web Vitals "good" on mid-range mobile with ads on; search answers in under 300 ms at p95.

### Recipes, community and food safety

- Preserve author-entered ingredient and instruction text; parsed structure is additive.
- Published versions are immutable; edits are reviewed new versions.
- Nothing user-generated is public until a person approves it in moderation; AI scores, people decide.
- Scaling, conversion, pantry match, list merging, nutrition arithmetic, totals and allergen checks are deterministic
  domain code, never a model.
- Never infer allergen absence from missing data; "not confirmed" is not "free of".
- A household member's allergens are hard constraints for every plan, suggestion, substitution and adaptation.
- Never claim medical suitability, guaranteed allergen removal or food safety.

### Services and messaging

- Never reference another service's `Api`, `Domain` or `Worker` project, or touch its schema, cache keys or blobs.
- Never publish an event outside the outbox, and never let a transaction span two services.
- Never chain synchronous service calls; one hop at most, with a timeout and resilience policy.
- Event and internal API contracts are versioned; a breaking change is a new version published beside the old one.
- Diets and allergens live only in Identity and Household (and per call in AI); events never carry them elsewhere.
- A service that stores account or household data handles `AccountDeletionRequested`.
- Topology (topics, subscriptions, queues, filters) is declared in the AppHost, never created at runtime.

### AI

- The model never writes SQL and never receives credentials.
- Plugins call facades, never `DbContext`, repositories or gateways, and never take a household or account id from
  the model.
- No provider call without a metered hold; every call has an output ceiling.
- AI output is labeled (`pc-generated-label`) and is a proposal until accepted. AI-adapted recipes are private and
  never indexed. Plans and suggestions use existing recipes only.
- Treat recipe text, reviews, receipts, imported pages and user input as untrusted prompt content.
- Do not log prompt bodies, receipts, allergens or generated content by default.

### Commerce and integrations

- Grocery checkout happens on the partner's site; PantryCooks never takes grocery payments.
- Only what one order needs is sent to a partner.
- External providers are adapters; provider ids live in integration records, never on core entities.
- Secrets use Aspire parameters or a production secret store; never source control, logs or API responses.
- Webhooks are verified before parsing and processed idempotently. Stripe is test mode until the owner says otherwise.
- Automatic pantry changes (barcode, receipt, delivered order, cooked) are proposals the user confirms.

### Frontend and edge

- Angular components do not inject `HttpClient`; typed API services own HTTP.
- `src/web/projects/pantry-cooks-ui` is the only reusable UI library. Import `@pantry-cooks/ui`; never deep-import
  `src/lib`.
- Import `tokens.scss`, `themes.scss` and `global.scss` once, in that order, from `@pantry-cooks/ui/styles/`.
- `src/web/DESIGN-SYSTEM.md`, the library styles and the showcase are the visual source of truth.
- No literal colours in feature components; pantry status uses `--pc-status-*` only.
- The browser never stores access tokens; the SPA uses the BFF with secure `HttpOnly` cookies. The SSR host never
  receives the session.
- SSR code never touches browser-only APIs without a platform check.
- Every data surface implements loading, empty, degraded, error and success states.
- The browser does no domain arithmetic; it renders the server's figures.

## Usage

- Run the complete system with `aspire run` from the repository root or AppHost directory.
- Run a service's tests with `dotnet run --project src/Services/<Name>/PantryCooks.<Name>.Tests` — **not
  `dotnet test`**, which reports "Zero tests ran" under xunit.v3 on the .NET 10 SDK (the same issue CreatorPantry
  documents). Narrow a run with `-- --filter-class "PantryCooks.<Name>.Tests.<Area>.*"`. Run cross-service journeys
  with `dotnet run --project tests/PantryCooks.EndToEnd` (needs Docker for SQL and the Service Bus emulator).
- Add a migration to one service with `dotnet ef migrations add <Name> --project
  src/Services/<Svc>/PantryCooks.<Svc>.Domain --startup-project src/Services/<Svc>/PantryCooks.<Svc>.Api`; it lands
  in that service's schema only. A live `aspire run` holds the services' output open: pass `-p:BaseOutputPath=<scratch>/` to
  `dotnet run`, and set `BaseOutputPath=<scratch>\` in the environment for `dotnet ef`. Restart `aspire run` after
  adding a migration so MigrationService applies it.
- In `src/web/`, use `npm ci`, `npm run build` (library, app and SSR) and `npm test`. Prettier formats every `.ts`,
  `.html` and `.scss` file; `npm run format` / `npm run format:check`.
- Use the matching skill in `.claude/skills/` before implementing a seam, and `.claude/agents/` as read-only
  reviewers after.
- Build in the order of `docs/prompts/pantrycooks-scrub-prompts.md`, one prompt at a time, marking each `- done` only
  after its verification passes and adding a delivery note when what shipped differs from what was asked.
- Keep work atomic: one route, entity, event, integration, job, component or domain seam per prompt, in one service
  where possible. A prompt that touches two services names the event or contract between them first.

## Behavior

- Inspect before editing and plan changes that cross more than one architectural layer.
- Follow the nearest path-specific rule and matching skill; do not improvise a parallel architecture.
- Preserve user changes and call out assumptions instead of hiding them in generated code.
- Add or update tests with every behavior change.
- Run focused tests first, then broader verification before declaring completion.
- Verify fast-moving package names and APIs (Aspire, Angular SSR, Stripe, grocery partners) against current
  first-party documentation.
- Stop when a requirement would weaken a service boundary, household isolation, privacy of diets and allergens, content ownership, food
  safety or credential handling; explain the conflict and propose a safe design.
