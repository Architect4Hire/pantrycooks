# PantryCooks — Recipe Platform SCRUB Prompts

Atomic prompts that build PantryCooks (working name), the Pantry family's consumer recipe site: an
Allrecipes/Epicurious-style recipe library with pantry, shopping list, grocery checkout and meal planning built
in. For use with Claude Code and a `.claude/` toolkit adapted from CreatorPantry's, in a new PantryCooks
repository. Path in the repo: `docs/prompts/pantrycooks-scrub-prompts.md`.

The requirements behind it are **Pantry Recipe Platform — Product Requirements** (2026-12-01). RP.0.1 copies them
into the repo as `docs/requirements.md`, which is then the record to cite. The look and the component inventory
come from the two mockups, `index.html` (recipe page) and `search.html` (search results). The colours come from the
PantryCooks logo. Both live in `.claude/skills/pantrycooks-design-system/references/`, and RP.0.3 installs the design
system from them.

## Reusable SCRUB skeleton

```text
SCOPE:        one observable change and the exact repository seam it touches
CONSTRAINT:   stack, rule files, skills, requirement IDs, and prerequisites
RESTRICTION:  explicit exclusions and invariants that must not be weakened
UTILIZATION:  skills, read-only reviewers, and tools to invoke
BEHAVIOR:     inspect, plan, wait for approval, implement, test, and report
```

Run one prompt at a time, in order, in a clean context where practical. Mark a prompt `- done` only after
its stated verification passes, and add a delivery note under it when what shipped differs from what was
asked.

There is one prompt per requirement ID (162 prompts in all). The exceptions are the decision record, the
building blocks, the three audits, and a few cross-cutting non-functional requirements that ride with the prompt that first needs them.
Each title ends with its release phase (**MVP**, **v1** or **v2**), and each CONSTRAINT line names the earlier
prompts it builds on.

## What this answers

On 2026-12-01 the owner asked for "a clone of allrecipes.com and epicurious.com — with value added features for
pantry management, shopping list management, online shopping integration, meal planning etc — a very rich and fully
featured product". They then asked for those requirements as SCRUB prompts, one per requirement.

The requirement IDs are the requirements document's. Its non-functional requirements had no IDs, so this document
numbers them NF-01..NF-13, and RP.0.1 writes those numbers back into `docs/requirements.md`.

| ID | Non-functional requirement | Phase |
| --- | --- | --- |
| NF-01 | Responsive web with server-side rendering for SEO; native iOS and Android (or PWA) in v1. | MVP, v1 |
| NF-02 | Recipe pages meet Core Web Vitals "good" (LCP < 2.5 s, INP < 200 ms, CLS < 0.1) on mid-range mobile, ads included. | MVP |
| NF-03 | Search answers in under 300 ms at p95. | MVP |
| NF-04 | 99.9% monthly uptime for browsing, lists and plans. | MVP |
| NF-05 | Shared lists and pantry sync across a household's devices in under 2 s; offline edits merge without loss. | MVP, v1 |
| NF-06 | schema.org Recipe, Article and Video markup; clean slugs; canonical URLs for syndicated content; sitemaps; image SEO. | MVP |
| NF-07 | WCAG 2.2 AA; screen-reader-friendly steps; captions on all video. | MVP |
| NF-08 | OAuth 2.0 / OIDC, MFA for admins, rate limiting, encrypted secrets, OWASP Top 10 coverage. | MVP |
| NF-09 | GDPR and CCPA consent and data rights; diet and allergen data treated as sensitive; no sale of personal data. | MVP |
| NF-10 | Image pipeline (responsive sizes, modern formats, CDN); video transcoding and adaptive streaming. | MVP, v1 |
| NF-11 | Funnel event tracking (view, save, plan, list, cart, cook), A/B testing, creator and partner dashboards. | MVP, v1 |
| NF-12 | English and US units at launch, built ready for locales, metric defaults and regional grocery partners. | MVP |
| NF-13 | Millions of recipes and tens of millions of reviews and pantry items without re-architecture. | MVP |

## Requirement coverage

Every requirement ID is assigned to exactly one prompt.

| Area | ID → prompt |
| --- | --- |
| Recipe data | RC-01 RP.1.2 · RC-02 RP.1.8 · RC-03 RP.1.3 · RC-04 RP.1.4 · RC-05 RP.1.5 · RC-06 RP.1.6 · RC-07 RP.1.9 · RC-08 RP.10.11 · RC-09 RP.12.4 · RC-10 RP.1.7 · RC-11 RP.10.13 · RC-12 RP.1.10 |
| Search | SR-01 RP.1.13 · SR-02 RP.1.15 · SR-03 RP.1.16 · SR-04 RP.6.5 · SR-05 RP.10.10 · SR-06 RP.12.1 · SR-07 RP.12.3 |
| Browse | BR-01 RP.1.17 · BR-02 RP.1.18 · BR-03 RP.1.19 · BR-04 RP.10.7 · BR-05 RP.10.8 · BR-06 RP.10.9 |
| Community | CM-01 RP.3.5 · CM-02 RP.7.5 · CM-03 RP.3.7 · CM-04 RP.3.8 · CM-05 RP.10.1 · CM-06 RP.10.2 · CM-07 RP.10.3 · CM-08 RP.3.9 · CM-09 RP.10.5 · CM-10 RP.12.15 · CM-11 RP.10.6 · CM-12 RP.12.16 · CM-13 RP.3.10 · CM-14 RP.10.4 |
| Editorial | ED-01 RP.4.2 · ED-02 RP.4.4 · ED-03 RP.10.17 · ED-04 RP.10.18 · ED-05 RP.10.19 · ED-06 RP.12.17 · ED-07 RP.11.2 · ED-08 RP.11.3 · ED-09 RP.4.3 · ED-10 RP.10.20 |
| Cooking | CK-01 RP.2.1 · CK-02 RP.2.2 · CK-03 RP.2.3 · CK-04 RP.2.4 · CK-05 RP.2.5 · CK-06 RP.10.14 · CK-07 RP.10.12 · CK-08 RP.12.18 · CK-09 RP.1.11 · CK-10 RP.10.15 · CK-11 RP.12.19 · CK-12 RP.10.16 |
| Pantry | PN-01 RP.6.1 · PN-02 RP.6.2 · PN-03 RP.6.3 · PN-04 RP.6.7 · PN-05 RP.6.8 · PN-06 RP.6.9 · PN-07 RP.6.10 · PN-08 RP.6.4 · PN-09 RP.6.12 · PN-10 RP.6.13 · PN-11 RP.6.14 · PN-12 RP.12.11 · PN-13 RP.12.9 · PN-14 RP.12.10 |
| Shopping list | SL-01 RP.5.2 · SL-02 RP.5.3 · SL-03 RP.6.6 · SL-04 RP.5.4 · SL-05 RP.5.5 · SL-06 RP.5.7 · SL-07 RP.5.6 · SL-08 RP.8.1 · SL-09 RP.8.2 · SL-10 RP.12.5 · SL-11 RP.8.3 · SL-12 RP.12.20 · SL-13 RP.8.4 |
| Grocery | GR-01 RP.9.2 · GR-02 RP.9.5 · GR-03 RP.9.3 · GR-04 RP.9.4 · GR-05 RP.9.6 · GR-06 RP.12.6 · GR-07 RP.12.8 · GR-08 RP.12.7 · GR-09 RP.4.6 · GR-10 RP.9.8 · GR-11 RP.9.10 · GR-12 RP.9.1 |
| Meal plan | MP-01 RP.5.8 · MP-02 RP.5.10 · MP-03 RP.8.5 · MP-04 RP.8.7 · MP-05 RP.8.8 · MP-06 RP.8.9 · MP-07 RP.12.12 · MP-08 RP.12.13 · MP-09 RP.12.14 · MP-10 RP.8.10 · MP-11 RP.8.11 · MP-12 RP.8.12 · MP-13 RP.5.9 |
| AI | AI-01 RP.7.1 · AI-02 RP.7.2 · AI-03 RP.7.3 · AI-04 RP.3.6 · AI-05 RP.7.4 · AI-06 RP.8.6 · AI-07 RP.3.4 · AI-08 RP.12.2 · AI-09 RP.3.3 |
| Pantry family | PF-01 RP.0.6 · PF-02 RP.10.25 · PF-03 RP.10.26 · PF-04 RP.0.10 · PF-05 RP.12.21 · PF-06 RP.12.23 |
| Accounts | AC-01 RP.0.5 · AC-02 RP.5.1 · AC-03 RP.0.7 · AC-04 RP.6.11 · AC-05 RP.0.8 |
| Monetization | MN-01 RP.4.7 · MN-02 RP.11.1 · MN-03 RP.9.7 · MN-04 RP.9.9 · MN-05 RP.12.22 |
| Admin | AD-01 RP.4.1 · AD-02 RP.3.2 · AD-03 RP.0.9 · AD-04 RP.4.5 · AD-05 RP.10.21 · AD-06 RP.10.22 · AD-07 RP.10.23 · AD-08 RP.10.24 · AD-09 RP.3.1 |
| Non-functional | NF-01 RP.0.2 · NF-02 RP.13.1 · NF-03 RP.1.14 · NF-04 RP.0.2 · NF-05 RP.5.7 · NF-06 RP.1.12 · NF-07 RP.0.4 · NF-08 RP.13.2 · NF-09 RP.0.8 · NF-10 RP.1.1 · NF-11 RP.0.11 · NF-12 RP.0.9 · NF-13 RP.13.3 |

## Decisions already made

1. **PantryCooks is the consumer hub of the Pantry family.** PantryPress is creator publishing, and CreatorPantry is
   AI-assisted recipe development. This site is where home cooks find, plan, shop and cook. Owner, 2026-12-01.
2. **Same stack and toolkit as CreatorPantry**: .NET with Aspire (API, Worker, Gateway), an Angular web app with
   server-side rendering, SQL Server, Redis, Azure blob storage and Azure AI Foundry, built with CreatorPantry's
   `.claude/` rules, skills and reviewers adapted. Owner, 2026-12-01.
3. **A new PantryCooks repository**, not modules inside CreatorPantry.
   Code shared with CreatorPantry (identity, AI gateway, Stripe) is adapted or packaged. Each prompt that touches
   one decides which. Owner, 2026-12-01.
4. **Households are MVP.** Shared lists (SL-06) are MVP and need a sharing unit, so AC-02 moves from v1 to MVP.
   The household is the tenant for lists, pantry and plans. Owner, 2026-12-01.
5. **One prompt per requirement ID.** Owner, 2026-12-01.
6. **The scope is the requirements document**, phased MVP, then v1, then v2. A prompt builds only what its IDs say.
7. **The look comes from the logo, the layout from the mockups.** Colours follow the PantryCooks logo, with values
   in `.claude/skills/pantrycooks-design-system/references/palette.md`:
   - Pantry teal is the primary;
   - Cooks orange is the commerce accent;
   - basil, amber and tomato are the other accents;
   - the light theme is cream and the dark theme deep teal-black.

   Type is Fredoka headings over DM Sans, and tap targets are at least 44 px. There are four fixed pantry status
   tokens. The theme mechanism is CreatorPantry's. The mockups (`index.html`, `search.html`) set layout and
   components only; their basil and paprika colours are superseded. Owner, 2026-12-01.
8. **The recipe page closes the loop on one screen.** Pantry match, "add missing to list", meal plan and shopping
   list sit beside the recipe, as `index.html` shows. Search ranks by pantry match when the user turns it on, as
   `search.html` shows.
9. **AI never passes for tested content.** Anything AI-generated is labeled and kept apart from test-kitchen and
   community recipes.
10. **Household is the tenant.** Pantry, lists and plans carry `HouseholdId`. Recipe box, notes, drafts and AI
    variants carry `AccountId`. Published content is public with an author. Routes are `/api/v1/households/{slug}/`,
    `/api/v1/me/` and public routes. Owner, 2026-12-01.
11. **Public pages render through Angular SSR behind the gateway.** The SSR host gets no session, and the signed-in
    app stays client-rendered. Owner, 2026-12-01.
12. **Identity copies CreatorPantry's B-13.** That means ASP.NET Identity plus a gateway-signed token, with no OIDC
    server. One account across the Pantry family (PF-01) is a later decision record. Owner, 2026-12-01.
13. **The `.claude/` toolkit and `CLAUDE.md` are provided**, adapted from CreatorPantry's. RP.0.1 installs them
    rather than writing them. Owner, 2026-12-01.
14. **Services, one per bounded context.** There are 11 services, from Identity to Notifications, each with its own
    API and its own schema in one SQL database. They talk over Azure Service Bus through an outbox and an inbox, using
    the emulator locally. Everything lives in one monorepo with one AppHost. Each prompt's CONSTRAINT line names its
    owning service, and the first prompt in a service creates it. Owner, 2026-12-01.


## Proposed, awaiting the owner

No prompt may hard-code these. Until the owner rules, each lives in configuration or in
`docs/architecture-decisions/` marked **proposed**.

| Item | Proposed value |
| --- | --- |
| Service-to-service token issuer | **Decided** by the owner on 2026-12-02: the gateway's internal token endpoint (`docs/architecture-decisions/rp-0-3-building-blocks.md`, PC-19). |
| Brand and domain | PantryCooks / `pantrycooks.com`. It was unregistered when checked on 2026-12-01; register it before anything public ships. |
| Grocery partners at launch | Instacart, Walmart, Kroger and Amazon Fresh are candidates. API access and terms are decided in the grocery-gateway prompt. |
| Nutrition source | USDA FoodData Central first, a licensed database if coverage falls short. Decided in the nutrition prompt. |
| Barcode product data | Open Food Facts first, a licensed source if coverage falls short. Decided in the barcode prompt. |
| Premium price, trial and paywall count | Decided in the premium-subscription prompt. |
| Seed content | A mix of test-kitchen recipes, PantryPress syndication and licensed recipes, decided before the MVP audit. |
| Native apps vs PWA in v1 | Decided in the apps prompt. |
| AI-adapted recipes in public search | Not indexed and not in search by default. Decided in the adaptation prompt. |
| Launch markets | US only at launch. |
| Success-metric targets | Set before the MVP audit. |

## Prerequisites already satisfied

Reuse these rather than rebuilding them:

- **The source material**: the requirements document, the two mockups and `styles.css` (2026-12-01).
- **The Pantry family identity**, if PantryPress or CreatorPantry already runs one. The sign-in prompts check what
  exists before adding anything.
- **CreatorPantry's patterns**: the AI gateway and allowance metering (AP.2.x), the Stripe gateway and webhooks
  (AP.6.x), the idempotent command executor, the outbox and the platform audit writer.
- **The CreatorPantry `.claude/` toolkit**: its rules, skills and reviewers. RP.0.1 adapts them.

## Out of bounds for this document

- **Other products' billing.** No changes to PantryPress's or CreatorPantry's billing, plans or AI allowance.
- **Scraping.** Nothing is scraped from other sites, and other sites' recipes are never republished. URL import
  (BR-05) saves a private copy for one user and never publishes it.
- **Health claims.** Nutrition is informational, and diets are labels, not advice.
- **Grocery payments.** This product never takes payment for groceries. Orders are finished on the partner's own
  checkout.
- **Sharing personal data.** Nothing personal is sold or shared with partners beyond what one order needs.

## Credentials and external prerequisites

- **Domain registration**, done by the owner.
- **Azure**: a subscription for Aspire deployment, SQL, Redis, blob storage, CDN and AI Foundry.
- **Grocery partners**: developer accounts.
- **Stripe**: test-mode keys and a webhook secret, stored as Aspire secret parameters.
- **Nutrition and barcode data**: keys, if a licensed source is chosen.
- **Ads and affiliates**: ad network and affiliate program accounts.
- **Email**: a sender for notifications and newsletters.
- **App stores**: Apple and Google developer accounts, if native apps are chosen.

## Checkpoints

| After | Demonstrable result |
| --- | --- |
| **RP.0.11** | The solution runs under `aspire run`. A user signs in with a Pantry family account, sets diets and allergens, and exports or deletes their data. The showcase renders every design-system component in both themes. |
| **RP.1.19** | A visitor finds a recipe by text, ingredients and filters in under 300 ms, opens a server-rendered page that validates as a schema.org Recipe, and saves it to their recipe box. |
| **RP.2.5** | On a phone, a cook scales a recipe, switches to metric and cooks it in cook mode with two timers running and the screen kept awake. |
| **RP.3.10** | A user submits a recipe with AI help; it passes the moderation queue, collects ratings, reviews and made-it photos, and reported content leaves the site. |
| **RP.5.11** | MVP audit passes: two household members share one list in real time, a week's plan builds that list, and editorial, ads and the SEO baseline are live. |
| **RP.6.14** | A household's pantry fills by typing, barcode or receipt; the recipe page says "You have 9 of 12"; search ranks by it; the list buys only what's missing; cooking deducts it. |
| **RP.7.5** | The kitchen assistant answers on a recipe, "what can I make?" ranks existing recipes from the pantry, and every AI answer is labeled, metered and guarded for allergens. |
| **RP.8.12** | A household generates a week's plan within every member's allergens, swaps a meal, plans leftovers and exports it to a calendar. |
| **RP.9.10** | A household sends its list to a connected partner's cart with products matched, swapped and remembered, and finishes the order on the partner's site. |
| **RP.11.5** | v1 audit passes, with premium subscriptions working end to end in Stripe test mode. |
| **RP.13.4** | The final audit passes with no open blocker. |

