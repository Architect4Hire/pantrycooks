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
| Shared schema feed and licence | `PantryCooks.Schema` (RP.0.10) is packed locally; which feed publishes it, and its licence, are decided before PantryPress or CreatorPantry depends on it (`rp-0-10-shared-schema.md`). |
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
- **Azure**: a subscription for Aspire deployment, SQL, Redis, blob storage, CDN and Azure OpenAI.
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
- Verification: the owner reviewed and approved the record (2026-12-03). `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` clean; tests —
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
- Delivery note: the record is `docs/architecture-decisions/rp-0-6-pantry-family-accounts.md` (PC-39, PC-40).
  - **PC-39, approved by the owner on review**: account linking with proof of both sign-ins now, and a family OIDC
    provider when single sign-on or the native apps need one. It compares four options (shared
    Identity, a family OIDC provider, linking, staying separate) and lists what each product needs from the other two.
    Nothing in it is built, and `.claude/rules/auth.md` keeps PF-01's restriction, now pointing to the record.
  - **PC-40 is decided by the owner**: `identity.Accounts.ExternalAccountId` is random (version 4), required, unique
    and immutable (EF refuses a change), and is not the `AccountId`. It is set at registration and backfilled by
    the migration for accounts that already exist. No route, contract or event carries it.
  - **The migration is hand-edited**. It adds the column nullable, runs `EXEC` `UPDATE … NEWID()`, then a raw
    `ALTER … NOT NULL`, then the unique index. EF's own default would have given every existing account the same
    empty Guid. EF's `AlterColumn` reads `sys.default_constraints`, which `SchemaOwnershipTests` refuses, and the
    guard was not loosened.
  - **PantryPress rules out shared accounts** (BIZ-010, ADR 0015). Any link needs the owner's change there, under
    PantryPress's own process. That change is out of bounds here.
- Review: `@integration-reviewer` found two blockers in the proposed link flow, and both are fixed in the record:
  - The flow could be started by an attacker, who could link their own account into a victim's (the login-CSRF
    shape). The product that holds the link now starts the flow, the code is bound to a verifier in the starter's
    session, and nothing is redeemed on arrival.
  - The code could have travelled in a server redirect. It now moves only by client-side navigation, in the URL
    fragment.

  Its warnings are applied as well:
  - Consumption is atomic and redemption is idempotent, and links are unique per account and product.
  - Every failed redemption gets one answer.
  - Each partner gets a per-partner derived id rather than the external id itself, and `auth.md` now says so.
  - The sibling facts are corrected: PantryPress's TOTP is optional and required for `PlatformAdmin`, its ADR 0013
    is amended by 0019, and CreatorPantry has no recorded MFA.
  - The exposure test now reads every exported type and both snapshots.
  - The record states that the column and the `auth.md` note were made before the owner's review.

  Left as a known gap: the backfill on existing rows was checked once by hand on SQL Server 2025, not by a
  repeatable test, because Identity's tests run on SQLite.
