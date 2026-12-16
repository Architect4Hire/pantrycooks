<p align="center">
  <img src="docs/images/PCLogo.png" alt="PantryCooks logo" >
</p>

<h1 align="center">PantryCooks</h1>

<p align="center">
  Find a recipe, know what's in your pantry, plan the week, shop once, and cook.
</p>

---

PantryCooks is the consumer recipe platform of the **Pantry family**. It's a community recipe library in the spirit
of Allrecipes and Epicurious, with reviews, tweaks and a test kitchen. On top of that it does what those sites don't:
a shared household pantry, shopping lists that sync in real time, grocery checkout through partners, and meal
planning, all tied together on the recipe page.

| Product           | What it is                                             |
| ----------------- | ------------------------------------------------------ |
| **PantryPress**   | Food-blog publishing for creators                      |
| **CreatorPantry** | AI-assisted recipe development for creators            |
| **PantryCooks**   | Where home cooks find, plan, shop and cook (this repo) |

> **Status:** pre-MVP. The requirements, the design system and the build plan are in place, and implementation
> follows the SCRUB prompts in [`docs/prompts/`](docs/prompts/pantrycooks-scrub-prompts.md), starting at RP.0.1.

## Features

- **Recipe library.** Structured recipes with parsed ingredients, versions, diet and allergen tags, nutrition,
  servings scaling and US/metric conversion, server-rendered pages with schema.org data, search with include and
  exclude ingredients and facets, category hubs, and a recipe box.
- **Community.** Submissions, ratings and reviews, structured tweaks, "I made it" photos, Q&A, profiles, follows and
  collections. Nothing goes public until a person approves it in moderation.
- **Editorial.** Test-kitchen-tested recipes, articles with live recipe cards, video, curated menus, seasonal hubs
  and newsletters.
- **Pantry.** A household pantry by location, filled by typing, barcode or receipt scan. Each recipe shows
  "You have 9 of 12", and search can rank by what you already have.
- **Shopping lists.** Built from recipes or the week's plan minus what's in the pantry, merged across recipes,
  grouped by aisle, and synced to every household member in real time.
- **Meal planning.** A weekly plan, generated plans that treat every member's allergens as hard limits, meal swaps,
  leftovers and calendar export.
- **Grocery checkout.** Send a list to a partner's cart with products matched and remembered. Checkout always
  happens on the partner's site.
- **AI, carefully.** A kitchen assistant on every recipe, "What can I make?", private labeled adaptations, review
  summaries and receipt scanning. AI output is always labeled, metered and checked for allergens, and it never passes
  for tested content.
- **Premium.** Ad-free pages, premium collections, advanced planning and a higher AI allowance, through Stripe.

## Architecture

PantryCooks is a set of **services, one per domain**, composed by a single .NET Aspire AppHost in one repository.
Each service owns its own API, its own schema in a shared SQL Server database, its own events and its own tests.
Services talk through **Azure Service Bus** (the emulator locally) using a transactional outbox and an idempotent
inbox. A YARP gateway is the browser's only door.

```mermaid
flowchart LR
  Browser((Browser)) --> Gateway[YARP Gateway<br/>BFF and session]
  Gateway --> SSR[Angular SSR<br/>public pages]
  Gateway --> Web[Web host<br/>signed-in app]
  Gateway --> Services
  SSR --> Services

  subgraph Services[Services]
    direction TB
    Identity & Catalog & Recipes & Search
    Community & Editorial & Household & Commerce
    AI & Media & Notifications
  end

  Services <--> Bus[[Azure Service Bus<br/>topics and queues]]
  Services --> SQL[(SQL Server<br/>one schema per service)]
  Services --> Redis[(Redis)]
  Media --> Blob[(Blob storage + CDN)]
  AI --> Models[Azure OpenAI]
  Commerce --> Partners[Grocery partners and Stripe]
```