---

# Phase 0 — Foundation

## RP.0.1 Decision record, requirements and toolkit — MVP

```text
SCOPE: Documentation only. Install the provided CLAUDE.md and .claude/ toolkit at the repository root (hooks
made executable), and create docs/requirements.md (the requirements document copied in, with NF-01..NF-13
numbered as in this file and AC-02 retagged MVP), docs/architecture-decisions/baseline.md recording "Decisions
already made" (including B-13 copied from CreatorPantry) and the "Proposed, awaiting the owner" table marked
proposed, and this file under docs/prompts/.
CONSTRAINT: the requirements document (2026-12-01); the CreatorPantry toolkit for record format and numbering.
RESTRICTION: Do not record a proposed value as decided. No code.
UTILIZATION: architecture-reviewer (read-only) on the record after implementation.
BEHAVIOR: Inspect what exists; show the record outline, the CLAUDE.md sections and each toolkit change; wait for
approval; implement; verify with a report of any requirement that conflicts with another; report anything that
differs from what was asked.
```

- done
- Delivery note: `CLAUDE.md`, the `.claude/` toolkit and this file were already installed and committed
  (`7c4a832 init`), byte-identical to the provided copy, with both hooks already `100755` in the index — so this
  prompt installed nothing and made no toolkit change. The requirements document lives at
  `docs/requirements/requirements.md`, where the owner put it, not at `docs/requirements.md` as this prompt
  specifies; `CLAUDE.md` and `readme.md` still name the latter. It already carried NF-01..NF-13 and AC-02 retagged
  MVP, so neither edit was needed. `docs/architecture-decisions/baseline.md` numbers PantryCooks' own decisions
  `PC-01`..`PC-14` and keeps the copied CreatorPantry decision at `B-13`, because `.claude/rules/auth.md` cites it
  by that name (`CLAUDE.md` does not mention it); a flat `B-01..B-14` would have collided. Eight
  requirement-to-requirement phase conflicts and one NF-08 wording conflict are recorded as open items O-01..O-04.
  `architecture-reviewer` reviewed the record afterwards; its findings on citations, phasing, the inferences the
  record was drawing and the fidelity of the B-13 copy are applied.

## RP.0.2 Solution skeleton under Aspire — MVP

```text
SCOPE: A new PantryCooks monorepo (one solution) with the Aspire AppHost, ServiceDefaults, Gateway, Web
(signed-in app), Ssr (Angular SSR for public pages) and MigrationService; SQL Server with one database, Redis,
blob storage and the Azure Service Bus emulator as resources; health checks and uptime probes; and a CI pipeline
that builds, runs each service's tests and publishes their OpenAPI and event snapshots. No service yet: each is
created by the first prompt that needs it, with the add-service skill.
CONSTRAINT: service: platform; NF-01, NF-04; .claude/rules/services.md, messaging.md, aspire.md, gateway.md;
add-aspire-resource skill.
RESTRICTION: No feature code. Secrets are Aspire secret parameters, never in appsettings. The web is served
through the Gateway only. Module boundaries are tested from the first commit.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the project layout, the resource graph and the CI steps; wait for approval;
implement; verify with aspire run and the CI pipeline passing; report anything that differs from what was asked.
```

- done
- Delivery note: the skeleton is `PantryCooks.slnx` with `PantryCooks.AppHost`, `PantryCooks.ServiceDefaults`,
  `PantryCooks.Gateway`, `PantryCooks.Web`, `PantryCooks.MigrationService`, the Angular workspace at `src/web`
  and `tests/PantryCooks.Platform.Tests`; SQL Server 2025 (one database, `pantrycooks`), Redis, Azurite blob
  storage and the Service Bus emulator as resources; `/alive` and `/health` on every HTTP host in every
  environment (the migration service is a worker and has neither), with the gateway reporting unready while a
  host it fronts cannot answer; and `.github/workflows/ci.yml`.
  Four decisions are recorded in `docs/architecture-decisions/rp-0-2-solution-skeleton.md` (PC-15..PC-18). What
  differs from what was asked:
  - **Aspire 17.0.0, not the 13.x shape the skills show** (PC-15). It matches the installed CLI. `Aspire.AppHost.Sdk`
    is obsolete, and `AddProject<Projects.X>` gives way to `AddDotnetProject("name", "<path>.csproj")`, so the
    AppHost holds no project reference to any host. `.claude/skills/add-aspire-resource/SKILL.md` and
    `.claude/skills/aspireify/references/apphost-wiring.md` keep their 13.x examples; both already say to confirm
    each API against the installed version.
  - **`src/WebHost/PantryCooks.Web/`, and no `src/Ssr/` directory** (PC-16, the owner's choice on 2026-12-01).
    `src/Web/` and `src/web/` are one directory on a case-insensitive filesystem and two on a case-sensitive CI
    runner. `PantryCooks.Ssr` is the Angular workspace's own Node server, because Angular 22's SSR output is one.
    `readme.md`'s layout is corrected; `CLAUDE.md`'s still shows `src/Web/` and `src/Ssr/`.
  - **The Angular workspace was created here, bare** (PC-17): one application, built twice — `/` for the SSR host
    and `/app/` for the web host, with a route table each. Without it neither host has anything to serve and
    "the web is served through the Gateway only" could not be verified. It holds no design system, no feature
    code and no colour; RP.0.4 adds `projects/pantry-cooks-ui` and the showcase to it, and `npm run build`
    gains the library build then. `src/web/CLAUDE.md`, which `.claude/rules/design-system.md` cites, is still
    missing and belongs with RP.0.4's web documentation.
  - **Four command queues are declared; the eleven event topics are not** (PC-18). The Service Bus emulator
    refuses a topic with no subscription and exits, so a topic is declared beside its first subscription, by the
    prompt that adds the consumer. `.claude/rules/aspire.md`'s Service Bus bullet is amended to say so, and
    `ApplicationModelTests` fails a topic declared without one.
  - **`tests/PantryCooks.Platform.Tests`** is a path `CLAUDE.md`'s layout does not list. Seventy-five tests in
    five groups: the application model (which resources exist, that only the gateway is reachable from outside,
    that the SSR and web hosts get no database, cache, messaging or storage reference, that SQL pins a 2025
    image, that both passwords are secret parameters, that no topic is declared without a subscription); the
    repository's shape (service boundaries, the solution's contents, no credential or literal host in any
    `appsettings`); the gateway's route table and the problem shape of the errors it makes
    itself; and the signed-in bundle as the web host serves it, over a bundle the test writes rather than one it
    builds, so it holds in CI too. Each group was checked by breaking a rule on purpose and watching
    the right test fail. They are not RP.0.3's `ServiceBoundaryTests`, which read assemblies. The project
    references the AppHost and — aliased, because each has a `Program` — the gateway and the web host; no
    service.
  - **Only `sql-password` and `redis-password` are generated** of the secrets `.claude/rules/aspire.md` lists;
    `internal-token-signing-key`, `idempotency-fingerprint-key` and the per-service credentials belong to RP.0.3
    and RP.0.5. Aspire 17 keeps a persisted parameter in `~/.aspire/secrets/<UserSecretsId>/<environment>.json`,
    not in `dotnet user-secrets` as that rule says; `dotnet user-secrets set "Parameters:<name>"` still overrides
    it, and the rule's promise — generated once per machine, no prompt, stable across runs — holds. Verified by
    running twice and by recreating the SQL container against an existing data volume.
  - **The SSR host needed security configuration Angular 22 requires**: `allowedHosts` (from
    `SSR_ALLOWED_HOSTS`, `localhost` locally and the public hostname in a deployment) and
    `trustProxyHeaders: ['x-forwarded-host', 'x-forwarded-proto']`, so a page can render its own public URL for
    the canonical link. Without them every request is a 400. The gateway sends those two headers and **removes**
    `X-Forwarded-For` on the public leg: the SSR host has no use for a visitor's address.
  - **Not done, deliberately**: no `/api/**` route at the gateway — it answers 404 with `ProblemDetails` until the
    first service owns a path, and `/internal/**` answers 404 permanently; no session, CSRF or token minting (RP.0.3,
    RP.0.5); no Angular dev-server or HMR resource (RP.0.4, where UI iteration starts); no DbGate or RedisInsight;
    no provider switches.
  - **Known gaps**: the SSR Node host exports no OpenTelemetry spans of its own, so a public-page trace is the
    gateway's two spans rather than three (`aspire docs get nodejs-opentelemetry-with-the-aspire-dashboard` has
    the fix); the edge rate-limit policy is configured and bound to the public route but not load-verified, and
    RP.13.2 (NF-08) owns its real numbers and a trusted-proxy-aware client partition; the document
    Content-Security-Policy will need revisiting for display ads (MN-01) and embedded video (ED-03).
  - Two defects of my own are worth recording, because each is now guarded by a test and neither was visible
    from the outside. `InvariantGlobalization` in `Directory.Build.props` strips the ICU data
    `Microsoft.Data.SqlClient` needs, so every SQL health check stayed unhealthy while the server was reachable
    and the logs said nothing; it is removed, and `ConfigurationHygieneTests` fails any project that sets it —
    which NF-12's "built ready for locales" wanted anyway. And in the web host, `WebApplication` inserts routing
    at the top of the pipeline, so the SPA fallback was selected for `/app/main-<hash>.js` before the static
    file middleware ran and every asset was answered with the shell's own HTML: status 200, plausible length,
    an application that never starts. `app.UseRouting()` is now explicit, after the static files, and
    `StaticAssetsBundleTests` fails if that order is lost.
- Review: `@architecture-reviewer` found no critical or high defect; the layering, the AppHost's declarativeness
  and the edge's routing and header stripping held. Six of its findings are applied:
  - A **bare 504**. YARP sets a status on a proxy failure and writes no body, so a public page whose SSR host
    was down came back with no content type, no error code and no retry advice. The edge now writes
    `ProblemDetails` for its own errors (`UseExceptionHandler`, `UseStatusCodePages`), verified live — a stopped
    SSR host answers `application/problem+json` with `code: upstream_unavailable`, `retry: later`, a trace id
    and no exception text — and `EdgeProblemShapeTests` holds it.
  - The **route table was unasserted**: the rule "nothing forwards a cookie or an `Authorization` header to the
    SSR host" lived only in configuration. `GatewayRouteTableTests` now reads that configuration — every route
    strips both, and `Forwarded`, `X-Real-IP`, `X-Forwarded-Port` and `X-Forwarded-Prefix` besides, which it did
    not before; sets rather than appends the forwarding headers it sends; sends the SSR host no visitor address;
    matches no `/internal` path; and names only destinations service discovery resolves.
  - The **isolation tests read only the model's relationships**, so a private value put straight into a host's
    environment would have passed. Both web hosts' environments are now resolved and read as well.
  - The **gateway held the Redis credential** it does not use until it owns a session; the reference moves to
    RP.0.5, where `.claude/rules/auth.md` puts the session store.
  - The record **overstated what a test checked** (PC-15) — corrected, and the test it described now exists.
  - The **database test asserted today's list** rather than the rule, so RP.0.5 would have had to edit it; it
    now says only a service's Api or Worker, or the migration service, may be given the database. The same for
    the `*.Contracts` rule, which nothing enforced, and for the two ways around every boundary test here (a
    `Reference` with a `HintPath`, a `Compile Include` reaching outside its project), which are now refused.
  Accepted with a reason rather than changed: `ProblemRetry` and `EdgeHardening` sit in ServiceDefaults because
  the gateway needs them and BuildingBlocks does not exist yet — RP.0.3 owns `ProblemResults` and should take
  both; `npm install` rather than `npm ci` for the workspace build, because that resource runs on every
  `aspire run` and `ci` reinstalls from scratch each time (CI does run `npm ci`); `AllowedHosts: "*"` on the
  hosts, which a deployment prompt narrows; and the document CSP has no nonce, which RP.0.4 will need for
  Angular's inlined component styles.
- Verification: `dotnet build` clean with warnings as errors; `dotnet format --verify-no-changes` clean; 75/75
  platform tests; `npm ci`, `npm run format:check`, `npm run build` and `npm test` clean in `src/web`;
  `aspire run` from an empty data volume brings every resource healthy (SQL 12s, the emulator 21s), the
  migration service finishes `exit code: 0` reporting no registered migrations, and through the gateway alone
  `/` is a server-rendered page whose `<h1>` is in the HTML, `/app/` and its deep links serve the signed-in
  bundle at base href `/app/`, `/api/v1/...` and `/internal/...` answer 404 `application/problem+json` carrying
  `code`, `retry` and a trace id, `/health` and `/alive` answer `Healthy`, and each half's own JavaScript loads
  (98 KB of `text/javascript` under `/app/` and under `/`) while `/app/pantry` falls back to the shell — with
  the security headers,
  correlation id and no `Server` header on every response, and one trace spanning the gateway and the host that
  answered. The CI steps were rehearsed locally (restore, Release build, format check, the test-discovery loop
  against `--no-build`, the snapshot collection, and the whole web job); the workflow itself has not run on
  GitHub, which needs a push.

## RP.0.3 Building blocks and messaging — MVP

```text
SCOPE: The BuildingBlocks projects every service uses: results and ProblemDetails, gateway-token validation per
service audience and service-to-service tokens, the schema-aware DbContext base with outbox and inbox tables,
the outbox dispatcher and Service Bus publisher, the consumer host with inbox idempotency and dead-lettering,
and the guard tests (ServiceBoundaryTests, SchemaOwnershipTests, EventContractTests). A throwaway sample service
publishes one event that another consumes, end to end on the emulator.
CONSTRAINT: service: BuildingBlocks; builds on RP.0.2 (NF-01); .claude/rules/messaging.md, services.md, auth.md;
add-integration-event and add-service skills.
RESTRICTION: No business logic in BuildingBlocks and no reference from BuildingBlocks to any service. Publishing
outside the outbox is impossible through the public API. The sample services are deleted once the first real
service exists.
UTILIZATION: service-boundary-auditor and architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the envelope, the outbox/inbox tables and the consumer host's retry and
dead-letter policy; wait for approval; implement; verify with tests for outbox atomicity, duplicate and
out-of-order delivery, poison messages, and a cross-service journey in tests/PantryCooks.EndToEnd; report
anything that differs from what was asked.
```

- done
- Delivery note: the owner chose, before implementation, the gateway's internal token endpoint as the service-token
  issuer, the sample services always on, idempotency keys included, and backoff-then-abandon for transient handler
  failures. Seven decisions are recorded in `docs/architecture-decisions/rp-0-3-building-blocks.md` (PC-19..PC-25,
  with its known gaps). What differs from what was asked:
  - **Five BuildingBlocks projects**, not three: the core, `.Persistence`, `.Messaging`, `.Testing` (helpers every
    service's tests share: an in-memory SQLite host with the real outbox, dispatcher and consumer pipeline, a test
    clock, test tokens, and the checks behind `ServiceBoundaryTests`, `SchemaOwnershipTests`, `EventContractTests`
    and `ProblemCatalogTests`) and `.Tests`. The idempotency store needs EF, so it lives in `.Persistence`.
  - **Idempotency keys and `IClock`** arrived here: the first by the owner's choice, the second because
    `Directory.Build.props` was waiting for it. `BannedSymbols.txt` now bans the system clocks outside tests.
  - **The gateway changed**: it mints service tokens on a second, non-external endpoint, only along the calls the
    AppHost declares, and routes `/api/v1/sample/pings` and `/api/v1/sample/pongs` to the samples.
    `ProblemRetry` and the HTTP problem codes moved from ServiceDefaults to BuildingBlocks, as RP.0.2's review asked.
  - **Correlation filters, one rule per event type**: Aspire 17 exposes no SQL filter. A subscription created in
    real Azure keeps a `$Default` rule unless removed (PC-22).
  - **No OpenAPI snapshot** for the samples; `OpenApiContractTests` arrives with the first real route (RP.0.5).
  - **A fix outside the scope**: the SSR resource had its own npm installer, which raced `web-build`'s in one
    `node_modules` and failed the first `aspire start` with `ENOTEMPTY`; it now has none.
  - **For RP.0.5**: delete everything marked `THROWAWAY (RP.0.3)` (PC-24) and replace the journey.