- Verification: the owner reviewed and approved the record (2026-12-03). `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean, and
  all Identity tests pass, including the new `ExternalAccountIdTests` and `ExternalAccountIdMigrationTests`. Breaking
  immutability on purpose failed its test. On a throwaway SQL Server 2025 container, three accounts made before the
  migration each got their own version 4 id, both through `dotnet ef database update` and through the generated
  script run as one batch.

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
- Delivery note: preferences live in Identity (`identity.AccountPreferences`, one row per account). The routes are
  `GET` and `PUT /api/v1/me/preferences` and `GET /api/v1/me/preferences/choices`, and the page is
  `/app/account/preferences`. Six decisions are recorded in `docs/architecture-decisions/rp-0-7-preferences.md`
  (PC-41..PC-46). What differs from what was asked:
  - **No default store** (PC-42, the owner's choice). A store is a grocery partner's, so it belongs to Commerce, and
    the grocery prompt adds it there.
  - **Diets and allergens are fixed keys in Identity for now** (PC-41, the owner's choice): 8 diets and the 9 major
    US allergens. RP.0.9 must create Catalog's terms under the same keys.
  - **Dislikes are free text** (PC-43, the owner's choice), up to 30 short phrases kept as typed.
  - **Protection at rest is the database's own encryption** (PC-44, the owner's choice). The fields are not
    encrypted in the application.
  - **The platform's first account-owned entity** (PC-45). `IAccountOwned` is new in BuildingBlocks.Persistence.
    `IdentityDbContext` filters owned rows to the caller and refuses to write another account's.
  - **The concurrency check is a `version` in the body**, not an `If-Match` header (PC-46). A save from an old read
    gets `account.preferences.stale.conflict` (409, retry `reread`). Each of the three lists must be sent, so an
    allergen list is never cleared by leaving it out.
  - **No event is published yet**: `AccountPreferencesChanged` arrives with its first subscriber (Household, with
    the member's consent).
  - **Household size is a number field, not a stepper**, so "not told" stays possible.
  - **No in-app "discard changes?" question**, because `ConfirmService` doesn't exist yet. The page warns on reload
    or close and says "Unsaved changes" beside Save.
- Review: `@api-contract-checker` and `@household-isolation-auditor` found no blocker. Applied:
  - a guard on writes, as well as the query filter on reads;
  - a first save that fails is answered "stale" only when the other save's row exists, and "not found" when the
    account is gone;
  - the page checks that household size is a whole number before sending;
  - the decoders require every field;
  - a gateway route assertion;
  - tests for an HTTP two-account case (with a stray `accountId` in the body), a service acting for a real account,
    one context following its caller, the cascade on account deletion, and a deleted account over HTTP.

  Not applied, with the reason: `[ActivatorUtilitiesConstructor]`, which the container's own constructor choice
  doesn't read; the write guard covers what it was for. Recorded as a known gap: the two races inside one repository
  call are tested through Business, not end to end.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 102 Identity, 139 platform, 77 BuildingBlocks.
  - The OpenAPI snapshot is regenerated, and its diff is purely additive.
  - `PreferencesApiTests.No_diet_allergen_or_dislike_ever_reaches_a_log` records every log line at every level
    through a save, a read, a refused save and a stale save. It failed when the dislikes were logged on purpose.
  - In `src/web`: `npm run build`, `npm run format:check` and `npm test` pass (page contract with 0 exemptions, 599
    library and 47 app specs).
  - The migration has not run against SQL Server yet. Restart `aspire run` so the MigrationService applies it.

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
- Delivery note: consent, the data export and deletion live in Identity. The routes are `GET /api/v1/account/consent-policy`
  (anonymous), `GET`/`PUT /api/v1/me/consent`, `POST`/`GET /api/v1/me/data-exports`, `GET …/{id}` and
  `GET …/{id}/archive`, and `POST /api/v1/account/deletions`. The banner sits on every page of both halves, and the
  signed-in page is `/app/account/privacy`. Eight decisions are recorded in
  `docs/architecture-decisions/rp-0-8-data-rights.md` (PC-47..PC-54). What differs from what was asked:
  - **Three choices were the owner's, made before implementation:**
    - deletion is immediate and confirmed with the password (PC-51);
    - an export is a `202` operation whose archive is built at download, with no stored copy (PC-50);
    - diets and allergens need recorded, explicit consent (`sensitive-preferences`), and withdrawing it erases them
      (PC-49). This changes RP.0.7: a save carrying either is refused with `account.preferences.consent_required`, the
      preferences page asks first, and the migration clears lists saved before consent existed.
  - **No advertising consent.** The design shown had one; the review found it asked consent to sharing personal data,
    which this prompt forbids, and it was removed. RP.4.7 decides it with the owner. The banner asks about analytics
    only; diets and allergens are asked on the preferences page.
  - **A visitor's answer is a first-party cookie** (`pc-consent`, keyed by purpose and wording version) with no
    server record, and it is carried to the account at sign-in (PC-48).
  - **A new library part, `pc-consent-bar`** (PC-54). The page contract forbids a feature from positioning anything
    against the window, and an in-flow banner would shift public pages.
  - **The deletion list is a building block.** `AccountDataTable` and `AccountDataCoverage` (PC-52) give every service
    the same guard: a table off the list, account data listed as none, an account-owned table retained, a retained
    table with a personal column, or an exported table with a column unaccounted for all fail.
  - **Nothing crosses services yet.** No other service holds account data, and the emulator refuses `identity-events`
    without a subscriber, so `AccountDeletionRequested` is designed (PC-53), not built.
  - **No `[OperationLimit]`**: `LimitedOperation` does not exist. The export routes sit behind the gateway's `account`
    rate limit.
- Review: `@architecture-reviewer` found one blocker and nine warnings.
  - **The blocker:** the guard let an account-owned table be listed as retained or anonymized. Fixed: only a
    tombstone keyed by the opaque id may be retained, and "anonymize" is gone.
  - **Also fixed:**
    - personal columns are now detected;
    - a withdrawal always moves the preferences' version on, so a save that read consent just before it is stale;
    - the privacy page no longer says "Saved." when nothing was recorded;
    - advertising consent is removed;
    - a test finds every exported column's value in the archive;
    - pre-consent lists are cleared.
  - **Recorded or declined:** the rest, each with its reason in the record's "Review" section.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 86 BuildingBlocks, 148 Identity, 149 platform, and 4 journeys in `tests/PantryCooks.EndToEnd` on SQL
    Server 2025, Redis, the Service Bus emulator and Mailpit from empty containers. The new journey reads the policy
    anonymously, is refused an allergen without consent, consents, downloads a zip holding it, is refused deletion
    with a wrong password, deletes, cannot sign in again, and signs the address up anew.
  - Completeness: `AccountDeletionTests` counts every row still naming an erased account in every table the list
    deletes from, and fails when the list names one it cannot count. `DataExportTests` checks every exported value
    and that no withheld secret appears.
  - The guards were each broken on purpose and failed: a table taken off the list, and the transport erasure
    skipped.
  - The OpenAPI snapshot diff is purely additive.
  - In `src/web`: `npm run build` is clean, `npm run format:check` passes, and `npm test` passes (page contract with
    0 exemptions, 604 library and 71 app specs).
  - `aspire run` was stopped to run the journeys and left stopped.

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

- done
- Delivery note: the Catalog service (schema `catalog`) is created and wired into the AppHost, the MigrationService and
  the gateway. Its routes:
  - public reads at `/api/v1/catalog/ingredients/lookup`, `…/suggestions`, `…/{key}` and `/api/v1/catalog/reference`;
  - the editors' routes at `/api/v1/admin/catalog/ingredients` (list, read, create, replace, `merge`, `retire`,
    `reinstate`).

  The pages are `/app/admin/catalog/ingredients` and `…/{new|id}`. Ten decisions are recorded in
  `docs/architecture-decisions/rp-0-9-ingredient-catalogue.md` (PC-55..PC-64). The owner approved the design and chose
  three things in it:
  - the starter source (PC-56);
  - the `Editor` role alone (PC-58);
  - read-only units now (PC-63).

  What differs from what was asked:
  - **No delete route at all** (PC-59). Catalog cannot see which recipes, pantries or lists point at an ingredient, so
    it is retired or merged instead. A merge is refused while the two ingredients disagree about an allergen.
  - **The starter catalogue is 351 ingredients written for PantryCooks** (`tools/catalog-starter/`).
    - 291 are linked to a USDA FoodData Central SR Legacy food (CC0), and 251 of those have a density computed from
      USDA's own cup or spoon weight. The generator stops on any description that is not exactly a USDA food's.
    - It loads once per version and never overwrites an editor's ingredient.
  - **"Nutrition key" is a link record** (`IngredientNutritionReferences`), not a column on the ingredient: provider ids
    stay out of core entities. Which source is used is still the nutrition prompt's decision.
  - **No allergen without a source** is enforced field by field. "Does not contain" must rest on an editor's review;
    the law only says what a food contains. No answer is "not confirmed", never "free of".
  - **No events yet** (PC-60). `catalog-events` would have no subscriber, which the emulator refuses.
    `IngredientChanged` and `IngredientsMerged` are designed.
  - **No record of who edited** (PC-62) until the admin audit log (RP.3.1), so Catalog holds no account data.
  - **`PlatformRoleNames` moved to BuildingBlocks** (PC-64), so Catalog can name `Editor` without referencing Identity.
  - **`dotnet ef migrations add` for Catalog takes the Domain as `--startup-project`**, not the Api: the Api does not
    reference the EF design package.
- Review: `@architecture-reviewer` found no blocker.
  - **Fixed:**
    - a merge could leave a plural word with the merged ingredient, where no lookup reaches it (the regression test
      failed with the fix taken out);
    - "does not contain" sourced to the regulatory list was accepted;
    - synonyms were deleted and re-added on every save rather than updated in place;
    - suggestions were cut to 200 candidates before being ranked, which could drop an exact word.
  - **Declined, with reasons in the record:**
    - moving the in-transaction checks from the repository to Business, since a separate read could be overtaken
      before the write;
    - an idempotent create, since a retry gets `key_taken` on the editor's own key;
    - a confirmation before clearing a "contains" answer, since `ConfirmService` does not exist yet.
  - **Recorded as a known gap:** the end-to-end journey grants `Editor` by writing to Identity's `AccountRoles`,
    because there is no route to grant a role until AD-06.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 119 Catalog, 148 Identity, 86 BuildingBlocks, 157 platform.
  - 5 journeys pass in `tests/PantryCooks.EndToEnd` on SQL Server 2025 from empty containers. The new journey checks
    that the starter catalogue loaded, then makes a visitor's lookups, has a cook refused the editors' routes, and has
    an editor create an ingredient that a lookup then finds.
  - The OpenAPI snapshot is new; `events-v1.json` is empty.
  - In `src/web`: `npm run build` is clean, `npm run format:check` passes, and `npm test` passes (page contract with
    0 exemptions, 604 library and 84 app specs).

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

- done
- Delivery note: the package is `src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/`, packed as
  `PantryCooks.Schema` 1.0.0. It holds `schemas/v1/` (a recipe, an ingredient and a vocabulary schema, the vocabulary,
  three examples) and a README for the consumers' engineers. Eight decisions are recorded in
  `docs/architecture-decisions/rp-0-10-shared-schema.md` (PC-65..PC-72). The owner approved the design and chose three
  things in it:
  - schema files only, with no C# types (PC-65);
  - ingredient keys resolved through Catalog's existing public lookup, with no new route and no snapshot (PC-68);
  - a recipe's allergens as a contains-list only, with no diet claims (PC-66).

  What differs from what was asked:
  - **The package is data, not code.** PantryPress's ADR 0001 forbids it any other product's code, so the contract
    is JSON Schema 2020-12 that any product can read; the package has no assembly.
  - **Neither sibling is changed.** Each adopts the schema by a record in its own repository, and the transport and
    attribution are RP.10.25's and RP.10.26's. The README gives each product's mapping notes.
  - **Nothing in PantryCooks writes or reads a document yet**: Recipes does not exist. The 351 starter ingredients
    are each validated as ingredient documents, through the editors' own rules.
  - **No feed and no licence.** The package is packed locally; both are now in "Proposed, awaiting the owner".
  - **The tests' validator is Corvus.Text.Json.Validator (Apache-2.0)**, not JsonSchema.Net, whose binaries carry a
    maintenance-fee agreement for organisations with revenue (PC-72). Its CTJ001 analyzer is removed from the Catalog
    test project's compilation.
- Review: `@api-contract-checker` found five blockers, and all are fixed:
  - a release could be frozen over a break; every version is now compared with the release before it;
  - an appended `oneOf` branch overlapping an old one passed as an addition;
  - closed lists had no reader rule; the README's "Reading a document" now has one, and an absent quantity means
    "not structured";
  - density was a floating-point number; it is now an exact decimal string;
  - the README named the `{key}` route as serving the ingredient document.

  Most warnings were applied:
  - words compared per locale, and duplicate keys reported;
  - unjudged shapes reported rather than thrown;
  - URLs with credentials refused;
  - `source.updatedAt` added;
  - fractions reduced by the receiver;
  - the ingredient key's length aligned with Catalog's;
  - the meta-schema test runs offline;
  - more gaps recorded.

  Three were declined, with reasons in the record: release checksums, pinning description rules in a test, and a
  pack-and-list test.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 260 Catalog (141 new, in `FamilySchema/`), 157 platform, 86 BuildingBlocks.
  - The new tests check that:
    - every schema is valid 2020-12 and named for its major;
    - the examples are valid, and 40 broken recipes and 15 broken ingredients are each refused;
    - the vocabulary is Catalog's, key for key;
    - every starter ingredient is a valid document;
    - the key rule is Catalog's, case by case;
    - no object is open, and no property is about a person;
    - the comparison names breaking, additive and editorial changes correctly;
    - the version follows the frozen releases.
  - Broken on purpose, each was caught:
    - an optional property added at 1.0.0 failed the version rules;
    - an `authorAccountId` failed the privacy test;
    - an object left open failed the closed-object test.
  - `dotnet pack` was run and the package listed: `README.md` and `schemas/v1/…` with its examples, and no `lib/`.
  - No OpenAPI or event snapshot changed: no route or event was added.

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

- done
- Delivery note: the funnel is a building block, not a service: `BuildingBlocks/Analytics` (the catalogue, the field
  kinds, `IAnalyticsLog`, the consent-gated subject, the flags) and `BuildingBlocks.Persistence/Analytics` (the row,
  the buffer, the writer, the retention sweep). `ServiceDbContext` maps `<schema>.AnalyticsEvents` into every
  service's own schema, as it already maps the outbox, inbox and idempotency tables. Eleven decisions are recorded
  in `docs/architecture-decisions/rp-0-11-analytics.md` (PC-73..PC-83, the last two from the review), and the rules are
  `.claude/rules/analytics.md`. The owner approved the design and chose four things in it:
  - a per-service table rather than a twelfth service (PC-73);
  - consent as a gateway-stamped claim on the user token rather than an event with a projection per service (PC-75);
  - a buffered, lossy writer off the request path rather than a write in the action's transaction (PC-77);
  - Catalog's ingredient lookup as one live producer, so the pipeline is not dead code (PC-78).

  The catalogue is ten events — `recipe_viewed`, `search_performed`, `recipe_saved`, `recipe_planned`,
  `list_lines_added`, `cart_handed_off`, `cook_started`, `cook_completed`, `review_submitted`,
  `experiment_exposed` — and a field can only be an id, a count, a duration, a flag, a declared choice or a
  configured token. **There is no text kind**, so free text cannot be recorded however the call is written (PC-74).

  What differs from what was asked:
  - **The store is queryable per service, not across them.** Each service owns its rows, so a funnel that spans
    services needs the reporting path PC-81 proposes; the dashboards NF-11 mentions stay RP.12.21's and RP.13.x's.
  - **Eight of the ten events have no producer yet**, because Recipes, Search, Household, Commerce and Community do
    not exist. Each later prompt records its own as it builds the surface.
  - **Nothing is recorded in the browser.** Every event is recorded by the service that served the action; cook
    mode's client-side events get a decided route in the prompt that builds cook mode (PC-78).
  - **Identity gained two columns and a decision.** The gateway's session routes act as the gateway, not as the
    account, so Identity's account-filtered consent record cannot be read there. The account's current answer is kept
    on the `Accounts` row, written in the consent decision's own transaction, rather than widening
    `IgnoreQueryFilters` to a path `.claude/rules/tenancy.md` does not list (PC-75).
  - **The gateway gained one transform.** A route that declares `Metadata.RefreshSession` — only the consent write —
    has its session read again before the response is written, so a withdrawal is honoured on the next request
    instead of up to five minutes later (PC-76).
  - **Retention is two-stage**, not asked for: the account is dropped from a row after 90 days and the row after 400
    (PC-80).
  - **Only Identity may name an account in a row.** The review found that Catalog was naming accounts it has no way
    to erase, so the right to name one is now tied to declaring the erasure (`ErasesAnalyticsAccounts()`, PC-82).
    Catalog therefore records anonymous counts until it joins the deletion choreography — which keeps this prompt
    out of PC-51's and PC-53's territory.
  - **The `add-background-job` skill's shape was not used.** Its durable job row, lease, attempt count and
    dead-letter path are for work someone is waiting for; the writer's work is lossy by design and has nothing to
    recover, so it is a hosted service in the shape of the outbox dispatcher instead (PC-77).
- Review: `@architecture-reviewer` found three blockers, three warnings and four suggestions after the build, and
  every blocker and warning is fixed (the detail is in the record's "Review" section):
  - Catalog named accounts nothing erases; naming one now requires declaring the erasure (PC-82);
  - the caller's `X-Correlation-Id` reached the row, which was both free text and a visitor identifier; the row now
    carries the server's own span id (PC-83);
  - the retention sweep was skipped on a host's first pass, so a host restarting often never swept;
  - the two new `Accounts` columns were not backfilled from the consent record;
  - a malformed answer from Identity could 500 a consent write that had already committed;
  - the sweep ran inline in the write loop and retried on every flush after a failure.

  Three suggestions were applied — losses to shutdown are counted, a route-table test fails a consent route without
  the refresh metadata, and an experiment's key and variants are held to the sensitive-name rule — and the fourth
  was to correct the design text, which is done.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 148 BuildingBlocks (62 new, in `Analytics/`), 153 Identity (5 new), 265 Catalog (5 new), 166 platform
    (9 new).
  - 5 journeys pass in `tests/PantryCooks.EndToEnd` on SQL Server 2025 from empty containers, now with Catalog
    recording its lookups through the real writer.
  - The new tests check that:
    - no field kind can hold text, and the two kinds that take a string refuse a search term and a review body
      without echoing either into the refusal;
    - no field's name reads as sensitive or as content, by whole camel-case words, with a flag the only exemption;
    - an undeclared event, an undeclared field, the wrong kind, an unoffered choice, a count or duration out of
      range, a field set twice and a missing required field are each refused and record nothing;
    - consent on names the account; consent off, never answered, a visitor, and a service acting for an account each
      record an anonymous count, with the account nowhere in the row;
    - a service that has not declared it erases an account's rows names nobody even with consent, and a caller's
      own `X-Correlation-Id` reaches neither a row's handle nor its fields;
    - a full buffer drops and counts rather than making a request wait; the sweep drops the account first and the
      row later, works in bounded batches, and runs as soon as a host starts rather than after six hours of uptime;
    - an experiment is stable per account and per salt, spreads by its weights, assigns nobody without a consenting
      account, records an exposure only for an assigned subject, and refuses configuration that could not be read
      back;
    - Identity reports the answer at sign-in and at every session check, and another purpose never grants this one;
    - the gateway stamps the claim only for a consenting account, forwards no token at all for a visitor, and
      honours a withdrawal and a grant on the very next request — while a route that does not ask for a refresh
      gets none, a refused write changes nothing, and Identity being down loses the refresh, not the session;
    - Catalog records an answered lookup as a search with its counts and not its words, records nothing for a
      refused one or for the type-ahead, and names nobody at all (PC-82);
    - the migration copies each account's latest analytics decision onto its row.
  - Broken on purpose, each was caught: a `reviewText` token field added to the catalogue failed the name rule and
    the review event's own test; the consent check taken out of the subject named a signed-in account that had not
    consented; Identity's `ErasesAnalyticsAccounts()` taken out left its deletion test with no analytics row to
    erase; and the account-data list without `AnalyticsEvents` failed every service's coverage guard, which is how
    the table was first listed.
  - Identity's OpenAPI snapshot gained one optional boolean on `SessionAccount` (an internal session model);
    `events-v1.json` is unchanged, since analytics events are not integration events and no route was added.

---

# Phase 1 — Recipes

## RP.1.1 Photo pipeline — MVP — done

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

- Delivered: the **Media** service (schema `media`) with its Api, Domain, Contracts, Tests and — the first in
  PantryCooks — a **Worker**, the stages the prompt asked for, and the decisions in
  `docs/architecture-decisions/rp-1-1-photo-pipeline.md` (PC-84..PC-96). The owner approved the stages and the limits
  before implementation and chose on the two questions the design could not settle (PC-86, PC-92).

  The pipeline:

  ```text
  POST /api/v1/media/uploads        202, signed in, 20 MiB + envelope
    BoundedCopy → ImageFileInspector (PNG/JPEG/WebP/GIF walked end to end)
    → pixel and dimension limits → SHA-256 → ClamAV → original stored privately
    → rows, then Media.ProcessAsset.v1 through the outbox
  media-requests → PantryCooks.Media.Worker
    AutoOrient → sRGB → strip → 320/480/640/960/1280/1920 × AVIF/WebP/JPEG
  GET /api/v1/media/assets/{id}     owner any state; anyone a ready one
  GET /api/v1/media/renditions/{id} anonymous, immutable, ETag, srcset with width descriptors
  ```

  What differs from what was asked:
  - **An asset is published content with an author, not an account-owned row** (PC-88). A query filter on the
    account would hide every picture from every anonymous recipe page, so the guarantee is instead that the
    repository has exactly two shapes of read — one that names an owner, one that returns only what is ready — and
    `IsolationTests` holds the pair to two accounts.
  - **PC-53's deletion choreography is built, not just Media's part of it** (PC-92). Media holds account data, and
    `.claude/rules/tenancy.md` says a service that does joins the workflow in the same change. Identity now
    publishes `AccountDeletionRequested`, Media answers `AccountDataErased`, and Identity completes the deletion
    when every participant has answered — which is also what gives `identity-events` and `media-events` their first
    subscribers, so both topics become declarable (PC-18) at once. The **export** half of PC-53 is deliberately not
    joined: deletion does not wait for an archive.
  - **The row is written before the bytes** (PC-89), which is the opposite of the obvious order and the reason is
    privacy: an object written before its row would survive its account's deletion, because the erasure finds bytes
    through the rows.
  - **An animation is refused** (PC-96). A rendition is one picture, so publishing an animation's first frame is not
    publishing what was uploaded.
  - **ClamAV is a required resource, on by default** (PC-86), rather than an optional provider behind a switch like
    the ones in `.claude/rules/aspire.md`'s table: nothing is public before its scan, and a pipeline that skipped
    the scan when no engine was configured would make that rule a comment. With the switch off, uploads are refused
    and say so.
  - **Magick.NET** is a new dependency (PC-87). It is the only .NET decoder that writes AVIF, which the rules ask
    for; verified on the machine rather than taken on trust.
  - **`MediaReady` and `MediaRejected` are not published** (PC-93): a topic needs a subscriber, and the first is
    Recipes' (RP.1.2). A page polls the asset meanwhile.
  - **No `[OperationLimit]`**, the same gap RP.0.8 and RP.0.11 recorded: `LimitedOperation` does not exist. The
    upload route is on the gateway's `account` limit, and the body and pixel limits bound what one request costs.
  - **One shared building block**: `BoundedCopy` (`BuildingBlocks/Io`), because URL import and receipt scanning read
    untrusted bytes too; and `EdgeHardening.UseRequestBodyLimit` takes a per-route resolver, because the gateway's
    endpoints are configuration and carry no `[RequestSizeLimit]` (PC-94).
  - **The end-to-end fixture's startup budget went from ten minutes to twenty**, because the model gained two hosts
    and a container that loads a virus database before it answers.
- Review: `@integration-reviewer` found two blockers, thirteen warnings and eight suggestions. Both blockers and
  eleven warnings are fixed; the record's "Review" section lists each one and what was done. The two blockers were
  both about erasure:
  - an upload or a render already in flight could commit after the erasure had swept, leaving a picture nobody
    would ever list again while Identity had been told Media was finished — now a committed tombstone refuses every
    write path and the erasure sweeps until nothing is left (PC-95);
  - a storage write that lost its answer left bytes with no row to name them — the prefix is now swept before the
    row goes.
  Fixing the second blocker's sibling also exposed a hole in the first fix: deleting *all* of an account's rows in
  the first pass would delete one that arrived mid-pass and leave its bytes unreachable, so each pass now deletes
  exactly the assets whose bytes it swept. A test puts an upload in flight during the first sweep and proves both
  are gone before Media answers.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 138 Media (new), 156 BuildingBlocks (8 new, `Io/BoundedCopyTests`), 161 Identity (8 new in
    `Accounts/DeletionChoreographyTests`, and the existing deletion test updated because `CompletedAt` now waits),
    180 platform (6 new), 265 Catalog unchanged.
  - **The cross-service journey caught a startup defect no unit test could see.**
    `tests/PantryCooks.EndToEnd/MediaJourneyTests` is written — a cook uploads through the gateway, ClamAV scans it,
    Azurite holds the original, the worker renders it, a visitor who is not signed in is served a rendition, and
    deleting the account makes it 404 — with a second journey proving the scan is real using EICAR, the string every
    engine is required to report.

    Running it against the real stack is what found that `MediaStorageInitializer`, a hosted service and so a
    singleton, held the scoped object gateway: the Api would not start at all. The 138 service tests missed it
    because the test factory removed that hosted service and because the fakes replaced scoped providers with
    singletons — so the lifetime graph was never validated. Both are fixed, each fake now matches the lifetime of
    what it replaces, and reintroducing the mistake fails `MediaApiTests` with the container's own message. The
    record's "What the journey caught that no unit test could" says why that matters for every service after this
    one.
    
    With that fixed the pipeline runs end to end: **6 journeys pass**, the media one covering the upload through
    the gateway, ClamAV's scan, the original in Azurite, the worker's renditions, an anonymous visitor served an
    AVIF with an immutable cache header and an entity tag, EICAR refused by the real engine, and the rendition
    answering 404 once the account was deleted — the two-service deletion choreography over real Service Bus
    included.

    Two things about the journey itself, neither a product defect. The EICAR check began as a journey of its own and
    failed on a **429**, as did the deletion a run later: every journey in a run comes from one address and so shares
    one `account` rate-limit window at the gateway, and a sixth journey's sign-ups and deletion exhaust thirty a
    minute. So the EICAR check moved into the same journey as the accepted upload — where the scanner has
    demonstrably answered, so a refusal is its verdict rather than a cold start — and the fixture raises
    `Edge__AccountPermitsPerMinute`, the same way it already zeroes the session revalidation interval. What the
    limit does is still asserted by the platform tests over the route table and by Identity's abuse tests.
  - The new tests check that:
    - each format is walked from its signature to its last byte, and a file cut short, malformed, padded, animated,
      or with bytes after the picture is refused with the reason;
    - a JPEG may be followed by complete JPEGs (a gain map) but not by a video tail, and a ZIP record hidden in a
      comment segment — which the walk accepts, as it must — is refused by the trailer search;
    - a chunk length that would overflow `int` is refused rather than thrown on;
    - an infected file, an unscannable one and an oversized one each leave no row and no byte, and a lying
      `Content-Length` does not get a file past the limit;
    - the same bytes uploaded twice answer with the same asset, the same bytes for a different purpose do not, a
      rejected picture can be uploaded again, and two accounts uploading one photograph each own their own copy;
    - every rendition carries no profile at all, a camera's rotation is applied before its tag is stripped, a GPS
      position is recorded on the original and published nowhere, and nothing is scaled up;
    - an upload is not readable by anyone else before it is ready, a rejected asset and a rendition of one are not
      readable at all, and an asset someone else owns answers exactly as one that does not exist;
    - an erasure takes the rows, the originals and the renditions, answers even for an account with nothing, and
      leaves another account untouched; and an upload or a render that arrives during or after it writes nothing;
    - the gateway route, the API action and `Media:MaxUploadBytes` agree, and configuration may tighten the limit
      but never loosen it.
  - Broken on purpose, each was caught: a flat-colour fixture that compressed under the size limit failed its own
    assertion rather than passing silently; an EXIF orientation tag that did not survive the encoder failed the
    rotation test until the fixture wrote it properly; and deleting all of an account's rows in the erasure's first
    pass left an in-flight upload's bytes in storage, which is how that hole was found.
  - `events-v1.json`: Media's is new (`Media.AccountDataErased.v1` and the `Media.ProcessAsset.v1` command);
    Identity's gained `Identity.AccountDeletionRequested.v1`. Media's `openapi-v1.json` is new: three routes,
    four models.

## RP.1.2 Recipe core: title, slug, summary and media — MVP — done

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

- Delivered: the **Recipes** service (schema `recipes`) with its Api, Domain, Contracts and Tests, the recipe
  aggregate root the rest of Phase 1 hangs from, and the decisions in
  `docs/architecture-decisions/rp-1-2-recipe-core.md` (PC-97..PC-105). The owner approved the entity, its indexes and
  the read contract before implementation and chose on the three questions the design could not settle (PC-99,
  PC-100, PC-102).

  The shape:

  ```text
  Recipes            Id · Slug · Title · Summary? · Status · HeroPictureAssetId? · VideoAssetId?
                     CreatedAt · UpdatedAt · PublishedAt? · Version
                     UX Slug · IX (Status, PublishedAt)
  RecipeSlugs        Slug PK · RecipeId · IsCurrent · CreatedAt · RetiredAt?
                     every slug the recipe has ever had; UX (RecipeId) WHERE IsCurrent = 1
  RecipeGalleryItems Id · RecipeId → cascade · AssetId · Position
                     UX (RecipeId, Position) · UX (RecipeId, AssetId)
  RecipePictures     AssetId PK · AssetVersionId · Purpose · Width · Height · AltText? · RightsHolder?
                     Attribution? · ReadyAt · ObservedAt      — a projection of Media.MediaReady
  RecipePictureRenditions  Id PK · AssetId → cascade · Format · MediaType · Width · Height · ByteSize

  GET  /api/v1/recipes/{slug}                   anonymous, published only; a retired slug answers the
                                                recipe with redirectedFromSlug set
  GET  /api/v1/admin/recipes                    Editor; by slug, cursor-paged, filterable by state
  POST /api/v1/admin/recipes                    Editor; a draft
  GET  /api/v1/admin/recipes/{id}               Editor; any state, with every slug it has had
  PUT  /api/v1/admin/recipes/{id}               Editor; a different slug is a rename
  POST /api/v1/admin/recipes/{id}/publish       Editor
  ```

  What differs from what was asked:
  - **A recipe's pictures come from a projection of a new `Media.MediaReady.v1`** (PC-100), which is what RP.1.1
    reserved for this prompt (PC-93). The owner chose it over returning bare asset ids: the recipe page's largest
    element is its photograph, so its `<picture>`, `srcset` and dimensions belong in the recipe's own answer rather
    than behind a second service's call during the render — and it is the only thing a picture can be *checked*
    against, so "images go through the photo pipeline only" is enforced rather than hoped. `MediaRejected` is still
    not published: nothing subscribes to it, and a projection row is only ever made for a picture that became ready.
  - **`MediaPurposes` and the rendition route moved into Media's Contracts.** The event carries a purpose and a
    consumer decides from it, so the values are published vocabulary; `MediaRoutes.RenditionUrl` means Media's own
    responses and Recipes' projected URLs are built from one copy of the path.
  - **A retired slug answers 200 with `redirectedFromSlug`**, not a 301 (PC-99) — Catalog's precedent for a merged
    ingredient's key, and what lets the SSR page issue the 301 in RP.1.10. Uniqueness is over **every slug ever
    issued**, not the live ones, so a rename never frees the old one for someone else (PC-98); the one case a slug
    comes back is the recipe taking back its own.
  - **Editor-only admin routes are how a recipe exists** until CM-01's submission flow (PC-102), mirroring Catalog's
    AD-03 API. The owner declined a starter recipe set: a recipe is a title and a picture until RP.1.3–RP.1.5.
  - **The whole state vocabulary is in the first migration; only `draft → published` is implemented** (PC-103). The
    public read answers one state, so the public ServiceModel carries no `status` at all.
  - **`VideoAssetId` ships with a column, a read field and no way to set one** (PC-104): Media cannot hold a video
    until ED-03 (RP.10.17), and both halves exist now so that prompt adds behaviour rather than a schema change and
    a contract field.
  - **Recipes joins PC-53's deletion choreography** (PC-101), which RP.1.1 built with Media. The review showed why
    it could not wait for RP.1.7: the projection holds the uploader's own description of a photograph and the credit
    they asked for, and a recipe page serves both, so a photographer who deleted their account could still be named
    beside a published recipe. Recipes now carries an author key on the projection (not `IAccountOwned` — that
    filter would hide every photograph from every anonymous page, PC-88), a tombstone against a picture already in
    flight, a handler for `Identity.AccountDeletionRequested`, `Recipes.AccountDataErased.v1` on its own topic, and
    its name on `AccountDeletionParticipants.All` so Identity *waits* for it. Erasing takes the pictures off the
    recipes that showed them; the recipes stay published, because a photographer's deletion is not a recipe's
    retraction.
  - **A published recipe is edited in place** (PC-108), which `.claude/rules/recipes.md` says a published version
    should not be. RC-11's versioning is RP.10.13's, and refusing the edit until then would leave MVP with no way to
    correct a published page — the owner's decision, recorded in the rule file as well as the record.
  - **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11 and RP.1.1 recorded: `LimitedOperation` does not exist.
  - **Publishing is gated and idempotent** (PC-106) and **a slug the unique key refuses is an answer** (PC-107),
    both from the review rather than from the design shown: neither changes what the prompt asked for, and both
    change what the service does when something goes wrong.
- Review: `@architecture-reviewer` and `@api-contract-checker` found thirteen things between them. **Eleven are
  fixed**, each with a test — the publish route accepted any state and a republish moved `updatedAt` (PC-106); the
  slug race answered 500 (PC-107); `picture_not_ready` promised success for a picture that will never exist, and is
  now two codes; the stale-version check ran after content validation; the OpenAPI document declared every create
  field required while the server did not; `video` left the contract (PC-104); the repository made product decisions
  and returned a ServiceModel; a view model sat in the controller file; the gallery's null semantics were
  misdocumented; and — beyond this service — the event snapshot did not walk into records a message *carries*, so a
  field of `MediaRenditionV1` could be renamed without `EventContractTests` noticing in any service. Two findings
  are **open with the owner**, because each overturns a decision they took: the picture projection's account data
  (PC-101) and editing a published recipe in place (RC-11). The record's "Review" and "Known gaps" sections have
  both, and what was recorded rather than changed.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: 98 Recipes (new), 141 Media (3 new in `Processing/RenditionTests`), 162 Identity (1 new, and the two
    choreography tests rewritten over `AccountDeletionParticipants.All` so the next service to join needs its
    handler and not a test rewrite), 157 BuildingBlocks (1 new, for the event snapshot's nested fields), 189
    platform (2 new), and 265 Catalog unchanged.
  - **7 cross-service journeys pass**, the new one proving both seams this prompt adds over the real stack. An
    editor uploads a picture through Media, ClamAV scans it, the worker renders it, `Media.MediaReady` travels over
    the Service Bus emulator into Recipes' projection — and until it arrives the create is refused with
    `recipes.recipe.picture_not_ready.conflict`, which the journey asserts on the way past rather than waiting
    blindly. Then the recipe is published, a visitor who is not signed in reads it with the whole `srcset` in one
    call, fetches a rendition's bytes from Media, and after a rename the old slug still answers with the canonical
    one. Finally the account is deleted, and the journey watches all three services settle it: the recipe stays
    published and stops showing the photograph, and the rendition answers 404.
  - The new tests check that:
    - a slug is taken from a title the same way every time, accents folded and punctuation collapsed, and a title
      with nothing a slug can be made of is refused rather than given one;
    - a rename keeps every slug the recipe has ever had, through a second rename, and a slug another recipe has
      used — live or retired — is refused, while the recipe may take its own back;
    - a save without a slug is not a rename, and a slug that is not one can neither be read nor written;
    - a draft, and a retired slug of a draft, both answer exactly as a recipe that does not exist, byte for byte but
      for the correlation id;
    - the public answer carries no state, no concurrency token and nothing naming an account;
    - a picture the pipeline has not finished, one uploaded for something other than a recipe, and one named twice
      in a gallery are each refused, with the field each is about;
    - a projected picture carries the `srcset` a page writes verbatim, every URL on Media's own rendition route;
    - the same `MediaReady` delivered twice changes nothing, an older one does not undo a newer one, one with no
      rendition and one for an unknown purpose are ignored, and a body that is not the event is dead-lettered;
    - `Media.MediaReady` is written to Media's outbox with the renditions, and nothing is published for a picture
      that was refused or for an account whose pictures have been erased;
    - an erasure takes an account's projected pictures and their words, takes them off the recipes that showed them
      while leaving those recipes published and leaving another account's pictures alone, answers even for an
      account that uploaded nothing, answers twice without a second tombstone, and refuses a picture that arrives
      during or after it — and an editor holding the old version is told to read again rather than saving the
      picture back;
    - a deletion is not complete until every service on `AccountDeletionParticipants.All` has answered, and Media's
      answer alone no longer completes one;
    - `PublishedAt` is set once, a save or a publish from an older version is refused and writes nothing, and the
      editors' list pages by slug and filters by state.
  - Broken on purpose, each was caught: enqueuing `MediaReady` before `CompleteRenderAsync` left the outbox row to
    be committed by the inbox's save, so a consumer would have been told a picture was ready that no longer existed
    (PC-105); the slug pre-check was disabled entirely and every slug test still passed, which is what proves the
    unique key's refusal really becomes `slug_taken` and not a 500 (PC-107); and a seventh journey signing in
    exhausted the gateway's sign-in limit for the run's single address, which is the fixture's problem rather than
    the product's and is raised there with the others.
  - `events-v1.json`: Recipes' is new and holds one event, its erasure answer, with a guard test tying it to the
    `recipes-events` topic and its first subscriber. Media's gained `Media.MediaReady.v1`, additively, and then
    `MediaRenditionV1`'s own fields when the snapshot learned to walk into a record a message carries; Identity's is
    unchanged. Recipes' `openapi-v1.json` is new: five routes, eleven models, nothing required on create and
    `version` alone on save.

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

- Delivered: the groups a recipe's ingredients and its method are divided into, through the recipe's own editors'
  routes, and the decisions in `docs/architecture-decisions/rp-1-3-recipe-groups.md` (PC-109..PC-114). The owner
  approved the model, the rendering rule and the write seam before implementation, and chose on the two questions
  the design could not settle (PC-109, PC-110).

  The shape:

  ```text
  RecipeIngredientGroups  Id · RecipeId → cascade · Name? (100) · Position · CreatedAt
                          IX (RecipeId, Position) — not unique, deliberately (PC-112)
  RecipeStepGroups        the same columns and the same index

  POST /api/v1/admin/recipes          + ingredientGroups[], stepGroups[]  ({ name })
  PUT  /api/v1/admin/recipes/{id}     + ingredientGroups[], stepGroups[]  ({ id?, name })
  GET  /api/v1/recipes/{slug}         + ingredientGroups[], stepGroups[]  ({ id, heading })
  GET  /api/v1/admin/recipes/{id}     + ingredientGroups[], stepGroups[]  ({ id, name })
  ```

  What differs from what was asked:
  - **Every recipe has at least one group of each kind** (PC-109), unnamed until someone names it, rather than the
    zero-or-more the rule file's "opt-in" could be read as. The owner chose it so that RP.1.4's steps and RP.1.8's
    lines have exactly one home instead of a grouped path and an ungrouped one. `.claude/rules/recipes.md` now says
    so, and the migration backfills one of each kind per existing recipe.
  - **No new route.** Groups are fields of the recipe's own create and `PUT` (PC-110), because the recipe's
    `Version` token already guards its aggregate; subresource routes were put to the owner and declined. A group
    named by its `id` keeps its row and its contents, so a rename, a reorder and a deletion from the middle leave
    every surviving group's id alone — unlike the gallery, which is still rewritten wholesale.
  - **The public read carries `heading`, not `name`** (PC-111): the words to draw, or null when a recipe has one
    group, named or not. The rendering rule is the server's in one place, so the page, the SSR render and the apps
    cannot disagree; the editors' read still carries the stored `name`.
  - **Neither index is unique** (PC-112). Position cannot be, because a reorder is a cycle of updates no statement
    order satisfies; name is not, because an index would answer case-sensitively on SQLite and insensitively on SQL
    Server and would answer with an exception rather than a field path. One method writes positions and one rules
    class checks names.
  - **An omitted group list means one unnamed group — the one the recipe already had** (PC-113), so a client that
    says nothing about grouping keeps the group the recipe's future lines and steps are in. The `PUT`'s replace
    semantics are otherwise RP.1.2's, third-group-and-beyond deletion included — and that is the one decision in
    this prompt **left open with the owner**, because it grows: a forgotten `ingredientGroups` costs a heading
    today and will cost the recipe's ingredients once RP.1.8 puts them inside a group. The record says what the two
    ways out are and that nothing in MVP depends on the answer yet.
  - **No new error code** (PC-114): every group refusal is `recipes.recipe.invalid` under the path of the group and
    field it is about (`ingredientGroups[1].name`). Recipes now answers several field errors at once, through an
    `Invalid(errors)` helper of Catalog's shape, because both kinds of group are checked together.
  - **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11, RP.1.1 and RP.1.2 recorded.
- Review: `@test-gap-analyzer` found eleven things. **One was a defect and is fixed** — a `null` *element* in a
  group list was read as a new unnamed group, so a save sending one would have inserted a group and deleted the
  recipe's own unnamed group with everything in it; it is now refused under that element's path. **Six were real
  test gaps and are closed**, each with a test: the mixed save that proves positions come out 1..n, a refused
  change writing nothing, a create refused for its slug leaving no group row, an erasure leaving groups alone while
  still making an editor's save stale, a retired slug's read carrying its headings, and the bounds themselves (50
  groups, a 100-character name after trimming) being allowed. **Three are recorded** rather than changed: the
  concurrent race answers `concurrency.stale.conflict` where the sequential one answers
  `recipes.recipe.stale.conflict` (both classified `reread`; RP.1.2's seam, and the SQLite host cannot interleave
  two writers), no test executes the migration (`EnsureCreatedAsync`; the backfill was verified by hand against
  SQL Server 2025 with rows present, and the missing snapshot-drift check is missing for every service), and NFC
  and NFD spellings of one heading are different names. Writing the first of those tests found the omitted-field
  edge biting in Recipes' **own fixture**: `RecipesHost.RenameAsync` omitted the group fields, so every rename in
  the suite was silently clearing the recipe's grouping. The helper now carries them forward by id, and the
  behaviour is pinned by a test of its own — which is also why PC-113 is left open with the owner.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **130 Recipes**, up from RP.1.2's 98 — 31 of them the new `Recipes/GroupTests.cs` and one new in
    `Recipes/ErasureTests.cs` — and 157 BuildingBlocks, 265 Catalog, 162 Identity, 141 Media and 189 platform all
    unchanged and passing.
  - **7 cross-service journeys pass.** The recipe journey now also proves the groups over the real stack: a recipe
    created with none answers one unnamed group of each kind with no heading to draw, the rename's `PUT` names that
    group by its id and adds a second beside it, and the visitor's next read carries both headings with the first
    group's id unchanged — a group kept rather than replaced, over the gateway and the Service Bus.
  - The new tests check that:
    - a recipe created without groups has one unnamed group of each kind, as a row and in both reads;
    - groups are written in the order given, with contiguous positions from 1, and read back in it from a second
      query;
    - a reorder keeps all three rows and all three ids and rewrites the positions; a rename keeps the id and leaves
      its neighbours alone; a deletion from the middle closes the positions up and takes only that row;
    - a save that names no groups at all keeps the group the recipe already had, by id, and one that sends an empty
      list keeps the first of several and deletes the rest;
    - a blank name is an unnamed group and a name is trimmed; one unnamed group beside named ones is allowed;
    - two groups sharing a name in either case, two unnamed groups, a name longer than its column, more groups than
      a recipe may have, an id on a create, another recipe's id and the same id twice are each refused — the last
      five under the path of the group and field they are about, and with neither recipe losing a group;
    - a save from an older version writes no group, leaving the first editor's two in place;
    - problems with both kinds of group are answered in one response;
    - a recipe with one group draws no heading even when that group is named, a second group brings the first's
      heading back without it being typed again, an unnamed group beside a named one draws none of its own, and a
      read through a retired slug carries the headings as the canonical one does;
    - one save may keep a group, insert one in the middle and delete another, and the positions come out exactly
      1..n in the order given — which is the whole of what the non-unique position index gives up;
    - a `null` in the list is refused rather than taken for an unnamed group, and neither of the recipe's own
      groups moves;
    - a refusal writes nothing: not the group that was fine, not the version, not a position, and a create refused
      for its slug leaves no group row behind;
    - an account's erasure leaves a recipe's groups exactly as they were — both group tables are `NotAccountData` —
      while still moving the recipe's version, so an editor part way through regrouping it is told to read again;
    - the bounds themselves are allowed: 50 groups, and a 100-character name measured after it is trimmed;
    - the two kinds of group do not share a namespace, so one recipe may have an ingredient group and a step group
      both called "For the sauce".
  - The migration's backfill, which no unit test executes (`EnsureCreatedAsync`) and which the journeys only run
    against an empty table, was run by hand against SQL Server 2025 with three recipes present: three unnamed
    groups of each kind at position 1, stamped `+00:00`.
  - `openapi-v1.json` regenerated and the diff read: purely additive — two optional request fields on the create
    and the save, two response arrays on each read model, and three new schemas. `events-v1.json` is unchanged;
    Recipes publishes nothing new.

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

- Delivered: a recipe's ordered steps with their photographs, their timers and the ingredient lines they use,
  inside the step groups RP.1.3 built, and the decisions in
  `docs/architecture-decisions/rp-1-4-recipe-steps.md` (PC-115..PC-120). The owner approved the step model, the
  write seam and the reference rule before implementation, and chose on the three questions the design could not
  settle (PC-115, PC-116, PC-120).

  The shape:

  ```text
  RecipeIngredientLines        Id · RecipeId (indexed, no FK) · IngredientGroupId → cascade · Position
                               Text (500) · CreatedAt
  RecipeSteps                  Id · RecipeId (indexed, no FK) · StepGroupId → cascade · Position
                               Text (2000) · PictureAssetId? · TimerSeconds? · CreatedAt
  RecipeStepIngredientLines    (StepId, IngredientLineId) · Position
                               line side cascades; step side NO ACTION + EF ClientCascade (PC-118)

  POST /api/v1/admin/recipes        ingredientGroups[].lines[]  ({ id?, text })
  PUT  /api/v1/admin/recipes/{id}   stepGroups[].steps[]        ({ id?, text, pictureAssetId?, timerSeconds?,
                                                                  ingredientLineIds[] })
  GET  /api/v1/recipes/{slug}       + lines[] ({ id, text }) and steps[] ({ id, number, text, picture?,
                                                                            timerSeconds?, ingredientLineIds[] })
  GET  /api/v1/admin/recipes/{id}   the same, with `name` for `heading`, plus warnings[] ({ path, message })
  ```

  What differs from what was asked:
  - **The ingredient line row arrives here** (PC-115), minimally: the author's text, its group and its position,
    and nothing parsed. RC-04's references had nothing to reference — RP.1.3 parked the row in RP.1.8, whose own
    scope (RC-02) is the parser — so without it the prompt's `SCOPE` line, its `RESTRICTION` and its "verify with
    tests for references" were all undeliverable. RP.1.8 adds its columns to a row that exists.
  - **PC-113 is replaced** (PC-116), as RP.1.3's record asked be decided "before RP.1.4 and RP.1.8 put anything
    inside a group". An omitted `ingredientGroups` or `stepGroups` now leaves the recipe's grouping, lines and
    steps alone, and an explicit `[]` is what clears them. Under PC-113 the same omitted field would have deleted
    the recipe's ingredients and its whole method and answered `200`. It breaks the `PUT`'s replace rule for two
    fields; `Slug` has been that exception since RP.1.2 for the same reason, and the `PATCH` the record describes
    stays available rather than taken.
  - **A step's number is the server's and is stored nowhere** (PC-117): 1..n across the whole method, running on
    through each heading rather than restarting at it, computed in `RecipeMapping` exactly as the heading rule is
    (PC-111). `Position` stays within the group, so a reorder or a group's deletion renumbers without touching a
    step.
  - **A new warning channel** (PC-118). A reference to a line the same save removes is dropped, the save succeeds,
    and `warnings: [{ path, message }]` on `AdminRecipeServiceModel` says so — a shape nothing in PantryCooks had,
    now also in `.claude/rules/api-contract.md`. A reference naming a line the recipe never had is refused
    `recipes.recipe.invalid` under the step's path, by PC-114's reasoning. The line-side foreign key cascades, so
    "never dangling" is the schema's guarantee too; the step side cannot also cascade, because two cascade paths
    into one table are what SQL Server refuses.
  - **A step cannot reference a line created in the same request** (PC-120): a new line has no id yet. Client-chosen
    ids and request-local keys were both put to the owner and declined.
  - **No new error code and no new route**, continuing PC-110 and PC-114.
  - **No `[OperationLimit]`**, the same gap RP.0.8, RP.0.11, RP.1.1, RP.1.2 and RP.1.3 recorded.
- Review: `@test-gap-analyzer` found eleven things. **One was a defect and is fixed** — a step's
  `ingredientLineIds` were checked for duplicates against the references already *kept*, so a line the same save
  removes, named twice in one step, was counted as two dropped references and the save succeeded, where the
  identical mistake about a surviving line is refused; the two halves of PC-118's boundary disagreed, and it now
  checks every id named. **Seven were real test gaps and are closed**, the worst of them PC-116's own rule, which
  was pinned only by group id and would have survived a regression that emptied the lines and steps under a kept
  group; also the absent-versus-`[]` distinction over HTTP, a line and a step moved out of a group the same save
  deletes (which only works because EF writes the move before the old group's deletion), deleting a step with
  references — the one path nothing but the application protects, now also in the journey against real SQL Server —
  another recipe's line or step id, step deletion and `stepGroups: []`, and one erased picture in four places
  across two recipes. One more was added beside them, closing a gap RP.1.3 recorded as missing for **every**
  service: `MigrationTests` asserts `HasPendingModelChanges` is false, because the suite's SQLite host builds its
  schema from the model and never reads a migration. **Three are recorded** rather than changed: two editors saving
  at one version (RP.1.2's seam, needing a SQL Server fixture the repository does not have), the delete actions
  themselves not being asserted in `sys.foreign_keys` — the journey proves the behaviour that depends on them
  instead — and the absence of `CHECK` constraints, which is a question about every table.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **178 Recipes**, up from RP.1.3's 130 — 45 of them the new `Recipes/StepTests.cs`, one the new
    `Architecture/MigrationTests.cs`, with `GroupTests` rewritten where PC-116 changed what an omitted field does
    and `ErasureTests` and `RecipesApiTests` each gaining one — and 157 BuildingBlocks, 265 Catalog, 162 Identity,
    141 Media and 189 platform all unchanged and passing.
  - **7 cross-service journeys pass.** The recipe journey now also proves the method over the real stack: the
    rename's `PUT` adds lines to both groups and says nothing about the step groups, which keeps them (PC-116); a
    second save writes three steps across two groups, one with a photograph and a reference, one with a 2400-second
    timer; the visitor's read answers them numbered 1, 2, 3 across the heading with the step's picture drawn from
    the same projection as the hero's; and a third save removes a line without mentioning the steps, answers one
    warning under `ingredientGroups`, and the visitor's next read no longer references that line. A fourth save
    then deletes a step group holding a referenced step, which is the one thing the unit suite cannot prove: the
    reference table's foreign key to the step is `NO ACTION`, so only a real SQL Server says whether the
    application's own removal is what keeps that request from being a 547.
  - `openapi-v1.json` regenerated and the diff read: no route changed and no request field became required. The
    group view models split in two and gained optional `lines`/`steps`, so a request that predates this prompt is
    unchanged on the wire; the response models gained `lines`, `steps` and `warnings`, and seven schemas are new.
  - The migration adds three empty tables and backfills nothing: unlike a group, of which every recipe has at least
    one, a line and a step are zero-or-more.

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

- Delivered: a recipe's prep, cook and rest times, its computed total, its yield wording, its serving count and
  its difficulty. The decisions are in `docs/architecture-decisions/rp-1-5-recipe-times.md` (PC-121..PC-126). The
  owner approved the fields and the computation before implementation, and chose on three questions:
  - what total time is when only some parts are entered (PC-122);
  - when the measured batch lands (PC-124);
  - what happens to a total a client sends (PC-123).

  The shape:

  ```text
  Recipes   + PrepMinutes? · CookMinutes? · RestMinutes?      0..43,200 minutes; 0 is an answer, null is not
            + YieldText? (100) · Servings? (1..1,000) · Difficulty? (easy | medium | hard)

  POST/PUT /api/v1/admin/recipes   times { prepMinutes?, cookMinutes?, restMinutes? }   totalMinutes → refused
                                   yield { text?, servings? } · difficulty?
  GET  /api/v1/recipes/{slug}      times { prepMinutes, cookMinutes, restMinutes, totalMinutes } | null
  GET  /api/v1/admin/recipes/{id}  yield { text, servings } | null · difficulty | null
  ```

  What differs from what was asked:
  - **The measured batch is not here** (PC-124). `.claude/rules/recipes.md` keeps a yield as three parts. RP.1.5
    ships the author's wording and the serving count. The batch ("2 loaves", "22–26 cookies") needs the exact
    quantity type and Catalog's unit ids, both of which arrive with RP.1.8. The owner chose to wait rather than
    have two shapes of a quantity in the meantime.
  - **Total time is the sum of the parts entered** (PC-122). It is null only when none was entered, and then there
    is no `times` at all. It is computed on every read and stored nowhere, for the same reason a step's number is
    (PC-117).
  - **A `totalMinutes` in a request is refused** under `times.totalMinutes` (PC-123), rather than skipped as an
    unknown field. The cost is a documented request field whose only accepted value is null.
  - **The bounds are the family schema's** (PC-121), so every recipe kept here makes a valid PF-04 document. A test
    reads `recipe.schema.json` itself to hold them together.
  - **The `PUT` replaces them** (PC-126): one left out is cleared, as the summary is. They are not PC-116's
    exceptions, because a figure can be typed again. The rename and save test helpers now send them back.
  - **No new error code, no new route, no event**, and **no `[OperationLimit]`**: the same gap every prompt since
    RP.0.8 has recorded.
- Review: `@test-gap-analyzer` raised eight points. **Two were test gaps and are closed:**
  - a malformed or overflowing number is a model-binding 400 that names its field, and never a 500;
  - the journey proves on real SQL Server that a `PUT` without times clears them.

  **Six are recorded rather than changed**, each in the record's "Review" section:
  - that 400 carries no stable `code`, which is a BuildingBlocks change for every service;
  - the read model is not itself a family-schema document, because a mapper writes that;
  - there are no `CHECK` constraints, a question about every table;
  - RP.1.2's title check still answers alone;
  - the family schema has no difficulty, and yield wording is counted in UTF-16 units, which makes PantryCooks the
    stricter side;
  - no event carries these fields yet.
- Verification:
  - `dotnet build` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **230 Recipes**, up from RP.1.4's 178. 46 of them are the new `Recipes/TimesAndYieldTests.cs` and 6 are
    new in `Api/RecipesApiTests.cs`. Platform (189) and Catalog (265) are unchanged and pass.
  - The new tests check that:
    - the six values are kept and both reads carry them;
    - a recipe that says none of it answers null, never zeros;
    - total time is the sum of whichever parts were entered, across nine combinations, including 0 as an answer;
    - a cook time of 0 is kept apart from one not given;
    - `totalMinutes` is refused, alone or beside the parts, and nothing is written;
    - minutes below 0 or above the ceiling, servings of 0, negative or above 1,000, a yield over 100 characters and
      a difficulty off the list (including `Easy`) are each refused under their own path;
    - the bounds themselves are allowed, and three parts at the ceiling still add up;
    - every problem with the times, yield, difficulty and groups is answered in one response;
    - a save replaces them and clears what it leaves out, and a save that sends back what it was answered with
      changes nothing;
    - a refused save and a stale save write none of it;
    - a retired slug reads them as the canonical one does, and a draft's are not public;
    - the limits equal the family schema's;
    - over HTTP, the parts and the computed total are under the names a page binds to, a sent total is refused
      under its own path, and a non-whole serving count is refused before the recipe.
  - **The recipe journey was extended but not run.** It needs Docker and `aspire run` stopped, and `aspire run`
    was live. It now creates the recipe with times, yield and difficulty and reads a total of 60 that no one typed,
    from the columns MigrationService adds. It then reads them cleared after the rename's `PUT`.
  - `openapi-v1.json` was regenerated and the diff read: it is purely additive, with no line removed. Two optional
    request objects and `difficulty` were added on the create and the save, three nullable response fields on each
    read model, and four new schemas. `events-v1.json` is unchanged.
  - The migration adds six nullable columns to `recipes.Recipes` and backfills nothing: every existing recipe
    simply has not said.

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

- Delivered: a recipe's cuisine, course, meal type, occasion, season, main ingredient, technique and equipment as
  managed taxonomy terms, and the decisions in `docs/architecture-decisions/rp-1-6-recipe-taxonomy.md`
  (PC-127..PC-133). The owner approved the taxonomy model and the 112 seed terms before implementation, and chose on
  three questions:
  - how Recipes first learns the terms: by the event **and** a backfill now (PC-130);
  - what an omitted taxonomy does on a `PUT`: clears it (PC-131);
  - whether a visitor sees a retired term: never (PC-132).

  The shape:

  ```text
  Catalog   TaxonomyTerms (Facet, Key unique) · TaxonomyTermNames (TermId, Locale)
            GET /api/v1/catalog/taxonomy?facet=&locale=       anyone; active terms by facet
            GET /internal/v1/catalog/taxonomy-terms           service tokens only; every term
            Catalog.TaxonomyTermChanged.v1 → catalog-events/recipes
  Recipes   TaxonomyTerms + TaxonomyTermNames (projection) · RecipeTaxonomyTerms (RecipeId, TermId) · Position
            POST/PUT /api/v1/admin/recipes   taxonomy { cuisines[], courses[], mealTypes[], occasions[], seasons[],
                                                        mainIngredients[], techniques[], equipment[] }   — keys
            GET /api/v1/recipes/{slug}       taxonomy { cuisines: [{ key, name }], … }
            GET /api/v1/admin/recipes/{id}   taxonomy { cuisines: [{ key, name, retired }], … }
  ```

  What differs from what was asked:
  - **Two services, not one** (PC-127). The prompt names Recipes, but taxonomy is Catalog's in the service catalog,
    and RP.4.5 edits terms there. So Catalog owns the terms, the seed, the public read and the event, and Recipes keeps
    a projection, as it does Media's pictures. This is Catalog's first event; `IngredientChanged` and
    `IngredientsMerged` still wait for a subscriber (PC-60).
  - **The first service-to-service call** (PC-130). Recipes reads every term from Catalog's internal API when it
    starts, so a message the emulator lost is made good. It uses RP.0.3's service-token building blocks for the first
    time, and the AppHost declares the edge `(recipes, catalog)`.
  - **The starter terms are code, loaded once per version with an event each** (PC-128), by the same loader as the
    starter catalogue, rather than migration seed data, which cannot write the outbox.
  - **A retired term may be kept but never added** (PC-131), so retiring a cuisine does not make its recipes
    unsaveable.
  - **Not here** (PC-133): schema.org `recipeCuisine`/`recipeCategory` (RP.1.12), taxonomy in the family schema
    (PF-04, a release change), an event from Recipes carrying the terms (with Search's subscription), an editor
    screen, and `[OperationLimit]`, the gap every prompt since RP.0.8 has recorded.
- Review: `@service-boundary-auditor` found no blocker. **Its one warning was a defect and is fixed:** a malformed
  term was completed and logged, out of sight of the dead-letter monitoring, and is now dead-lettered with its
  reason. `@test-gap-analyzer` found thirteen things. **Six are closed:**
  - that same defect, whose test had pinned the wrong behaviour;
  - a term with no default-locale name would have been drawn as its bare key;
  - nothing held Recipes' facets to Catalog's list;
  - the Gateway's mapping of Catalog's JSON was untested;
  - a rollback test accepted any exception;
  - a malformed taxonomy shape over HTTP was untested.

  **Seven are recorded** in the record's "Known gaps": a save racing a retirement, the backfill racing a delivery,
  the hosted retry loops, a publish that does not re-check terms, a key conflict blocking the backfill, one-character
  keys, and the unrun journey.
- Verification:
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **283 Recipes**, up from RP.1.5's 230 — 48 in the new `Recipes/TaxonomyTests.cs` and 5 in
    `Api/RecipesApiTests.cs`; **282 Catalog**, up from 265 — the new `Catalogue/TaxonomyTests.cs`,
    `Api/TaxonomyApiTests.cs` and a topic guard; **189 platform**, with the new topic, subscription and internal-call
    edge; 157 BuildingBlocks, 162 Identity and 141 Media unchanged and passing.
  - Two rules were broken on purpose to check the tests catch them: showing a retired term to a visitor, and refusing
    a retired term a recipe already has. Each failed a test, and both were restored.
  - **The recipe journey was extended but not run**: it needs Docker and `aspire run` stopped, and `aspire run` was
    live. It now reads Catalog's starter cuisines through the gateway, creates the recipe with four terms (waiting
    out the taxonomy's 400 until the terms reach Recipes by event or backfill), reads them back, and reads them
    cleared after the rename's `PUT`.
  - `openapi-v1.json` regenerated for both services and the diffs read: additions only. Catalog gains its two
    routes and six schemas; Recipes gains an optional `taxonomy` on the create and the save, `taxonomy` on both reads,
    and five schemas.
    Catalog's `events-v1.json` goes from `[]` to its one event; Recipes' is unchanged.
  - Two migrations: Catalog's adds two empty tables, which the loader fills; Recipes' adds three empty tables, which
    the event and the backfill fill. Neither backfills a recipe: every existing recipe simply has no terms.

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

- Delivered: a recipe's author, source and test-kitchen status, and the decisions in
  `docs/architecture-decisions/rp-1-7-recipe-provenance.md` (PC-134..PC-139). The owner approved the fields and who
  may set each before implementation, and chose on two questions:
  - how "tested" is set before Editorial exists: an interim route for the `TestKitchen` role (PC-138);
  - what an author's deletion does: the recipes stay and lose their byline (PC-137).

  The shape:

  ```text
  Recipes   + AuthorAccountId? (indexed) · Source (default 'editorial') · TestedAt?
  GET  /api/v1/recipes/{slug}                    + source · testKitchen { tested, testedAt }      no author
  GET  /api/v1/admin/recipes/{id}                + authorAccountId · source · testKitchen
  PUT  /api/v1/admin/recipes/{id}/test-kitchen   { version, tested }   TestKitchen role only, editorial only
  ```

  | Field | Set by | Changed by |
  | --- | --- | --- |
  | Author | The server, from the creating session | Never by a route; cleared by the author's deletion |
  | Source | The server, by the creating route | Never |
  | Tested | The `TestKitchen` role, on an editorial recipe | The `TestKitchen` role |

  What differs from what was asked:
  - **Six sources, not four** (PC-135): `.claude/rules/recipes.md` also names `creatorpantry` and `ai-adapted`, and
    both are vocabulary from the start. Only the editors' create exists, so only `editorial` is written today.
  - **An interim route for the mark** (PC-138). The rules give "tested" to Editorial's workflow, which does not exist
    until RP.4.1; RP.4.2 replaces the route with `RecipeTested` and retires it. Reading the editors' routes is now the
    `TestKitchen` role's as well as the `Editor`'s, because a tester needs a recipe's version; every write is one
    role's alone.
  - **Imported and AI-adapted are no one's but their account's** (PC-136). Every public read and the editors' read
    and list leave them out, so a row forced to `published` is still a 404, and staff cannot see one. The editors'
    publish now publishes **editorial recipes only**: community and syndicated recipes go public through moderation.
    No route creates any of these yet.
  - **A new erasure action in BuildingBlocks** (PC-137). `AccountErasure.Anonymize` keeps a row and clears whom it
    names; the coverage guard refuses it for an account's own rows and for a personal column. `recipes.Recipes` is now
    account data, listed as `Anonymize`. The author's private copies are deleted rather than anonymized, and a
    session that outlives its account creates recipes with no author.
  - **Not here** (PC-139): an author on a public page (bylines are RP.4.3's, from profiles), an audit trail for the
    mark (RP.3.1), tester notes (RP.4.2), an event carrying any of it, and `[OperationLimit]`.
- Review: `@test-gap-analyzer` found ten things. **Five were defects and are fixed**, each with a test:
  - the editors' publish went round moderation for community and syndicated recipes, and a test asserted it;
  - staff could read an account's private copy;
  - an author's deletion anonymized their private copies instead of deleting them;
  - a session that outlived its account could still name it as author;
  - a test-kitchen verdict left out of the body read as `false` and took the mark off.

  A stale unmark is now tested too. **Recorded rather than changed**, in the record's "Known gaps": whether a
  content edit clears the mark (**the owner's question**), a create racing an erasure, no `CHECK` on `Source`, and the
  backfill having run only on SQLite.
- Verification:
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **324 Recipes**, up from RP.1.6's 283: 29 in the new `Recipes/ProvenanceTests.cs` and 12 in the new
    `Api/RecipeRolesApiTests.cs`. **159 BuildingBlocks**, up from 157, for `Anonymize`. 189 platform tests pass
    unchanged. One BuildingBlocks analytics sweep test timed out once under load and passed on four reruns; its code
    is unchanged.
  - The authorization tests:
    - an editor is refused the mark;
    - a tester reads the editors' routes, marks a recipe, and is refused create, save and publish;
    - a moderator and a platform admin are refused both;
    - a person with no role is refused, and a visitor is unauthorized;
    - one person holding both roles does both;
    - a body naming an author, a source or a mark, on a create or a save, changes none of them;
    - neither an editor nor a tester can read or list an account's private copy.
  - Three rules were broken on purpose to check the tests catch them: the mark open to editors, the public source
    filter, and the author's erasure. Each failed a test, and all three were restored.
  - **The recipe journey was extended but not run**: it needs Docker and `aspire run` stopped, and `aspire run` was
    live.
  - `openapi-v1.json` regenerated and the diff read: 156 lines added, none removed. One route, two schemas, `source`
    and `testKitchen` on both reads, and `authorAccountId` on the editors'. `events-v1.json` is unchanged.
  - The migration adds three columns to `recipes.Recipes`. Every existing recipe becomes `editorial` with no author,
    because until now only editors could create one and no one recorded who did.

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

- Delivered: a deterministic ingredient line parser, a projection of Catalog's ingredients for it to match against, a
  person's confirmation and a review queue, and the measured batch PC-124 deferred. The decisions are in
  `docs/architecture-decisions/rp-1-8-ingredient-parser.md` (PC-140..PC-148). The owner approved the grammar, the
  confidence rule, the storage and routes and the cross-service contract before implementation, and chose on four
  questions:
  - the fixture's lines come from a US Government public-domain source (PC-146);
  - the measured batch lands here (PC-147);
  - a recipe with lines awaiting review may be published (PC-145);
  - the change touches Catalog as well as Recipes (PC-141).

  The shape:

  ```text
  Catalog   Catalog.IngredientChanged.v1 { ingredientId, key, state, mergedIntoId?, version, names[], words[] }
            GET /internal/v1/catalog/ingredients?after={key}           service tokens; 500 a page
  Recipes   Ingredients · IngredientNames · IngredientWords            projection, filled by event and backfill
            RecipeIngredientLines + the parse: status · confidence · reasons · parser version · quantity (rational)
                                    · unit key and word · ingredient id · item · preparation · optional
            Recipes + yield batch (amount or range, unit key or word)
            GET  /api/v1/admin/recipes/{id}                            lines[].parse
            GET  /api/v1/recipes/{slug}                                lines[].structure, parsed or confirmed only
            PUT  /api/v1/admin/recipes/{id}/ingredient-lines/{lineId}/parse      Editor
            GET  /api/v1/admin/recipes/ingredient-lines/needs-review             the queue
  ```

  What differs from what was asked:
  - **Two services, not one** (PC-141). The parser matches against Catalog's ingredients, so Catalog publishes
    `IngredientChanged` (PC-60's design, narrowed to names and words), adds a paged internal read, and Recipes
    projects both. The matching form moved to BuildingBlocks so both read words by one rule (PC-140).
  - **The fixture's source changed** (PC-146). The owner approved USDA MyPlate Kitchen, which did not resolve from
    the development machine; the 508 lines are every ingredient line of NHLBI's Heart-Healthy Eating collection,
    likewise public domain and copied verbatim.
  - **The measured batch is here** (PC-147), closing PC-124.
  - **Two reasons beyond the design**: `alternative-noted`, for a second ingredient offered after "or", and
    `another-ingredient`, for a different ingredient after the item's comma (PC-144). Either may carry an allergen the
    matched ingredient does not.
  - **A sweep parses lines without a save** (PC-145): every line written before this prompt, every line waiting for a
    person, and any parsed by an older grammar, hourly. It never touches a confirmation or a recipe's version.
  - **The taxonomy projection's version is now a concurrency token**, fixing a flaw RP.1.6 shipped (PC-141).
  - **No new error code** and **no `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Review: `@test-gap-analyzer` found twelve things. **Two were defects and are fixed**, each with tests:
  - "1 Tbsp butter (or margarine)" parsed confidently, so the alternative never reached a person;
  - two concurrent deliveries of one ingredient could put the projection back a version.

  **Five gaps are closed**: a second ingredient after the comma, amounts and ranges in words, lines no save had
  parsed, a re-save moving a waiting line to the back of the queue, and a test that "whole wheat flour" never becomes
  another flour. **Five are recorded** in the record's "Known gaps": no route to sample confident lines, the queue
  cursor not run on SQL Server, a size with no count, an omitted batch clearing the batch, and staff seeing a
  community draft's lines in the queue.
