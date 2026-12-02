# Baseline Architecture Decisions

*Status: Accepted — 2026-12-01. Recorded by RP.0.1.*

This record fixes the decisions PantryCooks is already built on, so later prompts stand on a stated baseline
instead of an assumption. It also lists what the owner has **not** yet decided, so no prompt hard-codes a
proposal. It does not implement code.

## Sources

- [`../../CLAUDE.md`](../../CLAUDE.md) and [`../../.claude/rules/`](../../.claude/rules/) — the architectural
  source of truth.
- [`../requirements/requirements.md`](../requirements/requirements.md) — *PantryCooks — Product Requirements* (2026-12-01), the functional
  source of truth and the owner of every requirement ID (`RC-01`, `PN-03`, `NF-05` …).
- [`../prompts/pantrycooks-scrub-prompts.md`](../prompts/pantrycooks-scrub-prompts.md) — the delivery sequence,
  its "Decisions already made" list and its "Proposed, awaiting the owner" table.
- CreatorPantry `docs/architecture-decisions/baseline.md` — the record format, and the source of **B-13**.

## Numbering

| Prefix | Meaning |
| --- | --- |
| `PC-01`..`PC-14` | PantryCooks' own baseline decisions, in the order the prompts document lists them. |
| `B-13` | Kept at CreatorPantry's identifier, because [`.claude/rules/auth.md`](../../.claude/rules/auth.md) cites it by that name: "The baseline copies CreatorPantry's B-13" (line 19) and "Gateway-to-service trust (baseline B-13, copied and extended to services)" (line 35). "The baseline" there means **this file**, not CreatorPantry's — whose B-13 differs, see [Copied from CreatorPantry](#copied-from-creatorpantry). `CLAUDE.md` does not mention B-13. |

Do not renumber either series; later documents and rule files reference these ids. A new decision takes the next
free `PC-` number. A further decision copied from CreatorPantry keeps its `B-` id.

## Decision table