| Service           | Owns                                                                                      |
| ----------------- | ----------------------------------------------------------------------------------------- |
| **Identity**      | Accounts, sign-in, roles, preferences, consent, data rights                               |
| **Catalog**       | Ingredients, units, conversions, aisles, taxonomy, diets, allergens, nutrition data       |
| **Recipes**       | Recipes, versions, parsing, scaling, submissions, recipe box, notes, imports, AI variants |
| **Search**        | Search index, facets, saved searches, recommendations, home feed                          |
| **Community**     | Ratings, reviews, tweaks, made-its, Q&A, profiles, collections, moderation                |
| **Editorial**     | CMS workflow, articles, test kitchen, menus, hubs, newsletter content                     |
| **Household**     | Households, pantry, pantry match, shopping lists, meal plans, real-time sync              |
| **Commerce**      | Grocery partners, cart hand-off, affiliates, ads, premium, entitlements                   |
| **AI**            | AI gateway, prompts, metering, every AI task                                              |
| **Media**         | Uploads, renditions, video                                                                |
| **Notifications** | Notification center, push, email, newsletter sending                                      |

The full rules are in [`.claude/rules/services.md`](.claude/rules/services.md) and
[`.claude/rules/messaging.md`](.claude/rules/messaging.md).

### Tech stack

| Area                      | Choice                                                                     |
| ------------------------- | -------------------------------------------------------------------------- |
| Runtime and orchestration | .NET 10, .NET Aspire                                                       |
| Services                  | ASP.NET Core Web API, EF Core 10                                           |
| Data                      | SQL Server 2025 (one database, a schema per service, vector search), Redis |
| Messaging                 | Azure Service Bus (emulator locally), outbox and inbox                     |
| Edge                      | YARP backend-for-frontend with `HttpOnly` session cookies                  |
| Frontend                  | Angular 22 (standalone components, signals, SSR for public pages), SCSS    |
| Design system             | `@pantry-cooks/ui` with light and dark themes from the PantryCooks logo    |
| Identity                  | ASP.NET Core Identity, local email-and-password accounts (PC-31)           |
| AI                        | Microsoft.Extensions.AI and Semantic Kernel on Azure OpenAI                |
| Payments                  | Stripe (premium only)                                                      |
| Observability             | OpenTelemetry through Aspire ServiceDefaults                               |

## Repository layout

```text
src/
├── AppHost/                 # the Aspire application model, including Service Bus topology
├── ServiceDefaults/         # telemetry, health, resilience, service discovery, edge hardening
├── BuildingBlocks/          # shared plumbing: auth validation, persistence base, outbox/inbox, messaging
├── Services/<Name>/         # Api, Domain, Contracts, Tests (and Worker where needed) per service
├── Gateway/                 # YARP BFF — the browser's only door
├── WebHost/                 # host for the signed-in Angular bundle, served under /app/
├── MigrationService/        # applies each service's migrations to its own schema
└── web/                     # Angular workspace, the @pantry-cooks/ui library, and the SSR host
tests/
├── PantryCooks.Platform.Tests/  # application-model and repository-shape guards
└── PantryCooks.EndToEnd/        # cross-service journeys against the AppHost
docs/
├── requirements/            # product requirements (RC-, SR-, PN-, SL-, MP-, GR-, NF- …)
├── architecture-decisions/  # decision records
└── prompts/                 # the SCRUB build plan
.github/workflows/           # CI: build, every service's tests, contract snapshots, the web workspace
.claude/                     # Claude Code toolkit: rules, skills, agents, hooks
CLAUDE.md                    # project memory for Claude Code
```