- Verification:
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - **The fixture: 508 real lines, 389 parsed without help (76.6%), and none of the confident ones wrong.** Of the 119
    sent to a person, 77 have no ingredient in the starter catalogue (lemon juice ×14, white pepper, "olive or canola
    oil"), 21 were right but unsure, 21 have a catalogue answer the parser did not find, and 2 were guessed
    differently, and flagged. The grammar was written with these lines in view, so the share is optimistic; the test
    fails on any confident wrong line and below 75%.
  - Tests: **528 Recipes**, up from RP.1.7's 324: the parser's grammar, fixture, fraction and family-schema tests, the
    save path, confirmation, queue, projection, sweep and batch, and the routes over HTTP. **269 Catalog** (282 less
    the 22 matching-form tests that moved, plus the event and the internal read). **181 BuildingBlocks**, up from 159
    with those tests. 189 platform, 162 Identity and 141 Media pass unchanged but for the platform's subscription
    test, which now reads both of Catalog's event types.
  - **The recipe journey was extended but not run**: it needs Docker and `aspire run` stopped, and `aspire run` was
    live. It now parses the traybake's lines against the real starter catalogue, finds "2 peppers" in the queue,
    confirms it as bell peppers and reads it back.
  - `openapi-v1.json` regenerated for both services and the diffs read: additions only, with no route or schema
    removed. The editors' line schema is a superset of the old one; the public line gains `structure`; requests gain
    only optional fields. Catalog's `events-v1.json` gains `IngredientChanged`.
  - One Recipes migration: 22 nullable columns (15 on the lines, 7 on the recipe's yield) and `IsOptional` (default
    false), and three empty tables, which the backfill fills. It backfills no line; the sweep parses them.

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

- Delivered: diet tags and allergen flags on every recipe, computed from its canonical ingredients on every read and
  stored nowhere, and a moderator's override of one tag, with a reason, on an append-only record. The decisions are in
  `docs/architecture-decisions/rp-1-9-diet-allergen-tags.md` (PC-149..PC-156). The owner approved the rule per tag,
  the unknown-status handling and the override before implementation, and chose on three questions:
  - Catalog answers each ingredient for vegetarian, vegan and gluten-free, from a conservative starter review (PC-153,
    PC-154);
  - low-carb and high-protein stay not confirmed until nutrition exists, settable only by a moderator (PC-150);
  - "audited" is an append-only record in Recipes until RP.3.1 (PC-152).

  A fourth question, whether the ingredient editor page gains the diet answers, had no answer; the page gained them.

  The shape:

  ```text
  Catalog   IngredientDiets · suitable | not-suitable · editor-review · citation      admin save, read, merge
            Catalog.IngredientChanged.v1 + allergens[] + diets[]   (optional)          starter-diets.json, loaded once
  Recipes   Ingredients + HasFacts · IngredientAllergens · IngredientDiets             the projection's facts
            RecipeTagOverrides · RecipeTagAuditEntries
            GET  /api/v1/recipes/{slug}                  + tags { diets[], allergens[] }: key, name, state, basis
            GET  /api/v1/admin/recipes/{id}              + tags: + computedState, lineIds, needsNutrition, override
            PUT  /api/v1/admin/recipes/{id}/tags/{tag}   Moderator
            GET  /api/v1/admin/recipes/{id}/tags/audit   staff
  ```

  What differs from what was asked:
  - **Two services and a page, not one service.** No ingredient said what diet it suited, so Catalog gained per-diet
    answers, its event and internal read carry every answer, and Recipes' projection holds them (PC-153, PC-155).
    The ingredient editor page gained a Diets section.
  - **The event guard gained a reviewed exception** rather than the fields being renamed (PC-155). Its "allergen" and
    "diet" word-match keeps a member's diets inside Identity and Household; an ingredient's facts are platform reference
    data. Catalog's own test names the two fields; every other such field is still refused. `.claude/rules/tenancy.md`
    says so.
  - **High-protein is Recipes' own key**; Catalog has no such diet. Pescatarian, keto and paleo are not computed.
  - **Dairy-free is the milk allergen**, never answered or overridden on its own, so the two cannot disagree.
  - **A moderator can now read the editors' routes**, because an override names the version read. Every write there
    stays the editors' (and is tested refused to a moderator).
  - **The override record is interim**, until RP.3.1's admin audit log takes the rows over. An account's deletion
    anonymizes it.
  - **The starter review answers 341 of 351 ingredients**, leaving 10 with none; it answers only where the food itself
    settles the question (PC-154).
  - **No tag event**: Search's facets need one, designed with its first subscriber (PC-156).
  - **No new error code beyond Catalog's merge conflict** (`catalog.ingredient.merge_diets.conflict`), and **no
    `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Review: `@test-gap-analyzer` ranked thirteen items. **Six were defects and are fixed**, each with a test that fails
  without the fix:
  - a "free of" override survived a Catalog correction (the fingerprint now covers the ingredients' answers);
  - a moderator could override a known `contains` to "free of" (refused);
  - dairy-free and an overridden milk could disagree (dairy-free follows milk in effect);
  - a diet override could contradict an allergen, such as vegan with milk (refused);
  - one bad answer in a newer Catalog message kept the older answers in force (the bad answer is dropped);
  - an override could be recorded with no actor (it throws).

  **Three gaps are closed** with tests: a moderator's reads and refused writes, no reason or actor on a public read of
  an override, and a moderator reading the record. **Four are recorded** in the record's "Known gaps": no tag event,
  gluten-free unchecked against barley and rye, a low-carb or high-protein override resting on judgement, and no
  merge-lag test. The reviewer asked whether an override over `not-confirmed` is allowed; it is, by the approved design
  (wooden skewers), and it lapses when the lines or their answers change.
- Verification:
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` are clean.
  - Tests: **581 Recipes**, up from 528: each of the fifteen tags, unknown and untrusted lines, a recipe with no
    lines, Catalog changing an answer, a merge, overrides (set, clear, refused, lapsed), the record and its erasure,
    and the routes and roles over HTTP. **291 Catalog**, up from 269: the diet answers, their contradictions, merge,
    the starter review and the event. 181 BuildingBlocks, 189 platform, 162 Identity and 141 Media pass. Web: `npm
    run build` is clean, and `npm test` (689) passes. Prettier passes on every web file this prompt touched; the 16
    files it flags were already flagged before this prompt.
  - **Mutation checks**, each made by hand and reverted:
    - reading an unknown line as "free of" fails 9 tests;
    - removing the lapse fails 1;
    - a recipe with no lines read as free of everything fails 2;
    - allowing an override over a known fact fails 1;
    - leaving the answers out of the fingerprint fails 1.
  - `openapi-v1.json` regenerated for both services and the diffs read: additions only. `diets` is on Catalog's
    ingredient reads and an optional request field; `tags` is on the recipe reads; the tag routes are new. Catalog's
    `events-v1.json` gains the two optional fields.
  - Two migrations. Catalog: one empty table, `IngredientDiets`, which the starter review fills. Recipes:
    `HasFacts` (default false) and four empty tables. The backfill fills the facts at the ingredients' current
    version.
  - **The recipe journey was extended but not run**: it needs Docker and `aspire run` stopped. It now reads the
    traybake's diet tags against the real starter catalogue.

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

- Delivered: the public recipe page at `/recipes/{slug}`, server-rendered from Recipes' public read, with its 301, 404
  and 503, schema.org `Recipe` JSON-LD, a canonical link and Open Graph tags; a ruled list that numbers a method
  across its groups; and a development script that publishes three seed recipes. The decisions are in
  `docs/architecture-decisions/rp-1-10-recipe-page.md` (PC-157..PC-163). The owner approved the component tree and
  the JSON-LD before implementation, and chose on two questions:
  - the seed recipes come from a development script that publishes them through the gateway, pictures included
    (PC-163);
  - the JSON-LD carries no `suitableForDiet` (PC-160).

  The shape:

  ```text
  AppHost   ssr.WithReference(recipes.Api)                    no credential, no WaitFor
  SSR host  server.ts → PageRequestContext.recipesApiOrigin   services__recipes-api__http__0
  Web       /recipes/:slug   resolver → ready | not-found | unavailable; 200 · 301 · 404 · 503 (Retry-After)
            RecipePageComponent · RecipePictureComponent · KitchenPanelComponent · RecipeHead (title, canonical,
            og:*, twitter:card, robots, JSON-LD with the nonce)
  Library   ol[pcRuledList] > li[value] shows its own number
  Tools     tools/recipe-seed/seed.mjs, recipes.mjs           development only
  ```

  What differs from what was asked:
  - **Recipes is unchanged.** Its public read already answered everything the page draws. The change is the SSR host,
    the AppHost's reference and the web workspace.
  - **The SSR host reads Recipes directly** by service discovery, and hands its outcome to the browser in
    `TransferState` (PC-157). Angular's HTTP transfer cache could not key the server's and the browser's URLs alike,
    and cannot carry a 404.
  - **Much of `index.html` waits for its own prompt** (PC-159):
    - timer buttons (RP.2.4); a step shows its timer in words;
    - check-off (RP.2.5), the servings stepper (RP.2.1), US/metric (RP.2.2), cook mode (RP.2.3);
    - save (RP.1.19), reviews and ratings (RP.3.7), bylines (RP.4.3), ads (RP.4.7);
    - hub links (RP.1.18); taxonomy terms show as text.
  - **The pantry, plan and list panels are signed-out prompts.** A signed-in cook gets "not open yet" instead of a
    sign-in link (PC-161).
  - **The head shows no diet badge**, only Tested, after the review (PC-159). Diets are in the Diet and allergens card,
    beside their caveat.
  - **A library change** (PC-162): `ol[pcRuledList]` restarted its count in every list, so a second step group read
    "1" where the server says "3". An `<li value>` now shows its own number.
  - **The seed is a Node script**, like `tools/catalog-starter`. It needs an account holding the Editor role, which
    there is no route to grant yet; its README gives the one SQL statement the recipe journey uses.
  - **No new error code** and **no `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Review: `@design-review` found no blockers and raised eleven items. **Eight are fixed**, with spec updates where
  they apply:
  - the head's diet badges;
  - "Not in the ingredients", now "Not in the listed ingredients";
  - "Try again" built from the router's URL mid-navigation;
  - no browser timeout;
  - three Sign in links with one name;
  - live roles on server-rendered notices;
  - the rail's label;
  - a ruled-list comment claiming what a screen reader says.

  **The rest are recorded** in the record's "Known gaps":
  - a signed-in cook sees the prompt until the session check answers;
  - no return to the recipe after sign-in;
  - a syndicated recipe's canonical URL and credit;
  - no public loading bar;
  - whether the landing page's one-body-size rule applies here.
- Verification:
  - Web: `npm run build` (library, signed-in bundle, SSR) is clean. `npm test` passes: the page contract (2 public
    pages, 0 exemptions), **605 library** specs (up 1, the row's own number) and **120 app** specs (up from 85).
    Prettier passes on every file this prompt touched except the showcase, which it flagged before this prompt.
  - **The built SSR host, rendering against a stand-in Recipes:**
    - 200 for a recipe, 301 with `Location` for a retired slug, 404, and 503 with `Retry-After: 120`;
    - Recipes read once per request, a redirect included (the first run read it twice and answered 200; fixed);
    - every request reached Recipes with no `Authorization` header;
    - a title of `</script><script>alert(1)</script>` came out escaped in the title, the meta tags, the `h1`, the
      JSON-LD and the transfer state.
  - **playwright at 1440px and 390px**, and 640px for 200% zoom: no sideways scroll, no hydration error, and the
    ingredients and method in the server HTML, so the page reads with JavaScript off.
  - .NET: **190 platform** tests pass, up from 189, with one new test that the SSR host references Recipes and
    nothing else, holds no credential and does not wait for it. `dotnet format --verify-no-changes` is clean on the two
    projects touched.
  - **Not run: the seed against a live stack, and Google's Rich Results test.** PantryCooks' AppHost was not running,
    and the test takes a public URL or pasted code. The JSON-LD is held to Google's fields by specs; the README says
    how to run the seed and paste each page into the test. **This prompt is not marked done until that passes.**
  - **No Lighthouse figures**, for the same reason (the record's "Known gaps").

## RP.1.11 Print view and save as PDF — MVP — done

```text
SCOPE: A print stylesheet and a "save as PDF" recipe card with title, ingredients, steps and source URL.
CONSTRAINT: service: web (SSR); CK-09; builds on RP.1.10 (RC-12); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: No ads, navigation or comments in print. Fits a letter or A4 page where the recipe allows.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the print layout; wait for approval; implement; verify with a print snapshot
per seed recipe; report anything that differs from what was asked.
```

- Delivered: the public recipe page prints as a recipe card. A "Print or save as PDF" button opens the browser's print
  dialog, whose PDF destination is the saved copy. The decisions are in `docs/architecture-decisions/rp-1-11-print.md`
  (PC-164..PC-168). The owner approved the print layout before implementation, and chose that the allergen rows print
  with their caveat and the diet labels do not (PC-167).

  ```text
  Web       /recipes/:slug   "Print or save as PDF" (pc-page-head actions) → window.print()
            resolver         RecipePage.ready gains readAt, handed on in TransferState
            @media print     only `.on-paper` parts of the page's column; rail hidden; body in points;
                             ingredients in two columns; allergens side by side; .as-of and .source on paper only
  Library   on paper         pc-page-head, pc-card, pc-sheet, ruled list, pc-topic-card are their content
            global.scss      @page margin 12.7mm
  ```

  On paper: the title, Tested, the summary, the facts, the ingredients, the method, the allergen rows with their
  caveat and the date they were worked out, and "From PantryCooks · {canonical URL}". Left off: the breadcrumb, the
  button, every picture, the pantry/plan/list panels and rail, the diets, "About this recipe" and the gallery.

  What differs from what was asked:
  - **"Save as PDF" is the browser's**, over one print stylesheet on the existing page. There is no print route and no
    PDF made on the server (PC-164).
  - **Paper is an allow-list** (PC-165). Ads (RP.4.7) and reviews (RP.3.7) don't exist yet; whatever those prompts add
    to the page stays off paper unless it is marked `on-paper`, and a spec fails if anything unmarked prints.
  - **Five library parts changed on paper** (PC-166): the page head also drops its breadcrumb and actions and sets its
    title and lede in points; the card and the sheet print as their content; the ruled list prints outlined dots and
    inked numbers without splitting a row; the topic card flows as blocks with its heading kept with what follows.
    `@page` is in `global.scss`.
  - **The printed allergen labels are dated** with the moment the page read the recipe (`readAt`), after the review
    (PC-167). The labels are worked out on every read, so an undated printout could outlive them. **This was not in
    the approved layout and awaits the owner.** Taking it out means removing the `.as-of` paragraph and its spec;
    `readAt` on the resolver's page can stay or go with it.
  - **The button does nothing with JavaScript off**; the browser's own Print gives the same card. A button drawn after
    hydration would have shifted the page.
- Review: `@design-review` raised one blocker, five warnings and seven suggestions.
  - **Changed:**
    - the labels' date (the blocker);
    - the library sets its own headings in points, so the page's `::ng-deep` reach is gone;
    - the allergen rows are a wrapping flex row, measured by a spec, as are the two ingredient columns;
    - `@page` is global.
  - **Declined, with reasons in the record:**
    - "From" in the footer;
    - a `<noscript>` hint;
    - global `.screen-only`/`.paper-only` classes;
    - a `columns` input on `pc-sheet`;
    - a showcase print preview;
    - regression checks of a kitchen view and recipe sheet that PantryCooks does not have.
- Verification:
  - Web: `npm run build` (library, signed-in bundle, SSR) is clean. `npm test` passes: the page contract (2 public
    pages, 0 exemptions), **609 library** specs (up 4) and **126 app** specs (up 6). The specs check paper by computed
    style, flipping each `@media print` rule to `all` where it stands. `npm run format:check` flags 23 files, none of
    them touched by this prompt.
  - **Print snapshots:** the built SSR host ran against a stand-in Recipes serving the three seed recipes in the public
    read's shape, and Playwright printed each to PDF on Letter and on A4, with JavaScript on and off. **Every seed
    recipe fits one sheet in all four.** In every run the print button, breadcrumb, panels, rail, diets and consent bar
    were off paper, and the footer carried the canonical URL. A long stand-in recipe (30 lines, 14 steps) runs to three
    sheets, with no step split and no heading left at a sheet's foot.
  - The snapshots caught two bugs the first specs missed, and both are fixed:
    - the page head's print rule losing to its own slot rule, so the button printed;
    - "Method" left alone at a sheet's foot.
  - **Not run:**
    - printing from Firefox or Safari;
    - printing against a live AppHost: the seed is still unrun there (RP.1.10);
    - Lighthouse: the button is server-rendered and moves nothing.

## RP.1.12 SEO baseline — MVP — done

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

- Delivered: sitemaps, `robots.txt`, one canonical origin, clean public URLs, an image rule in the page contract, and
  the shared head and JSON-LD helpers later pages use. The decisions are in
  `docs/architecture-decisions/rp-1-12-seo.md` (PC-169..PC-175). The owner approved the sitemap structure and the
  canonical rules before implementation, and chose that indexing is opt-in (PC-172).

  ```text
  Recipes   GET /api/v1/sitemaps/recipes, /api/v1/sitemaps/recipes/{page}     anonymous; 404 past the last page
  Gateway   recipes-sitemaps → Recipes, public-read limit
  AppHost   ssr: SSR_CANONICAL_ORIGIN (Seo:CanonicalOrigin), SSR_INDEXING (Seo:Indexing, off by default)
  SSR host  /robots.txt · /sitemap.xml → /sitemaps/pages.xml, /sitemaps/recipes-{n}.xml · 301 to a clean path
  Web       core/seo/: canonicalUrl · PageHead · sitemap builders · Article and VideoObject helpers
  Contract  public-image: a public <img> binds alt, width and height
  ```

  What differs from what was asked:
  - **The sitemap read is `/api/v1/sitemaps/recipes`, not under `/api/v1/recipes`**, where `sitemap` would hide a
    recipe of that slug. It is anonymous, because the SSR host holds no credential (PC-169).
  - **A syndicated recipe is left out of the sitemap**, because its canonical page is its source's (PC-170). None
    exists yet.
  - **"Canonical URLs for syndicated content later" is a hook.** `canonicalUrl` takes the source's URL when the public
    read carries one; it carries none until PantryPress intake (PC-171).
  - **"Clean slugs" was already true in Recipes.** What this prompt adds is 301s for a trailing slash and a slug in
    capitals (PC-173).
  - **Image alt and dimensions**: the recipe page already bound them; this prompt adds a page-contract rule that holds
    every public page to it (PC-174). There is no image sitemap.
  - **The taxonomy fields RP.1.6 left to this prompt were already in RP.1.10's JSON-LD.** There is still no
    `suitableForDiet` (PC-160).
  - **`RecipeHead` was split.** The generic part is `PageHead`, and the script id is now `pc-structured-data` (PC-175).
- Review: `@api-contract-checker` raised two blockers, eight warnings and several confirmations: the privacy filter,
  paging stability, the snapshot being additive, the error code, and no gateway drift.
  - **Both blockers are fixed:**
    - an `int` overflow on large page numbers, now a 404, with tests over the facade and HTTP;
    - an open redirect through `/\host`: backslashes now become slashes.
  - **Warnings taken:**
    - with indexing off, `X-Robots-Tag: noindex` on every response and 404 sitemaps;
    - a ten-minute cache of Recipes' good answers in the SSR host;
    - tighter decoders;
    - a text 404 for unknown sitemap files;
    - the facade's doc comments put back in order;
    - an exact-multiple paging test, and a gateway bare-path match test.
  - **Recorded rather than changed:** `lastModified` follows `UpdatedAt`, and the pages may shift between reads.
  - **Left as known gaps:** a million-row load check of the index, and automated tests of `server.ts`.
- Verification:
  - Recipes: **599 tests pass**, the sitemap's own included:
    - each private, unpublished and syndicated case is never listed;
    - a retired slug is never listed;
    - pages run in publication order with their latest change;
    - out-of-range and overflowing pages are 404s.
    The OpenAPI snapshot was regenerated; the diff is two new paths and four new schemas, nothing existing changed.
  - Platform: **194 tests pass**: the gateway route and its bare-path match, and a clean clone being "not indexable,
    no canonical origin".
  - Web: `npm run build` is clean. `npm test` passes: the page contract with `public-image` (0 exemptions), **609
    library** specs and **148 app** specs (up 22). `dotnet format --verify-no-changes` is clean on the five .NET
    projects touched.
  - **The built SSR host, against a stand-in Recipes, matched each rule:**
    - `robots.txt` on and off;
    - the index and pages on the configured origin, and on the request's own without one;
    - 404s past the last page and for unknown files; 503 with `Retry-After` when Recipes is down;
    - a cached page still served while Recipes was down;
    - 400 for a forged host; the 301s, including a raw `/\evil.example/` staying on this site;
    - `noindex` headers and 404 sitemaps with indexing off;
    - the canonical link, `og:url`, JSON-LD and printed source identical in the server's HTML and after hydration.
  - **Built with the NU1903 advisory downgraded on the command line.** Restore now fails on a high-severity advisory
    for `Microsoft.Bcl.Cryptography` 10.0.2 and 10.0.15, which arrives through the JWT bearer package's IdentityModel
    libraries. It was published after RP.1.10's run and has nothing to do with this prompt. Every .NET build and test
    here ran with `-p:WarningsNotAsErrors=NU1903`; the repository is unchanged. Pinning a patched version (10.0.16
    is out) is a separate change.
  - **Not run:**
    - against a live AppHost;
    - Search Console, which needs the registered domain;
    - a load test of the index at a million recipes.

## RP.1.13 Full-text search with typos and synonyms — MVP — done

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

- Delivered: the Search service, PantryCooks' first full-text search, and the search page. The decisions are in
  `docs/architecture-decisions/rp-1-13-search.md` (PC-176..PC-183). The owner approved the engine, its cost and the
  index schema before implementation, and chose on three questions: Meilisearch (PC-176), the source's label as the
  byline until bylines exist (PC-181), and no filters panel yet (PC-182).

  ```text
  Recipes   Recipes.RecipeVersionPublished.v1 from the outbox on every change to a published recipe's public face
            Recipe.PublicRevision · GET /internal/v1/recipes/published (service tokens; Search's backfill)
  Search    Api: copies of published recipes, Catalog ingredients (synonyms) and terms (tags) in `search`;
                 commands Search.IndexRecipes / Search.SyncSynonyms on search-indexing; GET /api/v1/search/recipes
            Worker: writes Meilisearch from the copy; at start creates, configures, syncs synonyms, rebuilds if empty
  AppHost   search-index (Meilisearch v1.60.1), search-index-master-key; search-api, search-worker; two subscriptions,
            two internal-call edges; ssr references search-api
  Gateway   /api/v1/search → Search, public-read limit
  Web       /search (library: toolbar, the search as a token, count, recipe cards, Load more; 400/503; noindex);
            a search form on the home page
  ```

  What differs from what was asked:
  - **"Authors" is the source's label** — "PantryCooks editors", "PantryPress" — the owner's choice (PC-181). No author's
    name is public yet, so Search holds no account and is not in the deletion workflow.
  - **Synonyms are Catalog's ingredient words** (PC-180), not a list of Search's own: courgette = zucchini comes from the
    starter catalogue.
  - **Recipes' new event needed a revision of its own** (`PublicRevision`, PC-178): a re-swept parse or an erased
    picture changes the public face without moving the editors' `Version`.
  - **The search page has no filters panel** (PC-182): ingredients, facets and pantry ranking are RP.1.15, RP.1.16 and
    RP.6.x. Sort is Best match, Quickest and Newest; Top rated and Most made wait for RP.3.7 and RP.3.8. Every search
    page is `noindex`.
  - **No `RecipeHidden` yet**: no recipe can leave the public until RP.3.2, which publishes it and has Search remove the
    document.
  - **Paging stops at the engine's 1,000 hits** (PC-183).
  - **No new error code in Recipes** and **no `[OperationLimit]`**, as every prompt since RP.0.8 has recorded. Search's
    codes are `search.query.invalid`, `search.cursor.invalid` and `search.index.unavailable`.
- Review: `@architecture-reviewer` raised one blocker (a backfill stopped part-way would be taken for finished), fixed
  with a resumable progress row and a test, and five warnings, three of them fixed. `@design-review` raised no blocker and
  four warnings, all fixed, and ten suggestions, five taken. The record's "Review" says what was declined and why.
- Verification:
  - Search: **45 tests pass**, and the **15 relevance fixtures** (`Relevance/Fixtures/relevance-v1.json`) passed against
    a real `getmeili/meilisearch:v1.60.1`, before and after the review's fixes: a typo, one- and two-word synonyms from
    Catalog's words, tags, the byline, a title outranking an ingredient line, word order, a retired ingredient's words.
    They skip unless `PANTRYCOOKS_SEARCH_ENGINE` names an engine; the test class says how to run one.
  - Recipes: **613 tests pass** (up from 599), the event on every staging path and none elsewhere included. Snapshots
    regenerated: events-v1 adds the event, openapi-v1 the internal route; both additive.
  - Platform: **198 tests pass**: the application model, subscriptions, internal-call edges, the SSR references.
  - Web: `npm run build` is clean; `npm test` passes: the page contract (3 public pages, 0 exemptions), **609 library**
    and **167 app** specs (up 19). The prompt's files pass Prettier.
  - `dotnet format --verify-no-changes` is clean on every project touched except the AppHost, which reports whitespace in
    the SSR block RP.1.12 wrote, unchanged here.
  - **Not run:** the whole system under `aspire run`; Lighthouse for the search page; a load test (RP.1.14).

## RP.1.14 Search performance budget — MVP — done

```text
SCOPE: A load test of search on a 1M-recipe synthetic index and the tuning to hold p95 under 300 ms.
CONSTRAINT: service: Search; NF-03; builds on RP.1.13 (SR-01); .claude/rules/backend.md.
RESTRICTION: The test runs in CI on a schedule, not on every commit.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the load profile; wait for approval; implement; verify with p50 and p95
reported; report anything that differs from what was asked.
```

- Delivered: a load test of search on a 1M-recipe synthetic index, run weekly and by hand, gated at p95 < 300 ms. The
  decisions are in `docs/architecture-decisions/rp-1-14-search-budget.md` (PC-184..PC-188). The owner approved the load
  profile before implementation, and chose on three questions: measure at Search's HTTP API (PC-184), gate at 20
  requests a second (PC-185), and run weekly plus by hand (PC-186).

  ```text
  Search    src/Services/Search/PantryCooks.Search.Load   console, not *.Tests: built and format-checked by CI, never run by it
              library v2: 1M recipes, seed 1314, Catalog's starter words (fixture), Search's own document builder
              Search's real Api in-process against a real Meilisearch; open model, timed from when each request was due
              warm-up 30 s · steady 20/s × 5 min (gated) · headroom 50/s × 1 min · engine processing 20/s × 1 min
              report: search-load.json, search-load.md, the job summary; exit 1 when the gate fails or the run does not finish
  CI        .github/workflows/search-load.yml   Sundays 03:00 UTC + workflow_dispatch; engine on 127.0.0.1, masked key
  AppHost   search-index image named in full; ApplicationModelTests holds the workflow's image equal to it
  ```

  What differs from what was asked:
  - **No tuning** (PC-188): the budget holds with Search's settings as RP.1.13 shipped them, with a wide margin. The
    candidates are recorded for the day a run fails.
  - **The gate is more than p95** (PC-185): every request sent, under 0.1% errors, results where they are expected, and
    1,000,000 recipes. A search that answers fast with nothing has not met its budget, and a smaller run says it is not
    the budget.
  - **The gateway hop and the network are not measured** (PC-184): the owner chose Search's Api.
  - **The harness lives in the Search service** (`PantryCooks.Search.Load`), not `tests/`: the boundary guard allows only
    a service's own projects to reference its Api. `.claude/rules/services.md`'s layout now names a `Load` project.
- Review: `@architecture-reviewer` raised three blockers, all fixed:
  - a small or empty library could pass the gate;
  - the queries were drawn from one generator on many threads;
  - the library differed from run to run, because each recipe was seeded with `HashCode`, which .NET seeds afresh per
    process.

  Of its thirteen warnings, all but the actions' commit pins are taken; the record's "Review" says how.
- Verification:
  - **The budget held on a million recipes** on this machine (16 cores, Docker with 16 GB), library v2:

    | Stage | Rate | Requests | p50 | p95 | p99 |
    | --- | --- | --- | --- | --- | --- |
    | steady (gated) | 20/s | 6,000 of 6,000, 0 errors | 14.2 ms | **26.2 ms** | 39.1 ms |
    | headroom | 50/s | 3,000 | 13.1 ms | 22.4 ms | 30.7 ms |
    | engine's own processing | 20/s | 1,200 | 3.0 ms | 15.0 ms | 35.0 ms |

    Indexing the million took 1.1 minutes. The report is kept beside the record.
  - **The first v2 run failed, rightly**: 122 typo searches found nothing, because the harness misspelled five-letter
    words into four-letter ones the engine does not forgive. Typos are now made from words of six letters or more.
  - **Two runs are discarded:** library v1's (12.5 ms, but a library no other run could build again), and that failed
    first v2 run.
  - Platform: **199 tests pass**, the new image check included. Search: 45 tests pass, and its relevance fixtures are
    unchanged. `dotnet format --verify-no-changes` is clean on the harness.
  - **Not run:** the scheduled job itself, so there is no figure from GitHub's 4-core runner yet. Its first run is the
    calibration.
  - The harness was built to a scratch output path, because an `aspire run` of the owner's held Search's binaries open.

## RP.1.15 Include and exclude ingredients — MVP — done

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

- Delivered: ingredients in and out of a recipe search, and the search page's filters panel. The decisions are in
  `docs/architecture-decisions/rp-1-15-ingredients.md` (PC-189..PC-194). The owner approved the query model before
  implementation and chose on three questions: the model as proposed (PC-189, PC-190), a library filters panel now
  (PC-193), and no reading of "no X" out of the search box (PC-194).

  ```text
  Search    GET /api/v1/search/recipes?include=…&exclude=… (repeatable, ≤10, echoed); search.IngredientWords,
              Ingredients.MergedIntoId (migration IngredientFilters); a Catalog word means its ingredient, its merged
              duplicates and every word it has; any other word means itself
            index: filterable ingredientIds, ingredientPhrases (every 1–4-word run of a line); DocumentVersion 2,
              rebuilt once by the Worker, resumably; a filtered search reads only documents with phrases
            Load: 8% of the mix names ingredients; library v3
  Web       pc-filter-panel, pc-filter-group (library), pc-combobox `name`, page-contract rule `filter-panel`;
            /search: Filters › Ingredients — tokens, "Add an ingredient" with Catalog's suggestions, Include, Leave out
  ```

  What differs from what was asked:
  - **Matching is broad on purpose** (PC-190): a line's trusted parse, or any run of its words. "Chicken" finds chicken
    stock, and "no butter" leaves out peanut butter. The starter catalogue has no plain "chicken", so the prompt's own
    example works as a word, not as one ingredient.
  - **"chicken, no mushrooms" typed in the search box is not read as tokens** (PC-194): tokens come from the panel.
  - **The filters panel is a new library part** (PC-193), which RP.1.16's facets fill. It holds only Ingredients for now.
  - **A filtered search reads only rebuilt documents** (PC-191): during the one-time rebuild, an ingredient search finds
    fewer recipes, never a wrong one.
  - **The load test's mix changed**: 8% of it names ingredients, taken from the one-word share, as the approved model
    said. Library v3 is the same recipes with phrases. Indexing a million now takes 4.3–4.9 minutes, up from 1.1.
- Review: `test-gap-analyzer` ranked nine gaps. Two were defects, both fixed with tests: with JavaScript off, an
  ingredient added on one side stayed on the other and Search refused it; and documents not yet rebuilt satisfied every
  exclude. Four boundary and rebuild tests were added. The record's "Review" says what was not taken and why.
- Verification:
  - Search: **89 tests pass**, 23 of them the relevance fixtures (8 new), against a real `getmeili/meilisearch:v1.60.1`.
    OpenAPI snapshot regenerated: `include` and `exclude` parameters and answer fields, additive.
  - The migration was scripted and run on SQL Server 2025 CU9 over a seeded `Initial`: word rows written from the
    JSON, and the merged row's version reset.
  - **The budget held on a million recipes**: steady p95 **31.8 ms** (ingredient searches 25.2 ms), 6,000 of 6,000,
    0 errors; headroom 40.9 ms. The report is beside the record. A run before the review's fixes (39.0 ms) is discarded.
  - Web: `npm run build` is clean; `npm test` passes, with the page contract under the new rule and **620 library** and
    **194 app** specs. The prompt's `.ts`, `.html` and `.scss` files pass Prettier, and `dotnet format` is clean on
    the Search projects.
  - The page was screenshotted at 1440 and 393 wide, in light and dark, from this build against a stub of Search's
    answer. "Clear all" on a phone and the field's label were fixed from what that showed.
  - **Not run:** the whole system under `aspire run`. The running AppHost had built its bundle at start, and its Search
    was answering 503.
  - Every .NET build ran with `-p:WarningsNotAsErrors=NU1903`, as RP.1.12 recorded.

## RP.1.16 Search facets — MVP — done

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

- Delivered: seven facets on the recipe search, each value with its count, and the filters panel that shows them.
  The decisions are in `docs/architecture-decisions/rp-1-16-facets.md` (PC-195..PC-201). The owner approved the facet
  list and the count rules before implementation and chose on three questions: rating and calories left out and
  recorded (PC-195), the full tag freshness — the event, an override's own publication and a sweep for a changed
  Catalog answer (PC-196, PC-197) — and one value at a time for cuisine, course and equipment, each a native select
  (PC-200).

  ```text
  Recipes   RecipeVersionPublished.v1 + dietTags[], allergenTags[] { key, state }, by a reviewed guard exception
            an override and its clearing publish the recipe again; recipes.RecipeTagRefreshes + TagRefreshSweep for a
              changed Catalog answer, 100 recipes a page, resumable        migration RecipeTagRefreshes
  Search    GET /api/v1/search/recipes?…&time=&diet=&without=&cuisine=&course=&equipment=&difficulty=
              answer + facets[] { facet, label, multiple, values[] { value, label, count, selected } }
            index: filterable termKeys, timeBands, diets, freeOf, difficulty; maxValuesPerFacet 1000
              DocumentVersion 3 (rebuild) and CopyVersion 2 (one more fill from Recipes)   migration RecipeFacets
              one MultiSearchAsync beside the main query: a count query per facet narrowed by
            Load: 10% of the mix names facets; library v4
  Web       pc-checkbox + name/value and count/countLabel; /search: one GET form, seven facet groups, counts, tokens
  ```

  What differs from what was asked:
  - **Rating and calories are not built** (PC-195): neither figure exists — ratings are RP.3.7's and nutrition
    RP.10.11's — and a facet with nothing behind it is a filter that silently matches nothing. Seven facets ship, and
    the answer's shape takes a new one without a breaking change.
  - **The prompt names one service, and the change touches two** (PC-196, PC-197). A recipe's tags are computed on
    every read and stored nowhere, so Search cannot have them without Recipes sending them — which RP.1.9 recorded as
    this prompt's to design. A moderator's override, and a Catalog answer that changes, now publish the recipe again.
  - **Time and difficulty are selects, not the mockup's pills**, so every facet is a form control and the panel
    narrows the search with JavaScript off; "leave out allergens" is a column of boxes with counts rather than pills,
    because the count is the point.
  - **The mockup's More group** — tested only, 4 stars and up, has video, one pan — and its "Save this search" and
    pantry switch are not in the prompt's list and wait for their own prompts.
- Review: `design-review` ranked fifteen items. **Five were taken**: the allergen group now says in words that a
  recipe not confirmed is left out and that this is not a guarantee; the hidden words beside a count carry a leading
  space, so the accessible name never runs the label into the figure; the panel is **one** form rather than two, so
  Include, Leave out and Apply filters all carry the whole search and the group rules sit right; focus returns to the
  facet control the cook used (WCAG 3.2.2); a dead class and a stale "40px" test name went. The rest is recorded
  below.
- Verification:
  - Search: **116 tests pass**, 33 of them the relevance fixtures (version 3: ten new facet queries and the counts,
    including a facet counted without its own choice), against a real `getmeili/meilisearch:v1.60.1`. Recipes: **622
    pass**, nine of them new for the tags on the event, the override's publication and the refresh sweep.
  - OpenAPI and event snapshots regenerated and read: additive on both services. Every query parameter is named, so
    the document still says `q` and not `Q`.
  - Web: `npm run build` is clean; `npm test` passes with the page contract under no new exemption, **622 library**
    and **205 app** specs. Prettier and `dotnet format` are clean on everything this prompt touched.
  - The page was looked at in a browser at 1440 and 393 wide, light and dark, and at 200% zoom, served from this
    build against a stub of Search's answer: the panel folds to "Filters, 6 on" on a phone, no control is under 44px,
    and the counted box reads "Gluten-free 182 recipes".
  - **The budget run failed its gate, and the facets are not why.** Steady p95 was **198.5 ms**, under the 300 ms
    budget, but 6.37% of requests timed out where at most 0.1% may. The owner's whole `aspire run` was up through it
    (SQL, two emulator MSSQL containers, ClamAV, Redis, storage, a second Meilisearch) at a load average of 12–27.
    By kind, the searches that *name* a facet were among the fastest (p95 **88.7 ms**, against 280 ms for several
    words and 577 ms for a deep page); the same mix straight at the engine at 20/s cost **0.57% errors without the
    counts and 0.91% with**, p95 49 ms against 34 ms. The report is beside the record.
- Known gaps:
  - **No passing budget run** on a quiet machine; the scheduled job is the calibration.
  - **Neither migration was run against SQL Server by hand**, unlike RP.1.15's.
  - **A select's accessible name carries its value** (`pc-select-field` wraps the select in its label), so "Cuisine"
    may read as "Cuisine, Italian (7)". It predates this prompt — the sort select has it too — and the fix is the
    library's label wiring, not this page's.
  - **A single-control facet is named twice**: the group's legend and the select's own hidden label say the same word.
  - **The tokens above the results are script-only**: with JavaScript off the panel's own controls are the way to take
    a filter off, as they already were for the ingredients.
  - **A facet count is a bare figure** beside its label for a sighted reader; the noun is said only to a screen reader.

## RP.1.17 Home feed — MVP — done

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

- Delivered: a public, server-rendered home page with three rows of recipe cards, and the view signal the first one
  is ranked on. The decisions are in `docs/architecture-decisions/rp-1-17-home-feed.md` (PC-202..PC-207). The owner
  approved the rows and their ranking inputs before implementation and chose on two questions: trending ranks on real
  views, counted by Recipes and published to Search (PC-202), and "for you" is one slot rather than a second row
  (PC-204).

  ```text
  BB        AnalyticsFunnel.TopIdsAsync: a service reads its own funnel in its own schema, paged, with a row ceiling
  Recipes   recipe_viewed recorded on the public read (anonymous, no referrer)
            RecipeViewRankingSweep (3 min then hourly) → Recipes.RecipeViewsRanked.v1, the week's top 500, via the outbox
  Search    GET /api/v1/search/home[?forYou=true] → rows[] { key, heading, lede, moreQuery, fallbackOf, asOf, recipes[] }
            search.RecipeViewCounts + ViewRankingState + TrendingRecipes                   migration HomeFeed
            Worker TrendingSweep (every 15 min): views × (1 + freshness over 14 days), 200 deep
            search_performed recorded on the recipe search, which recorded nothing before
  Web       /  one pc-list-shell a row, ul[pcCardGrid] flow="masonry" of pc-recipe-card, "See all …"; 503 + Retry-After
  ```

  What differs from what was asked:
  - **The prompt names one service, and the change touches two** (PC-202). Trending needs a per-recipe signal, and the
    only honest one is a recipe page being served, which happens in Recipes. PC-81 had said trending would come from
    "Search's own rows"; Search records a search, which names no recipe. The owner chose the real signal over a row
    ranked by publication date and called trending.
  - **"For you" is a slot, not a fourth row** (PC-204). Search holds nothing personal it may rank by — saves are
    RP.1.19's and a member's diets and allergens may never reach Search — so the row holds the trending recipes and
    says so, replacing the trending row for a signed-in visitor instead of repeating it.
  - **"Editor picks" is "From the test kitchen"** (PC-207): Editorial does not exist yet, so there is no curation to
    read. The row is tested recipes first, then the editors' own, newest first, and RP.10.23 is what it becomes.
  - **The feed asks the search engine nothing** (PC-205): every row is a read of Search's own copy, so the home page
    draws when the engine is down, which the recipe search cannot.
- Verification:
  - Search: **147 tests**, 114 passing and 33 the relevance fixtures skipped without an engine; 26 of them new for the
    feed's rows, the leaderboard's projection and Search's own funnel recording. Recipes: **629 pass**, seven of them
    new for the view, the window and the snapshot.
  - OpenAPI and event snapshots regenerated and read: additive on both services — one path and two schemas on Search,
    one event on Recipes. Identity (162), Catalog (291), Media (141) and the building blocks (181) all still pass.
  - Web: `npm run build` is clean; `npm test` passes with the page contract under no new exemption, **622 library** and
    **223 app** specs. Prettier and `dotnet format` are clean on everything this prompt touched.
- Review: `design-review` ranked sixteen items. **Ten were taken**: a zero-row feed drew a blank page and now says
  so; the visitor's own row replaces the row its `fallbackOf` names rather than whichever is first, and only when it
  carries the server's words explaining what it is; a row of cards is a **grid**, not masonry, because
  `DESIGN-SYSTEM.md` says a shelf of pictures is read along its rows — the rules file's line naming the home feed as
  masonry's case is corrected to follow it; the first card takes `priority`; the error sentence stopped claiming to
  know about the visitor's connection; "See all" no longer recases the server's heading; and an inert wrapper, an
  always-constant state binding, a repeated `aria-label` and an unused type went. The rest is recorded in the record.
- Added after the first review, at the owner's ask (PC-208, PC-209): both sweeps' timing is configuration
  (`Recipes:ViewRanking`, `Search:Trending` — first delay, interval, window, size and an `Enabled` switch, validated
  at startup, defaults unchanged), and each service's `appsettings.Development.json` turns its own pass down so a
  developer sees the loop close in a minute rather than an hour. And a Development host with an **empty** recipe
  library publishes six sample recipes through the editors' own facade — all editorial, two tested, seasons split
  across winter and summer, so every row of the feed has something to show. No route grants the `Editor` role yet, so
  a seeding script would have had to write to Identity's tables to use the editors' API; a seeder inside the service
  acts as the service instead and writes no row behind the domain's back.
- **A defect in RP.1.13 came out of running this end to end**: Search's data layer takes Recipes' and Catalog's
  internal clients, and only the **Api** registered them, so in the **Worker** nothing in Search's domain could be
  resolved — `IndexBootstrap` failed on its first line, retried for ever, the index was never created, and every
  recipe search had answered 503 since RP.1.13. The home feed was unaffected, because it reads Search's own copy and
  never the engine (PC-205), which is what made the contrast visible. Fixed by registering the two clients in the
  Worker, and guarded by `HostCompositionTests`, which fails when one of Search's hosts registers an internal client
  the other does not (confirmed to fail against the code as it stood).
- Known gaps: the trending row is empty until the first snapshot (up to an hour after a fresh start, or a minute on a
  developer's machine); crawler reads
  count as views, since the funnel holds no user agent by design; neither migration was run against SQL Server by
  hand; and the page was never opened in a browser, so there is no Lighthouse run and the signed-in swap's layout
  shift is unmeasured. The record has the rest.

## RP.1.18 Category hubs — MVP — done

```text
SCOPE: Crawlable hubs for cuisine, ingredient and occasion, each with SEO landing copy and a recipe grid.
CONSTRAINT: service: Search; BR-02; builds on RP.1.16 (SR-03), RP.1.12 (NF-06); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Every hub has unique copy, never a bare list.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the hub template; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: a crawlable page for each of Catalog's cuisine, main-ingredient and occasion terms, each with landing
  copy written for it, its own figures and a grid of recipes, plus the browse page that lists all 61 of them. The
  decisions are in `docs/architecture-decisions/rp-1-18-hubs.md` (PC-209..PC-216). The owner approved the hub
  template before implementation and chose on four questions: the URL shape (PC-209), where the copy comes from
  (PC-213, PC-214), how a cook gets past the first 24 recipes (PC-211) and the browse page's place in this prompt
  (PC-216).

  ```text
  Search   GET /api/v1/search/hubs                      groups[] { kind, heading, lede, hubs[] { key, name, count } }
           GET /api/v1/search/hubs/{kind}/{key}         copy, facts, searchQuery, indexable, recipes[], siblings[]
                                                        404 search.hub.not_found
           GET /api/v1/search/recipes?…&mainIngredient=&occasion=     RP.1.16's facets, two more; no index change
           Managers/Hubs/   HubKinds · HubCopy (61 written hubs) · HubFactWords · HubReadings · HubOptions
           Search:Hubs      CountsLife 5 min · QuickMinutes 30        no migration, no event, no engine call
  Web      /browse · /cuisines|ingredients|occasions/:key     pc-page-head, copy, facts, ul[pcCardGrid], siblings
           core/seo         collectionPageStructuredData (CollectionPage + ItemList + BreadcrumbList)
           recipe page      a cuisine, a main ingredient and an occasion now link to their hubs (RP.1.10's gap)
           footer           "Browse"
  SSR host /sitemaps/pages.xml → home + /browse + every hub with recipes · 301 for a capitalised hub key
  ```

  What differs from what was asked:
  - **An "ingredient" hub is Catalog's main-ingredient term**, not a canonical ingredient (PC-210), which is what
    `.claude/rules/recipes.md` says that facet is for. A hub per canonical ingredient would be thousands of thin
    pages with no copy of their own.
  - **The search route gained two facets**, `mainIngredient` and `occasion` (PC-211), so all three kinds of hub have
    a search to send a cook into. `termKeys` already carried them, so there is no index, document or migration
    change; the answer and the document are additive.
  - **No hub pages itself.** A hub shows 24 recipes and links into `/search?cuisine=italian`: one indexable address
    per hub and no `?cursor=` copies of the same list (PC-211).
  - **The copy lives in Search** (PC-213), because Editorial — which the service catalogue gives hub copy to — does
    not exist yet. 61 hubs are written for; a term nobody has written for is described by its own library (PC-214)
    rather than by a bare heading.
  - **A hub with no recipes is a 200 that asks not to be indexed** (PC-215), not a 404: the category exists.
  - **The browse page is in scope** at the owner's choice (PC-216), and the pages sitemap is written from the same
    hub list rather than a `/api/v1/sitemaps/hubs` route of its own.
  - **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Verification:
  - Search: **167 tests**, 134 passing and 33 the relevance fixtures skipped without an engine; 19 of them new for
    the directory, one hub, its figures, its written and composed copy, its siblings, the six ways there is no such
    hub, a hub answering while the engine refuses, the held figures and what lags with them, the written-copy guard
    and the two new facets.
  - OpenAPI snapshot regenerated and read: additive only — two paths, five schemas, two query parameters, nothing
    removed. No event changed, so `events-v1.json` is untouched.
  - Web: `npm run build` is clean; `npm test` passes with the page contract under no new exemption, **622 library**
    and **263 app** specs. Prettier and `dotnet format` are clean on everything this prompt touched.
  - **Two platform tests that had been failing since RP.1.17 are fixed**, both defects in the tests themselves and
    confirmed against a clean worktree first: `ApplicationModelTests` held Search's subscription on Recipes' topic to
    one event after RP.1.17 gave it two, and `ConfigurationHygieneTests`' credential pattern crossed line ends and
    matched a stretch of `SearchIndexGateway.cs` holding the word "token" and a colon. The pattern is line-bounded
    now, and a planted key still fails it. Platform tests: **199 pass**.
- Review: `design-review` and `seo-performance-reviewer` found no blocker in the code and raised items on both sides;
  **eleven were taken**. The sitemap no longer refuses the whole file — the home page's URL included — over one hub
  it cannot write a URL for; a hub's cards now win over a held count that has not caught up, so a page cannot read
  "No Italian recipes yet" over a card; the held reading is served while the next is taken and a failed read backs
  off; "See all" against "Narrow" became the server's `moreInSearch`; forty-seven written sentences that counted our
  own library in prose ("most of these recipes are done in under twenty minutes") were rewritten as statements about
  the food, and five that credited community tagging now say editors; the browse page lists a hub with no recipes
  without linking it; and a handful of smaller things — the siblings nav's id, a 44px target, a heading drawn over no
  copy, the recipe page's tracking key. Three were declined with the reason, in the record.
- Known gaps: the pages were never opened in a browser, so there is no Lighthouse run and no Rich Results check of
  the new `CollectionPage` data; nothing ran against a live AppHost; a sibling's count lags by up to five minutes
  (PC-212) and that grouped scan has never been measured at a million recipes; a hidden or retired recipe would still
  reach a hub, as it would reach the search, until RP.3.2 gives Search a removal path and the public-read test with
  it; a hub cannot be cached at the edge while a public page carries a CSP nonce; the copy is one locale's and
  changing it is a deploy until Editorial owns it; and the home page links no hubs — the footer, the recipe page's
  tags and `/browse` do. The record has the rest.

## RP.1.19 Recipe box — MVP — done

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

- done
- Delivered: an account's recipe box in Recipes — save a published recipe, shelve saves in named folders, and keep a
  private note on each — with the save control on the recipe page's rail and on every recipe card (home, hub and
  search), and `/app/recipe-box` as the library. The decisions are in
  `docs/architecture-decisions/rp-1-19-recipe-box.md` (PC-217..PC-225). The owner approved the route table and the
  states before implementation and chose on two questions: where the note lives (PC-219) and what names an entry
  whose recipe has gone (PC-218).

  ```text
  Recipes  GET    /api/v1/me/recipe-box?folder=&cursor=&limit=   items[] { recipeId, title, available, slug, picture,
                                                                 totalMinutes, difficulty, tested, folderId,
                                                                 folderName, note, savedAt, version }, nextCursor
           GET    /api/v1/me/recipe-box/folders                  folders[] { id, name, count, version }, unsortedCount
           POST   /api/v1/me/recipe-box/folders                  201 · PUT {folderId} · DELETE {folderId} → unsorted
           GET    /api/v1/me/recipe-box/saves?recipes=a,b,c      saved recipes only: what a page of cards asks once
           POST   /api/v1/me/recipe-box/saves                    201, then 200 — idempotent on (account, recipe)
           PUT    /api/v1/me/recipe-box/saves/{recipeId}         a move · DELETE takes the note with it
           GET|PUT /api/v1/me/recipe-box/saves/{recipeId}/note   from the version read; blank clears it
           Managers/RecipeBox/  RecipeBoxLimits · RecipeBoxFolder · RecipeBoxSave · RecipeBoxModels
           recipes.RecipeBoxFolders · recipes.RecipeBoxSaves     both IAccountOwned, both filtered, both erased
           RecipesDbContext  ICurrentCaller, two query filters, RefuseWritesForAnotherAccount   (PC-45's shape)
           20261212194802_RecipeBox                              no event, no topology, no contract
  Gateway  /api/v1/me/recipe-box/{**catch-all} → recipes, on the account limit
  Web      core/recipe-box      RecipeBoxStore: one store behind every save toggle on a page
           shared/recipe-box    RecipeNoteComponent: the note in a pc-drawer, shared by both surfaces
           public/recipe        the rail's "Recipe box" card: save, shelve, note, remove
           features/recipe-box  the library and the folders drawer · /app/recipe-box · header link
           home · hub · search  [saved] and (saveToggled) on every pc-recipe-card
  ```

  What differs from what was asked:
  - **A save remembers the recipe's title** (PC-218), read only once the recipe cannot be. The restriction asked for
    "no longer available"; an entry with no name is a row its owner cannot tell from the next one.
  - **The note is the save's** (PC-219), so unsaving removes it. Both screens that offer the removal say so first,
    and the route's documentation says it in bold.
  - **The save control went onto the home and hub cards too**, not only the search cards, because all three draw the
    same `pc-recipe-card`; leaving two of them inert would have been the odd choice.
  - **The recipe page's control is a rail card, not a page-head button** (PC-223), so the server-rendered head is the
    same for every visitor and a signed-out visitor is told the box exists.
  - **No event** (PC-224): `RecipeSaved` still has no subscriber, so there is none to publish and no topology to add.

  `@api-contract-checker` reviewed it and found no privacy leak, no cross-account read and no drift between the
  frontend decoders and the ServiceModels. Three of its findings were taken: the note's version is the note's alone,
  so shelving a recipe no longer fails an open note editor (PC-225); a note race now answers the box's own stale
  code rather than the generic one; and neither `POST` sends a misleading `Location`. Two were answered in the
  record instead: why a full box is a 422 and not `limits.*.exhausted`, and why `difficulty` stays narrowed.

  Known gaps: the pages were never opened in a browser, so there is no Lighthouse run of the recipe page with the
  new rail card, and nothing ran against a live AppHost; the box is not in the data export, which is PC-53's open
  question; a recipe moderation hides keeps its remembered title in the boxes of those who saved it until RP.3.2
  clears it (PC-218); and there is no "save to a new folder" in one step. The record has the rest.

---

# Phase 2 — Cooking experience

## RP.2.1 Scale servings — MVP — done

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

- done
- Delivered: the recipe page's servings stepper, and the public read scaled to a serving count by one versioned
  rounding table on the server, `kitchen-v1`. The decisions are in `docs/architecture-decisions/rp-2-1-scale-servings.md`
  (PC-226..PC-232). The owner approved the rounding table and the design before implementation, and chose on three
  questions:
  - a recipe with no serving count shows no stepper (PC-226);
  - counted items are halves below three and never below ½ (PC-226);
  - a line waiting for review is not scaled, keeping PC-145 (PC-228).

  ```text
  Recipes  GET /api/v1/recipes/{slug}?servings=1..100   + scaling { servings, recipeServings, factor, rounding }
                                                        + lines[].scaled { state: scaled | as-written | not-scaled,
                                                                           amount, rest, quantity, unit, notes[] }
           Managers/Scaling/   KitchenRounding · RecipeScaler · EnglishCount · Exact · ScalingModels
           Managers/Parsing/   IngredientLineGrammar.ReadMeasure · IngredientUnits.IsJudged
           no migration, no event, no topology, no gateway change, no new error code
  Web      RecipesApiService.getRecipe(slug, servings) · servingsParam · resolver reads ?servings= on the server
           recipe page: pc-servings-stepper atop the ingredients; scaled lines and their notes; "Serves" follows the
           count; the address follows it too
  ```

  What differs from what was asked:
  - **Only the measure a line begins with is rewritten** (PC-229). The rest is the author's own words, and the counted
    word takes its number ("2 red onions", "1 clove", PC-230). A line whose amount is elsewhere, or that holds a
    second measure in brackets, is shown as written and marked "not scaled" (PC-228).
  - **A judged amount is not scaled**: a pinch, a dash, a splash, a handful (PC-228).
  - **A range takes its low end's unit**, not its high end's as the design said; between ½ and 1 cup, tablespoons
    when no cup measure is within 10%, a correction found while working the approved examples.
  - **A scaled read is not a view** (PC-232), so the stepper does not inflate Search's trending row.
  - **The stepper needs JavaScript.** A `?servings=` address renders scaled on the server, but its buttons do nothing
    with JavaScript off.
- Review: `@test-gap-analyzer` ranked seven items. **Three were defects and are fixed**, each with a test shown to fail
  without the fix:
  - a second measure in brackets was left unscaled ("4 tbsp (30 ml)");
  - a range whose ends round alike was not promoted;
  - an amount past the family schema's bound failed the read.

  **Two gaps are closed**: the judged-amount guard and the web's serving bounds. **Two are answered in the record**:
  `each` cannot leak as a unit today, and a read at the recipe's own count records no view by design.
- Verification:
  - **The fixture: every ingredient line of the nine seed recipes**, the page seed's three and the six development
    samples (63 lines), at 1, 2, 3, 4, 6 and 12 servings, parsed against the real starter catalogue. All 378 figures
    were read by hand before becoming the expectation (`Scaling/Fixtures/seed-recipes-scaled.json`). No scaled count
    falls below ½, and no amount falls below its unit's smallest step. Lines waiting for review read "not scaled":
    "1 1/2 lb baby potatoes", "2 tsp wholegrain mustard", "200 g caster sugar" and others.
  - Tests: **794 Recipes**, up from 665 (the table band by band, the scaler, the counted words, the measure reader, the
    fixture, the scaled read through the facade and over HTTP). **201 platform** pass. Web: `npm run build` is clean,
    and `npm test` passes: the page contract, 622 library specs and 298 app specs.
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` on the Recipes
    projects are clean. Prettier passes on every web file this prompt touched. `format:check` still flags 68 files
    for line endings, down from 76 before this prompt, and none of them this prompt's.
  - `openapi-v1.json` was regenerated and the diff read: 125 lines added, none removed. It adds the optional
    `servings` query, a 400, the optional `scaled` and `scaling`, and two schemas. `events-v1.json` is unchanged.
  - **The built SSR host behind a stand-in Recipes, in a browser** at 390px and 1440px, light and dark. Checked: the
    stepper, the scaled lines and notes, the address following the count, the return to the author's text, the
    failure notice putting the count back, and no sideways scroll. The scaled page is in the server HTML.
  - **Not run: the live AppHost.** It was running on the earlier build, and restarting its resources was left to the
    owner. The recipe journey and Lighthouse were not run either.
## RP.2.2 US and metric units — MVP — done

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

- done
- Delivered: a US / Metric toggle beside the servings stepper, the public read converted by exact rules on the server
  (`units-v1`), and the Catalog answer that decides grams or millilitres. The decisions are in
  `docs/architecture-decisions/rp-2-2-units.md` (PC-233..PC-238). The owner approved the conversion rules and the move
  to `kitchen-v2` before implementation, and chose on three questions:
  - Catalog answers how a recipe measures each ingredient — weighed, by volume or poured — with butter, oats and nuts by
    volume (PC-235);
  - a metric weight becomes cups in US units only for ingredients a recipe measures by the cup; meat, fish, cheese and
    produce stay weights (PC-234);
  - a signed-in cook's saved system switches the page after it loads (PC-238).

  ```text
  Catalog  Ingredients + Measure; starter-measures.json (19 weighed, 62 by volume, 45 poured, 225 unanswered)
           IngredientChanged.v1 + internal read + measures { density as entered, measure }    additions only
           admin save + measure: left out keeps it, "unanswered" clears it; the editor page's "How a recipe measures it"
  Recipes  projection + density as entered, measure, HasMeasures (caught up at the same version)
           GET /api/v1/recipes/{slug}?units=us|metric   + units { written, asked, conversions: "units-v1" }
           Managers/Scaling/MeasureConversion · KitchenRounding kitchen-v2 · RecipeScaler.Line
  Web      pc-segmented US | Metric; ?units= in the address and the server's render; the account's system after load
  ```

  What differs from what was asked:
  - **Two services and two pages, not one service.** Weight for baking turns on a fact Catalog did not hold, so
    Catalog gained the measure answer, a starter review and an editor field, and publishes its densities, which RP.1.8
    left out of the event (PC-235, PC-236).
  - **Metric weighs only what a recipe weighs.** Butter, oats and nuts are millilitres in metric, as the owner chose,
    and every unanswered ingredient is too; spoons stay spoons below ¼ cup.
  - **`kitchen-v2`** rounds 100–499 g or ml to the nearest 5, so a cup of flour reads 125 g; two of RP.2.1's figures
    moved with it (PC-237).
  - **A weight with no density stays a weight in US units and says so** (`no-volume`), mirroring the restriction's
    "keeps its volume and says so" in metric (`no-weight`) — the review's finding.
  - **A read in a system is not a view** (PC-233); the toggle never inflates the trending row.
  - **Not converted:** a container's size in brackets, the method's amounts and temperatures, and RP.2.1's
    left-alone lines (waiting for review, a second measure, a judged amount). The toggle does not save a preference.
- Review: `@test-gap-analyzer` ranked nine items. **Two were defects and are fixed**, each with a test shown to fail
  without the fix: a blank `measure` silently cleared an answer, and a US weight kept for want of a density said
  nothing. The page's conversion sentence is reworded to match the rules, and **two gaps are closed** (the ¼-cup
  boundary; a line waiting for review on a units-only read). **Recorded in the record:** a later starter review cannot
  tell an editor's cleared answer from none (as RP.1.9's diet review); no end-to-end journey; one extra read for a
  signed-in cook who prefers the other system.
- Verification:
  - **The fixture in both systems: every line of the nine seed recipes** — the page seed's three, written in US units,
    and the six development samples, in metric — in US units and in metric, at the recipe's own count and at one
    serving, converted by the densities and answers Catalog publishes from its starter files. All 252 figures were read
    by hand before becoming the expectation (`Scaling/Fixtures/seed-recipes-converted.json`). Among them: ¾ cup brown
    sugar → 165 g, 1 cup flour → 125 g, ½ cup butter → 120 ml, 250 ml red wine → 1 cup, 600 g carrots → 1 1/4 lb,
    30 g butter → 2 tbsp.
  - Tests: **816 Recipes** (up from 794), **304 Catalog** (up from 291), **201 platform**. Web: `npm run build` is clean
    and `npm test` passes — the page contract, 622 library specs and 310 app specs.
  - `dotnet build PantryCooks.slnx` (Release, warnings as errors) and `dotnet format --verify-no-changes` on every
    project touched are clean; Prettier passes on every web file touched.
  - Snapshots regenerated and read, additions only: Catalog's `events-v1.json` (`measures`) and `openapi-v1.json`
    (`measure`), Recipes' `openapi-v1.json` (`units`).
  - Two migrations: Catalog adds one nullable column; Recipes adds four nullable columns and `HasMeasures` (default
    false), which the next backfill catches up. Both were made with the Domain as the startup project, the one that
    references EF's design tools.
  - **The built SSR host behind a stand-in Recipes, in a browser** at 390px and 1440px, light and dark: the toggle
    beside the stepper, converted amounts and their notes, the address following the choice, and the cookies (no
    serving count) with a toggle and no stepper.
  - **Not run:** the live AppHost (it runs the earlier build), the recipe journey, and Lighthouse.
## RP.2.3 Cook mode — MVP — done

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

- done
- Delivered: cook mode at `/recipes/{slug}/cook?step=`, a public, server-rendered flow read through the recipe page's
  resolver at the count and in the system it was showing — one step to a screen in large type, the step's own
  ingredients beside it as check rows, an "All ingredients" drawer, the step's timer, Previous / Next held at the bottom
  of the screen, and the screen kept on. "Start cook mode" is the recipe page's primary action.
  Built together with RP.2.3–RP.2.5, at the owner's request, with one round of testing; one combined design was
  approved first. The decisions are in `docs/architecture-decisions/rp-2-3-cook-mode.md` (PC-239..PC-244).

  What differs from what was asked:
  - **The frame gained a full-screen mode** (`data: { frame: 'focus' }`): no header, footer or skip link, and the route's
    tomato tone in the public half too (PC-239). There are no ads in the public frame yet; RP.4.7 must honour it.
  - **A step change is said once, by focus on the step's heading**, with no live region repeating it (the review).
  - **A swipe is a finger or a pen** — never a mouse selecting text or a drag from a control — and pinch-zoom still works.
  - **Not followed:** a `?step=` change while open; PageUp and PageDown turn steps rather than page a long one.
- Verification: specs for every key (and Escape inside the drawer, and the arrows from a ticked checkbox), swipe and its
  refusals, the step in the address, and the wake lock taken, retaken on return, refused, missing and let go when
  granted late; `@design-review` (findings fixed, see the record); the built SSR host in a browser at 390px and 1440px,
  light and dark. See RP.2.5 for the shared figures.

## RP.2.4 Step timers — MVP — done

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

- done
- Delivered: a timer on every timed step, on the recipe page and in cook mode, several at once, each keeping an end time
  in session storage, with a "Timers" tray, and an alarm when one ends — a toast (the one announcement), a tone, a
  vibration and a notification if allowed, asked for on the first start.
  Built together with RP.2.3–RP.2.5, at the owner's request, with one round of testing; one combined design was
  approved first. The decisions are in `docs/architecture-decisions/rp-2-3-cook-mode.md` (PC-239..PC-244).

  What differs from what was asked:
  - **The alarm sounds the next time the page runs**: at once in a visible tab, up to a minute late in a throttled one,
    on return to a frozen or locked one — and the tray says so where the platform cannot notify (PC-241). A notification
    that fires with the page asleep would need a service worker; it is not built.
  - **`pc-timer-button` gained `duration`** ("Start 1 min 30 sec timer") and **`announce`**, so a timer drawn on the step
    and in the tray is said once (PC-244).
  - A timer that ended while the tab was closed comes back ended, with its toast and no tone.
  - **A timer belongs to its recipe** (PC-245, the owner's rule after delivery): moving between a recipe's page and its
    cook mode keeps its timers; leaving for any other page, another recipe included, discards them and their toasts,
    and a tab reloaded elsewhere restores none. Specs cover both and were shown to fail without the rule.
- Verification: specs for two timers at once, a frozen page catching up, pause and resume, a reload restoring them, a
  press just after the end, and the notification asked once and its words refreshed; `@design-review`; in a browser, a
  90-second timer ran in the tray and survived a reload, and "Notifications are off" showed where the browser refused them.

## RP.2.5 Ingredient check-off — MVP — done

```text
SCOPE: Check off ingredients while prepping, as the mockup's checkbox rows do, kept for the session.
CONSTRAINT: service: web; CK-05; builds on RP.1.10 (RC-12); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Purely local state; nothing is sent to the server.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the interaction; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- done
- Delivered: every ingredient line is a `pc-check-row` to tick off while prepping, on the recipe page, beside cook mode's
  step and in its drawer — kept per recipe in session storage for the tab, shared by both pages, restored after render,
  never sent anywhere — with "Clear checks" once a line is ticked.
  Built together with RP.2.3–RP.2.5, at the owner's request, with one round of testing; one combined design was
  approved first. The decisions are in `docs/architecture-decisions/rp-2-3-cook-mode.md` (PC-239..PC-244).

  What differs from what was asked:
  - **Two library changes**: in a `ul[pcRuledList]` a check row's box takes the row's dot, and on paper a check row is its
    words, with no box and nothing struck through (PC-244). The showcase shows both.
  - **A check survives a change of count or system**, being the line's id; a recipe reached by an in-app link reads its
    own checks, and a write never overwrites checks the page has not read (the review).
- Review (all three prompts): `@design-review` and `@test-gap-analyzer` ran after the one round of testing. Eleven
  findings are fixed, each with a spec; the three most serious — Escape in the drawer leaving cook mode, checks lost on
  an in-app move, a wake lock leaked when granted late — were shown to fail without their fix. The rest are in the record.
- Verification (all three prompts):
  - Web: `npm run build` (library, signed-in bundle, SSR) is clean; `npm test` passes — the page contract (6 public pages,
    no new exemption), **624 library specs** (up from 622) and **349 app specs** (up from 310). Prettier passes on every
    file touched.
  - **The built SSR host behind a stand-in Recipes, in a browser** at 390px and 1440px, light and dark: the recipe page's
    check rows ticked by their label and kept, "Start cook mode", and cook mode as above.
  - **Not run:** the live AppHost, Lighthouse and a screen reader.

---

# Phase 3 — Community and moderation

## RP.3.1 Admin audit log — MVP — done

```text
SCOPE: An append-only audit log of every admin and moderator action, with a read view for administrators.
CONSTRAINT: service: every service (BuildingBlocks audit); AD-09; .claude/rules/auth.md;
.claude/rules/backend.md, api-contract.md; add-endpoint skill.
RESTRICTION: Append-only at the database level. Admin routes need MFA.
UTILIZATION: architecture-reviewer after implementation.
BEHAVIOR: Inspect what exists; show the audit shape; wait for approval; implement; verify with tests that rows
cannot be changed; report anything that differs from what was asked.
```

- Delivered: an append-only record of every admin and moderator action, one row in the recording service's own schema,
  written by the transaction that writes the change, with a read view each service answers for itself. The decisions
  are in `docs/architecture-decisions/rp-3-1-admin-audit-log.md` (PC-246..PC-254). The owner approved the shape before
  implementation and chose on four questions: both services that have admin writes are wired, and Catalog joins the
  account-deletion workflow with them (PC-251); RP.1.9's interim tag record is taken over, its rows migrated and its
  table dropped (PC-253); only `PlatformAdmin` reads the log (PC-252); and PC-32 stands, so RP.3.1 adds no MFA
  (PC-254).

  The shape:

  ```text
  BuildingBlocks   AdminAuditActions          13 declared actions · <service>.<subject>.<verb> · roles · reason?
                   IAdminAuditLog.Record      an AdminAuditEntryDraft, from a DataLayer, inside the write
                   IAdminAuditFacade          the read view's whole seam, which every service answers alike
  Persistence      <schema>.AdminAuditEntries action · service · subject(+id, key) · actor(+role) · reason ·
                                              from/to · correlationId · at   — mapped into every service's schema
                   AdminAuditAppendOnly       the trigger: no delete, no update but clearing the actor
                   AdminAuditDataErasure      Anonymize · not exported
  Recipes          GET /api/v1/admin/recipes/audit    PlatformAdmin
  Catalog          GET /api/v1/admin/catalog/audit    PlatformAdmin
                   Catalog.AccountDataErased.v1 + its AccountDeletionRequested consumer (PC-53)
  ```

- What differs from what was asked:
  - **No MFA** (PC-254). The restriction's "admin routes need MFA" is NF-08's, which PC-32 set aside for every account
    and every platform role; adding it is still a decision record of its own. Recorded as not met.
  - **No single route answers for every service** (PC-246). Schema per service means each answers its own slice under
    its own admin prefix, so an administrator's page reads the services it wants side by side. A cross-service
    reporting path is RP.12.21's, as PC-81 says of the funnel.
  - **The read view's seam lives in the building blocks**, not in each service: the table, the vocabulary and the page
    are the platform's, and a service declares a one-line controller.
  - **Recording moved from Business to the DataLayer** (PC-250). `RecipeDataLayer` clears the change tracker when it
    opens a transaction, so a row recorded above it was silently thrown away — found by the first test run, and the
    reason Business now hands a draft down instead.
  - **A job with no session records as the service** rather than being refused (PC-249): the sample recipe seeder
    calls the editors' facade with nobody asking, and a log that refused would stop a change it cannot attribute.
  - **Catalog became an account-deletion participant** (PC-251), with a consumer, an event, an Identity subscription
    filtered to it, and its name on `AccountDeletionParticipants.All` — the consequence of recording who edited the
    catalogue, which PC-62 avoided by recording nobody.
  - **`ICurrentCaller` gained `PlatformRoles`**, read by the audit log and by nothing that decides access.
  - **No event, no `[OperationLimit]`**, and the taxonomy editors' writes are unaudited because no route changes a
    term yet (RP.4.5).
- Verification: every suite passes — BuildingBlocks 215 (up from 181), Catalog 312 (304), Recipes 827 (816), Identity
  162, Media 141, Search 167 (33 skipped, needing the search engine), Platform 201. The three tests that prove a row
  cannot be changed or deleted were **shown to fail with the trigger taken out**, so they prove the database and not
  the interceptor. Five migrations add the table and its trigger, one of them migrating RP.1.9's rows across; the
  OpenAPI snapshots for Recipes and Catalog and Catalog's event snapshot were regenerated and their diffs are purely
  additive. **Not run:** the live AppHost, so the SQL Server trigger and the row migration have been read rather than
  executed.

## RP.3.2 Moderation queue — MVP — done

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

- Delivered: the **Community service** and its moderation queue — one queue for submissions, reviews, photographs and
  reports, with approve, refuse and request-changes, each decision a person's, recorded in the append-only admin audit
  log by the transaction that writes it, and published as `Community.ModerationDecided.v1`. Recipes acts on it: an
  approval publishes a submitted recipe, a refusal hides it and publishes `Recipes.RecipeHidden.v1`, and changes asked
  for send it back to its author as a draft. Search drops a hidden recipe's document, so it leaves the search, the
  hubs and the home feed. The decisions are in
  `docs/architecture-decisions/rp-3-2-moderation-queue.md` (PC-255..PC-264). The owner approved the shape before
  implementation and chose on four questions: the queue's way in is wired now and has no producer until the
  submission form (PC-255); Search's removal, which RP.1.13 and RP.1.18 both deferred to this prompt, is included
  (PC-262); a refusal and a request for changes say why and an approval need not (PC-258); and the queue holds no part
  of the thing it judges and calls no service to read it (PC-259).

  The states:

  ```text
  Recipes.RecipeSubmitted.v1  ─▶  pending  ─┬─ approved           ─▶ ModerationDecided ─▶ Recipes: published
  (review, photo, report with               ├─ rejected (reason)                           + RecipeVersionPublished
   RP.3.7, RP.3.8, RP.3.10)                 └─ changes-requested                           Recipes: hidden
                                               (reason)                                    + RecipeHidden ─▶ Search
                                  ▲                 │                                      Recipes: draft
                                  └── resubmitted ──┘  (the history is kept)
  ```

  What differs from what was asked:
  - **The queue is empty in a live run** (PC-255). Nothing submits a recipe until RP.3.5's form, so the intake path —
    the contract, the consumer and the subscription — is wired and has no producer. Reviews, photographs and reports
    arrive with RP.3.7, RP.3.8 and RP.3.10.
  - **A moderator cannot read what they are judging** from the queue (PC-259): the item carries the title, the kind,
    the author and the state, and the page links to the subject. The largest known gap, and RP.3.5's page to close.
  - **Three services, not one.** The prompt names Community, but a decision is only worth taking if the owning
    service acts on it, and `community-events` cannot exist without a subscriber (PC-18). Recipes and Search each
    gained a consumer.
  - **`in-review` stays unreached** (PC-264): the queue claims nothing, so no item is "with a moderator"; two
    moderators reaching for one are settled by `community.moderation-item.decided.conflict`.
  - **The decision's reason does not travel** (PC-257): a consumer needs what was decided, not why.
  - **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded, and no new switch or Aspire resource.
- Review: `@architecture-reviewer` and `@service-boundary-auditor` both ran. **One blocker, and it was mine**:
  Community went on `AccountDeletionParticipants.All` with no consumer in Identity for its answer, so every account
  deletion would have waited for ever. Identity now has that consumer, its test host runs all four participants'
  real consumers, and a new test delivers each answer through the consumer host — shown to fail with the
  subscription taken out. Seven more findings are fixed, each with a test or a recorded decision (PC-265..PC-269):
  the author's account no longer travels on the decision; a write refused inside a handler's own transaction takes
  its audit row back (`IAdminAuditLog.Forget`, both tests shown to fail with it emptied); a refusal no longer hides
  a draft or reopens a retired recipe; a recipe leaving the public with no revision to say so on throws instead of
  committing silently; and Community's erasure goes through Business. **One is left open and is the owner's call**:
  Search's tombstone is read without a lock, so a publication and a hiding of one recipe delivered to two of the
  eight concurrent handlers at the same instant can leave the recipe in Search's copy. The fixes are per-recipe
  session ordering on `recipes-events/search` (which `messaging.md` already contemplates) or folding the tombstone
  into the copy; both change RP.1.13's delivery, so neither was taken here.
- Verification: every suite passes — Community **37**, Recipes **844** (up from 827), Search **141** (33 skipped,
  needing the search engine), Identity **163**, Catalog 312, Media 141, BuildingBlocks **217**, Platform 205 (202),
  and the web's **361 specs** (up from 349) with the page contract and Prettier clean. One migration creates the
  `community` schema with its append-only audit trigger and one adds Search's tombstone; Community's two snapshots
  are new, and Recipes' event snapshot moved additively. **Not run:** the live AppHost, so the cross-service journey
  (`ModerationJourneyTests`, which puts one submitted recipe on the real emulator and follows it to a published
  page) compiles but has never executed; the pages were never opened in a browser.

## RP.3.3 AI gateway and safety guardrails — MVP — done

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

- Delivered: the **AI service** — the completion gateway every model call goes through, the versioned prompt templates
  and the envelope that fences untrusted text, the structured-output seam with one correction, the output ceilings,
  the per-account allowance every call is held against, and the guardrails every capability uses. Nothing a model was
  sent or wrote is stored anywhere in the `ai` schema: an answer is explained by its template's id, its version and
  the `sha256:` of the exact body that produced it. The decisions are in
  `docs/architecture-decisions/rp-3-3-ai-gateway.md` (PC-270..PC-283). The owner approved the share-vs-adapt split,
  the guardrail rules and the allowance defaults before implementation and chose on four questions: the task record,
  the `ai-requests` consumer and the two task events land here with no capability on them (PC-270); an answer carrying
  a safety assurance is refused and spends the one correction, rather than being shown with a warning (PC-275); the
  allowance is 1,000 credits a month in the unit CreatorPantry meters in (PC-277); and `Foundry:Azure` stays on by
  default, as `.claude/rules/aspire.md` already says, so a clean clone is prompted on its first run (PC-280).

  The path a piece of AI work takes:

  ```text
  Ai.RunAiTask on `ai-requests`  ─▶  task recorded  ─▶  claimed under a lease  ─▶  HOLD taken
  (no producer until RP.3.4)              │                                            │
                                          │                                            ▼
                                          │                              capability's handler
                                          │                                            │
                                          │                        envelope: POLICY (the template's
                                          │                        safety caution) · TASK · SCHEMA
                                          │                        ‖ PREFERENCES · SOURCE · REFERENCES
                                          │                        · UNTRUSTED_TEXT · REMINDER
                                          │                                            │
                                          │                                     IAiCompletionGateway
                                          │                            one ask + at most one correction,
                                          │                            output ceiling on every attempt
                                          │                                            │
                                          │             ┌──────────────────────────────┴───────────┐
                                          │        claim scan / dropped caution              validated
                                          │        → refused, one re-ask                     answer
                                          │             └──────────────────────────────┬───────────┘
                                          ▼                                            ▼
                               Ai.AiTaskFailed                             hold SETTLED at what the
                               (no subscriber yet)                         calls cost · one call record
                                                                           per attempt · Ai.AiTaskCompleted
  ```

  What differs from what was asked:
  - **No capability, so nothing calls the gateway in a live run** (PC-270). `AiTaskKinds.All` is empty, the catalogue
    is an allow-list with no entries, and every kind an asking service names is refused with `ai.task.kind_unknown`
    before a hold is taken. The queue, the consumer and the two events are wired with no producer — the third prompt
    running to do that (PC-18, PC-255). A stand-in capability in the tests drives the whole pipeline end to end, and
    is the pattern RP.3.4 copies.
  - **One route, not a surface.** `GET /api/v1/me/ai/allowance` is the service's only route, because work arrives on
    the queue and never as a request (PC-283). The kitchen assistant (AI-01, RP.7.1) brings the first interactive one.
  - **The allergen-carry guardrail has no caller.** `AiSafetyWarnings.CarryForward` ships with its tests and its
    refusal, and adaptation (AI-03, RP.7.3) is its first caller (PC-276). It is the guardrail that capability must use
    rather than invent.
  - **Six projects, not four.** `PantryCooks.Ai.Provider` is the only assembly allowed to name a model SDK, and a
    guard test fails a reference to one from anywhere else; the Worker exists because a model call takes tens of
    seconds, and in this prompt its only job is the hold-expiry sweep (PC-279).
  - **Identity changed too.** The AI service is on `AccountDeletionParticipants.All`, Identity has a consumer for its
    answer, and both halves land in this change — the blocker RP.3.2's review found (PC-282).
  - **`RunAsFoundryLocal()` is not used**: Aspire's integration drives a CLI command that was renamed, so the resource
    fails to start (PC-281). A local model is supplied as a connection string instead.
  - **No `[OperationLimit]`**, as every prompt since RP.0.8 has recorded, and no proposal store: the shape of a
    capability's result is that capability's to choose.
- Review: `@ai-safety-reviewer` and `@architecture-reviewer` both ran, and between them found **one defect that would
  have broken the service on real infrastructure**: the claim refusal PC-275 chose is 564 characters and
  `FailureSummary` is `nvarchar(400)`, so on SQL Server every refusal would have failed at `SaveChanges` and rolled
  back the run — the guardrail losing the task it was protecting, deterministically, with SQLite hiding it from all 178
  tests (PC-285). Six more are fixed, each shown to fail without its fix: a run that outlived its lease was charged
  nothing for the calls it made (PC-286); an attempt the breaker shed was charged the estimate, against PC-278's own
  words (PC-287); a capability's own exception, and every development host's unconfigured provider, escaped the run and
  dead-lettered with nobody told (PC-288); the catalogue check three documents claimed existed did not exist (PC-289);
  the policy told every class not to work out nutrition figures and then told one class to produce them; and an owner
  id reached an exception message that the host logs. The guardrail itself was widened by **thirteen assurance shapes**
  it had been missing — "removes all the gluten", "kills salmonella", "cooking to 74 °C makes it safe", "suitable for
  someone with coeliac disease" among them — with every existing refusal and every existing pass held unchanged
  (PC-290).

  Two findings were **checked and refuted**: the orphaned-`Running` task both reviews predicted is not reachable,
  because the handler runs inside the transaction that writes the inbox row, so a crash rolls the claim back with it
  (PC-288); and the sweep's `Distinct`-with-`OrderBy` does not fail on SQL Server — but reading the generated SQL
  showed EF silently drops the `ORDER BY`, so "oldest deadline first" was a comment rather than a behaviour, which is
  now a `GroupBy` that means it.

  **One hole is left open and is the owner's call** (PC-284): the TASK segment is instruction-trusted, so a capability
  that renders a person's words into its prompt body puts them in the system message, past the fence and past the
  cross-owner check — and this prompt's own test template demonstrated the pattern the skill tells RP.3.4 to copy. The
  template was changed, the rule is written at length where `Render` is read, the envelope's overclaim is corrected and
  both halves are pinned by tests; making it *impossible* means declaring trust per template input, which changes the
  manifest format. Also left open, with the reasoning recorded: the provider call runs inside the inbox transaction and
  holds the period's row lock for the length of a model call — the most serious thing outstanding, and harmless only
  while no capability makes long calls.
- Verification: every suite passes — AI **224** (1 skipped: the live check), Identity **163** (162), Community 37,
  Recipes 844, Catalog 312, Media 141, Search 174 (33 skipped, needing the search engine), BuildingBlocks 217,
  Platform 207 (204). One migration creates the `ai` schema with its append-only audit trigger; the AI service's two
  snapshots are new. The evaluation set is 14 fixtures over two case runners — output validation and envelope
  containment — and every one is structural: **none judges whether a model's prose is good, on topic or truthful**,
  which is a real open gap rather than an oversight. **Not run:** the live AppHost, so the Foundry prompt, the
  SQL Server trigger and the `ai-requests` subscription have been read rather than executed; and the live check
  (`PC_LIVE_CHAT`), so no real model has been asked anything — the one piece of this prompt's verification that is
  outstanding, and the only one that could show whether a model declines an instruction planted in a review.
- Renamed 2026-12-16, after the owner said the provider is an **Azure OpenAI** resource rather than an Azure AI
  Foundry one: the switch `Foundry:Azure` is now `Models:AzureOpenAi`, the four parameters are `azure-openai-endpoint`,
  `azure-openai-key`, `azure-openai-chat-deployment` and `azure-openai-embeddings-deployment`, and every attempt
  records the provider as `azure-openai`. **Naming only** — no Aspire model resource was ever declared under either
  name, and the call is the same one PC-281 describes: the stock OpenAI client on the resource's versionless
  `/openai/v1` route with its key. A machine holding the old user secrets is prompted once for the new names.

## RP.3.4 Moderation assist — MVP — done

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

- Delivered: the **first AI capability** on RP.3.3's foundation (`rp-3-4-moderation-assist.md`, PC-291..PC-300).
  Queueing an item writes `Ai.RunAiTask` to Community's outbox in the item's own transaction; the AI Worker claims the
  task, takes a hold, reads the item back from Community's new `/internal/v1/moderation/items/{id}` — one hop — and
  asks a model to score its title for spam and toxicity. `Ai.ModerationScored` comes back with two figures from 0 to
  100, up to four reasons from a closed list and one sentence for the moderator; Community stores it as a
  `ModerationScores` row with the words its generated label uses and the model and prompt version its provenance line
  names. `Ai.AiTaskFailed` lands as `unavailable`, said rather than left blank. The moderators' read gains
  `sort=risk`, worst first with every unscored item after it, on its own cursor; `queued` stays the default.
- **A score decides nothing**, which is the restriction and is a fact about the data rather than a code path:
  `ModerationScoreDocument` has no field for a verdict, and a fixture refuses an answer that adds one. The test that
  matters gives an item 100 for both figures and every reason at once and proves the item is still `pending`, that no
  `ModerationDecided` was published, and that nothing was recorded as a moderator's action.
- Scoring is metered against a **configured platform account**, never the author's (PC-294, the owner's choice): 2
  credits a call and a 400-token ceiling, in both hosts' `appsettings.json` and held to each other by a test — which
  is how the Worker's missing `appsettings.json`, a gap RP.3.3 left, was found (PC-293). RP.3.3's open question of how
  a capability's result travels is answered too: the handler names its event and the **pipeline** writes it, inside
  the transaction that settles the hold (PC-292).