| ID | Topic | Requirements | Status | Decision |
| --- | --- | --- | --- | --- |
| PC-01 | Product position in the Pantry family | PF-01..PF-06 | Decided | PantryCooks is the consumer hub: PantryPress is creator publishing, CreatorPantry is AI-assisted recipe development. This product is where home cooks find, plan, shop and cook. |
| PC-02 | Stack and toolkit | NF-01, NF-04 | Decided | CreatorPantry's stack: .NET 10 with Aspire, ASP.NET Core Web APIs on EF Core 10, Angular with SSR, SQL Server, Redis, blob storage and Microsoft Foundry, built with CreatorPantry's `.claude/` rules, skills and reviewers adapted. |
| PC-03 | A new repository | — | Decided | A new PantryCooks repository, not modules inside CreatorPantry. Shared code (identity, AI gateway, Stripe) is adapted or packaged; the prompt that touches one decides which. |
| PC-04 | Households are MVP | AC-02, SL-06 | Decided | Shared lists (SL-06) are MVP and need a sharing unit, so AC-02 moves from v1 to MVP. The household is the tenant for pantry, lists and plans. |
| PC-05 | One prompt per requirement ID | — | Decided | Every requirement ID is assigned to exactly one SCRUB prompt; a prompt builds only what its IDs say. |
| PC-06 | Scope and phasing | all | Decided | The scope is `docs/requirements/requirements.md`, phased MVP → v1 → v2. The requirements document, not a prompt, is the record to cite. |
| PC-07 | Look from the logo, layout from the mockups | NF-07 | Decided | Palette from the PantryCooks logo (`palette.md`), layout and component inventory from `index.html` and `search.html`; the mockups' own basil and paprika colours are superseded. |
| PC-08 | The recipe page closes the loop | RC-\*, PN-01..PN-03, SL-01, SL-03, SL-04, MP-01, MP-02, SR-04 | Decided (the layout; the pantry parts arrive on their own phases) | Pantry match, "add missing to list", meal plan and shopping list sit beside the recipe on one screen; search ranks by pantry match when the user turns it on. The match banner and the ranking are **v1** (SR-04, SL-03, delivered by RP.6.5); the MVP page carries the layout without them. |
| PC-09 | AI never passes for tested content | AI-09, ED-01 | Decided | Everything a model makes is labeled, kept apart from test-kitchen and community content, and stays a proposal until the user accepts it. |
| PC-10 | Household is the tenant | AC-02, AC-03, NF-09 | Decided | Pantry, lists and plans carry `HouseholdId`; recipe box, notes, drafts and AI variants carry `AccountId`; published content is public with an author. Routes are `/api/v1/households/{slug}/`, `/api/v1/me/` and public. |
| PC-11 | Public pages render through Angular SSR | NF-01, NF-02, NF-06 | Decided | Public pages render in `PantryCooks.Ssr` behind the gateway, which forwards no session; the signed-in app under `/app/**` stays client-rendered. |
| PC-12 | Identity copies CreatorPantry's B-13 | AC-01, PF-01, NF-08 | Decided | ASP.NET Core Identity plus a gateway-signed internal token, with no OIDC authorization server. One account across the Pantry family (PF-01) is decided in [`rp-0-6-pantry-family-identity.md`](rp-0-6-pantry-family-identity.md): linking by verified email, not single sign-on (PC-39). See **B-13**. |
| PC-13 | The toolkit is provided, not written | — | Decided | `CLAUDE.md` and the `.claude/` toolkit are supplied, adapted from CreatorPantry's. RP.0.1 installs them rather than authoring them. |
| PC-14 | Services, one per bounded context | NF-04, NF-13 | Decided | Eleven services (Identity, Catalog, Recipes, Search, Community, Editorial, Household, Commerce, AI, Media, Notifications), each with its own API and its own schema in one SQL database, talking over Azure Service Bus through an outbox and an inbox, in one monorepo with one AppHost. |
| PC-15..PC-18 | Solution skeleton: Aspire version, front-end host layout, the Angular builds, Service Bus topics | NF-01, NF-04 | Decided | In [`rp-0-2-solution-skeleton.md`](rp-0-2-solution-skeleton.md), taken while building the skeleton (RP.0.2). PC-16 is the owner's. |
| B-13 | Gateway-to-service trust (no OIDC server) | NF-08 | Decided (copied) | The gateway owns the session and attaches a short-lived gateway-signed internal token; no OAuth/OIDC authorization server and no refresh tokens. Extended here from one API to every service. |

## Decisions

### PC-01 Product position in the Pantry family

- PantryCooks is the **consumer hub** of the Pantry family. PantryPress publishes food blogs for creators;
  CreatorPantry develops recipes with AI help for creators.
- This product is not a creator workspace and does not publish to other platforms. It receives content from the
  siblings (PF-02, PF-03) and feeds community signals back (PF-06).

**Consequences:** a request to change PantryPress's or CreatorPantry's code, billing, plans or AI allowance is out
of bounds and needs its own record in that product.
**Rules:** `CLAUDE.md` ("Scope"), `services.md`, `recipes.md` ("Sources and states"). Owner, 2026-12-01.

### PC-02 Stack and toolkit

- .NET 10 with one Aspire AppHost and ServiceDefaults; ASP.NET Core Web APIs on EF Core 10; Angular 22 with SSR
  for public pages; SQL Server 2025 (one database, a schema per service, native vectors); Redis; blob storage
  behind a CDN; Microsoft Foundry for models (Foundry Local in development); Stripe for premium only.
- Azure Service Bus between services — the **emulator** locally, run by Aspire.
- Observability is OpenTelemetry through ServiceDefaults, one trace from the gateway through every service call,
  outbox message and consumer.

**Options considered:** a different messaging transport and a hosted search engine were left to their own prompts
(the search engine is selected in RP.1.x); nothing here presumes them.
**Consequences:** local development needs Docker for SQL Server, Redis and the Service Bus emulator.
**Rules:** `aspire.md`, `services.md`, `messaging.md`. Owner, 2026-12-01.