`PantryCooks.Ssr`, the server-rendering host for public pages, is the Angular workspace's own Node server
(`src/web/dist/pantry-cooks/server/`) rather than a .NET project; `docs/architecture-decisions/rp-0-2-solution-skeleton.md`
records why, along with the `src/WebHost` name.

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- The [Aspire CLI](https://learn.microsoft.com/dotnet/aspire/)
- [Node.js](https://nodejs.org/) LTS and npm
- [Docker](https://www.docker.com/) (SQL Server, Redis and the Service Bus emulator run in containers)
- Optional: an Azure OpenAI endpoint and key for AI features

### Run everything

```bash
aspire run
```

This starts every service, the gateway, the SSR and web hosts, SQL Server, Redis, blob storage and the Service
Bus emulator, then opens the Aspire dashboard. It installs the Angular workspace's packages and builds both
bundles first, so a clean clone needs nothing done by hand. On first run, local secrets (database and Redis
passwords, and later the signing keys and service credentials) are generated with no prompt and kept on this
machine, so a persistent database volume keeps working across runs. Override one with
`dotnet user-secrets set "Parameters:<name>" "<value>" --project src/AppHost/PantryCooks.AppHost`.

Every host answers two probes: `/alive` (liveness) and `/health` (readiness). Only the gateway's are reachable
from outside, and the gateway reports unready while a host it fronts cannot answer — that pair is what an uptime
monitor polls for NF-04's 99.9%.

No AI account? Turn the AI provider off once:

```bash
dotnet user-secrets set "Models:AzureOpenAi" "false" --project src/AppHost/PantryCooks.AppHost
```

Grocery partners, Stripe, email and nutrition data are each behind an off-by-default switch. See
[`.claude/rules/aspire.md`](.claude/rules/aspire.md) for the full first-run table.

### Tests

```bash
# The platform guards: the Aspire application model and the repository's own shape
dotnet run --project tests/PantryCooks.Platform.Tests

# The building blocks: outbox, dispatcher, consumer host, idempotency, tokens
dotnet run --project src/BuildingBlocks/PantryCooks.BuildingBlocks.Tests

# One service (use dotnet run, not dotnet test, with xunit.v3 on .NET 10)
dotnet run --project src/Services/Recipes/PantryCooks.Recipes.Tests

# Cross-service journeys (needs Docker)
dotnet run --project tests/PantryCooks.EndToEnd

# Frontend
cd src/web
npm ci
npm run build
npm test
```

### Migrations

Each service migrates its own schema:

```bash
dotnet ef migrations add <Name> \
  --project src/Services/<Svc>/PantryCooks.<Svc>.Domain \
  --startup-project src/Services/<Svc>/PantryCooks.<Svc>.Api
```

Restart `aspire run` afterwards so the MigrationService applies it.

## Design system

`@pantry-cooks/ui` uses CreatorPantry's theme mechanism with a palette taken from the PantryCooks logo:

- **Pantry teal** for primary actions, links and focus
- **Cooks orange** for the cart and missing items
- **Basil, amber and tomato** as accents and area tones
- A cream **light** theme and a deep teal-black **dark** theme
- Fredoka headings over DM Sans, with 44 px minimum touch targets
- Fixed pantry status colors, each also shown as a word and an icon: **have**, **low**, **missing**, **always have**

Every text color meets WCAG 2.2 AA in both themes. Values, sources and measured contrast are in
[`palette.md`](.claude/skills/pantrycooks-design-system/references/palette.md), and the reference mockups are beside
it.

## Building with Claude Code

This repo is set up for [Claude Code](https://claude.com/claude-code):

- [`CLAUDE.md`](CLAUDE.md) is the project constitution, loaded every session.
- [`.claude/rules/`](.claude/rules/) holds the architecture rules (services, messaging, tenancy, security, design
  system and more).
- [`.claude/skills/`](.claude/skills/) has step-by-step skills such as `add-service`, `add-integration-event`,
  `add-endpoint`, `add-pantry-feature` and `add-ssr-page`.
- [`.claude/agents/`](.claude/agents/) has read-only reviewers such as `@service-boundary-auditor`,
  `@household-isolation-auditor` and `@design-review`.
- [`docs/prompts/pantrycooks-scrub-prompts.md`](docs/prompts/pantrycooks-scrub-prompts.md) is the build plan: 162
  SCRUB prompts (Scope, Constraint, Restriction, Utilization, Behavior), one per requirement, in dependency order.

Run one prompt at a time. Mark it `- done` only after its verification passes, and add a delivery note when what
shipped differs from what was asked.

On a fresh clone, make the hooks executable once:

```bash
chmod +x .claude/hooks/*.sh
```

## Ground rules

These are enforced by tests and reviewers. The full list is in [`CLAUDE.md`](CLAUDE.md).

- A service touches only its own schema and references other services' `Contracts` only.
- Events go out through the outbox in the same transaction as the change, and every consumer is idempotent.
- Household and account data never crosses households or accounts, and every feature has a two-owner isolation test.
- Diets and allergens stay in Identity and Household, and never reach ads, analytics or partners.
- Scaling, conversions, pantry matching and allergen checks are code, not AI.
- Public pages never render anything personal on the server.
- Grocery checkout happens on the partner's site; PantryCooks never takes grocery payments.

## License

<!-- TODO: choose a license -->

All rights reserved.
