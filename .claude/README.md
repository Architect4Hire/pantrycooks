# PantryCooks Claude Toolkit

This folder turns the root `CLAUDE.md` constitution into path-specific rules, procedural skills, specialist reviewers
and lightweight enforcement hooks. It mirrors CreatorPantry's toolkit, adapted for a public recipe platform built as
**services** (one per bounded context, Azure Service Bus between them, a schema each in one database), with
household tenancy, server-rendered public pages and a design system drawn from the PantryCooks logo.

## Ported names

Rules and skills name building-block types and guard tests that CreatorPantry already has — `ModuleBoundaryTests`
(which becomes `ServiceBoundaryTests` here),
`BulkOperationBoundaryTests`, `ProblemCatalogTests`, `ProblemFamilyWireTests`, `OpenApiContractTests`,
`UploadRouteLimitDriftTests`, `ImageFileInspector`, `IdempotentCommandExecutor`, the outbox, the AI gateway and
evaluation harness. New to PantryCooks and built in its foundation prompts: `ServiceBoundaryTests`,
`SchemaOwnershipTests`, `EventContractTests`, the outbox dispatcher, inbox and consumer host. PantryCooks ports the
rest in its foundation prompts. Until one exists here, the rule that names it is
the specification for building it, and CreatorPantry's implementation is the reference.

## Precedence

1. Explicit user instruction for the current task.
2. Root `CLAUDE.md` project constitution.
3. The most specific rule under `.claude/rules/`.
4. The matching skill under `.claude/skills/`.
5. Existing repository conventions and nearby code.

When instructions conflict, stop and surface the conflict. Do not silently choose the weaker security, tenancy,
privacy, allergen-safety or content-ownership rule.

## Rules

| File | Purpose |
|---|---|
| `services.md` | Service catalog, repository layout, boundaries, schema-per-service data, sync vs async, consistency |
| `messaging.md` | Azure Service Bus (emulator locally): topology, envelope, outbox, inbox, versioning, tests |
| `tenancy.md` | Data zones (reference, published, household, account), resolution, query filters, cache keys, isolation tests |
| `backend.md` | Controller-to-repository seam, module ownership, models, validation, transactions, limits |
| `aspire.md` | AppHost, SSR host, dependencies, health, telemetry, resources, first run |
| `auth.md` | Identity, roles, MFA, BFF sessions, gateway-to-API trust (B-13 copied), SSR without sessions |
| `gateway.md` | Browser boundary, public-page routing to SSR, YARP routes, headers, cookies, rate limits, webhooks |
| `api-contract.md` | Public, household, account and admin URL shapes, versioning, errors, pagination, idempotency |
| `ai.md` | Model abstractions, metering, deterministic food math, allergen guardrails, labeling, evaluation |
| `frontend.md` | Angular 22 structure, public vs signed-in halves, page shapes, state, accessibility, tests |
| `design-system.md` | `@pantry-cooks/ui` paths, the logo palette, tones, public API, PantryCooks parts, extension rules |
| `seo-ssr.md` | Server rendering, structured data, canonical URLs, sitemaps, Core Web Vitals and search budgets |
| `recipes.md` | Recipe sources and states, structured lines, versions, scaling, conversion, diet/allergen/nutrition |
| `community.md` | User-generated content, moderation, editorial workflow, sponsored and affiliate content |
| `pantry.md` | Pantry, pantry match, shopping lists, real-time sync, meal plans |
| `commerce.md` | Affiliate links, grocery partners, ads, premium and Stripe |
| `media.md` | Uploads, metadata stripping, renditions, video, provenance, access |
| `external.md` | Typed gateways, resilience, rate limits, webhooks, provider isolation |

## Skills

Use one primary skill for the seam being built; load supporting skills where the primary one intersects another
boundary.

- `add-service`: a new service (or a split) with its projects, schema, topology, routes and wiring.
- `add-integration-event`: publish or consume an event or command through the outbox and inbox.
- `add-endpoint`: full HTTP-to-data vertical slice inside one service.
- `add-household-entity`: household- or account-owned persistence and isolation.
- `add-recipe-feature`: recipe data, parsing, versions, scaling, conversion, tags, nutrition.
- `add-pantry-feature`: pantry, pantry match, lists, plans, real-time sync, grocery hand-off.
- `add-community-feature`: user-generated content, moderation, editorial workflow.
- `add-ssr-page`: public server-rendered pages with structured data and performance budgets.
- `add-ai-capability`: model-backed features, structured outputs, guardrails and evaluation.
- `add-external-integration`: grocery partners, data sources, Stripe, syndication, webhooks.
- `add-background-job`: queued, scheduled, retryable or long-running work.
- `add-media-feature`: uploads, metadata, renditions and video.
- `add-notification`: in-app, push and email notifications.
- `new-component`: Angular component implementation.
- `pantrycooks-design-system`: build and change `@pantry-cooks/ui`; its `references/` hold the palette seed
  (`themes.scss`, `tokens.scss`, `palette.md`) and the mockups.
- Aspire skills: orchestration, monitoring, deployment and resource wiring.
- `playwright-cli`: browser-based behavior and visual verification.

## Review agents

Agents inspect and report. They do not own implementation unless the user explicitly assigns that role.

- `@service-boundary-auditor`
- `@household-isolation-auditor`
- `@api-contract-checker`
- `@architecture-reviewer`
- `@design-review`
- `@seo-performance-reviewer`
- `@ai-safety-reviewer`
- `@integration-reviewer`
- `@test-gap-analyzer`
- `@skills-evals`

## Hooks

- `secret-guard.sh` blocks obvious credential material before it is written.
- `format.sh` applies repository formatters after edits when the required tool is available.

Hooks are a backstop, not the architecture. Keep them fast, deterministic and easy to understand. On a fresh clone,
make them executable once: `chmod +x .claude/hooks/*.sh`.

## How to use this toolkit

1. Read the root constitution and the nearest rule.
2. Select the matching skill.
3. Inspect the existing implementation and tests.
4. State assumptions and plan the seam.
5. Implement the smallest complete vertical slice.
6. Run focused tests and static checks.
7. Run the relevant reviewer agent as a read-only audit.
8. Report files changed, behavior added, verification run and unresolved decisions.

The work itself is planned as SCRUB prompts in `docs/prompts/pantrycooks-scrub-prompts.md`; run one at a time.
`TBD` and `DECIDE` markers identify decisions the owner must make before implementation.