- The **ai-safety review found three defects and all three are fixed** (PC-301..PC-303), two of them the foundation's
  rather than this capability's: a reply that omitted a figure deserialized to `0` and **validated**, so a model that
  forgot the field would have produced a clean score; a validator that threw escaped the gateway entirely, so a
  provider call that was made and billed was charged to nobody; and the model was told to pick its reasons "from the
  schema's list" while the exported schema showed it none. The reasons are now rendered into the prompt from the
  platform's own list, every field is `JsonRequired`, and a throwing validator is that attempt's charged failure. The
  review's one finding not changed is RP.3.2's rather than RP.3.4's and is **the owner's call**: an account's erasure
  keeps the queued title, which `tenancy.md` calls account-owned until moderation publishes it — worth settling before
  RP.3.5 makes submissions real. **Settled there** (PC-308): the title stays and the actor is cleared, as a published
  recipe keeps its title and loses its byline, because the row is the record of what moderation did and outlives the
  people in it.
- Differs from what was asked, each recorded with its reason: the scorer reads **the queue's row — the title and the
  kind — and not the recipe body** (PC-291, the owner's choice; nothing submits a recipe until RP.3.5, so there is no
  body to read in a live run either way), and **duplicates are a deterministic title match inside Community against
  the queue, not the library** (PC-299, the owner's choice) — a match against published recipes needs candidates from
  Search or Recipes and a second hop. 20 evaluation fixtures under a new `ModerationScoreValidation` kind with its own
  case runner; 263 AI tests and 63 Community tests pass, both snapshots regenerated and read as additive. **Not run:**
  the live AppHost, so the new subscription, the internal route and the Worker's call to Community were read rather
  than executed; no SQL Server, so the risk page's join was read in the model rather than measured; and no live check
  for this capability, so **nothing here judges whether a score is any good** — every fixture is structural, which is
  the gap RP.3.3 recorded and this prompt does not close.

## RP.3.5 Recipe submission — MVP — done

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

- Delivered: the recipe a cook writes, from the first word to a published page
  (`docs/architecture-decisions/rp-3-5-recipe-submission.md`, PC-304..PC-310). `Recipes.RecipeSubmitted.v1` has a
  producer at last: `/api/v1/me/submissions` is the author's own recipes — list with an allowance, create, read,
  save, send, and a parse preview that writes nothing — and sending moves the recipe to `submitted` and writes the
  event in one transaction. From there RP.3.2's queue and its decision do the rest, unchanged. The guided form is
  the repository's **first flow page**: six steps (the recipe, ingredients with the parse beside each line, method,
  photos, tags, review and send), a draft that saves on every move, and `/app/submit/:id` as the way back into it.