### PC-03 A new repository

- PantryCooks lives in its own repository with one solution (`PantryCooks.slnx`) and one AppHost — not as modules
  inside CreatorPantry.
- Code shared in spirit with CreatorPantry (identity, the AI gateway and allowance metering, the Stripe gateway and
  webhooks, the idempotent command executor, the outbox, the platform audit writer) is **adapted or packaged**, and
  the prompt that touches one decides which. No PantryCooks code reads another product's tables.

**Consequences:** a fix made in CreatorPantry does not reach PantryCooks automatically; a shared pattern that drifts
is a known cost of this decision.
**Rules:** `services.md`, `auth.md`. Owner, 2026-12-01.

### PC-04 Households are MVP

- AC-02 (households) is **MVP**, not v1, because shared lists with real-time sync (SL-06) are MVP and need a unit
  to share within. `docs/requirements/requirements.md` carries the retag.
- The household is the tenant for pantry (PN-\*), shopping lists (SL-\*) and meal plans (MP-\*). Household roles are
  `Member` and `Owner`.
- Every account gets a personal household when the account is created; shared households are created explicitly.

**Consequences:** the Household service and `IHouseholdContext` exist from the MVP, and every household feature
owes a two-household isolation test from its first prompt.
**Rules:** `tenancy.md`, `pantry.md`. Owner, 2026-12-01.

### PC-05 One prompt per requirement ID

- Every requirement ID in `docs/requirements/requirements.md` is assigned to exactly one prompt in
  `docs/prompts/pantrycooks-scrub-prompts.md`, which carries the coverage table.
- The exceptions are the decision record, the building blocks, the three audits, and the few cross-cutting
  non-functional requirements that ride with the prompt that first needs them.

**Consequences:** a new requirement needs a new ID and a new prompt; widening an existing prompt to cover it hides
the change from the coverage table.
**Source:** the prompts document's *Decisions already made*, item 5, and its coverage table. `CLAUDE.md` ("Usage")
requires one prompt at a time and atomic work — not one prompt per requirement ID, which is the prompts document's
own rule. Owner, 2026-12-01.

### PC-06 Scope and phasing

- The scope is `docs/requirements/requirements.md`, phased **MVP → v1 → v2**. Each phase is gated on the previous phase's
  success metrics, whose targets are not yet set (see *Proposed*).
- `docs/requirements/requirements.md` is the record a prompt cites for product behaviour; `CLAUDE.md` and `.claude/rules/` are
  what it cites for architecture.

**Consequences:** a prompt that meets a product choice the requirements do not make stops and asks rather than
choosing. That stop rule is carried over from CreatorPantry's B-12 open item, not from a PantryCooks rule:
`CLAUDE.md` ("Behavior") requires a stop only where a service boundary, household isolation, privacy of diets and
allergens, content ownership, food safety or credential handling would be weakened.
**Rules:** `CLAUDE.md` ("Scope", "Behavior"). Owner, 2026-12-01.

### PC-07 The look comes from the logo, the layout from the mockups