- Review: `@service-boundary-auditor` and `@architecture-reviewer` found no critical defect. Applied:
  - **A blocker**: the outbox entity and its set were public, so a service could add a row that skipped the
    producer check. The transport entities are now internal, `BannedSymbols.ServiceBus.txt` bans the Service Bus
    client, sender, processor and receiver outside `BuildingBlocks.Messaging`, and a test fails if either is undone.
  - The on-behalf-of exchange accepted a user token minted for any service; now only the caller's own audience.
  - Internal-route protection now covers `/api/v1/internal/**` and refuses to start on an internal endpoint with no
    authorization, not only an anonymous one.
  - A per-caller allow-list of audiences at the gateway, declared once in the AppHost.
  - A consumer dead-letters an event whose `Producer` does not own it.
  - The sample projection's newer-than check moved into the `UPDATE` itself; read-then-write lost to two concurrent
    deliveries.
  - A permanent broker refusal fails the outbox row at once; the dispatcher restores the trace parent on every path.
  - The internal client has a 5 s ceiling on the whole call, retries included.
  - The event-contract guard refuses a breaking change even while regenerating the snapshot.
  - The broker settlement is a seam with its own tests; handler failures log the exception's type, not its text;
    `TransportDataErasure` erases an account's keys and sent outbox rows; the sample routes are rate limited.
  Recorded rather than changed, with reasons, under "Known gaps" in the record: TLS on the internal endpoint,
  `MaxDeliveryCount` against a long outage, a `Failed` head blocking its ordered stream, cross-instance clock order,
  and a backoff holding a processor slot.
- Verification: `dotnet build` (Debug and Release) clean with warnings as errors; `dotnet format
  --verify-no-changes` clean; tests — 72 BuildingBlocks, 9 SamplePublisher, 10 SampleConsumer, 105 platform, and
  5 journeys in `tests/PantryCooks.EndToEnd` on SQL Server 2025 and the Service Bus emulator from empty containers
  (a ping through the gateway reaches the consumer and is read back with a gateway-minted service token; `/internal`
  is 404 at the gateway and 401 without a service token; a message delivered twice is handled once; a body that is
  not the contract and a handler poison are dead-lettered with `body.invalid` and `handler.poison`). Each guard was
  checked by breaking it on purpose: a table in another schema, a token field and a changed contract, a direct Service
  Bus reference, another service's Domain, and the banned client. `aspire start` brings every resource healthy, and
  one trace runs gateway → publisher → outbox publish → consumer (14 spans), with idle dispatcher polls no longer
  exported. The CI workflow already runs every `*.Tests` project and the journey job; it has not run on GitHub.

## RP.0.4 Design system from the mockups — MVP

```text
SCOPE: Install @pantry-cooks/ui by the pantrycooks-design-system skill's "Installing the design system" steps:
port CreatorPantry's library and theme mechanism, install the logo palette seed (themes.scss, tokens.scss) for
light and dark themes, and build the components the mockups use, each on a showcase page: button variants, card,
tag and verified badge, pantry status chip, segmented control, stepper, switch, checkbox row, pill, token chip,
search field, progress bar, avatar, count badge, timer button, option card, notice, skeleton.
CONSTRAINT: service: web; NF-07; the pantrycooks-design-system skill and its references (palette.md,
themes.scss, tokens.scss, mockups); .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Every color passes WCAG 2.2 AA in both themes; adjust a shade rather than ship a failure, and say
which. Targets are at least 44 px. Real buttons, labels and ARIA, never clickable divs. No feature code in the
library.
UTILIZATION: design-review; playwright-cli for screenshots after implementation.
BEHAVIOR: Inspect what exists; show the token map (mockup value to token) and each component's states; wait for
approval; implement; verify with a spec per component for keyboard use and states, and showcase screenshots in
both themes; report anything that differs from what was asked.
```