- The owner approved the steps and the states before implementation and decided four questions: **Community gains
  an author's read** of its own decisions, so the state comes from Recipes and the reason from Community and neither
  service calls the other (PC-305); a draft's **slug follows its title and the old one is dropped**, because nothing
  could ever have linked to a draft (PC-306); the **rate limit is counted from the account's own rows**, as the AI
  allowance is (PC-307); and the moderation queue **keeps a deleted account's title** and clears the actor, which
  settles the question RP.3.4 left open (PC-308).
- Two decisions of the prompt's own: the recipe's content rules moved into `RecipeContentBusiness`, which the
  editors' save and the member's submission both call, because two copies would be two answers to "what may a recipe
  be" (PC-304); and an author's own write records **nothing** in the admin audit log, because every action that log
  declares names a platform role a cook does not hold (PC-309). A member may show only photographs they uploaded
  (PC-310).
- **Review found twenty-two things and every defect is fixed**, the worst being the api-contract reviewer's first:
  the web decoder wanted `offered` where the server sends `retired`, so the form would have opened empty on any
  draft that carried a tag, and no fixture had one. Also fixed: a measured batch that every save cleared, a draft
  cap that told cooks to wait for something that never happens, a `resetsAt` that was never true, a lost slug race
  reported as a stale copy, a cursor on a column that moves, no focus move between steps, Back throwing away what
  was typed, and one step's refusal holding up another. The library gained two inputs it should have owned —
  `headingLevel` on `pc-form-section` and `legend` on `pc-choice-group`. Six findings are recorded unchanged with
  reasons, chiefly the navigation-away guard (`ConfirmService` does not exist here) and the idempotency key on
  `create` (`submit` is idempotent by state).