- Pantry teal is the primary action colour, links and focus. Cooks orange is the **commerce** accent (cart, "Send
  to cart", "Add missing to list") and never a second primary. Basil, amber and tomato are the remaining accents.
- The light theme is the logo's cream; the dark theme is the logo's deep teal-black, tinted teal on purpose rather
  than CreatorPantry's neutral charcoal.
- Four fixed pantry-status tokens — `have`, `low`, `missing`, `always` — are used by every match chip, banner and
  card bar and nowhere else, and status is always a word and a glyph as well as a colour.
- Fredoka headings over DM Sans text; minimum 44 px targets, because cooks have wet hands. The theme mechanism is
  CreatorPantry's (`data-pc-theme`, `PcThemeService`, light palette on paper).
- The mockups (`index.html`, `search.html`) set layout and the component inventory **only**; their basil and paprika
  colours are superseded by `palette.md`.

**Consequences:** a literal colour in feature code is a defect, and a missing semantic intent is added to both
themes rather than worked around.
**Rules:** `design-system.md`, `frontend.md`. Owner, 2026-12-01.

### PC-08 The recipe page closes the loop on one screen

- The recipe page is a detail page that carries the pantry match banner, "add missing to list", this week's plan and
  the shopping list beside the recipe itself, as `index.html` shows.
- Search ranks by pantry match when the user turns it on, and each card shows "You have N of M", as `search.html`
  shows.
- One server-side service decides a line's `Have | Low | Missing | AlwaysHave` and a recipe's have-of-need count.
  The recipe page, search ranking, list subtraction and "what can I make?" all read it; none recomputes it, and the
  browser never computes it.
- **Phase.** The one-screen layout is MVP, but the pantry parts of it are not: the match banner and "Cook from my
  pantry" ranking are **v1** (SR-04, SL-03), delivered by RP.6.5. The MVP recipe page carries the plan and list
  actions without a match. See O-04 #1 and #2.

**Consequences:** pantry match is a server read on a public page, so it hydrates after render and is never cached
under a public recipe key.
**Rules:** `pantry.md`, `frontend.md`, `seo-ssr.md`. Owner, 2026-12-01.

### PC-09 AI never passes for tested content

- Every AI output is labeled (`pc-generated-label`) and stays a **proposal** until the user accepts it.
- AI-adapted recipes are account-private, never `TestKitchen` and never indexed. Keeping them out of **public
  search** is the enforced default, not a settled decision: it is *Proposed* below, `ai.md` admits "unless a
  decision record says otherwise", and `recipes.md` states it with no exception. The two rules differ; `recipes.md`
  is the stricter and is what ships.
- Plans, swaps and "what can I make?" rank **existing** recipes only.
- Moderation assist (AI-07) scores and orders the queue; a person makes every decision.
- Scaling, unit and temperature conversion, pantry matching and subtraction, list merging, nutrition arithmetic,
  allergen checks, prices, totals, authorization and quotas are deterministic domain code, never a model.
- A household member's allergens are hard constraints, filtered before the model sees candidates; nothing claims
  medical, allergen, nutrition or food-safety certainty, and missing allergen data reads "not confirmed", never
  "free of".

**Consequences:** AI-09 is an MVP requirement that constrains every later AI prompt, not a feature of its own.
**Rules:** `ai.md`, `recipes.md`, `community.md`. Owner, 2026-12-01.

### PC-10 Household is the tenant

- Four data zones, each owned by exactly one service: **platform reference** (no owner key), **published content**
  (author plus moderation state), **household-owned** (`HouseholdId`), **account-owned** (`AccountId`).
- Household routes are `/api/v1/households/{householdSlug}/...`, account routes `/api/v1/me/...`, and public
  content routes carry neither. The household is resolved from the route and membership; the account from the
  session only.
- `HouseholdId` and `AccountId` are never accepted from a body, query string, client header, AI tool argument or
  unrevalidated job payload. Unknown and inaccessible households both return 404.
- A member's diets and allergens may be held only by Identity (their own), Household (shared with their consent)
  and, per call, AI (never stored). They never reach an ad, analytics or grocery partner.

**Consequences:** every household feature owes a Household A / Household B test and every account feature an
Account A / Account B test, covering list, detail, mutation, search ranking, cache, real-time sync, background work
and AI retrieval. A single-owner test is not isolation coverage.
**Rules:** `tenancy.md`, `auth.md`, `api-contract.md`. Owner, 2026-12-01.

### PC-11 Public pages render through Angular SSR behind the gateway

- Public routes (home, recipe, article, hub, search, profile, collection) render in `PantryCooks.Ssr`. The gateway
  forwards **no** cookie, `Authorization` or identity header to it, and the SSR host never acts as a user.
- The SSR host reads public data from the owning services' anonymous APIs in parallel with a timeout each; a slow
  section renders a placeholder, and the recipe itself (Recipes) is the one required read.
- Anything personal — pantry match, saved state, plan and list panels, "for you" — renders as a signed-out
  placeholder on the server and hydrates in the browser from BFF calls.
- A public page reads with JavaScript off: title, ingredients, method and reviews are in the server HTML.
- The signed-in app under `/app/**` is the client-rendered bundle served by `PantryCooks.Web`.

**Consequences:** a public SSR response may be cached at the edge only when it is identical for every visitor;
anything varying by session is never cached at a shared layer.
**Rules:** `seo-ssr.md`, `gateway.md`, `frontend.md`. Owner, 2026-12-01.

### PC-12 Identity copies CreatorPantry's B-13

- ASP.NET Core Identity owns users, credentials, recovery, lockout, external logins (Google and Apple, AC-01) and
  platform role assignment. Platform roles are `Moderator`, `Editor`, `TestKitchen` and `PlatformAdmin`, each
  assigned explicitly and audited, and MFA is required for every one of them.
- There is **no OIDC authorization server**. The PF-01 record now exists
  ([`rp-0-6-pantry-family-identity.md`](rp-0-6-pantry-family-identity.md)) and does **not** add one: accounts are
  linked by verified email (PC-39), so this prohibition stands unchanged. Do not add OpenIddict, an OIDC server,
  refresh tokens or OAuth clients, and do not read another product's user tables.
- PF-01 is MVP only as far as the decision record and a stable external account id, both delivered by RP.0.6; the
  subject reserved is the account's own `AccountId` (PC-40). Single sign-on needs an authorization server and so a
  further record of its own.

**Consequences:** a third-party client would need a new decision record. The session model for NF-01's mobile
clients is **not** settled here: native apps versus a PWA is still *Proposed* (RP.11.4), and a native client may
need a record of its own.
**Rules:** `auth.md`, `gateway.md`. Owner, 2026-12-01. See **B-13** for the mechanism.

### PC-13 The toolkit is provided, not written

- `CLAUDE.md` and the `.claude/` toolkit (rules, skills, reviewers, hooks, settings) are supplied, adapted from
  CreatorPantry's. RP.0.1 **installs** them.
- A later change to a rule or skill is a change to the architecture and belongs with the prompt that needs it, with
  the reason stated.

**Consequences:** a rule file is not a draft to improvise against; a requirement that would weaken one stops and
proposes a safe design instead.
**Rules:** `CLAUDE.md` ("Behavior"), `.claude/README.md`. Owner, 2026-12-01.

### PC-14 Services, one per bounded context

- Eleven services, each owning its data, its API, its events and its tests: Identity, Catalog, Recipes, Search,
  Community, Editorial, Household, Commerce, AI, Media, Notifications. `.claude/rules/services.md` is the
  authoritative catalog.
- **One SQL database, one schema per service.** No foreign key, join, view, synonym or query crosses a schema. A
  service that needs another's data keeps a projection fed by events, or makes **one** synchronous call to the
  owner's `/internal/v1/` API for a read a request cannot wait on. No synchronous chains.
- A service references only BuildingBlocks and other services' `*.Contracts`. A reference to another service's
  `Api`, `Domain` or `Worker` is a defect.
- State changes others care about are integration events written to the service's **outbox** in the same
  transaction; work another service must do is a **command** on its queue; every consumer is idempotent through the
  **inbox**. Topology is declared in the AppHost, never created at runtime.
- Multi-service workflows (submission → moderation → publication, purchase → entitlement, account deletion) are
  choreographed by events, and the UI shows a pending state while they settle.
- Moving a capability between services, adding one or splitting one each need a decision record.

**Options considered:** a single modular monolith (CreatorPantry's shape) was not carried over. The owner's
decision states the choice, not the reasoning; NF-13's scale target and the independent deployability of Search, AI
and Media are **this record's inference** as to why, not the owner's stated grounds. The cost the choice carries
either way: eventual consistency between services, and a pending state wherever the UI depends on another service's
result.
**Consequences:** each service is deployable on its own, and a change needing two services to deploy in lockstep is
a contract defect. Cross-service journeys are tested in `tests/PantryCooks.EndToEnd` against the AppHost and the
emulator.
**Rules:** `services.md`, `messaging.md`, `backend.md`, `aspire.md`. Owner, 2026-12-01.

## Copied from CreatorPantry

### B-13 Gateway-to-service trust (no OIDC server)

*Recorded in CreatorPantry on 2026-09-22 by its microprompt 1.7, which had assumed an "approved OAuth/OIDC server
arrangement" that no record approved. Copied here by PC-12 and extended from one API to every service.*

Carried over (three adaptations are listed after the bullets):

- There is **no OAuth/OIDC authorization server** and no OAuth clients. ASP.NET Core Identity remains the only
  credential store.
- **Sign-in:** the gateway calls an internal credential check (Identity password check with lockout, confirmed
  email required) that is not reachable through the browser-facing proxy. On success the gateway creates the
  session — a Redis ticket behind an `HttpOnly`, `Secure` cookie with the narrowest viable domain, path and
  SameSite policy.
- **Per request:** the gateway strips client-supplied `Authorization`, `Cookie` and forwarding headers, then
  attaches a **gateway-signed internal token**: an ES256 JWT, issuer `pantrycooks-gateway`, `sub` the user id,
  `sid` the session id, lifetime at most two minutes. No other authentication scheme is accepted.
- **User vs service tokens:** `token_use=user` tokens are the only ones product routes accept. Internal session
  routes accept only the gateway's `token_use=service` token, and `/api/*/internal/**` returns 404 from browsers.
  In PantryCooks, read this as `.claude/rules/gateway.md` states it: `/internal/**` is **never routed** from a
  browser at all, and a service's own internal routes are `/internal/v1/...`.
- **Keys:** the gateway holds the private signing key (an Aspire secret parameter locally, a secret store when
  deployed); each service holds only the public key. Rotation by `kid` is a later hardening step.
- **Refresh and revocation:** no refresh tokens. Sessions slide; the gateway revalidates the user's security stamp
  so a password change ends sessions. Logout deletes the ticket and clears the cookie.
- **Secure by default:** every controller action requires an authenticated user; public reads opt out explicitly
  with `[AllowAnonymous]`.

**Adaptations made in copying it.** The heading reads "Gateway-to-service trust" where CreatorPantry's reads
"Gateway-to-API trust"; "OpenIddict hosted in the API" below reads "hosted in Identity"; and two CreatorPantry
details are **not** carried over — the `__Host-` cookie prefix, because PantryCooks' `auth.md` asks only for the
narrowest viable domain, path and SameSite policy and leaves the prefix to the gateway prompt, and "log out
everywhere" rotating the security stamp, which no PantryCooks requirement asks for yet.

Extended for PantryCooks' services (PC-14):

- The token's audience is **`pantrycooks-<service>`**, for the service the route belongs to, and every service
  validates only that token for its own audience.
- **Service-to-service calls** carry a `token_use=service` token for the callee's audience, minted by the gateway's
  internal token endpoint for the calling service's own identity (a per-service Aspire secret). A call made on a
  user's behalf also carries the user's account id as a signed claim, never a plain header. Internal routes accept
  only service tokens.
- The **SSR host** calls public API routes with a service token scoped to anonymous public reads, or with no token
  where the route is `[AllowAnonymous]`; it never acts as a user and never receives the session.
- **Event consumers** act as the service, not as a user, and revalidate the account or household a message names.
- Machine operations use hashed, rotatable API keys on explicit `ops` routes only, and never act as a user.

**Options considered:** OpenIddict hosted in Identity (the gateway as a confidential code + PKCE client) was
rejected for this phase in favour of fewer moving parts.
**Consequences:** the gateway's internal token endpoint becomes a dependency of every service-to-service call,
which is why its ownership was listed as *proposed* below; the owner confirmed it on 2026-12-02
([`rp-0-3-building-blocks.md`](rp-0-3-building-blocks.md), PC-19). Cross-product single sign-on (PF-01) needs its own record
and probably an authorization server; [`rp-0-6-pantry-family-identity.md`](rp-0-6-pantry-family-identity.md)
chose linking by verified email instead and left B-13 intact.
**Rules:** `auth.md`, `gateway.md`.

## Proposed, awaiting the owner

**No prompt may hard-code these.** Each lives in configuration or in this record marked **Proposed** until the
owner rules. A prompt that meets one stops and asks rather than choosing.

| Item | Proposed value | Status | Where it lives until decided | Decided by |
| --- | --- | --- | --- | --- |
| Service-to-service token issuer | The gateway's internal token endpoint (`.claude/rules/auth.md`). | **Decided** by the owner, 2026-12-02 | [`rp-0-3-building-blocks.md`](rp-0-3-building-blocks.md), PC-19. | RP.0.3 (building blocks) |
| Brand and domain | PantryCooks / `pantrycooks.com`. Unregistered when checked on 2026-12-01. | **Proposed** | Configuration and this record. Register before anything public ships. | Owner |
| Grocery partners at launch | Instacart, Walmart, Kroger and Amazon Fresh are candidates. | **Proposed** | Configuration behind the `Grocery:Partners` switch; no partner name in core code. | RP.9.1 (grocery partner decision and gateway) |
| Nutrition source | USDA FoodData Central first; a licensed database if coverage falls short. | **Proposed** | Configuration behind `Nutrition:Usda`. | RP.10.11 (nutrition per serving) |
| Barcode product data | Open Food Facts first; a licensed source if coverage falls short. | **Proposed** | Configuration behind `Barcode:Products`. | RP.6.7 (barcode scan) |
| Premium price, trial and paywall count | Not set. | **Proposed** | Configuration; Stripe price ids map to plan keys. | RP.11.1 (premium subscription) |
| Seed content | A mix of test-kitchen recipes, PantryPress syndication and licensed recipes. | **Proposed** | This record. | before the MVP audit (RP.5.11) |
| Native apps vs PWA in v1 | A PWA scoped to the signed-in app is the requirements document's recommendation. | **Proposed** | This record; NF-01 states it as an open question. | RP.11.4 (native apps or PWA) |
| AI-adapted recipes in public search | Not indexed and not in public search. | **Proposed**; the default is enforced meanwhile | `recipes.md` ("never public, indexed or searchable by others") enforces it with no exception; `ai.md` permits a decision record to loosen it. | RP.7.3 (recipe adaptation) |
| Launch markets | US only at launch. | **Proposed** | Configuration; NF-12 builds for locales without shipping them. | Owner |
| Success-metric targets | TBD in the requirements document's goals table. | **Proposed** | `docs/requirements/requirements.md`. | before the MVP audit |

## Open items

### O-01 NF-08 wording — "OAuth 2.0 / OIDC" vs B-13 — DECIDE

- **Question:** `docs/requirements/requirements.md` states NF-08 as "Secure sessions, MFA for admins, rate limiting, encrypted
  secrets, OWASP Top 10 coverage". The prompts document's NF table restates the same requirement as "**OAuth 2.0 /
  OIDC**, MFA for admins, …", which reads as requiring the authorization server that PC-12 and B-13 rule out.
- **Resolution assumed:** the requirements document wins (PC-06). NF-08 is met by the gateway-signed-token model in
  B-13; "OAuth 2.0 / OIDC" in the prompts document is a drafting artefact, not a requirement.
- **Impact:** RP.13.2 (the NF-08 security prompt) must not read its own NF line as a mandate for an OIDC server.
- **Fix if the owner disagrees:** a new decision record superseding PC-12 and B-13. RP.0.6 is **not** it: PF-01 is
  decided without an authorization server, so O-01's resolution stands.

### O-02 Requirement-ID drift between the two documents — watch

- `docs/requirements/requirements.md` and `docs/prompts/pantrycooks-scrub-prompts.md` restate the same requirements in different
  words (NF-01's "installable mobile … native apps or a PWA (open question)" against "native iOS and Android (or
  PWA) in v1", for instance).
- **Resolution assumed:** the requirements document is the record to cite; the prompts document is a build plan. A
  prompt whose SCOPE and whose requirement ID disagree follows the ID.
- **Impact:** none today. Re-check at each audit (RP.5.11, RP.11.5, RP.13.4).

### O-03 PF-01 scope at MVP — watch

- PF-01 is tagged MVP but delivers only a decision record and a stable external account id; the single sign-on the
  requirement describes follows later.
- **Settled by RP.0.6** ([`rp-0-6-pantry-family-identity.md`](rp-0-6-pantry-family-identity.md)): accounts are
  linked by verified email and each product keeps its own credentials (PC-39); the subject is the account's own
  `AccountId` (PC-40). PC-12 and B-13 stand.
- **Impact:** a prompt must not treat PF-01's MVP tag as licence to build cross-product sign-on, and must not treat
  RP.0.6's record as licence either — it builds no link and exposes no subject (PC-42).

### O-04 Requirements that conflict with each other on phase — resolve at the owning prompt

Found while recording this baseline. None changes a decision above; each is a phase mismatch that the owning prompt
must settle rather than discover.

| # | Conflict | Resolution assumed |
| --- | --- | --- |
| 1 | **PN-11** (shared household pantry with real-time sync) is v1, but **AC-02** (members share the pantry, lists and plan) and **PN-01..PN-03** are MVP, and PC-04/PC-10 make the pantry household-owned from the first entity. A household-tenanted pantry is already shared. | The pantry is household-owned at MVP. PN-11 covers only the **real-time sync** of the pantry, matching SL-06's for lists. The pantry prompt states this. |
| 2 | **SL-03** (subtract what the pantry holds) is v1, but **MP-02** (generate the week's list from the plan, *minus pantry stock*) is MVP. | MP-02 at MVP builds the list from the plan **without** subtraction; subtraction arrives with SL-03 in v1. The meal-plan-to-list prompt says which, or SL-03 is pulled to MVP by the owner. |
| 3 | **GR-07** (a delivered order syncs back to the pantry) is v2, but **PN-06** is v1 and already reads "or a grocery order is delivered". | PN-06 at v1 covers the checked-off list; GR-07 at v2 adds the partner's delivery callback. The pantry-proposal prompt keeps the two sources separate. |
| 4 | **AI-04** includes "nutrition estimation for submissions" at MVP, and RP.3.6 (MVP) builds it, but **RC-08** (nutrition per serving from a nutrition database) is v1 and the nutrition source is still *Proposed*. | Unresolved — the owner's call. RP.3.6's MVP estimate is a labeled proposal to the author; RC-08's v1 panel is what a reader sees. Neither can ship before a nutrition source is chosen (RP.10.11), so RP.3.6 either waits for it or ships without the nutrition part. Whatever ships, `ai.md` keeps the arithmetic in deterministic code: a model may map an ingredient, never compute a figure. |
| 5 | **CK-03** (cook mode, "swipe **or voice** to advance") is MVP, but **CK-08** (hands-free voice control in cook mode) is v2. | CK-03 ships swipe and tap at MVP; every voice interaction in cook mode belongs to CK-08. |
| 6 | **MN-01** (display ads) is MVP, but the ad-free entitlement arrives with **ED-07** premium in v1. | Assumed, not accepted by the owner: MVP carries ads with no way to remove them. The ads prompt still honours "no ads in cook mode, in an ingredient list or a method, or on any `/app/**` page". |
| 7 | **SR-03** lists **calories** among the MVP search facets, but **RC-08** (nutrition per serving) is v1 and the nutrition source is *Proposed*. | The calories facet ships with RC-08 in v1, not with SR-03 at MVP. The facets prompt states the omission rather than indexing a figure that does not exist. |
| 8 | **RC-11** (version history; a published recipe stays stable while edits are reviewed) is v1, but `recipes.md` and `CLAUDE.md` state immutable published versions as a standing architectural rule from the first recipe entity. | The rule holds from the first entity — a published version is immutable in the MVP schema. RC-11 at v1 adds the user-facing version history and review flow on top of it. |