- done
- Delivery note: `@pantry-cooks/ui` is installed at `src/web/projects/pantry-cooks-ui`, with its showcase at
  `/design-system`, `src/web/CLAUDE.md`, `DESIGN-SYSTEM.md` and the page-contract check. Five decisions are recorded
  in `docs/architecture-decisions/rp-0-4-design-system.md` (PC-26..PC-30). What differs from what was asked:
  - **The whole CreatorPantry library, not eighteen parts** (PC-26, the owner's choice). Every part is ported and
    renamed `Pc*` / `pc-`, and fifteen PantryCooks parts are added: the fourteen in `.claude/rules/design-system.md`
    plus `pc-avatar`, which the prompt named and the rule now lists. The prompt's "tag and verified badge" is
    `pc-badge` with the `check` icon (the Tested badge), its "pill" is `pc-status-pill`, and its "stepper" is
    `pc-servings-stepper` (`pc-stepper` is the flow read-out).
  - **No shade was adjusted.** Every pair `palette.md` lists and every pair CreatorPantry's `design-system.spec.ts`
    measured passes AA in both themes, and the pantry-status pairs are added to that spec. Warnings moved from
    orange to amber, because orange is commerce here.
  - **`themes.scss` is the seed unchanged; `tokens.scss` is not quite.** Its font stacks name the self-hosted
    variable families (`'Fredoka Variable'`, `'DM Sans Variable'`) first, and its header comment is rewritten.
    PC-30's "installed unchanged" means the values.
  - **Outside `service: web`**: the gateway now makes a per-response CSP nonce, and the SSR and web hosts use it
    (PC-28), because the RP.0.2 policy refused Angular's own component styles and the SSR event-replay script. Fonts
    are self-hosted (PC-27). The showcase is a public, server-rendered `noindex` page (PC-29).
  - **Known gaps** (in the record): no Angular dev-server resource in the AppHost, no `ConfirmService`, no signed-in
    shell or page frame yet, and comments that still explain rules by CreatorPantry's history.
- Review: `@design-review` found no blocker. Two of its warnings broke this prompt's own restrictions and are fixed:
  - **The recipe card's save toggle** was named "Save ‹title›" while it showed "Saved" when pressed, which fails
    WCAG 2.2's 2.5.3 (Label in Name). The visible word is now always "Save", with the title as visually hidden text.
    `aria-pressed` carries the state, and the bookmark becomes a check, so pressed is not colour alone.
  - **The token chip's remove button** was 42px tall because of the chip's border. It is 44px now, laid over the
    border so the chip does not grow, and its spec measures the button itself.
  Three of its suggestions are fixed as well:
  - **The recipe card's printed rating** now uses the same rounding as the stars' spoken label, so "4.75" is "4.8"
    on screen and to a screen reader alike. The rule lives in `rating-format.ts`, outside the public API.
  - **`pc-segmented` says in development** when it is given other than two to four answers.
  - **`pc-avatar`'s picture** is positioned from `global.scss` (`pc-avatar > [pcAvatarPicture]`) rather than
    through the deprecated `::ng-deep`, and its spec still measures it.
  Left open, with the reason: **`pc-pantry-match` draws its own `progressbar`** rather than the "labelled
  `pc-progress`" the rule describes. `pc-progress` prints a label-and-value row that repeats the banner's title, and
  fills with the primary, not `--pc-status-have`. Making it fit means a new `pc-progress` variant, which is a design
  decision for the recipe-page prompt that first uses the banner. `pc-match-bar` shares the pattern. The review also
  said `pc-avatar` was missing from the rule's list. It was not, so nothing changed.
- Verification: in `src/web`, `npm run format:check`, `npm run build` (library, signed-in bundle, SSR) and `npm test`
  pass. The page contract holds with no exemption, and 599 library specs and 10 application specs pass, each
  component's covering its keyboard use and states. Showcase screenshots in the light and dark themes, plus one at
  phone width, were reviewed. A checkout with `core.autocrlf=true` writes eight workspace files with CRLF, which
  fails `format:check` locally; the committed files are LF and CI's checkout is unaffected.

## RP.0.5 Sign-up and sign-in — MVP

```text
SCOPE: First prompt in the Identity service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: Sign-up and sign-in with email, Google and Apple, with sessions, email verification,
password reset, and MFA available to everyone and required for admin roles.
CONSTRAINT: service: Identity; AC-01; .claude/rules/auth.md; .claude/rules/external.md; add-external-integration
skill; NF-08.
RESTRICTION: Read what PantryPress and CreatorPantry already run first and reuse it. No password stored outside
the identity service.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show what identity exists today and the share-or-build proposal; wait for
approval; implement; verify with tests for each sign-in method, reset, and an admin without MFA refused; report
anything that differs from what was asked.
```

- done
- Delivery note: the Identity service exists (`src/Services/Identity`, schema `identity`), the gateway owns the browser
  session, and the signed-in app has the account pages. Eight decisions are recorded in
  `docs/architecture-decisions/rp-0-5-identity.md` (PC-31..PC-38). What differs from what was asked:
  - **Local email-and-password accounts only; no Google or Apple sign-in** (PC-31, the owner's choice). AC-01's
    external logins are set aside; `CLAUDE.md` and `.claude/rules/auth.md` are amended, and
    `docs/requirements/requirements.md` is left as the owner wrote it.
  - **No MFA anywhere, admin roles included** (PC-32, the owner's choice), setting aside AC-01's and NF-08's MFA for
    admins. So the verification's "an admin without MFA refused" has no test: there is nothing to refuse.
  - **Email through Mailpit** (PC-33, the owner's choice): Identity sends its three account emails itself over SMTP to
    the AppHost's `mail` resource, queued off the request, rather than as a command to a Notifications service that
    does not exist yet.
  - **Nothing to reuse** (PC-34): PantryPress runs its own identity and rejects sharing one; CreatorPantry has email
    and password only. CreatorPantry's gateway session and account rules are copied; Identity is built here.
  - **More than one service's worth of change.** The gateway gained its session routes (`/bff/…`), a Redis ticket
    store and the per-service user token on proxied routes (PC-35). BuildingBlocks gained the OpenAPI document and
    its snapshot guard (PC-37), the key-encryption rule (PC-38), and a narrow allowance in the schema guard for EF's
    seed read of `[sys].[identity_columns]` (PC-36). Every service's guard tests now include `ProblemCatalogTests`
    and `OpenApiContractTests`.
  - **The account pages** (sign in, sign up with "Check your email", confirm, forgot, reset, change password) sit
    under `/app/account/…` in an `AccountFrameComponent`, because there is no signed-in shell yet; the start page
    says who is signed in.
  - **The samples are deleted** (PC-24), and with them the emulator-level proof of duplicate and poison delivery;
    `BuildingBlocks.Tests` still covers both in-process, and an end-to-end messaging journey returns with the first
    service that publishes (RP.5.1).
  - **The end-to-end fixture was not isolating its containers**: under Aspire 17 SQL stayed persistent between runs,
    and the storage emulator mounted the developer's own volume. It now walks every container-backed resource and
    sets the session lifetime outright. The storage emulator still keeps a persistent container name between journey
    runs (on an anonymous volume, not the developer's); nothing stores blobs yet.
- Review: `@integration-reviewer` found one blocker and five warnings; all are fixed or accepted with a reason in
  PC-38. Fixed: key rings encrypted at rest (a host outside Development refuses to start without the certificate);
  email queued so no request waits on SMTP and timing does not reveal an account; one link of each kind a minute per
  account; TLS required for SMTP with credentials; a wrong current password counts toward lockout; display names
  refuse format characters; `returnUrl` is an allowlist; and tests for the staleness bound, a refused check, the
  SMTP endpoint and headers. Writing the test for "each sign-in gets a new session" found a defect the review had
  passed: signing in again reused the old session's ticket key, so the old cookie opened the new session; it is
  fixed. Accepted: lockout as a lever to lock someone out (now stated in `auth.md`), sign-in's one-round-trip timing
  difference, and the internal token endpoint's plain HTTP (RP.0.3's known gap).
- Verification: `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` clean; tests —
  77 BuildingBlocks, 56 Identity (sign-up, confirmation, sign-in, lockout, reset, change, two-account isolation, the
  OpenAPI snapshot, the internal route accepting the gateway alone), 135 platform (the session, antiforgery, the user
  token, the rate limit, the application model), and 3 journeys in `tests/PantryCooks.EndToEnd` on SQL Server 2025,
  Redis, the Service Bus emulator and Mailpit (sign up, confirm from the email Mailpit holds, sign in, read the
  account, sign out; a reset ending a session signed in elsewhere; the internal routes unreachable from a browser).
  In `src/web`, `npm run build`, `npm run format:check` and `npm test` (page contract, 599 library and 37 app specs)
  pass. `aspire start` brings every resource healthy, the migration service applies Identity's migration and exits 0,
  and through the gateway the sign-up page is served, a sign-up is answered 202 and its confirmation email arrives in
  Mailpit. The CI workflow has not run on GitHub.

## RP.0.6 One account across the Pantry family — MVP

```text
SCOPE: Write the decision record for one account across PantryPress, CreatorPantry and PantryCooks (shared
Identity, an OIDC provider, or account linking by verified email), with what each needs from the other two
products, and reserve a stable external account id on PantryCooks accounts so a later link needs no migration.
CONSTRAINT: service: Identity; PF-01; builds on RP.0.5 (AC-01); .claude/rules/auth.md.
RESTRICTION: Build nothing B-13 forbids (no OIDC server, no OAuth clients) until the owner approves the record.
A product never reads another's tables.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the options with their cost and risk; wait for approval; implement; verify
with a review of the record by the owner; report anything that differs from what was asked.
```

- done
- Delivery note: the record is `docs/architecture-decisions/rp-0-6-pantry-family-identity.md` (PC-39 to PC-42). The
  owner chose **linking by verified email** over a shared Identity store and over an OIDC provider, and chose to
  reserve the account's **own `AccountId`** as the family subject rather than add a second column. What differs from
  what was asked, or is worth knowing:
  - **PF-01's wording is only partly met, by the owner's choice.** Linking delivers one *identity*, not one
    *sign-in*: a person still signs in to each product. True single sign-on needs an authorization server, which
    B-13 forbids and which this record defers to one of its own. `CLAUDE.md` and `.claude/rules/auth.md` now say
    "one identity, not one sign-in" so no later prompt reads PF-01's MVP tag as licence to build sign-on.
  - **The reservation is a form and a set of invariants, not a column.** Reusing `AccountId` means there is no new
    identifier to migrate to, so `PantryFamilyAccount` (in `Identity.Contracts`) fixes the one spelling a subject
    takes outside the product and the three invariants behind it — assigned once, never moved, never reissued. The
    record states the costs the owner accepted: the internal key is now also an external subject, a v7 `Guid` leaks
    its account's creation time, and it can never be re-keyed.
  - **One migration, which the prompt did not ask for in those words** (`ReserveFamilySubject`): `EmailIndex` on
    `identity.Accounts` is now unique and filtered. Linking joins accounts on a confirmed address, and that
    uniqueness was riding on `UserNameIndex` because the user name is the email — Identity's own `EmailIndex` is not
    unique and its check runs only in `UserManager`. Without this, the record that designs linking would have needed
    exactly the migration PF-01 asked us to avoid.
  - **PC-34 is corrected.** Its conclusion holds, but PantryPress's rejection of a shared account lives in BIZ-010
    and in ADR 0015's context and rejected options, not in an identity ADR's decision, and it has only ever
    considered PantryPress and CreatorPantry: **no PantryPress record mentions PantryCooks at all.** CreatorPantry's
    B-13 says nothing about cross-product sign-on.
  - **Sharper constraints than the prompt assumed**, found by reading both siblings: PantryPress's ADR 0001 forbids
    any runtime call to a sibling, so an authority hosted by a product would stop PantryPress signing anyone in
    alone; no cookie may be scoped above a host in any of the three, so a family sign-in could only be a redirect or
    token flow; and PantryPress lets an unconfirmed account sign in, so the link scheme requires `EmailConfirmed` on
    both sides rather than a matching address.
  - **Nothing cross-product is built** (PC-42): no link record, no route, no event, no token claim, no sibling
    client, and no subject is exposed anywhere — a test holds that the account a person reads carries no id.
    B-13 and PC-12 stand, and the baseline's O-01 and O-03 are updated to say so.
  - **Work the siblings need is named, not done**: PantryPress needs an outbound author identity and amendments to
    BIZ-010 and ADR 0015; CreatorPantry needs a stable creator identity, a published-author projection, and the same
    unique-address index. Each is that product's own record.
- Review: `@integration-reviewer` found **two blockers, both in what the record claimed rather than in the code**,
  and both are fixed:
  - **"The subject is exposed nowhere" was false.** The gateway already carries `AccountId` as the `sub` of every
    user token and as `NameIdentifier` in the session ticket (RP.0.5's design). PC-42 now states exactly where the
    id does appear inside the platform and what is genuinely kept clean of it — the browser, every public and
    account response, every event, and any sibling product — and `auth.md`, the `Account` doc comment, the
    `PantryFamilyAccount` doc comment and the test's own summary are corrected to match. The practical effect: the
    costs PC-40 records already apply internally today, which strengthens rather than weakens the case the record
    makes.
  - **"One *confirmed* address belongs to one account" overstated the index**, which is on the address whatever its
    confirmation state. More seriously, the reviewer found that a confirmation flag is not proof of ownership: an
    address can be squatted before its owner signs up, and a resend-confirmation request then mails a **live link
    for the squatter's account** to the owner's mailbox, so the owner's click confirms someone else's account. It
    predates RP.0.6 and the new index neither causes nor worsens it, but PC-39's whole premise rested on the
    unqualified claim. It is now a stated known gap, a named prerequisite of the linking record, and a rule in
    `auth.md`. **It is also a live weakness in Identity worth fixing on its own merits** — flagged for RP.0.8 or a
    hardening prompt, not silently absorbed here.
  - Warnings acted on: the record no longer claims all three reserved invariants are "held by tests" (only "never
    moves" is; the other two are enforced by shape and by documentation), and a `MigrationDriftTests` guard now
    fails if an EF configuration changes without a migration — the drift class that let the address index differ
    from the model in the first place. Warnings left for their own prompts, each named in the record: the
    change-of-address flow must move `UserName` and `Email` together and map the collision exception
    `AccountRepository` maps only on creation, and RP.0.8's erasure must free both normalized columns while keeping
    the id.
  - Confirmed clean by the review: nothing B-13 or PC-12 forbids was added; both snapshots are still accurate and
    needed no regeneration; no path accepts an account id from a request; and `PantryFamilyAccount` is strict — the
    reviewer compiled it and ran 19 cases, with braces, parentheses, the undashed form, padding, a trailing
    newline, non-hex letters, full-width digits, Unicode hyphens, `urn:uuid:`, the empty `Guid`, empty and null all
    refused, and no non-canonical string resolving to an account.
- Verification: `dotnet build -c Release` (warnings as errors) and `dotnet format --verify-no-changes` clean; tests —
  **72 Identity** (56 before, plus 15 for the subject's form, its invariants across a reset and a password change,
  one address refusing two accounts through the context rather than through `UserManager`, and the account response
  carrying no id, plus the migration-drift guard), 77 BuildingBlocks and 135 platform, all passing, and 3 journeys
  in `tests/PantryCooks.EndToEnd` on SQL Server 2025 — where the migration service logs
  `Applying migration '20261202163733_ReserveFamilySubject'` and sign-up, confirmation and sign-in pass after it, so
  the filtered unique index is verified on the real engine and not only on SQLite. No frontend change, so `src/web`
  is untouched.

## RP.0.7 Account preferences — MVP

```text
SCOPE: A preferences record (diets, allergens, dislikes, skill level, unit system, household size, default
store) and its settings page.
CONSTRAINT: service: Identity; AC-03; builds on RP.0.5 (AC-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; NF-09.
RESTRICTION: Diets and allergens are sensitive: never logged, never sent to an ad or analytics partner, never in
a URL.
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the model and the page; wait for approval; implement; verify with specs and
a test that sensitive fields never reach a log; report anything that differs from what was asked.
```

- done
- Delivery note: the record is `identity.AccountPreferences` (migration `20261202171230_AccountPreferences`), the
  routes are `GET` and `PUT /api/v1/me/preferences`, and the page is `/app/account/preferences`. What differs from
  what was asked, or is worth knowing:
  - **The diet and allergen vocabulary is in Identity, deliberately and temporarily** (the owner's choice when the
    model was shown). Catalog owns `DietaryTag` and `Allergen` as platform reference data, and Catalog does not
    exist until RP.0.9 — but an account has to be able to say "no peanuts" before there is a recipe to say it
    about. `Managers/Preferences/PreferenceVocabulary` holds ten diet keys and the fourteen allergens the EU
    requires declared (a superset of the United States' nine), validates every key, and is served to the page
    inside the `GET` response as `options`, so the page holds no vocabulary of its own. When Catalog lands,
    Identity validates against a projection of its terms and that file is deleted; the stored keys are the slugs
    Catalog's starter catalogue will use, so no value has to be rewritten.
  - **Household size is the account's own answer**, not the size of a household: shared households and their
    membership are the Household service's (RP.5.1). **Default store is free text** until Commerce owns grocery
    partners and their stores, where a store becomes an integration record rather than a column here.
  - **No `AccountPreferencesChanged` event**, though `.claude/rules/services.md` names one. There is no consumer,
    and the emulator refuses a topic with no subscription (PC-18), so `identity-events` cannot be declared yet; a
    test holds that a save writes nothing to the outbox. When the first consumer exists the event carries the
    units, the skill level and the household size and **no diet, allergen or dislike** — only Identity, Household
    (with consent) and AI (per call) may ever hold those.
  - **Concurrency is a `version` in the body, not an `ETag` and `If-Match`.** It meets api-contract.md's
    "equivalent explicit check" and the owner approved it with the model, but the v1 mobile apps cannot be
    updated in step with the API: if they want the HTTP precondition instead, that is a decision record and a
    change made before they ship, not after.
  - **One sensitive field is checked in the browser**, against the rule that the browser does no domain
    arithmetic: a household size that is not a whole number is refused on the page. `householdSize` is an `int` on
    the wire, so a fraction cannot be refused by field — the body would not deserialize and the answer would be
    about the body rather than about that control.
  - **The three lists must be sent on every save.** A `PUT` replaces, and a list left out is refused rather than
    read as "none", because absence read as absence of an allergen is exactly what `.claude/rules/recipes.md`
    forbids. Stating absence works: an empty list clears.
  - **One fix outside this prompt's scope, in BuildingBlocks**, which this prompt surfaced: `ProblemResults`
    `MalformedRequest` copied the model binder's own messages into the problem body, and the framework's message
    for a JSON type error carries the fully-qualified name of the ViewModel it was binding and the byte offset it
    stopped at. It now names the fields the binder could not read and replaces every message with one fixed
    sentence. RP.0.7 is the first route with a typed body field, which is how a shipped violation of
    api-contract.md's "problem bodies never carry exception text" came to light; it applied to every service.
- Review: `@api-contract-checker` found two blockers and seven warnings; all are fixed or accepted with a reason
  above.
  - **Blocker: an omitted list was silently read as empty**, so a client that left `allergens` out cleared the
    account's allergens — and the test helper hid it by defaulting every list to empty, so no test ever sent one
    absent. Every part of the record is now required on a save, with a field error naming what was left out and
    nothing written; a theory covers each of the five, and a separate test covers an empty list meaning none.
  - **Blocker: "Reload latest" discarded the person's unsaved edits**, against `.claude/rules/frontend.md`'s rule
    that an unsaved edit survives a recoverable error. A conflict now keeps every field as it was and offers two
    named choices — **Keep my changes**, which takes the newer version and leaves the form alone so the next save
    is accepted, and **Discard mine and show the latest** — with the notice saying in words that keeping them
    writes over what was saved elsewhere, so nothing is overwritten silently either.
  - Warnings acted on: the malformed-body leak above; the EF converters for the units and the skill level now
    throw on a stored value outside their list, which is what their comment already claimed (they had read as the
    first option, silently turning a person's metric setting into US); the browser's decoder now requires the
    chosen units and skill level to be among the lists sent with them, so a server that disagrees with itself is a
    refusal rather than a form with nothing selected; a new test holds every `/api` route's header transforms
    identical, so the copied block cannot drift; and tests were added for each gap the review named.
  - **Writing the review's test for the whole-number rule found a defect the review had passed**: `ngModel` on a
    `type="number"` control emits a number, so the string signal held a number and `submit()` threw on `.trim()`.
    Any person who typed a household size would have pressed Save and had nothing happen, with no message. The
    value is now normalised at the boundary.
  - Accepted with the reason stated above: the body `version` rather than an `ETag`, and the vocabulary's home
    until RP.0.9.
- Verification: `dotnet build -c Release` (warnings as errors) and `dotnet format --verify-no-changes` clean;
  tests — **103 Identity** (72 before, plus 31 for the defaults, a round trip, replace-not-merge, each refused
  field, de-duplication, the five omitted parts, an empty list, the stale save, two-account isolation, a caller
  that is not a user, an account id in the body changing nothing, `no-store` on both answers, no account id in
  the response, no outbox row, the unreadable body naming the field and not the server, and the regenerated
  OpenAPI snapshot), 77 BuildingBlocks and **140 platform** (135 before, plus the route table naming its service,
  its rate-limit policy, its stripped antiforgery header and its transforms matching every other `/api` route),
  all passing. **4 journeys** in `tests/PantryCooks.EndToEnd` on SQL Server 2025, Redis, the Service Bus emulator
  and Mailpit, where the migration service logs `Applying migration '20261202171230_AccountPreferences'` and the
  new journey then signs an account in through the gateway, reads its defaults, saves, reads back, is refused for
  a stale version and for an incomplete body, and finds a second account reading only its own defaults and a
  visitor refused. In `src/web`, `npm run build`, `npm run format:check` and `npm test` pass: the page contract
  with no new exemption, 599 library specs and **48 app specs** (37 before, plus 11 for this page). The OpenAPI
  diff is additive — two paths and three schemas, nothing renamed or removed. `aspire run` was not started by
  hand for this prompt; the end-to-end fixture brings the same application model up.

## RP.0.8 Consent, data export and account deletion — MVP

```text
SCOPE: A consent banner and record; a data export (one archive of everything the account owns); an account
deletion that erases or anonymizes every row the account owns.
CONSTRAINT: service: Identity; AC-05, NF-09; builds on RP.0.7 (AC-03); .claude/rules/tenancy.md (household is
the tenant for shared data); .claude/rules/backend.md, api-contract.md; add-endpoint skill.
RESTRICTION: Deletion lists every table it touches, and a test fails when a new account-owned table is missing
from the list. No sale or sharing of personal data.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the consent states, export contents and deletion table list; wait for
approval; implement; verify with tests for export completeness, deletion and the new-table guard; report
anything that differs from what was asked.
```

- done
- Delivery note: the records are `identity.AccountConsentDecisions` and `identity.AccountExports` (migration
  `20261202182023_DataRights`, which also adds `Accounts.DeletedAt`); the routes are `GET`/`PUT
  /api/v1/me/consent`, `GET /api/v1/consent-policy`, `POST /api/v1/me/exports`, `GET
  /api/v1/me/exports/{exportId}`, `GET /api/v1/me/exports/{exportId}/archive` and `POST
  /api/v1/account/deletions`; the page is `/app/account/privacy` and the banner is in the application root. What
  differs from what was asked, or is worth knowing:
  - **The three choices the owner made when the design was shown.** Deletion is **immediate** rather than a
    30-day grace period, because a grace period needs the durable-job infrastructure that does not exist yet.
    The archive is **built from the live rows when it is downloaded** rather than snapshotted at request time,
    so one account's diets and allergens are never copied into a second place at rest that no scheduled job
    sweeps up — the cost, stated in the archive's own README, is that it holds the data as it stands at download.
    All three purposes ship (`analytics`, `advertising`, `marketing-email`), because RP.0.11 and ED-10 both say
    they build on this record.
  - **Consent is one append-only table**, not a current-state table plus a history. The latest row per purpose
    *is* the current state, and the rest is the proof of when consent was given and withdrawn that GDPR Article 7
    asks for. An answer identical to the one standing writes nothing, so the record keeps the instant the person
    actually decided rather than the instant a page last confirmed it for them, and a toggled switch cannot grow
    the table.
  - **A purpose with no answer reads as refused, and `essential` is not a choice.** A `PUT` must carry every
    optional purpose — one left out is refused, not read as a refusal, for the same reason RP.0.7 refuses an
    omitted allergen list. `essential` (the session cookie and its antiforgery token) is stated in words and
    refused as an input. The **policy version** is part of every decision: raising
    `ConsentVocabulary.PolicyVersion` makes every earlier answer read as undecided and the banner ask again.
  - **There is no "do not sell or share" switch**, and that is deliberate: PantryCooks sells and shares nothing,
    so the CCPA right is met by the statement on the page rather than by a choice that would always have one
    answer.
  - **One route the prompt did not ask for: `GET /api/v1/consent-policy`, anonymous.** The banner has to ask a
    visitor who has no account, and record their answer against the version of the policy they were shown. Public
    pages are server-rendered with no session and the gateway forwards no cookie to the SSR host, so the server
    cannot know what this visitor chose and must not — a page that varied by choice could not be cached for
    everyone. Without this route the browser would have had to keep its own copy of the policy version, which
    would drift from the server's the first time the policy changed. It is the only Identity route a visitor with
    no session may read, and the only one that is cacheable.
  - **An anonymous visitor's answer lives in `localStorage`**, under one key, holding the purposes and the policy
    version and no identifier of any kind: nothing is recorded against a person who has not signed up. The two
    homes never copy from each other — the review below says why both directions are wrong. `ConsentService`
    watches the session's own signal, so signing in makes the account's record the answer and signing out takes
    it and the browser's copy away; the next person at a shared keyboard inherits nobody's choices.
  - **The banner is a new library part, `PcBannerComponent`**, because `position: fixed` in a feature stylesheet is
    a page-contract failure and a bar about the *site* rather than the page is a shape the library did not have.
    It is deliberately not a dialog: no scrim, no focus trap, nothing made `inert` and **no close control**, so the
    page under it stays readable and crawlable and the question can only be answered, never dismissed. "Accept
    all" and "Reject all" are drawn alike and sit next to each other.
  - **Deletion tombstones the `Accounts` row and erases everything else in one transaction.** The id and
    `DeletedAt` stay, because the id is the account's Pantry family subject and must never be issued to another
    person (PC-40); every personal column is cleared, so the address is free to sign up with again — as a new
    account, with a new id, which an end-to-end journey proves. `AccountQueries.Living()` is the one definition of
    "an account that still exists", and every repository query and every `UserManager` lookup goes through it, so
    nothing reads a tombstone as an account.
  - **`RP.0.6`'s loose end was not a defect after all.** Its review left "RP.0.8's erasure must free both
    normalized columns while keeping the id", which implied `UserNameIndex` needed to become filtered before a
    second account could be deleted. It already was: EF Core's SQL Server convention adds `IS NOT NULL` to a
    unique index on a nullable column, and the initial migration shows it. The filter is now **stated** in
    `AccountConfiguration` with the reason, so turning the convention off cannot silently take it away, and a test
    deletes two accounts to prove it.
  - **`AccountDataMap` is the list the restriction asks for**, and three things read it — the erasure, every
    export manifest, and the answer the page shows before anything is deleted — so none keeps a list of its own.
    `AccountDataMapTests` compares it with the live model in both directions: a table added without a disposition
    fails, and so does a disposition for a table that no longer exists.
  - **No `AccountDeletionRequested` event, and no audit entry.** `.claude/rules/tenancy.md` makes deletion a
    choreographed workflow, but there is no second service that holds account data and the emulator refuses a
    topic with no subscription (PC-18); a test holds that the outbox stays empty, and the first service that
    stores account data adds the event, its subscription and that test's opposite in the same change. AD-09's
    admin audit log has no infrastructure yet, so the tombstone and its `DeletedAt` are the whole record of the
    deletion.
  - **No scheduled sweep of expired exports**, for the same reason: an expired request is pruned when the account
    next asks for one. Each account may ask for ten in a day (`DataRightsPolicy`), counted from the rows the work
    writes inside its own filter, and the refusal carries the caller's own figures only.
  - **Two findings about things outside this prompt, both recorded in the journey rather than fixed.** After a
    deletion the browser cannot even sign itself out — the antiforgery token was bound to a session that no longer
    validates, so `POST /bff/sign-out` answers 400; it does not matter, because `SessionService.signOut` treats
    the page as signed out whatever the answer and the cookie left behind names a session the gateway will not
    revalidate, but clearing a cookie whose validation failed is the gateway's own business. And the end-to-end
    fixture now raises the edge's per-minute limits **for the test run only**: those limits are per client
    address, every journey is one address, and the suite was failing on the sign-in limit rather than on anything
    it was testing.
  - **Two improvements to shared test code this prompt forced.** `LinkFromEmailAsync` now takes an instant and
    reads only email sent after it: one address can hold two confirmation links once a deletion has freed it, and
    the older token is no longer good. `GatewayRouteTableTests` now holds every route's `RateLimiterPolicy` to a
    constant on `EdgePolicy`, which nothing checked — the table is configuration and the policies are code.
- Review: `@architecture-reviewer` found **three blockers and eleven warnings**. All three blockers and seven of
  the warnings are fixed; the rest are accepted with the reasons below.
  - **Blocker: consent was not kept in step with signing in and out.** `ConsentService.ensureRead()` is
    memoised, and nothing re-read it when the session changed, so an answer given *after* an in-app sign-in was
    written to `localStorage` instead of to Identity — the record of record simply missed it. Worse the other
    way: the service mirrored an account's answer into `localStorage` on every read, and after a sign-out that
    copy was read as the *next* visitor's own answer, so one person's grants followed another on a shared device.
    The service now watches the session's signal (one-way: the session knows nothing of consent) and re-reads on
    every change, forgetting both the record and the browser's copy on sign-out; **the mirror is gone**, so an
    account's answer is never written to a browser at all. Two specs cover the sign-in and the sign-out.
  - **Blocker: a browser's answer was saved into whichever account signed in next.** It was meant to spare
    people a second question; what it actually did was create a consent record without the account holder's act —
    on a shared device, possibly from someone else's answer — and record it as a `banner` decision timestamped
    now. That contradicts the premise that silence is never consent. It is gone: an account that has answered
    nothing is asked, even when this browser has answered.
  - **Blocker: the tombstone kept the join date** while `AccountDataMap` told the person it had been erased, and
    the test for "its id and nothing else" never checked the column. `CreatedAt` is now overwritten with the
    epoch (the column is required) and asserted.
  - **The erasure did not actually read the map**, though three comments said it did: it was four hand-written
    deletes, so a table added as `Erased` later would have been silently kept. The deletes are now one dictionary
    keyed by table name, and a new guard test holds its keys to the map's own `Erased` list in both directions.
  - **Warnings acted on:** the DataLayer no longer decides the export allowance, builds the archive, chooses who
    is emailed or returns a ServiceModel — Business sequences the password check, the erasure and the notice, and
    the DataLayer's operations decide nothing; the 429's `resetsAt` is computed from the **oldest** request still
    in the window rather than from now, which was overstating the wait, with a test for it; `forgetAccount()`
    touched `localStorage` with no platform check; the consent repository's unused `HistoryAsync` is deleted; and
    three pieces of copy that overclaimed are corrected — the deletion email and the page no longer say every
    device "has been signed out" (the gateway revalidates every few minutes, so "no device can use the account
    again" is what is true), the email no longer invites a reply to a no-reply address, and the archive's README
    no longer points at an announcement nothing sends.
  - **The banner could hide a focused control** at the foot of a page (WCAG 2.2, 2.4.11). It now marks the
    document while it shows, and `global.scss` turns that into `scroll-padding-block-end`, so tabbing to the last
    control on a page scrolls it above the bar; the mark is cleared when the bar goes and never set on the server.
  - **Accepted, with the reason:** the erasure's transaction and its list of cleared columns stay in the
    repository, because every statement in it is one EF operation on one context and the retrying execution
    strategy has to wrap the whole of it — moving it to the DataLayer would mean a `DbContext` there or a new
    unit-of-work abstraction, which is a larger change than this prompt should make. The export request is
    counted and inserted without serialising the two, and takes no idempotency key, so a double-click can spend
    two slots: an export row is tiny, the cap is a courtesy, and `api-contract.md` does not list exports among
    the commands that carry a key. The archive's download count counts fetches of a URL that appears in no link
    and no address bar. The deletion email's predecessor, the password-changed email from RP.0.5, carries the
    same "has been signed out" overclaim and is left alone as that prompt's text.
  - **One gap worth the owner's attention**, named by the review and left for the prompt that adds the deletion
    choreography: an export or a consent decision written in the same instant as the erasure can land after the
    children are deleted and survive against the tombstoned id. The window is milliseconds and needs the same
    person deleting and saving at once; the real fix is a `Deleting` state that refuses writes, which belongs with
    the `AccountDeletionRequested` workflow rather than beside it. The reviewer also holds that deviating from
    `.claude/rules/tenancy.md`'s choreography deserves a decision record rather than only a code comment — that
    is the owner's call, and this prompt did not ask for one.
- Verification: `dotnet build -c Release` (warnings as errors) and `dotnet format --verify-no-changes` clean;
  tests — **161 Identity** (103 before, plus 58 for the consent defaults, a recorded answer with its moment and
  place, an identical answer writing nothing, a withdrawal keeping the row that granted it, an older policy
  version reading as undecided, each of the five refused bodies, two-account isolation, the export's operation
  resource and its contents, the archive's five entries and their contents, an archive carrying no account id or
  credential, an account that saved nothing, an archive built at download, the download count, expiry, the daily
  cap and its figures, one account's export refused to another, the full erasure, the tombstone's every cleared
  column, a deleted account unreadable and unsignable, the freed address, two deletions, the other account
  untouched, a wrong password erasing nothing and counting toward lockout, the notice email, a mail server that is
  down not undoing the deletion, an empty outbox, the allowance resolving one window after the oldest request
  rather than one window from now, and the seven guard tests over `AccountDataMap` — one of which holds the
  erasure's own table list to it), 77
  BuildingBlocks and **149 platform** (140 before, plus two theories for each of the four new gateway routes and
  the test that every route's rate-limit policy is one the edge registers),
  all passing. **5 journeys** in `tests/PantryCooks.EndToEnd` on SQL Server 2025, Redis, the Service Bus emulator
  and Mailpit, where the migration service logs `Applying migration '20261202182023_DataRights'` and the new
  journey reads the policy with no session, records choices, downloads a real ZIP holding the account's own rows
  and not its id, deletes the account, finds its session and password dead, signs up again with the freed address
  as a new account, and leaves a second account's session and choices untouched. In `src/web`, `npm run build`,
  `npm run format:check` and `npm test` pass: the page contract with **no new exemption**, **604 library specs**
  (599 before, plus 5 for `pc-banner`) and **73 app specs** (48 before, plus 14 for the consent service and 11 for
  the privacy page). The OpenAPI diff is additive — six paths and ten schemas, nothing renamed or removed — and
  `events-v1.json` is still empty. `aspire run` was not started by hand; the end-to-end fixture brings the same
  application model up.

## RP.0.9 Canonical ingredient catalogue — MVP

```text
SCOPE: First prompt in the Catalog service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: A canonical ingredient entity (name, synonyms, plural, default aisle, density for
volume-weight conversion, allergen flags, nutrition key), a starter catalogue import, a free-text lookup
service, and the admin screen to edit them. Names and units are locale-ready.
CONSTRAINT: service: Catalog; AD-03, NF-12; .claude/rules/backend.md, api-contract.md; add-endpoint skill.
RESTRICTION: Platform data, not per-account. Never hard-deleted while referenced; merge instead. No allergen
without a source.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the entity, the starter data source and its license, and the lookup rules;
wait for approval; implement; verify with tests for synonyms, plurals, merging and an unknown ingredient; report
anything that differs from what was asked.
```

## RP.0.10 Shared ingredient and recipe schema contract — MVP

```text
SCOPE: Publish the canonical ingredient and recipe schema as a versioned contract package that PantryPress and
CreatorPantry consume.
CONSTRAINT: service: Catalog; PF-04; builds on RP.0.9 (AD-03); .claude/rules/api-contract.md.
RESTRICTION: Breaking changes need a new major version. The contract carries no account data.
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the package, its versioning and the consumers' upgrade path; wait for
approval; implement; verify with contract tests in this repo; report anything that differs from what was asked.
```

## RP.0.11 Event tracking and A/B flags — MVP

```text
SCOPE: A first-party event pipeline (view, search, save, plan, list, cart, cook, review) into a queryable store,
gated by consent, and an A/B flag service.
CONSTRAINT: service: BuildingBlocks (analytics events); NF-11; builds on RP.0.8 (NF-09);
.claude/rules/backend.md; add-background-job skill.
RESTRICTION: No event carries diet, allergen, health or free text. No consent means anonymous counts only. No
third-party tracker here.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the event catalogue and its fields; wait for approval; implement; verify
with tests that a sensitive field is refused and consent off sends no identifier; report anything that differs
from what was asked.
```

---

# Phase 1 — Recipes

## RP.1.1 Photo pipeline — MVP

```text
SCOPE: First prompt in the Media service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: Upload, virus scan, strip metadata, resize to responsive sizes in AVIF, WebP and JPEG,
store in blob storage behind a CDN, and serve with width descriptors. Used by recipes, reviews and profiles.
Video comes with ED-03.
CONSTRAINT: service: Media; NF-10; .claude/rules/media.md; add-media-feature skill.
RESTRICTION: Location metadata always stripped. Size and type limits enforced server-side. Nothing public before
its scan.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the stages and limits; wait for approval; implement; verify with tests for
each stage and a refused file; report anything that differs from what was asked.
```

## RP.1.2 Recipe core: title, slug, summary and media — MVP

```text
SCOPE: First prompt in the Recipes service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: The recipe aggregate root with title, unique stable slug, summary, hero image, gallery
and optional video reference, a migration and a read API.
CONSTRAINT: service: Recipes; RC-01; builds on RP.1.1 (NF-10); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; NF-13.
RESTRICTION: A renamed recipe keeps its old slug as a redirect. Images go through the photo pipeline only.
UTILIZATION: architecture-reviewer and api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the entity, indexes and read contract; wait for approval; implement; verify
with model-shape tests and slug redirect tests; report anything that differs from what was asked.
```

## RP.1.3 Ingredient and step groups — MVP

```text
SCOPE: Ingredient groups ("For the sauce") and step groups on the recipe, ordered, with names.
CONSTRAINT: service: Recipes; RC-03; builds on RP.1.2 (RC-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Group order is stable. A recipe with one group shows no group heading.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the model and rendering rule; wait for approval; implement; verify with
ordering tests; report anything that differs from what was asked.
```

## RP.1.4 Ordered steps with photos, timers and ingredient references — MVP

```text
SCOPE: Steps with text, optional photo, optional timer seconds, and references to the ingredient lines they use.
CONSTRAINT: service: Recipes; RC-04; builds on RP.1.3 (RC-03); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: A reference to a removed ingredient line is dropped with a warning, never left dangling.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the step model; wait for approval; implement; verify with tests for
references and timers; report anything that differs from what was asked.
```

## RP.1.5 Times, yield, servings and difficulty — MVP

```text
SCOPE: Prep, cook and rest time, computed total time, yield, serving count and difficulty.
CONSTRAINT: service: Recipes; RC-05; builds on RP.1.2 (RC-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Total time is computed, never entered. Servings are a positive whole number.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the fields and computation; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.1.6 Recipe taxonomy — MVP

```text
SCOPE: Cuisine, course, meal type, occasion, season, main ingredient, technique and equipment as managed
taxonomy terms on a recipe.
CONSTRAINT: service: Recipes; RC-06; builds on RP.1.2 (RC-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Terms come from the managed list only (AD-04 edits it); no free-text tags.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the taxonomy model and seed terms; wait for approval; implement; verify with
tests; report anything that differs from what was asked.
```

## RP.1.7 Author, source and test-kitchen status — MVP

```text
SCOPE: Author, source (community, editorial, PantryPress, imported) and test-kitchen status on a recipe.
CONSTRAINT: service: Recipes; RC-10; builds on RP.1.2 (RC-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Only the test-kitchen role sets "tested" (ED-01 adds the workflow). Imported recipes are never
public.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the fields and who may set each; wait for approval; implement; verify with
authorization tests; report anything that differs from what was asked.
```

## RP.1.8 Ingredient line parser — MVP

```text
SCOPE: Parse free text into quantity (whole, decimal, unicode and typed fractions, ranges), normalized unit,
canonical ingredient, preparation note and optional flag, with a confidence score; low confidence goes to a
person.
CONSTRAINT: service: Recipes; RC-02; builds on RP.0.9 (AD-03), RP.1.3 (RC-03); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Deterministic first. The original text is always kept beside the parse. AI suggestions arrive with
AI-04.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the grammar and the confidence rule; wait for approval; implement; verify
with a fixture of at least 300 real lines, reporting the share parsed without help; report anything that differs
from what was asked.
```

## RP.1.9 Diet and allergen tags — MVP

```text
SCOPE: Compute diet tags (vegetarian, vegan, gluten-free, dairy-free, low-carb, high-protein) and allergen flags
from canonical ingredients, recompute on edit, and allow an audited moderator override with a reason.
CONSTRAINT: service: Recipes; RC-07; builds on RP.1.8 (RC-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: An ingredient with unknown status makes the recipe "not confirmed" for that allergen, never "free
of" it. No health claim in any label.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the rule per tag and the unknown-status handling; wait for approval;
implement; verify with tests per tag, an unknown ingredient and an override; report anything that differs from
what was asked.
```

## RP.1.10 Recipe page with structured data — MVP

```text
SCOPE: The public recipe page as index.html lays it out, rendered by the SSR host, with schema.org Recipe
JSON-LD, canonical URL and Open Graph tags. Pantry, plan and list panels render as signed-out prompts until
their prompts ship.
CONSTRAINT: service: Recipes; RC-12; builds on RP.1.4 (RC-04), RP.1.5 (RC-05), RP.1.6 (RC-06), RP.1.9 (RC-07),
RP.1.7 (RC-10), RP.0.4 (NF-07); .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Readable with JavaScript off. Design-system components only.
UTILIZATION: design-review; playwright-cli at phone and desktop widths after implementation.
BEHAVIOR: Inspect what exists; show the component tree and the JSON-LD; wait for approval; implement; verify
with specs, and Google's Rich Results test passing on the seed recipes; report anything that differs from what
was asked.
```

## RP.1.11 Print view and save as PDF — MVP

```text
SCOPE: A print stylesheet and a "save as PDF" recipe card with title, ingredients, steps and source URL.
CONSTRAINT: service: web (SSR); CK-09; builds on RP.1.10 (RC-12); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: No ads, navigation or comments in print. Fits a letter or A4 page where the recipe allows.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the print layout; wait for approval; implement; verify with a print snapshot
per seed recipe; report anything that differs from what was asked.
```

## RP.1.12 SEO baseline — MVP

```text
SCOPE: XML sitemaps, robots rules, canonical URLs (including for syndicated content later), clean slugs, image
alt and dimensions, and Article and Video markup helpers for later prompts.
CONSTRAINT: service: web (SSR) and Recipes; NF-06; builds on RP.1.10 (RC-12); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills; .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Private, imported and AI-adapted recipes are never in a sitemap or indexable.
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the sitemap structure and canonical rules; wait for approval; implement;
verify with tests that private content is excluded; report anything that differs from what was asked.
```

## RP.1.13 Full-text search with typos and synonyms — MVP

```text
SCOPE: First prompt in the Search service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: A search index over title, ingredients, tags and authors with typo tolerance and
synonyms (courgette = zucchini), fed from the outbox, and the search page from search.html (results, sort,
active filters), minus pantry ranking.
CONSTRAINT: service: Search; SR-01; builds on RP.1.10 (RC-12), RP.0.9 (AD-03); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; add-aspire-resource skill; .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Index updates never run on a request thread. Only public recipes are indexed.
UTILIZATION: architecture-reviewer and design-review after implementation.
BEHAVIOR: Inspect what exists; show the engine choice with its cost, and the index schema; wait for approval;
implement; verify with relevance fixtures and the page specs; report anything that differs from what was asked.
```

## RP.1.14 Search performance budget — MVP

```text
SCOPE: A load test of search on a 1M-recipe synthetic index and the tuning to hold p95 under 300 ms.
CONSTRAINT: service: Search; NF-03; builds on RP.1.13 (SR-01); .claude/rules/backend.md.
RESTRICTION: The test runs in CI on a schedule, not on every commit.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the load profile; wait for approval; implement; verify with p50 and p95
reported; report anything that differs from what was asked.
```

## RP.1.15 Include and exclude ingredients — MVP

```text
SCOPE: Include and exclude ingredients in a search ("chicken, no mushrooms"), as token chips in the filters
panel.
CONSTRAINT: service: Search; SR-02; builds on RP.1.13 (SR-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Excluding an ingredient also excludes its synonyms.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the query model; wait for approval; implement; verify with tests and specs;
report anything that differs from what was asked.
```

## RP.1.16 Search facets — MVP

```text
SCOPE: Facets for time, rating, diet, allergen, cuisine, course, difficulty, equipment and calories (when
present), with counts, as search.html lays them out.
CONSTRAINT: service: Search; SR-03; builds on RP.1.13 (SR-01), RP.1.9 (RC-07); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Excluding an allergen also excludes recipes "not confirmed" for it. Counts reflect the other active
filters.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the facet list and count rules; wait for approval; implement; verify with
tests per facet and specs; report anything that differs from what was asked.
```

## RP.1.17 Home feed — MVP

```text
SCOPE: A home page with trending, seasonal, editor picks and a personalized "for you" row.
CONSTRAINT: service: Search; BR-01; builds on RP.1.13 (SR-01), RP.0.11 (NF-11); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: "For you" falls back to trending for a new or signed-out visitor. Trending is computed in the
Worker.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the rows and ranking inputs; wait for approval; implement; verify with specs
and ranking tests; report anything that differs from what was asked.
```

## RP.1.18 Category hubs — MVP

```text
SCOPE: Crawlable hubs for cuisine, ingredient and occasion, each with SEO landing copy and a recipe grid.
CONSTRAINT: service: Search; BR-02; builds on RP.1.16 (SR-03), RP.1.12 (NF-06); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Every hub has unique copy, never a bare list.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the hub template; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.1.19 Recipe box — MVP

```text
SCOPE: Save a recipe, organize saves into folders, and keep a private note per recipe; save buttons on the
recipe page and search cards.
CONSTRAINT: service: Recipes; BR-03; builds on RP.1.10 (RC-12), RP.1.13 (SR-01); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Private to the account. A deleted recipe stays in the box as "no longer available".
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the routes and states; wait for approval; implement; verify with isolation
tests between accounts; report anything that differs from what was asked.
```

---

# Phase 2 — Cooking experience

## RP.2.1 Scale servings — MVP

```text
SCOPE: A servings stepper that rescales every quantity and re-rounds to kitchen-friendly amounts.
CONSTRAINT: service: Recipes; CK-01; builds on RP.1.8 (RC-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: The server owns the rounding table (one versioned table) so web and apps agree. No "0.33 eggs".
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the rounding table; wait for approval; implement; verify with a fixture of
the seed recipes at 1, 2, 3, 4, 6 and 12 servings; report anything that differs from what was asked.
```

## RP.2.2 US and metric units — MVP

```text
SCOPE: A US / metric toggle on the recipe page, using weight for baking ingredients in metric.
CONSTRAINT: service: Recipes; CK-02; builds on RP.2.1 (CK-01), RP.0.9 (AD-03); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Conversion uses the catalogue's densities; an ingredient with no density keeps its volume and says
so.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the conversion rules; wait for approval; implement; verify with fixtures in
both systems; report anything that differs from what was asked.
```

## RP.2.3 Cook mode — MVP

```text
SCOPE: One step per screen, large type, swipe and keyboard to advance, screen wake lock, the step's ingredients
beside it.
CONSTRAINT: service: web (reads Recipes); CK-03; builds on RP.1.4 (RC-04); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: No ads in cook mode. Every control works without touch.
UTILIZATION: design-review; playwright-cli on a phone viewport after implementation.
BEHAVIOR: Inspect what exists; show the layout; wait for approval; implement; verify with specs for keyboard use
and wake lock; report anything that differs from what was asked.
```

## RP.2.4 Step timers — MVP

```text
SCOPE: Inline step timers, several at once, with notifications, shown in the recipe and in cook mode.
CONSTRAINT: service: web; CK-04; builds on RP.2.3 (CK-03); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Timers keep time when the tab is in the background or the screen locks, and say so where the
platform can't.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show timer behavior per platform; wait for approval; implement; verify with specs
for two timers at once; report anything that differs from what was asked.
```

## RP.2.5 Ingredient check-off — MVP

```text
SCOPE: Check off ingredients while prepping, as the mockup's checkbox rows do, kept for the session.
CONSTRAINT: service: web; CK-05; builds on RP.1.10 (RC-12); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Purely local state; nothing is sent to the server.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the interaction; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

---

# Phase 3 — Community and moderation

## RP.3.1 Admin audit log — MVP

```text
SCOPE: An append-only audit log of every admin and moderator action, with a read view for administrators.
CONSTRAINT: service: every service (BuildingBlocks audit); AD-09; .claude/rules/auth.md;
.claude/rules/backend.md, api-contract.md; add-endpoint skill.
RESTRICTION: Append-only at the database level. Admin routes need MFA.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the audit shape; wait for approval; implement; verify with tests that rows
cannot be changed; report anything that differs from what was asked.
```

## RP.3.2 Moderation queue — MVP

```text
SCOPE: First prompt in the Community service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: A queue for submissions, reviews, photos and reports, with approve, reject and
request-changes actions and reasons.
CONSTRAINT: service: Community; AD-02; builds on RP.3.1 (AD-09); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Nothing user-generated goes public without passing it. Every action is audited (AD-09).
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the queue states; wait for approval; implement; verify with tests per
transition; report anything that differs from what was asked.
```

## RP.3.3 AI gateway and safety guardrails — MVP

```text
SCOPE: First prompt in the AI service: create it with the add-service skill (projects, schema, topology, routes,
AppHost), then: The AI completion gateway (versioned prompt templates, structured output with one correction,
output-token ceilings, per-account metering against a configured allowance) and the guardrails every AI feature
uses: allergen warnings kept on adapted content, no medical claims, AI output labeled.
CONSTRAINT: service: AI; AI-09; .claude/rules/ai.md; add-ai-capability skill; CreatorPantry's AI gateway and
AP.2.x metering.
RESTRICTION: No provider call without a metered hold. Rates are configuration. Untrusted text is delimited in
every prompt. Allergens reach the guardrail but are never logged.
UTILIZATION: ai-safety-reviewer and architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show share-vs-adapt for CreatorPantry's gateway, the guardrail rules and the
allowance defaults; wait for approval; implement; verify with guardrail tests and one Live check; report
anything that differs from what was asked.
```

## RP.3.4 Moderation assist — MVP

```text
SCOPE: AI pre-scoring of queue items for spam, toxicity and duplicate recipes, ordering the queue and flagging.
CONSTRAINT: service: AI, results stored by Community; AI-07; builds on RP.3.2 (AD-02), RP.3.3 (AI-09);
.claude/rules/ai.md; add-ai-capability skill.
RESTRICTION: A person makes every decision; scores never publish or remove anything on their own.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the score fields and prompts; wait for approval; implement; verify with an
evaluation set and a test that no item publishes without a human; report anything that differs from what was
asked.
```

## RP.3.5 Recipe submission — MVP

```text
SCOPE: A guided submission form (details, ingredients with a live parse preview, steps, photos, tags) with
drafts, submitted to moderation, and a status the author can see.
CONSTRAINT: service: Recipes; CM-01; builds on RP.1.8 (RC-02), RP.3.2 (AD-02); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills; .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Nothing public before moderation. The author's original text is kept. Rate-limited per account.
UTILIZATION: design-review and api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the form steps and states; wait for approval; implement; verify with specs
for each step and a resumed draft; report anything that differs from what was asked.
```

## RP.3.6 AI help for submissions: tags, parsing and nutrition estimate — MVP

```text
SCOPE: On submission, AI proposes tags, parses lines the parser could not, and estimates nutrition, all shown to
the author to accept or change.
CONSTRAINT: service: AI, results stored by Recipes; AI-04; builds on RP.3.5 (CM-01), RP.3.3 (AI-09);
.claude/rules/ai.md; add-ai-capability skill.
RESTRICTION: Proposals only; the author or a moderator confirms. Estimates are labeled.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the prompts and the review UI; wait for approval; implement; verify with an
evaluation set; report anything that differs from what was asked.
```

## RP.3.7 Ratings and reviews — MVP

```text
SCOPE: 5-star ratings with optional written reviews, one per account per recipe and editable; average and count
on recipe pages and search cards.
CONSTRAINT: service: Community; CM-03; builds on RP.1.10 (RC-12), RP.3.2 (AD-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: An edit replaces the account's rating. Averages are maintained incrementally and reconciled
nightly. Reviews pass moderation first.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the aggregation and edit rule; wait for approval; implement; verify with
concurrency tests on the average; report anything that differs from what was asked.
```

## RP.3.8 "I made it" check-ins — MVP

```text
SCOPE: An "I made it" action with optional photos and note; the made-it count and a photo gallery on the recipe.
CONSTRAINT: service: Community; CM-04; builds on RP.3.7 (CM-03), RP.1.1 (NF-10); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Photos go through the pipeline and moderation. One check-in per account per recipe per day.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the flow and gallery; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

## RP.3.9 Public profiles — MVP

```text
SCOPE: Profiles with bio, avatar, recipes, reviews, made-it gallery, collections and a badges area.
CONSTRAINT: service: Community; CM-08; builds on RP.3.5 (CM-01), RP.3.8 (CM-04); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Only what the account chose to make public is shown.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the profile layout; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.3.10 Report, block and private profiles — MVP

```text
SCOPE: Report content and users, block a user, and a private-profile setting.
CONSTRAINT: service: Community; CM-13; builds on RP.3.9 (CM-08), RP.3.2 (AD-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: A private profile shows nothing beyond the display name. A blocked user sees none of the blocker's
content and cannot reply to it. Reports go to the moderation queue.
UTILIZATION: workspace-isolation-auditor (adapted for accounts) after implementation.
BEHAVIOR: Inspect what exists; show the visibility matrix; wait for approval; implement; verify with a test per
cell of the matrix; report anything that differs from what was asked.
```

---

# Phase 4 — Editorial and ads

## RP.4.1 Editorial CMS workflow — MVP

```text
SCOPE: First prompt in the Editorial service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: Editorial roles (writer, editor, test kitchen, publisher), drafts, scheduled publishing
and a workflow.
CONSTRAINT: service: Editorial; AD-01; builds on RP.3.1 (AD-09); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Scheduled publishing runs in the Worker. Every state change is audited.
UTILIZATION: architecture-reviewer and design-review after implementation.
BEHAVIOR: Inspect what exists; show the states and roles; wait for approval; implement; verify with tests per
transition; report anything that differs from what was asked.
```

## RP.4.2 Test-kitchen tested recipes — MVP

```text
SCOPE: A "Test-kitchen tested" badge with tester notes and the tested date, set through the workflow.
CONSTRAINT: service: Editorial; ED-01; builds on RP.4.1 (AD-01), RP.1.7 (RC-10); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Only the test-kitchen role sets it.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the badge and notes; wait for approval; implement; verify with authorization
tests; report anything that differs from what was asked.
```

## RP.4.3 Bylines and contributor profiles — MVP

```text
SCOPE: Editorial bylines and contributor profiles; PantryPress creators can be bylined.
CONSTRAINT: service: Editorial; ED-09; builds on RP.4.1 (AD-01), RP.3.9 (CM-08); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: A byline links to a profile only when it is public.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the byline rules; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.4.4 Articles with embedded recipe cards — MVP

```text
SCOPE: Articles (guides, roundups, technique, ingredient deep dives) built from blocks that embed live recipe
cards, server-rendered with Article markup.
CONSTRAINT: service: Editorial; ED-02; builds on RP.4.1 (AD-01), RP.1.12 (NF-06); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: An embedded card shows the recipe's live title, rating and image, never a stale copy.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the block set and page; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

## RP.4.5 Taxonomy and hub manager — MVP

```text
SCOPE: Admin screens for taxonomy terms (create, rename, merge, retire) and hub landing copy.
CONSTRAINT: service: Catalog; AD-04; builds on RP.1.6 (RC-06), RP.1.18 (BR-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: A merge rewrites references and redirects the old hub URL. A term in use is retired, never deleted.
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the operations; wait for approval; implement; verify with merge and redirect
tests; report anything that differs from what was asked.
```

## RP.4.6 Affiliate links — MVP

```text
SCOPE: First prompt in the Commerce service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: Affiliate links for equipment and specialty ingredients on recipes and articles, with
disclosure.
CONSTRAINT: service: Commerce; GR-09; builds on RP.1.10 (RC-12), RP.4.4 (ED-02); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Disclosure sits beside the links. Links carry no account data.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show placements and disclosure; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

## RP.4.7 Display ads — MVP

```text
SCOPE: Ad slots with reserved space, lazy loading and a per-page budget.
CONSTRAINT: service: Commerce; MN-01; builds on RP.1.10 (RC-12); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills; NF-02.
RESTRICTION: No ads in cook mode or inside ingredients or steps. No layout shift. Ads get no diet, allergen or
account data. Pages still meet Core Web Vitals with ads on.
UTILIZATION: design-review; Lighthouse after implementation.
BEHAVIOR: Inspect what exists; show slot placements and the budget; wait for approval; implement; verify with
Core Web Vitals reported before and after; report anything that differs from what was asked.
```

---

# Phase 5 — Lists, planning and the MVP gate

## RP.5.1 Households — MVP (moved from v1)

```text
SCOPE: First prompt in the Household service: create it with the add-service skill (projects, schema, topology,
routes, AppHost), then: A household (owner and members) that shares lists now and pantry and plans later; invite
by link or email, accept, leave and remove; every account has a personal household.
CONSTRAINT: service: Household; AC-02; builds on RP.0.5 (AC-01); .claude/rules/tenancy.md (household is the
tenant for shared data).
RESTRICTION: Every shared query is filtered by household and tested for isolation. Only the owner removes
members.
UTILIZATION: workspace-isolation-auditor (household) after implementation.
BEHAVIOR: Inspect what exists; show the tenancy rule and invite flow; wait for approval; implement; verify with
two-household isolation tests; report anything that differs from what was asked.
```

## RP.5.2 Add a recipe to a list — MVP

```text
SCOPE: Add a recipe's ingredients to a list in one tap, choosing which to include.
CONSTRAINT: service: Household; SL-01; builds on RP.5.1 (AC-02), RP.1.8 (RC-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Lists belong to a household.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.5.3 Merge duplicates across recipes — MVP

```text
SCOPE: Merge the same ingredient from several recipes into one line, converting units (2 cups + 250 ml milk =
one line).
CONSTRAINT: service: Household; SL-02; builds on RP.5.2 (SL-01), RP.2.2 (CK-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: No amount is ever lost; incompatible units stay as separate lines under one name.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the merge rules; wait for approval; implement; verify with merge fixtures;
report anything that differs from what was asked.
```

## RP.5.4 Group by aisle — MVP

```text
SCOPE: Group lines by aisle, with an aisle order the user can change per store.
CONSTRAINT: service: Household; SL-04; builds on RP.5.2 (SL-01), RP.0.9 (AD-03); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Unknown ingredients go to "Other", never hidden.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the aisle model; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.5.5 Multiple named lists — MVP

```text
SCOPE: Several named lists per household (weekly shop, Costco, party).
CONSTRAINT: service: Household; SL-05; builds on RP.5.2 (SL-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Deleting a list asks first.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the list switcher; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.5.6 Free-text and non-food items — MVP

```text
SCOPE: Add free-text and non-food items (paper towels, dish soap) to a list.
CONSTRAINT: service: Household; SL-07; builds on RP.5.2 (SL-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Free text is matched to an ingredient only when the user accepts the match.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the add field; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.5.7 Shared lists in real time — MVP

```text
SCOPE: Real-time sync of a household's lists across devices (add, check off, edit, reorder) with who-added
attribution and conflict rules.
CONSTRAINT: service: Household; SL-06, NF-05; builds on RP.5.2 (SL-01), RP.5.1 (AC-02); .claude/rules/tenancy.md
(household is the tenant for shared data); add-aspire-resource skill.
RESTRICTION: Changes reach other members in under 2 s. Two members checking one line at once leave it checked
once. Another household never receives an update.
UTILIZATION: architecture-reviewer and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the transport, conflict rules and latency test; wait for approval;
implement; verify with concurrency and isolation tests and the measured latency; report anything that differs
from what was asked.
```

## RP.5.8 Weekly meal plan calendar — MVP

```text
SCOPE: A weekly plan with breakfast, lunch, dinner and snack slots; drag or add recipes from anywhere; the "This
week's dinners" card.
CONSTRAINT: service: Household; MP-01; builds on RP.5.1 (AC-02); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: The plan belongs to the household.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the plan model and UI; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

## RP.5.9 Eating-out and skip markers — MVP

```text
SCOPE: Mark a slot as eating out or skipped.
CONSTRAINT: service: Household; MP-13; builds on RP.5.8 (MP-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: A marked slot adds nothing to a list.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the markers; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.5.10 Build the week's list from the plan — MVP

```text
SCOPE: One action turns the week's plan into shopping list lines (minus pantry stock once SL-03 ships).
CONSTRAINT: service: Household; MP-02; builds on RP.5.8 (MP-01), RP.5.3 (SL-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Idempotent: doing it twice does not double the list.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the build rule; wait for approval; implement; verify with an idempotency
test; report anything that differs from what was asked.
```

## RP.5.11 MVP release audit — MVP

```text
SCOPE: Audit everything Phases 0–5 delivered against every MVP requirement and NF: function, SEO, Core Web
Vitals, accessibility, security, privacy, isolation, and that seed content and success-metric targets are set.
CONSTRAINT: service: every service; all MVP IDs; NF-01..NF-13.
RESTRICTION: Report first; no unrelated redesign.
UTILIZATION: architecture-reviewer, api-contract-checker, workspace-isolation-auditor, integration-reviewer,
ai-safety-reviewer, design-review and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show findings ranked; wait for approval; implement; verify with the fixes, then
focused and end-to-end tests rerun, and a delivery note here; report anything that differs from what was asked.
```

---

# Phase 6 — Pantry

## RP.6.1 Pantry inventory by location — v1

```text
SCOPE: A household pantry with locations (pantry, fridge, freezer, spice rack, custom), each item a canonical
ingredient.
CONSTRAINT: service: Household; PN-01; builds on RP.5.1 (AC-02), RP.0.9 (AD-03); .claude/rules/tenancy.md
(household is the tenant for shared data); .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: The pantry belongs to the household.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the model and page; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.6.2 Pantry item details — v1

```text
SCOPE: Quantity, unit, purchase date, best-by date, optional price and store on each item.
CONSTRAINT: service: Household; PN-02; builds on RP.6.1 (PN-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Price and store are optional and private to the household.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the fields; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.6.3 Fast add — v1

```text
SCOPE: Type-ahead add, a staples quick-pick list and voice add.
CONSTRAINT: service: Household; PN-03; builds on RP.6.1 (PN-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: A staple takes no more than two taps. Voice is opt-in.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the add flows; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.6.4 Always-have staples — v1

```text
SCOPE: Mark staples (salt, oil) that never trigger a shopping need unless marked low.
CONSTRAINT: service: Household; PN-08; builds on RP.6.1 (PN-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: A staple marked low behaves like any low item until restocked.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the rule; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.6.5 Pantry match: recipe page and search ranking — v1

```text
SCOPE: A pantry-match service (have, low, missing, always per ingredient line) driving the recipe page's status
chips and "You have 9 of 12" banner with "Add missing to list", and search's "Cook from my pantry" switch and
per-card match bar, as the mockups show.
CONSTRAINT: service: Search; SR-04; builds on RP.6.1 (PN-01), RP.1.13 (SR-01), RP.1.10 (RC-12);
.claude/rules/backend.md, api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Matching runs on the server. Unit-incompatible amounts count as "have, amount unknown", never as
enough. Search stays under 300 ms at p95.
UTILIZATION: test-gap-analyzer and design-review after implementation.
BEHAVIOR: Inspect what exists; show the match rules and ranking formula; wait for approval; implement; verify
with fixtures and a latency test; report anything that differs from what was asked.
```

## RP.6.6 Lists subtract the pantry — v1

```text
SCOPE: List building subtracts what the pantry holds and shows "you have 1 of 3 needed".
CONSTRAINT: service: Household; SL-03; builds on RP.6.5 (SR-04), RP.5.3 (SL-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Unknown amounts are never subtracted.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the subtraction rule; wait for approval; implement; verify with fixtures;
report anything that differs from what was asked.
```

## RP.6.7 Barcode scan — v1

```text
SCOPE: Scan a barcode to add a packaged item with brand and size from a product database, learning
barcode-to-ingredient mappings.
CONSTRAINT: service: Household; PN-04; builds on RP.6.1 (PN-01); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Decide the data source with the owner first. An unknown barcode asks the user and is remembered for
that household until reviewed.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the data source options with coverage and cost; wait for approval;
implement; verify with recorded fixtures; report anything that differs from what was asked.
```

## RP.6.8 Receipt scan — v1

```text
SCOPE: Photograph a receipt; OCR and AI extract lines into proposed pantry items for review.
CONSTRAINT: service: Household, extraction by AI; PN-05; builds on RP.6.1 (PN-01), RP.3.3 (AI-09);
.claude/rules/ai.md; add-ai-capability skill.
RESTRICTION: Nothing is added without review. The image is deleted after extraction unless kept.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the extraction schema and review screen; wait for approval; implement;
verify with an evaluation set of receipts with accuracy reported; report anything that differs from what was
asked.
```

## RP.6.9 Auto-add from checked-off lists — v1

```text
SCOPE: Checking off a list line (and later a delivered order) offers to add it to the pantry.
CONSTRAINT: service: Household; PN-06; builds on RP.6.1 (PN-01), RP.5.7 (SL-06); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: An offer, never silent.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.6.10 Auto-deduct when cooked — v1

```text
SCOPE: Marking a recipe cooked proposes the deductions, which the user confirms or edits.
CONSTRAINT: service: Household; PN-07; builds on RP.6.5 (SR-04), RP.2.3 (CK-03); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Always confirmed. A quantity never goes below zero; an over-deduction empties the item and says so.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests for partial and
over-deduction; report anything that differs from what was asked.
```

## RP.6.11 Notification center — v1

```text
SCOPE: First prompt in the Notifications service: create it with the add-service skill (projects, schema,
topology, routes, AppHost), then: A notification center with push and email channels and per-type controls
(replies, followers, expiring items, plan reminders).
CONSTRAINT: service: Notifications; AC-04; builds on RP.0.5 (AC-01); add-notification skill;
.claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Every type can be turned off. Email honors unsubscribe at once.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the types, channels and settings; wait for approval; implement; verify with
opt-out tests; report anything that differs from what was asked.
```

## RP.6.12 Expiring-soon alerts — v1

```text
SCOPE: Expiring-soon alerts with "use it up" recipe suggestions (the mockup's card).
CONSTRAINT: service: Household; PN-09; builds on RP.6.2 (PN-02), RP.6.11 (AC-04), RP.6.5 (SR-04);
add-background-job skill.
RESTRICTION: One alert per item per expiry, batched daily.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the alert copy and timing; wait for approval; implement; verify with
once-only tests; report anything that differs from what was asked.
```

## RP.6.13 Low-stock thresholds — v1

```text
SCOPE: A threshold per item that adds it to the shopping list when stock falls below it.
CONSTRAINT: service: Household; PN-10; builds on RP.6.2 (PN-02), RP.5.2 (SL-01); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Adds once per crossing, not on every change below it.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the rule; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.6.14 Shared household pantry sync — v1

```text
SCOPE: Real-time sync of the household pantry on the list transport, with offline edits merged on reconnect.
CONSTRAINT: service: Household; PN-11; builds on RP.6.1 (PN-01), RP.5.7 (SL-06); .claude/rules/tenancy.md
(household is the tenant for shared data).
RESTRICTION: Concurrent quantity edits merge as deltas, never last-write-wins on a total.
UTILIZATION: workspace-isolation-auditor (household) and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the merge rule; wait for approval; implement; verify with offline and
concurrency tests; report anything that differs from what was asked.
```

---

# Phase 7 — AI features

## RP.7.1 Kitchen assistant on a recipe — v1

```text
SCOPE: A chat panel on each recipe answering questions about it ("Can I use yogurt instead of sour cream?",
"Make it for 2"), grounded in the recipe, its tweaks and the substitution table.
CONSTRAINT: service: AI; AI-01; builds on RP.3.3 (AI-09), RP.1.10 (RC-12); .claude/rules/ai.md;
add-ai-capability skill.
RESTRICTION: Answers cite what they rest on. A substitution that breaks the user's allergens is refused with the
reason. Labeled AI.
UTILIZATION: ai-safety-reviewer and design-review after implementation.
BEHAVIOR: Inspect what exists; show the prompt, grounding and UI; wait for approval; implement; verify with an
evaluation set with the grounded-answer rate; report anything that differs from what was asked.
```

## RP.7.2 "What can I make?" — v1

```text
SCOPE: Rank existing recipes by pantry match with optional time, diet and mood inputs, with an AI re-rank of the
top candidates.
CONSTRAINT: service: AI; AI-02; builds on RP.6.5 (SR-04), RP.3.3 (AI-09); .claude/rules/ai.md; add-ai-capability
skill.
RESTRICTION: Only existing recipes; nothing generated. Diets and allergens filter before ranking.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the ranking pipeline; wait for approval; implement; verify with an
evaluation set; report anything that differs from what was asked.
```

## RP.7.3 Recipe adaptation — v1

```text
SCOPE: Adapt a recipe (vegan, gluten-free, lower-sodium, air-fryer) into a private, labeled variant in the
recipe box.
CONSTRAINT: service: AI; AI-03; builds on RP.3.3 (AI-09), RP.1.19 (BR-03); .claude/rules/ai.md;
add-ai-capability skill.
RESTRICTION: Private and labeled AI-adapted; never tested, indexed or in public search unless the owner rules
otherwise. Allergen warnings carry over.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the schema, labels and the public-search question for the owner; wait for
approval; implement; verify with an evaluation set per adaptation; report anything that differs from what was
asked.
```

## RP.7.4 Review summary — v1

```text
SCOPE: An AI summary at the top of reviews ("what most cooks changed"), refreshed as reviews arrive.
CONSTRAINT: service: AI; AI-05; builds on RP.3.7 (CM-03), RP.3.3 (AI-09); .claude/rules/ai.md; add-ai-capability
skill.
RESTRICTION: It only states what reviews say, and is labeled.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the prompt and refresh rule; wait for approval; implement; verify with an
evaluation set; report anything that differs from what was asked.
```

## RP.7.5 Paste or import text into a submission — v1

```text
SCOPE: A paste-or-import box on the submission form that drafts a structured recipe for the author to edit.
CONSTRAINT: service: Recipes; CM-02; builds on RP.3.5 (CM-01), RP.3.3 (AI-09); .claude/rules/ai.md;
add-ai-capability skill.
RESTRICTION: The author confirms every field and the draft still goes through moderation.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with an evaluation set;
report anything that differs from what was asked.
```

---

# Phase 8 — Lists and planning, v1

## RP.8.1 Lines remember their recipes — v1

```text
SCOPE: Each line remembers which recipes it came from; removing a recipe removes its lines.
CONSTRAINT: service: Household; SL-08; builds on RP.5.3 (SL-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Never removes an amount another recipe or the user also added.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the provenance model; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.8.2 Offline lists in store — v1

```text
SCOPE: Lists work offline and sync on reconnect.
CONSTRAINT: service: Household; SL-09; builds on RP.5.7 (SL-06); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Offline edits merge by the SL-06 rules.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the offline store; wait for approval; implement; verify with offline tests;
report anything that differs from what was asked.
```

## RP.8.3 Preferred brand and size — v1

```text
SCOPE: A preferred brand and size per item, carried into grocery orders later.
CONSTRAINT: service: Household; SL-11; builds on RP.5.2 (SL-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Per household.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the field; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.8.4 Recurring items — v1

```text
SCOPE: Items that reappear every week or month.
CONSTRAINT: service: Household; SL-13; builds on RP.5.5 (SL-05); add-background-job skill.
RESTRICTION: A recurring item already on the list is not added twice.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the schedule; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.8.5 Household profile — v1

```text
SCOPE: Members, servings per meal, and each member's diets, allergens and dislikes, used by plans, lists and AI.
CONSTRAINT: service: Household; MP-03; builds on RP.5.1 (AC-02), RP.0.7 (AC-03); .claude/rules/tenancy.md
(household is the tenant for shared data).
RESTRICTION: A member's allergens are visible to the household only with that member's consent; AC-03's
sensitive-data rules apply.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the model and consent rule; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.8.6 Plan AI: candidate re-rank and explanations — v1

```text
SCOPE: The AI step plan generation and swaps share: re-rank candidate recipes against the household's goals and
explain each pick in a line.
CONSTRAINT: service: AI, used by Household; AI-06; builds on RP.3.3 (AI-09), RP.8.5 (MP-03);
.claude/rules/ai.md; add-ai-capability skill.
RESTRICTION: It ranks existing recipes only; allergens are filtered before it sees anything.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the prompt and inputs; wait for approval; implement; verify with an
evaluation set; report anything that differs from what was asked.
```

## RP.8.7 Generate a week's plan — v1

```text
SCOPE: Generate a plan from goals (time per night, budget, diets, variety, use the pantry first).
CONSTRAINT: service: Household; MP-04; builds on RP.8.6 (AI-06), RP.6.5 (SR-04), RP.5.8 (MP-01);
.claude/rules/backend.md, api-contract.md; add-endpoint skill.
RESTRICTION: Every member's allergens are hard constraints. The user accepts the plan before anything reaches a
list.
UTILIZATION: ai-safety-reviewer and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the constraint solver and the AI step; wait for approval; implement; verify
with constraint tests and an evaluation set; report anything that differs from what was asked.
```

## RP.8.8 Swap one meal — v1

```text
SCOPE: Swap a single meal for alternatives that meet the same constraints.
CONSTRAINT: service: Household; MP-05; builds on RP.8.7 (MP-04); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Same hard constraints as MP-04.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the swap UI; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.8.9 Leftover planning — v1

```text
SCOPE: Cook once and schedule the leftovers later in the week.
CONSTRAINT: service: Household; MP-06; builds on RP.5.8 (MP-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Leftovers add nothing to the list.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.8.10 Plan templates — v1

```text
SCOPE: Save a week as a template, reuse it, and share it publicly.
CONSTRAINT: service: Household; MP-10; builds on RP.5.8 (MP-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: A public template shows recipes only, never household details.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.8.11 Shared household plan — v1

```text
SCOPE: Comments on plan slots and a "who's cooking" assignment.
CONSTRAINT: service: Household; MP-11; builds on RP.5.8 (MP-01), RP.5.1 (AC-02); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Visible to the household only.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the UI; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.8.12 Calendar export and prep reminders — v1

```text
SCOPE: iCal and Google Calendar export, plus reminders to thaw or marinate.
CONSTRAINT: service: Household; MP-12; builds on RP.5.8 (MP-01), RP.6.11 (AC-04); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Calendar links are secret and revocable.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the feed and reminders; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

---

# Phase 9 — Grocery commerce

## RP.9.1 Grocery partner decision and gateway — v1

```text
SCOPE: Read each candidate partner's current developer documentation (Instacart, Walmart, Kroger, Amazon Fresh),
record which to launch with and their terms, and add an application-owned grocery gateway interface with the
first partner's adapter.
CONSTRAINT: service: Commerce; GR-12; .claude/rules/external.md; add-external-integration skill.
RESTRICTION: No partner type outside its adapter. Partner tokens are secrets. Adding a partner changes no client
code.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the documentation review and the decision; wait for approval; implement;
verify with recorded fixtures; report anything that differs from what was asked.
```

## RP.9.2 Connect a store — v1

```text
SCOPE: Connect a grocery account or pick a store by ZIP code.
CONSTRAINT: service: Commerce; GR-01; builds on RP.9.1 (GR-12); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Only what the partner needs is sent.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the connection flow; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.9.3 Product matching — v1

```text
SCOPE: Map each list line to a store product (brand, size, price), let the user swap, and remember choices.
CONSTRAINT: service: Commerce; GR-03; builds on RP.9.2 (GR-01), RP.8.3 (SL-11); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Remembered choices are per household and per store.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the matching rules and swap UI; wait for approval; implement; verify with
fixtures; report anything that differs from what was asked.
```

## RP.9.4 Live price and availability — v1

```text
SCOPE: Live prices and availability; out-of-stock lines get alternatives.
CONSTRAINT: service: Commerce; GR-04; builds on RP.9.3 (GR-03); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Prices show their time and are not cached past the partner's terms.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the freshness rule; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.9.5 Send a list or recipe to the cart — v1

```text
SCOPE: Send a list or one recipe to the partner cart in one action (the mockup's "Send N items to cart").
CONSTRAINT: service: Commerce; GR-02; builds on RP.9.3 (GR-03); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Checkout happens on the partner's site; this product never takes payment for groceries.
UTILIZATION: integration-reviewer; playwright-cli in the partner's sandbox after implementation.
BEHAVIOR: Inspect what exists; show the hand-off and what data leaves; wait for approval; implement; verify with
tests and one sandbox run; report anything that differs from what was asked.
```

## RP.9.6 "Shop this recipe" for visitors — v1

```text
SCOPE: A "Shop this recipe" button on recipe pages for signed-out visitors.
CONSTRAINT: service: Commerce; GR-05; builds on RP.9.5 (GR-02); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: No account data is created or sent.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the button and flow; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.9.7 Grocery referral revenue — v1

```text
SCOPE: Track referral and affiliate revenue from cart hand-offs.
CONSTRAINT: service: Commerce; MN-03; builds on RP.9.5 (GR-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Attribution carries no personal data.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the attribution model; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.9.8 Sponsored products and brand recipes — v1

```text
SCOPE: Sponsored products and brand recipes, clearly labeled, with frequency caps.
CONSTRAINT: service: Commerce; GR-10; builds on RP.9.3 (GR-03); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Sponsored never outranks organic without a label. No sensitive data in targeting.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show placements and labels; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

## RP.9.9 Brand partnerships — v1

```text
SCOPE: Sponsored content and brand partnerships with disclosure labels across recipes and articles.
CONSTRAINT: service: Commerce; MN-04; builds on RP.9.8 (GR-10), RP.4.4 (ED-02); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Disclosure is always visible.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the content types; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.9.10 Attribution and revenue reporting — v1

```text
SCOPE: Reports of attribution and revenue per partner, recipe and creator.
CONSTRAINT: service: Commerce; GR-11; builds on RP.9.7 (MN-03); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Aggregates only.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the report; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

---

# Phase 10 — Community, content and admin, v1

## RP.10.1 Structured tweaks — v1

```text
SCOPE: Tweaks on reviews (swap, add, change amount, change time) shown as a filterable list and the mockup's
tweak chip.
CONSTRAINT: service: Community; CM-05; builds on RP.3.7 (CM-03); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Tweaks reference canonical ingredients where they can.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the tweak model; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.10.2 Helpful sorting and review filters — v1

```text
SCOPE: Helpful votes, sort by most helpful, and filters by tweaks, photos and diet.
CONSTRAINT: service: Community; CM-06; builds on RP.10.1 (CM-05); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: One vote per account per review.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the filters; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.10.3 Recipe Q&A — v1

```text
SCOPE: Questions and answers on each recipe with an accepted answer.
CONSTRAINT: service: Community; CM-07; builds on RP.3.2 (AD-02); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Through moderation.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the thread; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.10.4 Comment threads — v1

```text
SCOPE: Threaded comments with mentions on recipes and articles.
CONSTRAINT: service: Community; CM-14; builds on RP.3.2 (AD-02), RP.6.11 (AC-04); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Mentions notify only accounts that allow it. Blocked users can't mention or reply.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the threads; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.10.5 Follows and activity feed — v1

```text
SCOPE: Follow cooks and see their new recipes and made-its in a feed.
CONSTRAINT: service: Community; CM-09; builds on RP.3.9 (CM-08); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Private profiles never appear in feeds.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the feed rules; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.6 Reputation and badges — v1

```text
SCOPE: Badges (first recipe, 100 reviews, top contributor, test-kitchen featured) and reputation.
CONSTRAINT: service: Community; CM-11; builds on RP.3.9 (CM-08); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Badge rules are configuration.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the badge list; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.7 Public and shared collections — v1

```text
SCOPE: Public and shared collections that others can follow.
CONSTRAINT: service: Community; BR-04; builds on RP.1.19 (BR-03); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: A collection shows only public recipes to others.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.10.8 Import a recipe from a URL — v1

```text
SCOPE: Import a recipe from any URL into the user's own box using the page's schema.org data.
CONSTRAINT: service: Recipes; BR-05; builds on RP.1.19 (BR-03); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Private to the importer, keeps its source link, never published, indexed or shown to anyone else.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the import flow and its legal boundary; wait for approval; implement; verify
with tests; report anything that differs from what was asked.
```

## RP.10.9 Similar and "goes well with" — v1

```text
SCOPE: Similar-recipe and "goes well with" recommendations on each recipe.
CONSTRAINT: service: Search; BR-06; builds on RP.1.13 (SR-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Computed in the Worker.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the signals; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.10 Saved searches and alerts — v1

```text
SCOPE: Save a search (search.html's "Save this search") and get alerts for new matches.
CONSTRAINT: service: Search; SR-05; builds on RP.1.16 (SR-03), RP.6.11 (AC-04); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Alerts are batched and can be turned off.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the alert rule; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.11 Nutrition per serving — v1

```text
SCOPE: Nutrition per serving computed from canonical ingredients and a nutrition source.
CONSTRAINT: service: Recipes; RC-08; builds on RP.0.9 (AD-03); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Decide the source with the owner first. Values say "estimated"; missing data shows as missing,
never as zero.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the source options with coverage and cost; wait for approval; implement;
verify with fixtures; report anything that differs from what was asked.
```

## RP.10.12 Nutrition panel — v1

```text
SCOPE: A nutrition panel that updates when servings or substitutions change.
CONSTRAINT: service: Recipes; CK-07; builds on RP.10.11 (RC-08), RP.2.1 (CK-01); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Labeled as estimated.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the panel; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.10.13 Recipe version history — v1

```text
SCOPE: Version history, with edits reviewed before they replace the published version.
CONSTRAINT: service: Recipes; RC-11; builds on RP.3.2 (AD-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: The published version stays stable while an edit is in review.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the version model; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.14 Substitutions — v1

```text
SCOPE: Substitutions per ingredient, curated plus community-sourced, flagged by diet and allergen.
CONSTRAINT: service: Recipes; CK-06; builds on RP.0.9 (AD-03), RP.10.1 (CM-05); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: A substitution that adds an allergen is flagged.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the table; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.10.15 Private notes and personal edits — v1

```text
SCOPE: Private notes and personal edits on any recipe, shown only to their author.
CONSTRAINT: service: Recipes; CK-10; builds on RP.1.19 (BR-03); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Never public.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the edit model; wait for approval; implement; verify with isolation tests;
report anything that differs from what was asked.
```

## RP.10.16 Equipment list — v1

```text
SCOPE: An equipment list on each recipe linked to technique guides.
CONSTRAINT: service: Recipes; CK-12; builds on RP.1.6 (RC-06), RP.4.4 (ED-02); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Equipment terms come from the taxonomy.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the list; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.10.17 Video — v1

```text
SCOPE: Step videos, short clips and technique lessons, with transcoding, adaptive streaming and captions.
CONSTRAINT: service: Editorial; ED-03; builds on RP.1.1 (NF-10); .claude/rules/media.md; add-media-feature
skill.
RESTRICTION: No video publishes without captions.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the pipeline; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.18 Curated menus — v1

```text
SCOPE: Curated menus (Thanksgiving, date night, weeknight week) that add straight to a meal plan.
CONSTRAINT: service: Editorial; ED-04; builds on RP.5.8 (MP-01), RP.4.1 (AD-01); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Adding is idempotent.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the menu page; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.10.19 Seasonal and holiday hubs — v1

```text
SCOPE: Seasonal and holiday hubs scheduled ahead in the CMS.
CONSTRAINT: service: Editorial; ED-05; builds on RP.4.1 (AD-01), RP.1.18 (BR-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Scheduling runs in the Worker.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the schedule; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.20 Newsletters — v1

```text
SCOPE: A weekly digest and topic newsletters (weeknight, baking, healthy).
CONSTRAINT: service: Editorial, sending by Notifications; ED-10; builds on RP.6.11 (AC-04), RP.0.8 (NF-09);
.claude/rules/external.md; add-external-integration skill.
RESTRICTION: Consent and one-click unsubscribe.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the sign-up and send; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.10.21 Duplicate detection and merge — v1

```text
SCOPE: Detect duplicate recipes and merge them.
CONSTRAINT: service: Recipes; AD-05; builds on RP.3.4 (AI-07); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: A merge keeps both recipes' reviews and redirects the loser's URL. Audited.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the detection and merge; wait for approval; implement; verify with tests;
report anything that differs from what was asked.
```

## RP.10.22 User management — v1

```text
SCOPE: Warn, suspend, shadow-ban and appeals.
CONSTRAINT: service: Identity; AD-06; builds on RP.3.1 (AD-09); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Audited and MFA-gated.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the actions; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.23 Home and hub curation — v1

```text
SCOPE: Curate home and hub layouts with scheduling.
CONSTRAINT: service: Editorial; AD-07; builds on RP.1.17 (BR-01), RP.4.5 (AD-04); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Audited.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the curation screen; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.24 Partner and placement management — v1

```text
SCOPE: Manage partners, ads and sponsored placements.
CONSTRAINT: service: Commerce; AD-08; builds on RP.9.8 (GR-10), RP.4.7 (MN-01); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Audited.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the screens; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.10.25 PantryPress syndication — v1

```text
SCOPE: PantryPress creators syndicate recipes here with canonical links, attribution and an author profile.
CONSTRAINT: service: Recipes; PF-02; builds on RP.0.10 (PF-04), RP.3.2 (AD-02); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Syndicated pages carry the source's canonical URL. Through moderation.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the contract; wait for approval; implement; verify with contract tests;
report anything that differs from what was asked.
```

## RP.10.26 CreatorPantry publishing — v1

```text
SCOPE: CreatorPantry publishes finished recipes directly to a creator's profile after review.
CONSTRAINT: service: Recipes; PF-03; builds on RP.0.10 (PF-04), RP.3.2 (AD-02); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Nothing publishes without moderation. AI-assisted recipes say so.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the contract; wait for approval; implement; verify with contract tests;
report anything that differs from what was asked.
```

---

# Phase 11 — Premium, apps and the v1 gate

## RP.11.1 Premium subscription — v1

```text
SCOPE: A premium tier sold through Stripe Checkout with the Customer Portal and verified, idempotent webhooks;
monthly and annual, with a free trial.
CONSTRAINT: service: Commerce; MN-02; .claude/rules/external.md; add-external-integration skill; CreatorPantry's
AP.6 Stripe pattern.
RESTRICTION: Prices are configuration. Test mode until the owner says otherwise. Keys are secrets, never logged.
UTILIZATION: integration-reviewer and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the price and trial questions for the owner, the plan and the webhook
events; wait for approval; implement; verify with replay and signature tests; report anything that differs from
what was asked.
```

## RP.11.2 Premium benefits — v1

```text
SCOPE: Premium unlocks ad-free pages, premium collections, advanced meal planning and a higher AI allowance.
CONSTRAINT: service: Commerce; ED-07; builds on RP.11.1 (MN-02); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Checked on the server.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the entitlement map; wait for approval; implement; verify with tests per
benefit; report anything that differs from what was asked.
```

## RP.11.3 Metered paywall — v1

```text
SCOPE: A metered paywall on premium editorial with a configurable free-view count.
CONSTRAINT: service: Editorial; ED-08; builds on RP.11.2 (ED-07); .claude/rules/backend.md, api-contract.md;
add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system
skills.
RESTRICTION: Crawlers see premium pages as the rules for paywalled content allow.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the meter; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.11.4 Native apps or PWA — v1

```text
SCOPE: Decide native apps versus a PWA with the owner, then ship the shell with barcode scanning, offline lists,
push and wake lock on iOS and Android.
CONSTRAINT: service: web and mobile; builds on RP.6.7 (PN-04), RP.8.2 (SL-09), RP.6.11 (AC-04); NF-01 (its v1
part); .claude/rules/frontend.md, design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Same API and design tokens. Store billing rules are followed if premium is sold in-app.
UTILIZATION: architecture-reviewer and design-review after implementation.
BEHAVIOR: Inspect what exists; show the trade-offs (capability, cost, store rules); wait for approval;
implement; verify with a smoke test per platform; report anything that differs from what was asked.
```

## RP.11.5 v1 release audit — v1

```text
SCOPE: Audit everything Phases 6–11 delivered against every v1 requirement and the NFs.
CONSTRAINT: service: every service; all v1 IDs; NF-01..NF-13.
RESTRICTION: Report first; no unrelated redesign.
UTILIZATION: architecture-reviewer, api-contract-checker, workspace-isolation-auditor, integration-reviewer,
ai-safety-reviewer, design-review and test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show findings ranked; wait for approval; implement; verify with the fixes, then
focused and end-to-end tests rerun, and a delivery note here; report anything that differs from what was asked.
```

---

# Phase 12 — v2

## RP.12.1 Natural-language search — v2

```text
SCOPE: Search in plain language ("something cozy with leftover rice under 30 minutes"), turned into structured
filters.
CONSTRAINT: service: Search; SR-06; builds on RP.1.16 (SR-03), RP.3.3 (AI-09); .claude/rules/ai.md;
add-ai-capability skill.
RESTRICTION: The parsed filters are shown and editable.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the parsing schema; wait for approval; implement; verify with an evaluation
set; report anything that differs from what was asked.
```

## RP.12.2 Image recognition — v2

```text
SCOPE: Recognize ingredients and dishes in a photo, for pantry add and photo search.
CONSTRAINT: service: AI; AI-08; builds on RP.3.3 (AI-09); .claude/rules/ai.md; add-ai-capability skill.
RESTRICTION: Photos are not stored after use.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the model choice; wait for approval; implement; verify with an evaluation
set; report anything that differs from what was asked.
```

## RP.12.3 Search by photo — v2

```text
SCOPE: Search by a photo of ingredients or a dish (search.html's camera button).
CONSTRAINT: service: Search; SR-07; builds on RP.12.2 (AI-08), RP.12.1 (SR-06); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Same as AI-08.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.12.4 Cost per serving — v2

```text
SCOPE: Estimated cost per serving from regional grocery prices.
CONSTRAINT: service: Recipes; RC-09; builds on RP.9.4 (GR-04); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Labeled as an estimate with its store and date.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the price source; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.5 List total and budget warning — v2

```text
SCOPE: An estimated list total from partner prices, with a budget warning.
CONSTRAINT: service: Commerce; SL-10; builds on RP.9.4 (GR-04); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Labeled as an estimate.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the total; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.12.6 Compare stores — v2

```text
SCOPE: Compare cart totals across connected stores.
CONSTRAINT: service: Commerce; GR-06; builds on RP.9.4 (GR-04); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Same freshness rules as GR-04.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the comparison; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.7 Sales and coupons — v2

```text
SCOPE: Suggest recipes that use items on sale near the user.
CONSTRAINT: service: Commerce; GR-08; builds on RP.9.4 (GR-04); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Location stays at ZIP level.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the signals; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.8 Delivered orders fill the pantry — v2

```text
SCOPE: A delivered grocery order syncs into the pantry.
CONSTRAINT: service: Commerce; GR-07; builds on RP.9.5 (GR-02), RP.6.9 (PN-06); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Proposals the user confirms, as in PN-06.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the sync; wait for approval; implement; verify with fixtures; report
anything that differs from what was asked.
```

## RP.12.9 Smart-fridge import — v2

```text
SCOPE: Import from smart fridges and connected devices where a partner API exists.
CONSTRAINT: service: Household; PN-13; builds on RP.6.1 (PN-01); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Proposals the user confirms.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the integrations; wait for approval; implement; verify with fixtures; report
anything that differs from what was asked.
```

## RP.12.10 Leftovers in the pantry — v2

```text
SCOPE: A cooked dish becomes a pantry item with a use-by date.
CONSTRAINT: service: Household; PN-14; builds on RP.6.10 (PN-07); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Use-by dates are the user's to change.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.12.11 Waste log — v2

```text
SCOPE: Log what was thrown out or expired, with a monthly savings and waste summary.
CONSTRAINT: service: Household; PN-12; builds on RP.6.2 (PN-02); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Private to the household.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the summary; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.12 Ingredient overlap — v2

```text
SCOPE: Plans favor recipes that share perishables to cut waste.
CONSTRAINT: service: Household; MP-07; builds on RP.8.7 (MP-04); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: A preference, never a hard constraint.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the scoring; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.13 Nutrition summary — v2

```text
SCOPE: Nutrition per day and week against optional targets the user sets.
CONSTRAINT: service: Household; MP-08; builds on RP.10.11 (RC-08), RP.5.8 (MP-01); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: No medical advice and no default targets.
UTILIZATION: ai-safety-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the summary; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.14 Batch and meal prep — v2

```text
SCOPE: Combine several recipes into one prep schedule.
CONSTRAINT: service: Household; MP-09; builds on RP.5.8 (MP-01), RP.2.4 (CK-04); .claude/rules/backend.md,
api-contract.md; add-endpoint skill; .claude/rules/frontend.md, design-system.md; new-component and
pantrycooks-design-system skills.
RESTRICTION: Steps keep their timers.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the schedule; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.15 Remixes — v2

```text
SCOPE: Fork a recipe into a new version that credits and links the original.
CONSTRAINT: service: Community; CM-10; builds on RP.3.5 (CM-01); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Always credits the original.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.12.16 Challenges and contests — v2

```text
SCOPE: Themed challenges with a gallery and winners.
CONSTRAINT: service: Community; CM-12; builds on RP.3.8 (CM-04); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Rules and prizes reviewed by the owner before launch.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the flow; wait for approval; implement; verify with specs; report anything
that differs from what was asked.
```

## RP.12.17 Cooking school — v2

```text
SCOPE: Multi-lesson courses with progress tracking.
CONSTRAINT: service: Editorial; ED-06; builds on RP.10.17 (ED-03), RP.11.2 (ED-07); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Every lesson video captioned.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the course model; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.12.18 Voice control in cook mode — v2

```text
SCOPE: Hands-free "next", "repeat", "start timer".
CONSTRAINT: service: web; CK-08; builds on RP.2.3 (CK-03); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Opt-in; listening is always visible; no audio stored.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the commands; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.19 Cast and smart displays — v2

```text
SCOPE: Cast to TV and smart-display layouts.
CONSTRAINT: service: web; CK-11; builds on RP.2.3 (CK-03); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Same content rules as cook mode.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the layouts; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

## RP.12.20 Voice assistants — v2

```text
SCOPE: "Add eggs to my list" through Alexa and Google Assistant.
CONSTRAINT: service: Household; SL-12; builds on RP.5.2 (SL-01); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Account linking is revocable.
UTILIZATION: integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the skills; wait for approval; implement; verify with tests; report anything
that differs from what was asked.
```

## RP.12.21 Creator analytics — v2

```text
SCOPE: Views, saves, made-its, grocery conversions and revenue share per recipe for creators.
CONSTRAINT: service: Commerce; PF-05; builds on RP.9.10 (GR-11), RP.10.25 (PF-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Aggregates only, never individual users.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the dashboards; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.22 Creator revenue share — v2

```text
SCOPE: Revenue share for syndicated PantryPress content.
CONSTRAINT: service: Commerce; MN-05; builds on RP.12.21 (PF-05); .claude/rules/backend.md, api-contract.md;
add-endpoint skill.
RESTRICTION: Terms are configuration.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the payout model; wait for approval; implement; verify with tests; report
anything that differs from what was asked.
```

## RP.12.23 Community signals to CreatorPantry — v2

```text
SCOPE: Send ratings, tweaks and common substitutions to CreatorPantry to improve recipes.
CONSTRAINT: service: Community; PF-06; builds on RP.10.26 (PF-03), RP.10.1 (CM-05); .claude/rules/external.md;
add-external-integration skill.
RESTRICTION: Aggregates only.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the contract; wait for approval; implement; verify with contract tests;
report anything that differs from what was asked.
```

---

# Phase 13 — Non-functional and final audits

## RP.13.1 Core Web Vitals audit — MVP, v1, v2

```text
SCOPE: Measure and fix LCP, INP and CLS on mid-range mobile across page types with ads on.
CONSTRAINT: service: web (SSR); NF-02; NF-02.
RESTRICTION: Report first.
UTILIZATION: design-review; Lighthouse after implementation.
BEHAVIOR: Inspect what exists; show the measurements; wait for approval; implement; verify with fixes and
remeasurement; report anything that differs from what was asked.
```

## RP.13.2 Security audit — MVP, v1, v2

```text
SCOPE: OWASP Top 10 review, auth and MFA, rate limits, secrets handling and dependency scan.
CONSTRAINT: service: every service; NF-08; NF-08; .claude/rules/auth.md.
RESTRICTION: Report first.
UTILIZATION: architecture-reviewer and integration-reviewer after implementation.
BEHAVIOR: Inspect what exists; show findings ranked; wait for approval; implement; verify with fixes and
retests; report anything that differs from what was asked.
```

## RP.13.3 Scale test — MVP, v1, v2

```text
SCOPE: Load test at millions of recipes and tens of millions of reviews and pantry items.
CONSTRAINT: service: every service; NF-13; NF-13.
RESTRICTION: Report first.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the load profile; wait for approval; implement; verify with measurements and
fixes; report anything that differs from what was asked.
```

## RP.13.4 Final audit — MVP, v1, v2

```text
SCOPE: Audit the whole product against every requirement and NF-01..NF-13.
CONSTRAINT: service: every service; every requirement ID.
RESTRICTION: Report first; no unrelated redesign.
UTILIZATION: every reviewer after implementation.
BEHAVIOR: Inspect what exists; show findings ranked; wait for approval; implement; verify with the fixes, then
tests rerun, and a delivery note here; report anything that differs from what was asked.
```