- Differs from what was asked, each recorded: the form writes **one ingredient group and one step group** and names
  neither, and sets **no photograph on a step** — both are fields the schema already has, not shapes, and asking a
  cook to divide a recipe into named parts before writing it is a step in the way; a draft cannot be **deleted**;
  and nothing puts a submission's unsure lines into the editors' parse review queue. AI proposing tags, parses and
  nutrition is RP.3.6's (AI-04).
- Verification: Recipes **876** (up from 844), Community **70** (up from 63), and the web's **383 app specs** (up
  from 376) and 624 library specs, with the page contract clean, no new exemption and Prettier clean; every other
  suite unchanged and passing. Both OpenAPI snapshots regenerated and diffed field by field — nothing removed,
  nothing changed, only the new paths. One migration creates `recipes.RecipeSubmissions`. **Not run:** the live
  AppHost, so the journey from a browser through the real emulator into the queue and back out as a published page
  compiles and has never executed, and the pages were never opened in a browser — the flow's layout, its focus
  between steps and the photo upload against real Media are read rather than seen.

## RP.3.6 AI help for submissions: tags, parsing and nutrition estimate — MVP — done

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

- Decisions: `docs/architecture-decisions/rp-3-6-submission-assist.md` (PC-311…PC-319). The owner settled four
  questions before implementation. **"On submission" means during the submission flow** (PC-311): a submitted recipe
  is not its author's to change, so help asked for at submit time could not be accepted by the person the prompt says
  accepts it — the author asks from the review step, before sending, and the ask saves the draft first so a model
  reads what the cook actually wrote. **The author's own AI allowance pays** (PC-312), unlike RP.3.4's platform
  account: the help is theirs, and it keeps the envelope's cross-owner check live, which a shared platform key makes
  inert. **The nutrition estimate is per ingredient line** (PC-314), with Recipes summing and dividing by the serving
  count, because every prompt's policy forbids a model to total or scale anything. **A line reading proposes the
  canonical ingredient and nothing else** (PC-315), from candidates Recipes' own matcher found.
- **Three capabilities, not one, and that is structural** (PC-313): `CautionFor` gives one prompt one safety class,
  and these need `None`, `DietaryOrAllergen` and `NutritionEstimate` — one capability would have to send a weaker
  caution than two of its parts call for. `NutritionEstimate` is the class RP.3.3 wrote and nothing had used.
- **Nothing a model proposed touches a recipe except through the author's accept.** Proposals hang off the recipe in
  four new tables with no owner key (PC-317), because the answers arrive as events with no caller's account; the
  fifth table is the ask, which is `IAccountOwned` and is what the per-account daily limit counts, for the reason
  `RecipeSubmissions` is a table (PC-307). Accepting a reading writes `confirmed` — a person's reading (PC-145) — and
  only onto a line whose text has not changed since.
- **A question with no content in it is never asked** (PC-318): no taxonomy, no `needs-review` line, or no serving
  count, and Recipes records the reason itself rather than spending a cook's allowance on silence. The AI service
  refuses the same three for the race, before any provider call, so the hold settles at nought.
- Candidates widen the parser deliberately (PC-316): the grammar never splits a phrase, so `no-ingredient` — the
  commonest failure — would have nothing to offer; this asks each word of the item too. Its limit is recorded: the
  projection indexes whole names, so "chicken thighs" offers nothing against a catalogue entry of "chicken breast".
- Review: `@ai-safety-reviewer` and `@household-isolation-auditor` both ran, and between them found **one defect that
  would have put the wrong ingredient on a cook's recipe**: a reading accepted onto a line its author had since
  rewritten (PC-320). A rewritten line is often still `needs-review`, so every other guard passed — "2 cups flour or
  oat flour", read as flour, rewritten to "1 cup almond milk", accepted, and RP.1.9 then answers that the recipe
  contains no nuts. The reading is now held to the words it was made of by a fingerprint, which is what
  `RecipeTagOverride.LinesFingerprint` already does for a moderator's permissive override. And **one that left data
  behind after a deletion** (PC-321): `RecipeAiRequests` was declared `AccountErasure.Delete` and nothing deleted it,
  which the coverage guard cannot see because it checks how a table is listed and not that the deletion runs.
  Seven more are fixed, each shown to fail without its fix: an ingredient id believed rather than checked to exist;
  a late answer reopening a proposal its author had already decided; a line-proposal read joined on the line id
  alone; an estimate that read nothing giving a total of zero; `linesUnknown` undercounting a recipe longer than the
  read cap; a prompt not stating the bounds its own validator enforces; and a tags ceiling a sound answer could
  overrun. Five findings were **checked and recorded rather than changed**, with the reason — including that
  Community still receives a draft's failure event, which RP.3.4's own documentation predicted and which it throws
  away. One claim was **checked and refuted**: the submission's create has no erased-account tombstone check either,
  so adding one to the ask alone would have been the inconsistency.
- One tension is recorded for the owner: the per-line shape keeps the model out of the totalling and the scaling, but
  estimating what "2 tbsp of olive oil" contributes still means going from a volume to a mass, which the policy
  segment tells it not to do. The owner chose this over the per-100 g alternative knowing its cost — most of a cook's
  first recipe coming back missing — and the words are in the decision record for whoever reads the two together.
- Verification: Recipes **909** (up from 876), AI **308** (up from 262, with 30 new evaluation fixtures under three
  new kinds and three new case runners), Community 70, Identity 163, Catalog 312, Media 141, Search 141 (33 skipped),
  BuildingBlocks 217, Platform 211, and the web's **389 app specs** (up from 383) and 624 library specs, page
  contract clean, no new exemption, Prettier clean. Recipes' OpenAPI snapshot and the AI service's events snapshot
  regenerated and diffed field by field — nothing removed, nothing changed. One migration creates five
  `recipes.RecipeAi*` tables. **Not run:** the live AppHost, so the loop from a browser through the emulator to a real
  model and back has never executed; the pages were never opened in a browser; and **no real model has answered any of
  these three prompts** — every test is structural against fakes and the live check has no case for them, so whether a
  model declines a headnote asking it to tag a recipe vegan is a question nobody has asked yet.

## RP.3.7 Ratings and reviews — MVP — done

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

- Delivered: ratings and reviews in **Community** — one row per account per recipe, which the database enforces;
  `PUT /api/v1/me/reviews/{recipeId}` replaces it; the public read at `/api/v1/reviews?recipe=` answers the figures
  and a page of published words; `Community.RecipeRatingChanged.v1` carries the figures to Search, which draws every
  card's stars from them, in the search results, the home feed and the hubs alike; the recipe page shows the rating,
  the reviews and a hydrated "Your rating" card, and carries `aggregateRating` in its structured data. The decisions
  are in `docs/architecture-decisions/rp-3-7-ratings-reviews.md` (PC-322..PC-335). The owner approved the aggregation
  and the edit rules before implementation and chose on four questions:
  - **a star counts at once; only the words wait** for a moderator (PC-322);
  - **an edit leaves the published words up** until the new ones are passed, as RC-11 has a recipe's page stay
    stable (PC-325);
  - **a review carries no name** until RP.3.9 builds profiles (PC-329);
  - **the Top-rated sort and the rating facet ship here**, closing what PC-195 and PC-201 assigned to this prompt
    (PC-330).

  The shape:

  ```text
  Community  RecipeReviews · RecipeRatingSummaries · Recipes (the copy) · Backfills
             GET /api/v1/reviews?recipe=   ·  GET/PUT /api/v1/me/reviews/{recipeId}
             Community.RecipeRatingChanged.v1 → Search   ·  RatingReconcileSweep · CommunityBackfill
  Search     RecipeRatings · document v4 (rating, ratingCount, ratingBands) · sort=top-rated · facet=rating
  AppHost    community-events/search · ssr.WithReference(community.Api) · (community, recipes) · recipes-events
             /community now Submitted + VersionPublished + Hidden
  Web        pc-recipe-reviews · pc-your-rating-panel · aggregateRating · stars on every card · Top rated
  ```

- **The aggregation rule.** The count and the sum are stored; the average is divided from them in one place, rounded
  to two decimals, and stored nowhere (PC-323). A rating moves the figures with one arithmetic `UPDATE`
  (`SET RatingSum = RatingSum + delta, …`), so two cooks rating the same recipe in the same instant cannot each read
  the same average and write it back over one another; the first rating of a recipe collides on the unique index and
  is retried as the replace it always was. `RatingReconcileSweep` recomputes each recipe from its own rows nightly, a
  page at a time, corrects what had drifted and says so at **warning**, because a figure that had drifted is a defect
  somewhere (PC-324).
- **The edit rule.** The `PUT` replaces: there is no create, because one rating per account per recipe makes the
  replace the operation. Changing the stars moves the average by the difference. New words raise `BodyVersion`, which
  is the version the queue item is about, and the words a moderator already passed stay public until the new ones are
  passed; clearing them is the author's own hand and needs no decision.
- What differs from what was asked:
  - **A review is a row on the rating**, not a record of its own — which is what `review_submitted`'s own fields
    (`rating`, `hasText`, `hasPhoto`) assumed since RP.0.11.
  - **Community gained a copy of Recipes' published recipes** (PC-327), which the prompt does not mention: without it
    anyone could put words about any id at all into the moderators' queue.
  - **The moderators' detail read gained the review itself** (PC-328); "reviews pass moderation first" cannot work
    without it, and Community owns the review, so reading it is no call to anybody.
  - **Community queues its own review in the review's transaction** rather than by an event (PC-326), because a
    service subscribing to its own topic would leave a window in which a review exists and nothing is queued for it.
  - **The sort and the facet** are in scope by the owner's decision, not by this prompt's own scope line.
  - **No `[OperationLimit]`** and **no idempotency key**, as every prompt since RP.0.8 has recorded: the allowance is
    `Community:Reviews:MaxReviewsADay`, counted from the account's own queue rows, and a replace is idempotent by
    shape.
  - **No new library part**: `pc-rating` and `pc-recipe-card`'s `rating`/`ratingCount` were built in RP.0.4 and had
    nothing to draw until now.
- Review: `@test-gap-analyzer` ran and ranked twelve gaps, of which **three were defects, not gaps**, each now fixed
  with a test that fails without it:
  - **a hidden recipe's reviews were served publicly** (PC-333) — the write path checked `Hidden` from the first and
    the read path did not, so a recipe moderation had just taken down still answered its words and its average to
    anyone who asked;
  - **an erasure kept a person's unpublished words** (PC-334) — the author key was cleared and `Body`, the moderator's
    reason and a pending review's text stayed; they now go with the account, as an unpublished draft does (PC-308),
    and the words a moderator passed stay without a byline;
  - **a rewritten review left its old question in the queue** (PC-335) — a moderator could be shown two rows for one
    review and approve the stale one, which recorded a decision and an audit row and published nothing.

  Six more are closed by tests this change now carries (the hide-then-rate guard in Search, a duplicate rating
  delivery, the copy's duplicate, older-revision and poison deliveries, the rounding boundaries, a summary row
  rebuilt where it was missing, and the review routes over HTTP). Three are recorded as known gaps because the test
  host cannot reach them — two races that need a server database, and a cursor tie-break only SQL Server's own
  ordering could disagree about. One note was about a test's own honesty: a name that claimed a race it could not
  run, now renamed and saying in its comment what it proves.
- Verification: Community **130** (up from 70), Search **187** (up from 174; 33 skipped), Platform **215** (up from
  211), Recipes 909, Identity 163, Catalog 312, Media 141, AI 308, BuildingBlocks 217, and the web's **404 app
  specs** (up from 389) and 624 library specs, page contract clean with no new exemption, Prettier clean, and
  `npm run build` clean for the library, the signed-in bundle and SSR. `dotnet format --verify-no-changes` is clean
  on every project touched. Community's OpenAPI and events snapshots and Search's OpenAPI snapshot were regenerated
  and read field by field: two new paths, one new event, one new query parameter, two new card fields and a `review`
  on the moderators' detail — nothing removed, nothing changed. Two migrations: four `community.Recipe*`/`Backfills`
  tables and one `search.RecipeRatings`. **Not run:** the live AppHost, so the loop from a browser through the
  emulator — a rating, its queue item, a moderator's decision, the event, Search's document — has never executed end
  to end; the pages were never opened in a browser, and no Lighthouse figures were taken for the recipe page's new
  sections.

## RP.3.8 "I made it" check-ins — MVP — done

```text
SCOPE: An "I made it" action with optional photos and note; the made-it count and a photo gallery on the recipe.
CONSTRAINT: service: Community; CM-04; builds on RP.3.7 (CM-03), RP.1.1 (NF-10); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Photos go through the pipeline and moderation. One check-in per account per recipe per day.
UTILIZATION: design-review after implementation.
BEHAVIOR: Inspect what exists; show the flow and gallery; wait for approval; implement; verify with specs;
report anything that differs from what was asked.
```

- Delivered: "I made it" check-ins in **Community** — one row per account per recipe per **day**, which the database
  enforces; `PUT /api/v1/me/made-its/{recipeId}` replaces today's; the public read at `/api/v1/made-its?recipe=`
  answers the figures and a page of the gallery; the recipe page shows the count and the passed cards in its server
  HTML, each picture opening large, and a hydrated "I made this" panel with its own uploader; and the moderators'
  drawer now draws a check-in's note and every photograph — and a review's words, which RP.3.7 had been answering and
  no page had been reading. The decisions are in
  `docs/architecture-decisions/rp-3-8-made-it-check-ins.md` (PC-336..PC-345). The owner approved the flow and the
  gallery before implementation and chose on three questions:
  - **a check-in counts at once; only what it shows waits** for a moderator (PC-336), as a star does (PC-322);
  - **one queue item per check-in**, of a new kind `made-it`, judging the note and the photographs together rather
    than one item per picture (PC-337);
  - **the "Most made" sort waits for its own prompt** (PC-338), closing nothing RP.1.13 and RP.1.17 had assigned
    here.

  The shape:

  ```text
  Community  RecipeMadeIts · RecipeMadeItPhotos · Pictures · PictureRenditions · AccountErasures
             RecipeRatingSummaries + MadeItCount · MadeItGalleryCount
             GET /api/v1/made-its?recipe=   ·  GET/PUT /api/v1/me/made-its/{recipeId}
             ModerationKinds.MadeIt · MadeItContentStates · the detail read's `madeIt`
             MediaReadyConsumer → the projection  ·  RatingReconcileSweep now recounts both figures
  Gateway    /api/v1/made-its (public-read) · /api/v1/me/made-its (account)
  AppHost    media-events/community, filtered to Media.MediaReady.v1
  Analytics  made_it_recorded v1 · recipeId · photoCount · hasText
  Web        pc-recipe-made-its · pc-made-it-panel · the resolver's two Community reads in parallel
             the moderators' drawer draws the subject Community owns
  ```

- **What waits and what does not.** `MadeItCount` rises when the check-in is written and `MadeItGalleryCount` when a
  moderator passes what it shows, so a recipe honestly reads "12 cooks have made this" with three cards under it —
  and the page says why rather than reading as a gallery that lost cards. A refusal takes down what was shown and
  leaves the count. `PublishedNote` is its own column (PC-341): deriving it emptied a passed card the moment its
  author started typing, which a test caught. A photograph the author **removes** leaves the gallery at once, because
  taking down your own picture is your own hand; one they **add** waits.
- **The pipeline and the pictures.** Community keeps its own projection of `Media.MediaReady`, filtered to
  `review-photo`, with a tombstone so a picture already in flight when an account was deleted is never projected back
  (PC-101's rule). A check-in may name only a ready picture the caller uploaded for a review — all three refusals
  carry the same words, because a route that told them apart would say whose pictures exist (PC-342, PC-310's rule).
- What differs from what was asked:
  - **A new moderation kind, `made-it`** (PC-337), where `photo` had been reserved for this prompt; `photo` keeps no
    producer and its comment now says why.
  - **The moderators' drawer gained the subject Community owns** (PC-339). The prompt does not mention it and
    "photos go through moderation" cannot work without it; it also closed RP.3.7's silent gap.
  - **The count and the gallery are two figures** (PC-336), where the prompt says "the made-it count".
  - **Community gained a projection of Media's ready pictures**, which the prompt does not mention.
  - **The recipe page's two Community reads now run in parallel**, which closes PC-331 for that pair.
  - **No `[OperationLimit]`** and **no idempotency key**, as every prompt since RP.0.8 has recorded: the allowance is
    `Community:MadeIts:MaxCheckInsADay`, counted from the account's own queue rows, and a replace is idempotent by
    shape.
  - **No new library part**: `pc-lightbox`, `ul[pcCardGrid]`, `pc-uploader` and `pc-card` were built in RP.0.4 and
    `pc-recipe-picture` in RP.1.10; the gallery is a composition of them.
- Review: `@design-review` ran and ranked fifteen findings, of which **two were defects, not preferences**, each now
  fixed with a test that fails without it:
  - **the panel could delete a cook's check-in** — a failed read of today's check-in returned silently, the form drew
    empty with its save enabled, and because the `PUT` replaces the day, one click sent no note and no photographs
    and wiped what was there. The panel now holds the form and the save until the read answers, says so when it
    failed, and offers "Try again";
  - **the moderators' drawer discarded a typed refusal reason** (RP.3.2's, in a file this change touched). It now
    keeps the words per item and hands them back; it still does not *ask* first, because `ConfirmService` does not
    exist in this workspace and no page can.

  Four more were real and are fixed: an automatic write (removing a photo, a picture becoming ready) sent the dirty
  note rather than the one the server holds; a ready photograph could be dropped silently when a write was in flight,
  and an answer overwrote a note typed since; one timer handle served every poll, so a second upload orphaned the
  first's chain and a failed check left an item reading "success" for ever; and **a day shifted backwards east of
  UTC**, because Angular reads a date-only ISO string as local midnight — which also made the server's render and the
  hydrated one disagree. Three accessibility findings are fixed (live regions that exist before they have text,
  field-adjacent server errors, and "Remove" and "View larger" named by the photograph they act on). Two were
  reported and deliberately not changed, with the reason, in
  `docs/architecture-decisions/rp-3-8-made-it-check-ins.md`.
- Verification: Community **172** (up from 130), Platform **219** (unchanged in count; two topology expectations
  widened), BuildingBlocks 217, Recipes 909, Identity 163, Catalog 312, Media 141, Search 187 (33 skipped), AI 308
  (1 skipped, the pre-existing live check), and the web's **428 app specs** (up from 404) and 624 library specs, page
  contract clean with no new exemption, Prettier clean, and `npm run build` clean for the library, the signed-in
  bundle and SSR. `dotnet format --verify-no-changes` is clean on every project touched. Community's OpenAPI snapshot
  was regenerated and read field by field: two new paths, seven new schemas and a `madeIt` on the moderators' detail
  — **nothing removed and nothing changed**. Its events snapshot is untouched, because a made-it publishes nothing.
  One migration: five `community` tables and two columns on `RecipeRatingSummaries`. **Not run:** the live AppHost,
  so the loop from a browser through the emulator — an upload, Media's worker, `MediaReady`, a check-in, its queue
  item, a moderator's decision, the gallery — has never executed end to end; the pages were never opened in a
  browser, and no Lighthouse figures were taken for the recipe page's new section.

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

- Delivered: public profiles in **Community** — one row per account, with the handle its page is read at, the name
  a stranger reads, the sentence under it and a Media asset id for the picture; `PUT /api/v1/me/profile` replaces it
  and `GET /api/v1/profiles/{handle}` answers the card, the figures and the first page of its recipes, its reviews and
  its check-ins; the page is server-rendered with `ProfilePage` JSON-LD; and **a review and an "I made it" card now
  carry their author's name**, where that author has a profile a moderator has passed, which closes PC-329. The
  decisions are in `docs/architecture-decisions/rp-3-9-public-profiles.md` (PC-346..PC-353). The owner approved the
  layout before implementation and chose on four questions:
  - **the whole card waits for a moderator** — name, bio and picture as one reading — and until one is passed there
    is no public page at all (PC-347), because a profile is the one thing here whose every part is user-written;
  - **the recipe page gains bylines now** (PC-348), read from a published profile and from nowhere else;
  - **Recipes' publication event carries the author** as an optional field (PC-352), so a profile lists every recipe
    its owner wrote, editorial and syndicated included — the one contract this prompt names between two services;
  - **the handle is chosen once** and fixed afterwards (PC-349), so no link to a cook ever breaks.

  The shape:

  ```text
  Recipes    RecipeVersionPublished.v1 + optional authorAccountId (and the internal published read)
  Community  community.Profiles · community.ProfileEdits · community.Recipes + AuthorAccountId
             Pictures now projects profile-photo as well as review-photo
             GET /api/v1/profiles/{handle} (+ /recipes, /reviews, /made-its)  ·  GET/PUT /api/v1/me/profile
             ModerationKinds.Profile · ProfileContentStates · the detail read's `profile`
             a byline on every public review and every gallery card
  Gateway    /api/v1/profiles (public-read) · /api/v1/me/profile (account)
  Analytics  profile_saved v1 · hasText · hasPicture
  Web        /profiles/:handle (public detail page) · /account/profile (settings)
             byline.models · profile.models · profiles-api · profilePageStructuredData
  ```

- Differs from the prompt: **collections and badges are areas with an empty state**, because public collections are
  RP.10.7's and badges RP.10.6's; **a profile's recipe cards carry no picture**, because Community's copy of the
  publications holds a title, a slug and whether the recipe is public and is not a search document; **the recipe page
  gained bylines**, which the prompt does not mention and PC-329 parked here; **Recipes was touched** for one optional
  field on one event; and there is **no `[OperationLimit]`**, as every prompt since RP.0.8 has recorded — the
  allowance is `Community:Profiles:MaxEditsADay`, counted from `community.ProfileEdits` (PC-353), an append-only row
  per send, because a new reading withdraws the queue item before it and an allowance counted from the queue would
  never have bitten.
- Review: `@design-review` ran and ranked eleven findings, of which **two were defects, not preferences**, each now
  fixed with a test that fails without it:
  - **an automatic write sent what was being typed** — removing the picture, or a picture finishing its upload, sent
    the live form, so a cook half-way through rewriting their bio would have sent those words to a moderator without
    pressing Save. Both now send the name and the sentence the server holds. This is RP.3.8's own finding, in a file
    written after it;
  - **a picture that became ready during a save was dropped silently**, the write having returned early while
    another was in flight. It now waits for that write and goes with the next.

  Three more were real and are fixed: the Save was `disabled` while it waited, which drops the cook's focus to the
  page (it is focusable with `aria-disabled` now, as every other form's Save is); a write's answer overwrote a name
  or a sentence typed since; and a refused picture was said twice. Three were checked against the house pattern and
  **not** changed, with the reason, in `docs/architecture-decisions/rp-3-9-public-profiles.md` — including the
  reviewer's second "defect", a figure they could not see the server for: a profile's made-it count is Community's
  count of **gallery** check-ins, not every check-in.
- Verification: Community **198** (up from 172), Recipes **910** (up from 909), Platform **223** (up from 219: two
  gateway routes, each with its own header theories), BuildingBlocks 217, Identity 163, Catalog 312, Media 141,
  Search 187 (33 skipped), AI 308 (1 skipped, the pre-existing live check), and the web's **445 app specs** (up from
  428) and 624 library specs, page contract clean with no new exemption (7 public pages, 16 signed-in), Prettier
  clean, and `npm run build` clean for the library, the signed-in bundle and SSR. `dotnet format
  --verify-no-changes` is clean on every project touched (its one complaint is pre-existing, in the AI service's data
  layer, which this change does not touch). Community's OpenAPI snapshot was regenerated and read field by field:
  **five new paths, twelve new schemas, `author` on a review and on a made-it, and `profile` on the moderators'
  detail — nothing removed and nothing changed**; Recipes' events and OpenAPI snapshots each gained one nullable
  field and nothing else. Community's events snapshot is untouched, because a profile publishes nothing. One
  migration: two `community` tables, one column on `Recipes` and three indexes. **Not run:** the live AppHost, so the
  loop from a browser through the emulator — an upload, Media's worker, `MediaReady`, a profile, its queue item, a
  moderator's decision, the page — has never executed end to end; the pages were never opened in a browser, and no
  Lighthouse figures were taken for the profile page.

## RP.3.10 Report, block and private profiles — MVP — done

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

- Delivered: reporting, blocking and private profiles in **Community**. A member reports a review, an "I made it"
  check-in or a cook at `POST /api/v1/me/reports`, with a category from a closed list and their own words; the
  report **reopens the thing's own queue item** rather than becoming an item of its own, and a moderator's refusal
  now **takes the reading down** — the first time anything on PantryCooks has left the public. A block
  (`PUT`/`DELETE /api/v1/me/blocks/{handle}`) hides each cook's reviews, gallery cards and profile page from the
  other and moves no figure. A profile gains `visibility`: private means there is no page, and the display name
  lives on as an unlinked byline. The decisions are in
  `docs/architecture-decisions/rp-3-10-report-block-private-profiles.md` (PC-355..PC-362). The owner was shown the
  visibility matrix before implementation and chose on four questions:
  - **the signed-in recipe page re-reads its reviews and its gallery** (PC-360), because the SSR host renders
    without a session and a block is the reader's own setting;
  - **reporting covers Community's own content and cooks** (PC-356) — a recipe's queue item is keyed on a version
    Recipes publishes nowhere;
  - **service and API only**, no Report or Block control and no visibility switch;
  - **a block is named by a handle** (PC-359), never by an account id from a request.

  The shape:

  ```text
  Community  community.ContentReports (one per reporter per thing) · community.AccountBlocks (key: the pair)
             community.Profiles + Visibility ('public' for every profile already written)
             community.ModerationItems + ReportCount
             POST/GET /api/v1/me/reports  ·  GET /api/v1/me/blocks  ·  PUT/DELETE …/blocks/{handle}
             PUT /api/v1/me/profile + visibility   ·   the queue's row + reportCount, its detail + reports
             a refusal takes down the reading it was taken about (review · check-in · profile)
             the reviews, the gallery and the profile page filter by the reader's blocks
  Gateway    /api/v1/me/reports · /api/v1/me/blocks (account)
  Analytics  content_reported v1 (subjectKind, category) · cook_blocked v1 (action) · profile_saved + visibility
  Web        the recipe page's reviews and gallery re-read their first page when there is a session
  ```

- Differs from the prompt: **a private profile is a 404, not a page carrying the name** (PC-355) — which is not the
  matrix the owner approved, but is what `.claude/rules/tenancy.md`, `auth.md` and `community.md` say between them,
  and the name survives as an unlinked byline; **a recipe cannot be reported** (PC-356), the gap that matters most
  here and the same one `.claude/rules/recipes.md` records as "no route retires a recipe"; **`ModerationKinds.Report`
  still has no producer** (PC-357), against its own doc comment, because an item of its own would invert what
  `approved` means on one kind of six and make ten reports ten things to judge; **takedown is new behaviour in three
  apply paths** (PC-358), which the scope implies without saying that nothing could be taken down before;
  **"cannot reply to or mention them" has no surface**, there being no replies and no mentions yet (CM-14, CM-07);
  **one web change** (PC-360) where the `CONSTRAINT` names no frontend rule, because without it a block would do
  nothing on the page most people read; and **no `[OperationLimit]`**, as every prompt since RP.0.8 has recorded —
  the allowances are `Community:Reports:MaxReportsADay` (20) and `Community:Blocks:MaxBlocks` (500), counted from
  the account's own rows, and every write here is idempotent by shape.
- Review: `@household-isolation-auditor`, the prompt's own `UTILIZATION` adapted for accounts, ranked twelve
  findings, of which **three were defects**, each now fixed with a test that fails without it:
  - **a private cook could be told from a refused one** (PC-361): the block and report routes resolved only a profile
    a moderator had passed, so a signed-in stranger got 204 for a private cook and 404 for a refused or waiting one —
    the distinction the public read's 404 withholds, and the one this change's own error-code documentation claimed
    never to make. Every handle that names a cook now answers alike, and only a handle nobody has taken is not found;
  - **changes asked of a reported, public reading left it up** (PC-362), and because a decided item is never reopened,
    every later report of it was counted and ignored. `Withdraw` is now true of anything but an approval: "nothing
    becomes public" cannot mean "and what is public stays there";
  - **strangers' words about a deleted cook survived them**: the erasure took the reports an account *sent* and left
    the ones other members had sent **about** it. Cook-kind reports now go with the profile, which PC-350 deletes
    outright; a report about a review or a check-in stays, because the review stays.

  **One finding was wrong** — the reviewer read the moderators' `ListAsync` as the author's own read and concluded a
  reported author sees the report count; `ToAuthorModel` has no such field. Two are real and left with the reason in
  the decision record (a report whose subject has nothing queued is recorded and moves nothing; the two new tables are
  account-owned without `IAccountOwned`, as the queue and the reviews are). And one is **pre-existing and left for the
  owner**: a `profile` queue item keeps its title, which is the deleted cook's name, since RP.3.9.
- Verification: Community **238** (up from 198: 12 block tests, 20 report tests, 8 private-profile tests, one per
  cell of the matrix and one per defect the reviewer found), Platform **227**, BuildingBlocks 217, Recipes 910, Identity 163, Catalog 312, Media 141,
  Search 187 (33 skipped), AI 308 (1 skipped, the pre-existing live check), and the web's **448 app specs** (up from
  445: three for the signed-in re-read) and 624 library specs, page contract clean with no new exemption, Prettier
  clean, and `npm run build` clean for the library, the signed-in bundle and SSR. `dotnet format
  --verify-no-changes` is clean but for the pre-existing complaint in the AI service's data layer, which this change
  does not touch. Community's OpenAPI snapshot was regenerated and read field by field: **three new paths, six new
  schemas, `reportCount` and `reports` on the moderators' reads, `visibility` on the profile write and read, and
  `linked` on a byline — nothing removed and nothing changed**. The events snapshot is untouched, because a report,
  a block and a visibility switch publish nothing. One migration: two `community` tables, two columns and five
  indexes, with `Visibility` backfilled to `public`. **Not run:** the live AppHost, so the loop from a browser
  through the emulator — a report, its queue item, a moderator's refusal, the content leaving the page — has never
  executed end to end; no page was opened in a browser; and no Lighthouse figures were taken for the recipe page
  with the extra signed-in read on it.

---

# Phase 4 — Editorial and ads

## RP.4.1 Editorial CMS workflow — MVP — done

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

- Delivered: the **Editorial** service, the eighth, and the CMS workflow every kind of editorial content moves
  through. `Draft → InReview → Approved → Scheduled → Published → Archived` is **one table**,
  `EditorialTransitions`, read by the route, the Business, the audit row and the desk's buttons alike; a verb it
  does not hold cannot be taken. Scheduled publishing runs in Editorial's **Worker**, and every transition is one
  append-only audit row written in the transaction that makes the change — the sweep's own publications as
  `service:editorial`, because nobody was asking. The decisions are in
  `docs/architecture-decisions/rp-4-1-editorial-workflow.md` (PC-362..PC-367). The owner was shown the states and
  the roles before implementation and chose on two questions:
  - **one row with a `kind`** (PC-362), so each later prompt adds a body and not a second workflow;
  - **`Writer` and `Publisher` as platform roles** (PC-365), seeded by Identity, rather than desk roles of
    Editorial's own.

  The shape:

  ```text
  Editorial  editorial.EditorialItems (kind · state · title · slug · summary · writer · schedule · version)
             GET/POST /api/v1/admin/cms/items  ·  GET/PUT …/{id}  ·  POST …/{id}/transitions
             GET /api/v1/admin/editorial/audit (PlatformAdmin)
             Worker: ScheduledPublishSweep — publishes what is due, a batch at a time
             Editorial.AccountDataErased.v1 → identity   ·   Identity.AccountDeletionRequested.v1 → editorial
  Shared     PlatformRoleNames + Writer, Publisher   ·   AdminAuditActions + nine editorial actions, subject `item`
             Identity: PlatformRoles seeded (migration EditorialRoles) · AccountDeletionParticipants + editorial
  Gateway    /api/v1/admin/cms · /api/v1/admin/editorial (account)
  Web        /app/admin/cms — the desk as a library, a piece and every move in a drawer
  ```

- Differs from the prompt: **the desk is one page, not the two the plan showed** — a piece carries three fields
  until RP.4.4 gives an article its blocks, and an edit that is not part of a page's own form belongs in a drawer
  (`.claude/rules/frontend.md`), so the page a body needs arrives with the body; **no
  `Editorial.ArticlePublished`**, which has no subscriber until RP.4.4 and so no topic entry (PC-18) — a
  publication is Editorial's own business today; **the `TestKitchen` role has no transition**, which is RP.4.2's,
  so a test-kitchen cook opens the desk and reads it and that is all, and Recipes keeps its interim route
  meanwhile (PC-138); **nothing leaves `archived`**, there being no prompt that needs it; and **no
  `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Review: `@architecture-reviewer` and `@design-review`, the prompt's own `UTILIZATION`, ranked twenty findings
  between them, of which **six were defects**, each now fixed with a test or a guard that fails without it:
  - **two members of the desk could both act on one reading** (PC-364): the version was read and compared in
    memory inside a transaction, which under READ COMMITTED holds nothing, so two editors could both commit
    against version 3 and both audit rows claim the same transition — and two hosts' sweeps, or a sweep and a
    publisher unscheduling, could publish one piece twice. `Version` is now a concurrency token, a lost race is
    `editorial.item.stale.conflict`, and the duplicate-slug catch is narrowed so a lost race is never reported as
    a URL problem. The migration was regenerated rather than stacked, being unshipped;
  - **`Writer` + `Editor` on one account could approve its own piece** (PC-365), against what this change's own
    role documentation claims. A move marked `RequiresAnotherPerson` is now refused to the piece's own writer
    whatever roles they hold;
  - **a created piece's audit row named no id**, so the one row saying a piece was created was the one row an
    administrator could not find by asking for that piece's history. The data layer now rewrites the subject with
    the id it alone knows;
  - **an approval's words reached the append-only log** (PC-367), where an erasure clears the actor but never the
    reason. A reason is recorded only for a move that takes one;
  - **the desk discarded unsaved fields** when a drawer was closed by Escape, the scrim or Close, keeping only the
    move's note. Every field now survives, per piece, as `.claude/rules/frontend.md` requires;
  - **the moves were a hand-drawn radio row** redrawing `PcChoiceGroupComponent`, and **the page kept its own copy
    of which moves need words and which need a time** (PC-363) — the second copy of the workflow this change's own
    decision argues against. The server now carries each move's requirements beside its verb, and the desk draws
    the library's choice group.

  Four more were taken as improvements: a failed drawer read was silent, a `retry: reread` refusal was a dead end,
  Cooks orange was used for a kind against the palette, and a reload after a move emptied the list. **Two findings
  were rejected with the reason recorded**: the DataLayer's `Apply` stays where one copy keeps a publisher's
  publication and the sweep's identical (PC-364), and the desk stays readable to all four roles, because an editor
  reviews every writer's work (PC-367). **One was stale** — `Messaging__MaxConcurrentCalls` on the Worker, which
  reads nothing because Editorial registers no consumer — and is removed.
- Verification: Editorial **71**, Platform **235** (up from 227), BuildingBlocks 217, Identity 163, Community 238,
  Recipes 910, Catalog 312, Media 141, Search 187 (33 skipped), AI 308 (1 skipped), and the web's **463 app specs**
  (up from 448) and 624 library specs, page contract clean with no new exemption, Prettier clean, and
  `npm run build` clean for the library, the signed-in bundle and SSR. `dotnet format --verify-no-changes` is clean
  but for the pre-existing complaint in the AI service's data layer, which this change does not touch. Editorial's
  OpenAPI and events snapshots were written and read: four paths, eleven schemas, one event. One migration in
  `editorial` (one table, five indexes, the outbox, inbox, idempotency, audit and funnel tables, and the audit
  log's append-only trigger) and one in `identity` (two seeded roles). **Not run:** the live AppHost — Docker was
  not available on this machine, so `EditorialJourneyTests` compiles but has never executed, and the loop from a
  browser through the real Worker to a published piece is unproven; no page was opened in a browser; and the desk's
  cursor has never run against SQL Server, which is a question about Community's and Search's identical cursors as
  much as this one.

## RP.4.2 Test-kitchen tested recipes — MVP — done

```text
SCOPE: A "Test-kitchen tested" badge with tester notes and the tested date, set through the workflow.
CONSTRAINT: service: Editorial; ED-01; builds on RP.4.1 (AD-01), RP.1.7 (RC-10); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Only the test-kitchen role sets it.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the badge and notes; wait for approval; implement; verify with authorization
tests; report anything that differs from what was asked.
```

- Delivered: the test kitchen's **verdict on a recipe** — the mark, the date and the tester's notes — recorded on the
  editorial desk by the `TestKitchen` role and nobody else, and shown on the recipe's own page. The decisions are in
  `docs/architecture-decisions/rp-4-2-test-kitchen.md` (PC-368..PC-374). The owner was shown the badge and the notes
  before implementation and chose on three questions:
  - **a record of its own, with no workflow** (PC-368) rather than a new kind moving through RP.4.1's table: a
    verdict has no page, no URL and no reader of its own, and putting it through `Draft → … → Published` would have
    made the mark a publisher's rather than the kitchen's;
  - **one synchronous hop to Recipes** (PC-370), so a tester finds the recipe by the address on its page and is
    refused a community or syndicated one to their face, rather than a desk that shows only ids;
  - **the notes public**, on the recipe's page, with the date in the badge's own words (PC-373).

  The shape:

  ```text
  Editorial  editorial.RecipeTests (recipeId PK · title · slug · testedAt? · notes? · tester? · version)
             GET …/recipe-tests · …/{recipeId} · …/recipes/{slug}   (four desk roles)
             PUT …/{recipeId} { version, notes }  ·  DELETE …/{recipeId}?version=   (TestKitchen only)
             Editorial.RecipeTested.v1 { recipeId, revision, testedAt?, notes? } → recipes
             editorial.recipe-test.recorded · editorial.recipe-test.withdrawn
  Recipes    + TesterNotes · TestRevision   ·   consumes the verdict, restages the publication
             GET /internal/v1/recipes/test-kitchen/{recipeId} · …/slugs/{slug}
             retired: PUT /api/v1/admin/recipes/{id}/test-kitchen (PC-138)
  Web        /app/admin/cms/test-kitchen — the verdicts as a library, the recipe and its notes in a drawer
             the recipe page: "Tested · 4 December 2026", and a "From our test kitchen" card
  ```

- Differs from the prompt: **the test kitchen has no transition**, which is how RP.4.1 described what this prompt
  would add (PC-368) — "set through the workflow" is now "recorded on the desk, by the role the workflow kept
  apart", and `EditorialTransitions` is untouched; **the date is the server's** and a tester cannot say when the
  kitchen cooked it (PC-371); **a renamed recipe shows its old title on this desk** until the kitchen touches the
  verdict again, because the title is a copy for the list and not an answer about the recipe (PC-370); and **no
  `[OperationLimit]`**, as every prompt since RP.0.8 has recorded.
- Review: `@test-gap-analyzer`, the prompt's own `UTILIZATION`, ranked ten gaps, of which **four were defects**, each
  now fixed with a test that fails without it:
  - **the development seeder's mark swallowed the kitchen's first real verdict** (PC-372): the seeder marked a sample
    tested at revision 1, which is also Editorial's first, so the first verdict about a seeded recipe was refused as
    "no newer than the one in effect" — the desk answering 200 with new notes while the page went on showing the
    seeder's. A mark this service sets itself is now revision **0**, which every verdict supersedes, and a *message*
    below 1 is still a poison message;
  - **what changed was decided from a read taken outside the write's transaction** (PC-372): a withdrawal and a
    re-test delivered at once could leave the recipe's page saying tested and Search's badge off, with no audit row
    for the re-test — the same class of defect PC-364 fixed for the workflow. The repository now answers what it did
    from the row it loaded, and the data layer records and restages only on that;
  - **a mark with no verdict behind it was invisible to the desk** (PC-370): a recipe RP.1.7's route or the seeder had
    marked read as untested, so a tester was shown the opposite of what every reader saw, and withdrawing answered
    404. The subject read now carries `markedAt` and the drawer says so;
  - **a malformed answer from Recipes was a 500**, and Editorial's duplicate-key catch answered "somebody else changed
    this verdict" to any failed update, including a truncation. The first is now the same `.unavailable` a timeout is;
    the second is narrowed to the insert.

  Five more are real and **left with the reason**: nothing scans a tester's prose for a safety claim, which is a
  policy decision and no human prose on this platform is scanned (recorded as an open question); the cursor's
  `Guid.CompareTo` tie-break has never run against SQL Server, which is a question about RP.4.1's, Community's and
  Search's identical cursors as much as this one; Editorial's two concurrency branches are unreachable on SQLite; the
  data export is pending for every table (PC-53); and the internal client's own 404-to-null mapping is replaced by a
  stand-in in Editorial's tests, as the assist client's is. **One was wrong**: the reviewer read
  `A_duplicate_delivery_changes_nothing` as proving only inbox dedupe — it does, and a second test now proves the
  handler's own idempotence under a different message id, which is the gap it should have named.
- Verification: Editorial **113** (up from 71: 33 for the verdicts and 9 over HTTP), Recipes **923** (up from 910),
  Platform 235, BuildingBlocks 217, Identity 163, Catalog 312, Community 238, Media 141, Search 187 (33 skipped),
  AI 308 (1 skipped, the pre-existing live check), and the web's **480 app specs** (up from 463: 16 for the test
  kitchen's page and one for the recipe page's notes card) and 624 library specs, page contract clean with no new
  exemption, Prettier clean, and `npm run build` clean for the library, the signed-in bundle and SSR. `dotnet format
  --verify-no-changes` is clean but for the pre-existing complaint in the AI service's data layer, which this change
  does not touch. Both OpenAPI snapshots were regenerated and read: **Editorial gains three paths and four schemas and
  one event, and Recipes gains two internal paths and `notes` on its test-kitchen model and loses the interim
  `PUT …/test-kitchen` with its `TestKitchenViewModel`** — the one removal this change makes, and the diff a reviewer
  reads for it. Two migrations: one `editorial` table with two indexes, and two `recipes` columns with no backfill, so
  a mark RP.1.7 left keeps revision 0 and any verdict supersedes it. **Not run:** the live AppHost — Docker was not
  available on this machine, so the new `EditorialJourneyTests` journey (a recipe published, found by its address
  across two services, a verdict recorded, the badge and notes on the public page, then withdrawn) compiles and has
  never executed, and neither has the loop through the real broker; no page was opened in a browser; no Lighthouse
  figures were taken for the recipe page with the notes card on it; and the desk's cursor has still never run against
  SQL Server.

## RP.4.3 Bylines and contributor profiles — MVP — done

```text
SCOPE: Editorial bylines and contributor profiles; PantryPress creators can be bylined.
CONSTRAINT: service: Editorial; ED-09; builds on RP.4.1 (AD-01), RP.3.9 (CM-08); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: A byline links to a profile only when it is public.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the byline rules; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: the editorial desk's **bylines**, and the **contributor pages** they link to. The decisions are in
  `docs/architecture-decisions/rp-4-3-bylines-contributors.md` (PC-375..PC-381). The owner was shown the byline rules
  before implementation and chose on four questions:
  - **a fifth kind on the one workflow** (PC-375) rather than a record of its own: a contributor's page *is* a page
    the desk publishes at a URL, which is the opposite of RP.4.2's verdict (PC-368), so "is this name public?" is
    `published` and nothing else — and because `approve` is refused to a piece's own writer, nobody publishes their
    own bio;
  - **the page names the session's account or none, and a deletion clears it and keeps the page** (PC-379), unlike a
    cook's profile, which goes with them (PC-350): the desk wrote, passed and published this page and answers for it.
    The cost is in the account-data list in those words — a departed writer's name stays on their masthead page until
    the desk archives it;
  - **no picture** (PC-378's "and no picture"): `pc-avatar` draws initials on the page and on every byline, and a face
    would be a new Media purpose, Editorial's first `MediaReady` projection, a new subscription and a tombstone —
    RP.3.9-sized work about Media rather than about bylines;
  - **an editorial recipe's byline is left as the source's label** (PC-181): doing it would mean a contributor
    reference in the `recipes` schema, Search re-indexing every card's byline and Search joining the account-deletion
    workflow — three services for a prompt whose `CONSTRAINT` names one.
- The rest: `editorial.Contributors` and `editorial.ItemBylines`; `EditorialKinds.Contributor` and
  `ContributorOrigins` (`staff`, `pantrypress`, `guest`) as published vocabulary; `/api/v1/admin/cms/contributors` for
  the pages and `byline` on the desk's own save, with **every move still taken on `…/items/{id}/transitions`** because
  there is one state machine and one route along it (PC-380); `GET /api/v1/contributors/{slug}`, **Editorial's first
  anonymous read of any kind**, which answers a published page and the same 404 for everything else (PC-381);
  `ssr.WithReference(editorial.Api)` and the gateway's `/api/v1/contributors` on the public-read limit; a byline that
  is **not** the piece's writer and carries `linked`, true only of a published page (PC-377, PC-378);
  `/contributors/:slug` server-rendered with `ProfilePage`/`Person` and their own site as `sameAs`; and
  `/app/admin/cms/contributors` with the byline picked in the desk's own drawer.
- `@test-gap-analyzer` found **two defects**, both fixed with a test apiece: a save from the contributors' drawer
  took a colleague's byline claim off their page silently (whose byline a page is, is now that account's own to set
  and to let go, refused on the server and not offered by the form), and a save about the standfirst sent the byline
  it happened to hold, so one malformed read would have un-credited everybody (the byline now travels only when it
  has been changed). It also found the picker reading one page of contributors, now the server's own ceiling.
- Verified: Editorial **165 tests** (up from 129), the platform's **238**, and the web's **508 app specs** (up from
  480: the contributors' page, the public page, the byline, the decoders, and one for the clean form of a
  contributor's address, which `cleanPublicPath` now lower-cases as it does a recipe's slug — without it a
  capitalised link to a byline's page 404s where a capitalised link to a recipe redirects) and 624 library specs, page contract
  clean with no new exemption, Prettier clean, and `npm run build` clean for the library, the signed-in bundle and
  SSR. The OpenAPI snapshot was regenerated and read: **three paths and six schemas added, and `byline` on
  `EditorialItemServiceModel` and `SaveEditorialItemViewModel`** — every change additive, nothing removed. One
  migration: two `editorial` tables with two indexes and no backfill, so every piece the desk already holds carries an
  empty byline. **Not run:** the live AppHost — Docker was not available on this machine, so the new
  `EditorialJourneyTests` journey (two contributors written, one published through the workflow, a byline saved with
  one linked name and one not, then archived) compiles and has never executed; no page was opened in a browser; and no
  Lighthouse figures were taken for the contributor page.

## RP.4.4 Articles with embedded recipe cards — MVP — done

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

- Delivered: an article's **body** — the blocks the desk builds one out of — and the public page that reads it. The
  decisions are in `docs/architecture-decisions/rp-4-4-articles-recipe-cards.md` (PC-382..PC-388). The owner was
  shown the block set and the page before implementation and chose on four questions:
  - **five kinds** (PC-382) — `heading`, `paragraph`, `list`, `recipe`, `note` — in one table and one template,
    because three would mean writers putting dashes and "Tip:" into paragraphs and a later prompt migrating the prose
    back out of them;
  - **Search answers every card, in one read** (PC-384): a `recipe` block holds the recipe's **id and nothing else**,
    so there is no column in the `editorial` schema a stale copy could live in, and the title, the rating and the
    picture are read when the page renders — the same card the home feed, the search page and every hub draw. A
    recipe that has left the public is not in the answer, so the page draws no card for it;
  - **no picture of its own** (PC-387): an article's pictures are its recipe cards', and a lead picture is the Media
    work RP.4.3 deferred — the cost to the `Article` rich result is stated rather than discovered;
  - **the articles' sitemap now** (PC-386), answered by Editorial and written by the SSR host, because the prompt
    names RP.1.12 and recipes already have one.
- The rest: `editorial.ArticleBlocks` with the body replaced whole and an omitted `blocks` leaving it alone
  (PC-383); the article's own page on the desk writing its head **and** body, with its byline and every move left to
  the desk, one place for each job (PC-385); `GET /api/v1/search/recipes/cards?ids=`, Search's thin read over its own
  copy; `/articles/:slug` server-rendered with `Article` JSON-LD whose authors are RP.4.3's byline, each linked only
  where that contributor's page is published; `/sitemaps/articles.xml` named in the index only when there is
  something in it (PC-386); and **no `Editorial.ArticlePublished`** — the page and the sitemap are both read from
  Editorial, so it still has no subscriber (PC-388).
- `@design-review` found **two blockers**, both fixed with a test apiece: the desk's drawer still drew an article's
  head — PC-385's edit never landed and the record claimed otherwise — and a refused save threw away every block the
  writer had typed. Eleven more findings are fixed, among them the public page silently dropping every card when
  Search did not answer, each recipe block sitting in its own grid so a roundup read as half-width cards, an
  editorial aside drawn as a system `pc-notice`, `minus`/`plus` standing in for up and down (the library gained
  `chevron-up`/`chevron-down`), focus lost after a move, and the picker reading a failed search as "nothing found".
- Verified: Editorial **195 tests** (up from 165), Search's cards read, the platform's **246**, and the web's **536
  app specs** (up from 508) and 624 library specs, page contract clean with no new exemption, Prettier clean, and
  `npm run build` clean for the library, the signed-in bundle and SSR. Both OpenAPI snapshots were regenerated and
  read: **Editorial gains three paths and six schemas, Search one path and one schema** — every change additive,
  nothing removed. One migration: one `editorial` table with one index and no backfill, so every piece the desk
  already holds has an empty body. **Not run:** the live AppHost — Docker was not available on this machine, so the
  new `EditorialJourneyTests` journey (a recipe published, its card in Search's copy, an article built around it,
  published, and read with its card and its sitemap entry) compiles and has never executed; no page was opened in a
  browser; and no Lighthouse figures were taken for the article page.

## RP.4.5 Taxonomy and hub manager — MVP — done

```text
SCOPE: Admin screens for taxonomy terms (create, rename, merge, retire) and hub landing copy.
CONSTRAINT: service: Catalog; AD-04; builds on RP.1.6 (RC-06), RP.1.18 (BR-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: A merge rewrites references and redirects the old hub URL. A term in use is retired, never deleted.
UTILIZATION: api-contract-checker after implementation.
BEHAVIOR: Inspect what exists; show the operations; wait for approval; implement; verify with merge and redirect
tests; report anything that differs from what was asked.
```

- Delivered: the taxonomy's **editors** — create, rename, retire, reinstate and merge a term, and write its hub's landing
  copy. The decisions are in `docs/architecture-decisions/rp-4-5-taxonomy-manager.md` (PC-389..PC-393). The owner was
  shown the operations before implementation and chose on two questions:
  - **hub copy is Catalog's, on the term** (PC-389), not Editorial's workflow: this replaces where PC-213 put it, and the
    61 written hubs moved out of Search's code into the starter load, so an editor can change them;
  - **the operations as shown** (PC-391), a merge open to any `Editor`: a rename never changes the address, a merge is
    permanent and within one kind of term, and there is no delete at all.
- The rest: `/api/v1/admin/catalog/taxonomy`; `mergedIntoId` and `landing` as optional fields on
  `Catalog.TaxonomyTermChanged.v1` rather than the event of its own PC-133 expected; Recipes' `TaxonomyMergeSweep`, which
  moves every recipe that names a merged term — drafts and unanswered tag proposals included — and publishes the public
  ones again, with no queue because the recipes still naming it are the work (PC-392); Search's `redirectedFromKey`,
  which the hub page turns into a **301**, and an old `?cuisine=` filter read as the survivor (PC-393); and
  `/app/admin/catalog/taxonomy`.
- Differs from the prompt: **it names one service and touches three** — Catalog owns the change, and the references and
  the old address are Recipes' and Search's; and **a term not in use is not deleted either**, because Catalog cannot know.
- Review: `@api-contract-checker` found nothing breaking. Three findings are fixed: an address that was a 404 between two
  merges' events, a merged term naming no survivor being kept, and two wrong 409 shapes. Looking at the page in a browser
  found three layout defects no spec had.
- Verified: Catalog **346** tests, Recipes **934**, Search **202** (33 skipped), Platform 246, BuildingBlocks 217, and the
  web's **554** app specs and 624 library specs, the page contract with no new exemption and the build clean. Every
  contract change is additive: five paths and thirteen schemas in Catalog, one field in Search. Three migrations, one
  table. The merge path was also run through the three services' own code on a real SQL Server 2025, and the redirect
  through the built SSR host. **Not run:** the live AppHost — too little memory was free beside a developer's running
  one — so `TaxonomyJourneyTests` compiles and has never executed, and the loop through the real broker is unproven.

## RP.4.6 Affiliate links — MVP — done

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

- Delivered: the **Commerce service**, and its first capability. The decisions are in
  `docs/architecture-decisions/rp-4-6-affiliate-links.md` (PC-394..PC-400). The owner was shown the placements and the
  disclosure before implementation and chose on four questions: **one "Where to buy" card** on a recipe, after it and
  before the reviews (PC-394); **a `product` block** the writer places in an article (PC-395); **the plain sentence, with
  "Affiliate link, <shop>" on every link** (PC-396); and **the `Editor`** as who keeps them (PC-397).
- The rest: a link is for one of Catalog's equipment terms or ingredients, from Commerce's own copy, and follows a merge
  (PC-398); the address goes out exactly as written, straight to the shop, which is told the site and never the page
  (PC-399); `pc-affiliate-links` is the only template that draws one, held by a new page-contract rule; and
  `/app/admin/commerce/affiliate-links`.
- Differs from the prompt: **it names one service and touches three** — an article's block is Editorial's, and Identity
  waits for Commerce's answer to an account's deletion. **Clicks are not counted**, and Commerce has no Worker, no
  membership projection and no provider, because nothing here needs one (PC-400).
- Review: `@test-gap-analyzer` found that a recipe naming a retired ingredient was still sold it, and four gaps in the
  tests; all are fixed. `@service-boundary-auditor` found nothing that had to change.
- Verified: Commerce **57** tests, Editorial **197**, Identity 163, Platform 253, BuildingBlocks 217, and the web's **587**
  app specs and 624 library specs. Also run on a real SQL Server 2025, through the built SSR host, and in a browser in both
  themes. **Not run:** the live AppHost, for want of memory beside a developer's running one, so `AffiliateJourneyTests`
  compiles and has never executed.
- Found and left alone: Editorial's Api calls Recipes without `AddServiceIdentity`, so the test kitchen's lookup should
  fail in the real host; and the editorial desk's links begin with `/app/`, which doubles to `/app/app/…`.

## RP.4.7 Display ads — MVP — done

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

- Delivered: the slots, off until a network is chosen. The decisions are in
  `docs/architecture-decisions/rp-4-7-display-ads.md` (PC-401..PC-406). The owner was shown the placements and the budget
  before implementation and chose on three questions: **two slots on a recipe**, both after it (PC-401); **articles too, and
  no other page** (PC-402); and **no identifiers, ever**, which settles the question RP.0.8 left and adds no consent
  (PC-403).
- The rest: `GET /api/v1/ads/slots` from Commerce; `pc-ad-slot`, a sandboxed frame on a domain of its own that is told its
  slot and its size, so `script-src` names nobody new (PC-404); space held by the stylesheet, and an ad fetched when nearly
  in view, one at a time (PC-405); `Ads:FrameUrl`, read by one parser for Commerce and the gateway (PC-406); and an
  `ad-slot` rule in the page contract.
- Differs from the prompt: **no ad network is integrated**, because none is chosen, so the Core Web Vitals were measured
  with a stand-in made to behave badly. A network that needs cookies, or to run in our page, cannot be used.
- Review: `@design-review` found an ad cut off on a 320px phone, ways round the contract rule, and a page that could wait
  three seconds for its slots; all are fixed.
- Verified: Commerce **72** tests, Platform **272**, Identity 163, and the web's **603** app specs and 624 library specs.
  **Core Web Vitals before and after:** Lighthouse mobile 85 and 84, LCP 3.4 s and 3.5 s, CLS 0.060 and 0.028; on a slowed
  phone with both ads loaded, the same LCP, CLS and worst interaction (48 ms) as without. **LCP misses 2.5 s in Lighthouse
  with ads or without**, which this prompt found and did not cause. **Not run:** the live AppHost.
- Before ads are turned on: write the ad page, on a domain that is not `pantrycooks.com`'s, and say on the privacy page that
  a network sees the reader's network address.

---

# Phase 5 — Lists, planning and the MVP gate

## RP.5.1 Households — MVP (moved from v1) — done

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

- Delivered: the **Household service**, and the scope everything a household owns will be filtered to. The decisions are in
  `docs/architecture-decisions/rp-5-1-households.md` (PC-407..PC-413). The owner was shown the tenancy rule and the invite
  flow before implementation and chose on four questions: an invitation is good for **one person, once** (PC-409); an
  owner **hands over before leaving** (PC-411); a **personal household is never shared** (PC-407); and people are known by
  **a name they choose** in each household (PC-410).
- The rest: a household is entered once per request, from its slug and the caller's own membership (PC-408); Identity
  publishes its first event about a new account, and the first read makes a personal household for everybody who had none
  (PC-413); Household sends its own invitations, so the SMTP code moved from Identity into a shared building block (PC-412);
  and `/app/households`, a page for each, and `/app/households/join`.
- Differs from the prompt: **it names one service and touches two**. A household can also be renamed, a member can change
  their own name in it, and the owner can hand it over, none of which it asked for and each of which it needs. A
  deleted owner's household passes to its longest-standing member, because there is nobody left to ask.
- Review: `@household-isolation-auditor` and `@service-boundary-auditor` found no leak and no blocker. An owner handing over to
  themselves, a double accept and a burst past the daily allowance are fixed. A real SQL Server found what neither
  reviewer nor SQLite did: an account erased while it was joining kept its place, with Azure SQL's default isolation.
- Verified: Household **70** tests, Identity **165**, Platform **279**, BuildingBlocks 217, and the web's **629** app specs and
  624 library specs. Also run on a real SQL Server 2025, races included, and in a browser with two people, from an emailed
  invitation to leaving. **Not run:** the live AppHost, for want of memory beside a developer's running one, so
  `HouseholdJourneyTests` compiles and has never executed.

## RP.5.2 Add a recipe to a list — MVP — done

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

- Delivered: a household's shopping list, and a recipe's chosen lines onto it from the recipe page. The decisions are in
  `docs/architecture-decisions/rp-5-2-add-recipe-to-list.md` (PC-414..PC-420). The owner was shown the flow before
  implementation and chose on four questions: the list gets **the amounts on screen** (PC-414); the household is
  **chosen in the drawer**, starting on the last one used (PC-416); a list page that **reads, ticks off and takes off**
  (PC-419); and only **optional lines** start unticked (PC-417).
- The rest: Recipes answers a recipe's lines as the page showed them on a new internal route, Household's one hop, so the
  browser never sends a line (PC-414); a line keeps a name and an amount, or its whole words, so no amount is lost
  (PC-415); one list to a household, made when first asked for, and an add that is idempotent (PC-418).
- Differs from the prompt: **it names one service and touches two**, because the amounts on screen are Recipes' to work
  out. It also fixes `pc-check-row`, which squeezed a line Recipes left unscaled to one letter a line on the recipe page
  (PC-420), found while checking this in a browser.
- Review: `@test-gap-analyzer`. Taken: the drawer could add to the household being left mid-switch, and the list page
  kept the first household's lines when the route changed (both fixed); HTTP and gateway tests, the 500-line edge, the
  refused count's message, a line already taken off, the gateway boundary, and the key's fallback. Declined, with reasons
  in the record: SQL Server concurrency, a reused key, imported recipes, the preparation words, a binding spec, and E2E.
- Verified: Household **92** tests, Recipes **939**, Platform **279**, and the web's **648** app specs and **625** library
  specs. Also checked in a browser, through the built SSR recipe page and the real Household API on SQL Server, at three
  widths in both themes. **Not run:** the live AppHost, as before.

## RP.5.3 Merge duplicates across recipes — MVP — done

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

- Delivered: the same ingredient from several recipes is one line on a household's list, its amounts added up across
  units, and lines that cannot be added up stand under one name. The decisions are in
  `docs/architecture-decisions/rp-5-3-merge-duplicates.md` (PC-421..PC-429). The owner was shown the merge rules before
  implementation and chose on four questions: the arithmetic and rounding table become **a building block** both
  services use (PC-421); a list is **merged on every read** (PC-422); a mixed total is said in **the system that came
  first** (PC-424); and it is rounded by **the kitchen table**, with each recipe's own amount beside it (PC-425).
- The rest: volumes with volumes and weights with weights, a plain count with another in the same word, and anything else
  alone (PC-423); ticked lines never added to unticked, and one press ticks or takes off a whole entry (PC-426); Recipes
  says when an amount is a plain count (PC-427); "things to buy" counts what the list shows (PC-428).
- Differs from the prompt: **it names one service and touches three projects outside it** — a new building block, Recipes
  (the arithmetic moved out of it, and two fields on its shopping read) and the shared check row. It also fixes two
  things RP.5.2 shipped: a can's size in the author's words was dropped from the list's amount (PC-427), and a tick or a
  removal took the keyboard's focus off the list (PC-429). `toBuy` changed meaning in place, before any release (PC-428).
- Review: `@test-gap-analyzer`. Taken: a size after the unit was still lost, as written and scaled (fixed and tested);
  the removal notice now says every recipe's lines went; the summary's count over HTTP; lines from before RP.5.3.
  Declined, with reasons in the record: describing words like "large", `toBuy`'s meaning, a tick and what was added since,
  and a fixture that already exists.
- Verified: **20 merge fixtures**; Household **121** tests, Recipes **887** (the rounding table's 54 cases moved out),
  BuildingBlocks **271**, Platform **279**, and the web's **649** app specs and **626** library specs. Also checked in a
  browser against the real Household API on SQL Server, at three widths in both themes, by keyboard. **Not run:** the
  live AppHost, as before.

## RP.5.4 Group by aisle — MVP — done

```text
SCOPE: Group lines by aisle, with an aisle order the user can change per store.
CONSTRAINT: service: Household; SL-04; builds on RP.5.2 (SL-01), RP.0.9 (AD-03); .claude/rules/frontend.md,
design-system.md; new-component and pantrycooks-design-system skills.
RESTRICTION: Unknown ingredients go to "Other", never hidden.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the aisle model; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: a household's shopping list in aisles, walked in the order of the store it is being shopped at, with
  anything the catalogue cannot place under "Other". The decisions are in
  `docs/architecture-decisions/rp-5-4-group-by-aisle.md` (PC-430..PC-436). The owner was shown the aisle model before
  implementation and chose on four questions: Household keeps **its own copy** of Catalog's ingredients and aisles
  (PC-430); the household's **own stores**, each with an order, the list remembering which (PC-433); **up and down
  buttons** in a drawer (PC-434); and a ticked line **stays in its aisle** (PC-435).
- The rest: Catalog carries an ingredient's aisle on its event and internal read, and answers its aisles (PC-431); "Other"
  is in every order and takes whatever cannot be placed (PC-432); until Catalog's aisles are read an order is not
  refused as the cook's mistake (PC-436).
- Differs from the prompt: **it names one service and touches two** — Catalog says where an ingredient is shopped for,
  which only it knows — and it adds a subscription (`catalog-events/household`) and an internal call edge
  (`household → catalog`), both in the AppHost.
- Review: `@test-gap-analyzer`. Taken: Catalog's aisles are now read again every hour; an order before they are read is a
  503, not a refusal; choosing a store takes the household's row; a rename keeps the order; a bad row in the startup
  read. Declined, with reasons in the record: dead-lettering a startup read's row, live updates, and the reread showing
  the other person's order.
- Verified: Household **139** tests, Catalog **349**, Platform **279**, Recipes **887**, Search **202**, Commerce **72**,
  and the web's **658** app specs and **626** library specs. Also checked in a browser against the real Household API on
  SQL Server, at three widths in both themes, by keyboard. **Not run:** the live AppHost, as before.

## RP.5.5 Multiple named lists — MVP — done

```text
SCOPE: Several named lists per household (weekly shop, Costco, party).
CONSTRAINT: service: Household; SL-05; builds on RP.5.2 (SL-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Deleting a list asks first.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the list switcher; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: several named lists to a household, chosen, made, renamed and deleted from the list page, and chosen in the
  recipe page's drawer. The decisions are in `docs/architecture-decisions/rp-5-5-named-lists.md` (PC-437..PC-443). The
  owner was shown the switcher before implementation and chose on four questions: a **"List" menu on the list page**,
  each list at its own address (PC-438); the recipe drawer **chooses a list**, across households (PC-441); a household's
  **last list stays** (PC-439); and a delete **asks in a drawer that says what goes** (PC-440).
- The rest: up to 20 lists, one name each ignoring case, the first made under the household's row now that the one-list
  index is gone (PC-437); anybody in the household manages them (PC-442).
- Differs from the prompt: it fixes RP.5.4's store menu, which, like the new "List" menu, was not on an empty list's page,
  so a new list could not be left from its own page (PC-443), found in a browser.
- Review: `@test-gap-analyzer`. Taken: a press's key is renewed when the list or the ticks change; the delete drawer counts
  afresh; a deleted remembered list starts on its own household's first; a household whose lists could not be read is
  said; a make whose answer was lost opens the list it made. Declined, with reasons in the record: owner-only deletes, the
  first list made by the recipe page, a guard test on the row lock, and the counting read.
- Verified: Household **145** tests, and the web's **673** app specs and **626** library specs. Also checked in a browser
  against the real Household API on SQL Server, the recipe page server-rendered, at three widths in both themes. **Not
  run:** the live AppHost, as before.

## RP.5.6 Free-text and non-food items — MVP — done

```text
SCOPE: Add free-text and non-food items (paper towels, dish soap) to a list.
CONSTRAINT: service: Household; SL-07; builds on RP.5.2 (SL-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: Free text is matched to an ingredient only when the user accepts the match.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the add field; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: "Add to the list" on the list page, which puts anything typed on the list as written, and an ingredient only
  when the cook presses one of Catalog's offers for those words. The decisions are in
  `docs/architecture-decisions/rp-5-6-typed-items.md` (PC-444..PC-449). The owner was shown the add field before
  implementation and chose on three questions: offers are **buttons under the field**, and Add and Enter add the words
  alone (PC-445); a typed amount **stays in the words** (PC-444); an unmatched line goes to **"Other"** (PC-446).
- The rest: Household's copy of Catalog keeps each ingredient's name, which a chosen ingredient is checked against and
  listed under (PC-447); a matched line sits beside what recipes asked for and in no total (PC-448); the offers are
  Catalog's own public suggestions, so Household gains no call to Catalog in a request (PC-449).
- Differs from the prompt: no new library part. The field is a feature composition of `pc-field`, a native input and
  `pcButton`s. `pressKey` moved to `core/household/` for both pages that use it.
- Review: `@test-gap-analyzer`. Taken: an offer made for words since changed could be pressed, and send an ingredient
  for words the cook never matched — the prompt's one rule; offers now belong to the exact words they were made for.
  Also the repeated-press guard compares the words as kept, and Enter with offers showing has a spec. Declined, with
  reasons in the record: a retry test for the backfill, a Catalog rename, two adds racing at the 500th line, and the
  press key's fallback.
- Verified: Household **158** tests, and the web's **682** app specs and **626** library specs. Also checked in a browser
  against the real Household API on SQL Server, at three widths in both themes. **Not run:** the live AppHost, as before.

## RP.5.7 Shared lists in real time — MVP — done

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

- Delivered: one hub, `/hubs/household/{householdSlug}`, which every member's open page connects to over the gateway,
  and a shopping list that reads itself again when anybody in the household changes anything. The decisions are in
  `docs/architecture-decisions/rp-5-7-live-lists.md` (PC-450..PC-455). The owner was shown the transport, the conflict
  rules and the latency test before implementation and chose on three questions: **SignalR over a WebSocket with Redis
  as the backplane** (PC-450), **a notice that carries no content**, the page re-reading through its ordinary
  authorised reads (PC-451), and **who added a line on the line itself**, by the name they chose in that household, as
  well as in the live sentence (PC-453).
- The rest: the hub enters its household exactly as a route does and names its group from the household it entered,
  never from the slug a client sent, so another household cannot be reached (PC-450); the notice is the facade's, after
  the write, so a refusal and a replay announce nothing and a broker that is down costs liveness and never a write
  (PC-452); the conflict rules are the server's — a tick is first-wins in one arithmetic `UPDATE`, a removal beats a
  tick, and every page draws one server answer (PC-454).
- Differs from the prompt: three things, each recorded. **No offline write queue** (PC-455): reconnecting re-reads,
  which is the merge, but holding writes while the network is gone is neither in this prompt's scope nor in its
  restriction and is its own prompt — `.claude/rules/pantry.md` and `frontend.md` now say so. **No negotiation**, so
  there is no fallback transport: a browser that will not hold a WebSocket open gets no live updates and sees changes
  on its next read, which is a loss of liveness and nothing else. And a connection is authorised at its handshake only,
  so it is closed after ten minutes and the page connects again — what an ex-member's socket can learn until then is
  that something happened, and nothing more, because the notice carries no content.
- Also: `BrowserSession.UsesSession` now covers `/hubs`, or the upgrade would reach the service with no token at all,
  and a new gateway test fails any route that asks for a user token on a path the session is not read on. The live
  tests run on a file-backed SQLite in WAL (`HouseholdApiFactory.OnDisk()`), because a live page holds a request open
  and the in-memory database is one connection — which is also what lets the two-members-at-once tick test send both
  presses at the same time.
- Review: `@architecture-reviewer` and `@test-gap-analyzer`, which found real defects and not only gaps. Taken, each
  with a test that fails without the fix: an **ex-member's open socket went on naming the people still there** for up
  to ten minutes, which made PC-451's claim false — membership is now re-checked every 30 s and the connection closed
  (PC-456, a new decision); a page **dropped earlier notices** when two arrived in one moment, leaving the open list
  stale with nothing to correct it; **nothing re-read on reconnect**, so every routine ten-minute close lost whatever
  was announced in the gap; **no sequence guard** on the page's reads, so a slow answer could overwrite a newer one,
  which PC-454 had claimed; the **own-echo window was started by plain reads too**, so another member's change a moment
  after a page load went unattributed; a **throwing or stalled announcer could cost a write** (now caught at the facade
  and bounded at the transport); and a **hub upgrade had no origin check**, the `GET` having no antiforgery token
  (PC-457, a new decision). The facade's call to a gateway is recorded as a reviewed exception in
  `.claude/rules/backend.md` with its reason. Also checked against first-party documentation: YARP proxies WebSockets
  with no middleware of the gateway's own, and its 100 s activity timeout is longer than SignalR's 15 s ping.
- Verified: Household **173** tests and the platform's **288**, and the web's **699** app specs and **626** library
  specs, with the OpenAPI snapshot regenerated (two optional `addedBy` fields, additive). The measured latency is
  **7–81 ms** against the 2 s budget, printed by the test. **Not run:** the live AppHost, as before — so the Redis
  backplane itself is exercised only by its configuration, not by two running instances, and the gateway's WebSocket
  hop is tested by its route and its token rather than by a socket end to end.

## RP.5.8 Weekly meal plan calendar — MVP — done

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

- Delivered: one week of a household's plan at `/api/v1/households/{slug}/meal-plans/{weekStart}` — seven days, four
  meals each — with a recipe planned into a meal, moved and taken out; the plan page at
  `/app/households/{slug}/meal-plan`, a library of day cards on the amber tone; and the recipe page's **"This week's
  dinners"** card, which replaces the `pc-kitchen-panel` placeholder RP.1.10 left and plans the recipe into a day at the
  count and in the units the page is showing. The decisions are in
  `docs/architecture-decisions/rp-5-8-meal-plan.md` (PC-458..PC-464). The owner was shown the plan model and the UI
  before implementation and chose on four questions: a planned meal keeps **the title and slug Recipes answered**,
  rather than the recipe's id alone with its card read from Search (PC-458); **the page names the week**, a Monday the
  server refuses anything else in place of, rather than giving the household a time zone now (PC-459); a planned recipe
  **moves by a control**, not by dragging (PC-460); and a change to the plan **reaches the household's open pages**, as
  a change to a list does (PC-461).
- The rest: a row is one recipe in one cell and `(household, date, meal, recipe)` is unique, so planning one dinner
  twice plans one, with no idempotency key at all (PC-462); every word of a day and a week comes down written, because
  a browser formatting `2026-12-28` reads it as midnight UTC and west of Greenwich draws the day before (PC-463); and
  planning happens **from a recipe's own page**, which is how MP-01's "from anywhere" is read here, while the plan page
  shows, moves and takes out (PC-464). Household makes RP.5.2's one hop for it, so a recipe that is not public is
  refused at the door with the words a shopping list uses.
- Differs from the prompt: **no dragging** (PC-460), which is the prompt's own word for how a recipe reaches a slot. A
  "Move" control and a drawer do it instead, by one path for a pointer and a keyboard; it is what this codebase already
  does for an article's blocks and a store's aisles, and WCAG 2.2's dragging rule requires the single-pointer
  alternative in any case. Dragging is its own prompt, over a model that already has everywhere to put a meal. And
  **the plan page carries no recipe picker**: its head links to search, because a second search surface in the
  signed-in half belongs to MP-04's generated plans.
- Also: **today is still UTC's** on the server, in the two places it is read — how far ahead a week may be planned, and
  whether the week's label says its year. A household's time zone is the calendar export's to add (MP-12, RP.8.12),
  where a reminder fires at an hour; `.claude/rules/pantry.md` now says so. `MealPlanSlots` joins Household's
  account-data list as `Anonymize`: the plan stays for the people still in the household and loses who planned each
  meal.
- Review: `@design-review`, which found no blocker and nine things worth fixing. Taken, each with a spec where one
  could hold it: today's card **no longer takes `featured`** (a list never features its items), the days head their
  cards at **level 3**, the **week navigation stays mounted** — it was unmounted under the finger that pressed it, and
  a week that would not load left no way out — **focus follows a moved meal** to where it landed, a **re-read that
  failed is said** rather than leaving a removed recipe on screen beside "it is off Monday's dinner", a row with a
  change on its way is **refused and not only marked**, the plan drawer **does not close mid-write**, and a household
  whose week could not be read is **not switched to**, with nothing plannable until the cook chooses again. Four
  findings were not taken, each recorded with its reason in the decision record — the day card's shell, an empty
  week's empty state, the signed-out card while the session is unknown (which is `pc-kitchen-panel`'s own documented
  behaviour, shared by every panel beside it), and a discard check on two selects.
- Verified: Household's **195** tests (22 new) and the platform's **288**; the web's **720** app specs (21 new) and
  **626** library specs, the page contract, `npm run format:check` and `npm run build` (library, app and SSR); the
  OpenAPI snapshot regenerated, three paths and five schemas added and nothing existing changed. **Not run:** the live
  AppHost, as for RP.5.7, so the plan's live notice is exercised by its facade and its recorded transport rather than
  by two running instances.

## RP.5.9 Eating-out and skip markers — MVP — done

```text
SCOPE: Mark a slot as eating out or skipped.
CONSTRAINT: service: Household; MP-13; builds on RP.5.8 (MP-01); .claude/rules/frontend.md, design-system.md;
new-component and pantrycooks-design-system skills.
RESTRICTION: A marked slot adds nothing to a list.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the markers; wait for approval; implement; verify with specs; report
anything that differs from what was asked.
```

- Delivered: a meal of a day marked as one the household is not cooking — **eating out** or **skipped** — at
  `PUT /api/v1/households/{slug}/meal-plans/{weekStart}/markers`, cleared by sending no marker; the mark, its words and
  who made it on every meal of the week's read, with `marked` beside `planned`; a `pc-menu-select` on each meal of the
  plan page that has nothing planned in it; and the recipe page's card reading a dinner the household is not cooking as
  what it is. The decisions are in `docs/architecture-decisions/rp-5-9-meal-markers.md` (PC-465..PC-470). The owner was
  shown the markers before implementation and chose on four questions: a mark is **its own row per cell** rather than a
  slot with no recipe (PC-465); marking a meal a recipe is planned for is **refused**, and the recipe left alone
  (PC-466); planning or moving a recipe into a marked meal **clears the mark** and says so in the answer's `warnings`
  (PC-467); and a cook sets one from **a menu on each unplanned meal** rather than a drawer per day (PC-468).
- The restriction holds **structurally**: because of PC-466 and PC-467 together, no path leaves a meal both marked and
  planned, so a marked meal has nothing in it to buy for and RP.5.10 has no rule to remember (PC-469). A test holds the
  week's answer to it. Nothing of a mark reaches the funnel: a mark is no step of it, and the screen it was set from is
  something only the browser knows (PC-470).
- Also: the plan's answer gained a required `warnings` array — additive on an answer the server always sends, and the
  second warning in PantryCooks after RP.1.4's dropped step reference, which `.claude/rules/api-contract.md` now names
  beside it. `MealPlanMarkers` joins Household's account-data list as `Anonymize`: the mark stays for the people still
  in the household and loses who made it.
- Differs from the prompt: nothing. The prompt's word is "slot", and a mark is on one meal of one day, which is what a
  slot is here.
- Review: `@test-gap-analyzer`, as the prompt asks, which held the invariant sound — every write that puts a recipe in
  a cell and every write that marks one runs under the household's row lock and checks or clears the cell inside that
  transaction — and found **one real defect**: a move that cleared a mark said nothing, because `MoveAsync` dropped the
  data layer's answer and the week it returned had nowhere to say it. The move now answers the same shape a plan does —
  the slot, the week and what it cost — and the page says the mark that went. Taken with it: the **clear was unlocked**
  (a mark written between its read and its delete was lost); **three writes could draw a stale week**, having skipped
  the read-sequence guard the reads use; a **second menu choice while the first was saving vanished** without a word;
  and seven tests for real gaps, the invariant now put to a sequence of sixty mixed writes checked against the rows
  themselves. Three findings were not taken, each recorded with its reason — a concurrency test and a cascade test both
  need SQL Server rather than the suite's SQLite, and requiring the `marker` key would depart from how "null means
  none" already works on the store route.
- Verified: Household's **215** tests (20 new) and the platform's **288**; the web's **728** app specs (8 new) and
  **626** library specs, the page contract, `npm run format:check` and `npm run build`; the OpenAPI snapshot
  regenerated — one path, two schemas and the marker fields added, `warnings` now required on a plan's answer and the
  move answering that shape too. **Not run:** the live AppHost, as for RP.5.7 and RP.5.8, and so no test shows the
  household row lock is what keeps marking and planning the same cell apart.

## RP.5.10 Build the week's list from the plan — MVP — done

```text
SCOPE: One action turns the week's plan into shopping list lines (minus pantry stock once SL-03 ships).
CONSTRAINT: service: Household; MP-02; builds on RP.5.8 (MP-01), RP.5.3 (SL-02); .claude/rules/backend.md,
api-contract.md; add-endpoint skill.
RESTRICTION: Idempotent: doing it twice does not double the list.
UTILIZATION: test-gap-analyzer after implementation.
BEHAVIOR: Inspect what exists; show the build rule; wait for approval; implement; verify with an idempotency
test; report anything that differs from what was asked.
```

- Delivered: one action at `POST /api/v1/households/{slug}/meal-plans/{weekStart}/shopping-list` that puts every
  recipe planned in the week on one of the household's lists — each one's lines as Recipes works them out at the count
  and in the system it was planned at, the lines its author did not mark optional — and the plan page's "Build the
  shopping list" button, which picks the list in a drawer and says what the build came to. The decisions are in
  `docs/architecture-decisions/rp-5-10-build-list-from-plan.md` (PC-471..PC-476). The owner was shown the build rule
  before implementation and chose on four questions: **one read of Recipes per planned recipe**, four at a time, rather
  than a batch read added to Recipes (PC-471); a line remembers **the planned meal it was built from**, which is what a
  second build sees (PC-472); a line the cook took off **comes back** on the next build (PC-473); and the plan page gets
  **the button** as well as the endpoint (PC-474).
- The restriction holds in the database: `ShoppingListLines.PlanSlotId` with a unique index on
  `(household, list, planned meal, recipe line)`, and the skipping done inside the transaction that writes, under the
  household's row lock. So pressing twice adds nothing, **and** a recipe planned for two meals buys for both — the
  two halves of "idempotent" that pull against each other. A marked meal contributes nothing because it holds no
  recipes (PC-469), so the restriction needed no code of its own.
- Also: "what a list keeps of one recipe line" (PC-415) moved into `Managers/ShoppingLists/ShoppingListLines`, so a
  cook's own add and a week's build read one copy of it rather than two (PC-304's rule); `MealPlanBusiness` asks
  `ShoppingListBusiness` for the list as a cook reads it, recorded in `.claude/rules/backend.md` as a reviewed pair
  (PC-475); and a recipe that could not be read is left out and named in `warnings`, the third such warning in
  PantryCooks (PC-476).
- Differs from the prompt: **the button**. The constraint names `backend.md`, `api-contract.md` and the `add-endpoint`
  skill, and not the frontend rules, unlike RP.5.8's and RP.5.9's; the owner chose to have it rather than ship an
  action nobody could take, since MP-02 has no later prompt. Also, as the scope itself says, **nothing is subtracted
  for pantry stock** — SL-03 (RP.6.6) is where that arrives.
- Review: `@test-gap-analyzer`, as the prompt asks, which found no way through to a doubled list past the owner's own
  decisions, and **four real defects**, all fixed: two recipes' lines could **share an instant** (`built.Count` was read
  lazily inside the `AddRange`, so the built order was decided by an id rather than by the build); a **retired recipe
  was told to try again for ever**, the unreachable and the gone having had one warning between them; the **count of
  recipes counted planned meals**, so one recipe planned twice read as "from 2 recipes"; and a **planned meal taken out
  while Recipes was being read was still bought for**, the plan having been read before reads that take seconds. It
  also named two limits of keying on the planned meal, now recorded and pinned by tests (PC-477): a meal taken out and
  planned again is a new meal, and a line a cook added from a recipe's own page has no meal, so in both cases the build
  adds beside what is there. Three findings were not taken, each with its reason — a two-build concurrency test needs
  SQL Server rather than the suite's SQLite (the database backstop is tested instead), a recipe whose line ids change
  is Recipes' question, and an overall time budget for the fan-out is recorded rather than guessed at.
- Verified: Household's **238** tests (23 new, the idempotency test the prompt asks for among them, and the route's
  own HTTP test) and the platform's **288**; the web's **731** app specs (4 new) and **626** library specs, the page
  contract, `npm run format:check` and `npm run build`; the OpenAPI snapshot regenerated — one path and two schemas
  added, nothing existing changed. **Not run:** the live AppHost, as for RP.5.7 through RP.5.9, so two builds at once
  are not raced against a real database and the fan-out runs against the test host's own Recipes.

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
