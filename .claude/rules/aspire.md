# Aspire and Local Composition

`PantryCooks.AppHost` is the single source of truth for the complete application model. Do not hide required
infrastructure in manual setup scripts or developer-specific configuration.

## Required resources

- Gateway, Web host (signed-in app), SSR host (public pages) and MigrationService.
- One `Api` project per service in the catalog (`.claude/rules/services.md`), plus a `Worker` for AI, Media, Search,
  Notifications and Editorial (RP.4.1: scheduled publishing is a clock and a write, and neither belongs on a request
  thread).
- SQL Server 2025 with persistent local data and **one database** (`pantrycooks`); each service gets that database's
  connection and works only in its own schema (vector support for recipe similarity and semantic search).
- **Azure Service Bus** through `AddAzureServiceBus("messaging").RunAsEmulator()`, with every topic, subscription,
  filter and queue in `.claude/rules/messaging.md` declared in the AppHost. A **topic is declared together with
  its first subscription**: the emulator refuses a topic that has no subscription and exits before the namespace
  exists, so a topic belongs to the prompt that first gives it a subscriber
  (`docs/architecture-decisions/rp-0-2-solution-skeleton.md`, PC-18). Queues are declared as soon as they are
  named.
- Redis (sessions, cache, real-time backplane). The gateway keeps its session tickets and its cookie's Data
  Protection keys there (RP.0.5), and **Household** is the one service given it (SL-06, NF-05, RP.5.7): it is the
  SignalR backplane for a household's live lists, so two instances of that service reach one household's open pages.
  With no `cache` connection string the backplane is in-process, which is what a single local instance and the tests
  run on. `ApplicationModelTests` fails a third resource given it.
- Mailpit (`mail`), the local mail server Identity sends account email to, Household sends invitations to (RP.5.1, PC-412),
  and a developer reads both from (PC-33). Development only: a deployment gives those two services a real mail server
  through the same `mail` connection string, read by `PantryCooks.BuildingBlocks.Mail`. No other service is given it.
- Blob/object storage or a compatible local emulator, behind a CDN in deployment. Only Media is given it
  (`.claude/rules/media.md`).
- **A malware scanner** (`clamav`), which every upload passes through before a byte is written: `clamav/clamav` on a
  versioned tag, because that tag ships the virus database inside the image and a `_base` tag does not. Required, not
  optional — nothing is public before its scan (RP.1.1, PC-86). It speaks its own protocol on 3310 rather than HTTP,
  so it has no health check: an upload while clamd is still loading its signatures is refused with a 503 and retried.
  With `Media:Scanner:Enabled` false, Media registers a gateway that says so and refuses every upload; it never
  reports clean without looking.
- Configured chat and embedding model resources, given to the AI service's Api and Worker only (RP.3.3). Each is one
  connection string — `Endpoint=…;Key=…;DeploymentId=…` — composed from parameters, under the names `chat` and
  `embeddings`. **No Aspire model resource is declared**, by either name: `AddAzureOpenAI()` provisions one, and
  `AddFoundry().RunAsFoundryLocal()` drives the Foundry CLI's `foundry service` command, which the CLI renamed to
  `foundry server`, so that resource fails to start and everything waiting on it stalls (microsoft/aspire#20189,
  PC-281). An endpoint, a key and a deployment name are three values, and the same pass-through reaches any other
  OpenAI-compatible server — a local model included — without a second code path.
- The search index: Meilisearch (`search-index`, `getmeili/meilisearch` on a pinned tag, a data volume), given to
  Search's Api and Worker only (RP.1.13, PC-176). It is disposable: Search's Worker rebuilds it from Search's own copy
  in SQL when it finds it empty, so a lost volume costs a rebuild, not data.
- Angular development server through `AddJavaScriptApp` or the selected Aspire integration.

## Dependency order

- MigrationService waits for SQL and runs every service's migrations, each into its own schema and history table,
  before any service starts.
- Each service waits for the MigrationService, Service Bus, Redis and only the other resources it uses (storage and
  the scanner for Media, models for AI, the index for Search). A service does **not** wait for other services: it
  starts degraded and recovers (`.claude/rules/services.md`, Operation).
- A service's `Worker` is declared with `AddPantryWorker`: the same database, Service Bus and **the same credential**
  as its Api, because it is the same service asking, and no endpoint at all, because it answers no request.
- SSR references the services whose public read APIs it renders (Recipes, Search, Community, Editorial since RP.4.3's contributor page and RP.4.4's article, and Commerce since RP.4.6's affiliate links) — no database,
  Service Bus, signing key or session secret.
- Gateway waits for every service it routes to, Web and SSR.
- Workers wait for their queues/stores and the MigrationService.
- Use `WaitFor`, health checks and service references; do not use arbitrary sleeps.

## Configuration

- Use resource references and service discovery instead of literal localhost ports.
- Secrets are parameters marked secret and supplied through user-secrets or the deployment secret store.
- AppHost stays declarative; it contains no domain workflows.
- ServiceDefaults owns common OpenTelemetry, health, resilience and service-discovery setup.
- Pin SQL Server to a version supporting the vector capabilities actually used.

## Verification

Run `aspire run`, inspect the dashboard, and verify health, logs, traces across services (one trace from the gateway
through a request, its outbox message and its consumers), Service Bus dead-letter counts, and clean startup from an
empty data volume. A project that works only when services are started manually is incomplete.

## First run on a new machine

Generated once per machine and persisted to that machine's user secrets on first `aspire run`, with no prompt:
`sql-password`, `redis-password`, `idempotency-fingerprint-key`, `internal-token-signing-key` (a matched ECDSA
P-256 pair), `search-index-master-key` (the search engine's, RP.1.13) and one `service-credential-<service>` per service (its identity at the gateway's internal token
endpoint). The Service Bus emulator needs Docker and its own SQL Edge container, both started by Aspire. If the dashboard ever prompts for one, the machine's parameter store was reset.

Real Azure values each developer supplies for themselves — prompted on first run when `Models:AzureOpenAi` is
`true` (the default in the AppHost's `appsettings.json`, confirmed by the owner for RP.3.3, PC-280):
`azure-openai-endpoint`, `azure-openai-key`, `azure-openai-chat-deployment`,
`azure-openai-embeddings-deployment`. The provider is an **Azure OpenAI** resource, and the endpoint is its **v1**
one, including the `/openai/v1` path — that route carries no `api-version`, which is why the stock OpenAI client
reaches it (PC-281). A developer with no model account turns it off once; the Api and Worker then register model
clients that report "not configured" and refuse every call:

```
dotnet user-secrets set "Models:AzureOpenAi" "false" --project src/AppHost/PantryCooks.AppHost
```

Off by default, each behind a switch in the AppHost's `appsettings.json`, so no machine is prompted until someone
turns it on. Each is supplied as one connection string the API (and the Worker where noted) takes; a missing or
half-made one reads "not configured", never a host that will not start:

| Switch | Parameters | Connection string | Added by |
|---|---|---|---|
| `Grocery:Partners` | one key/secret per partner | `grocery-<partner>` | the grocery-gateway prompt |
| `Nutrition:Usda` | `usda-fdc-api-key` | `nutrition-usda-fdc` | the nutrition prompt |
| `Barcode:Products` | `barcode-api-key` (if a licensed source) | `barcode-products` | the barcode prompt |
| `Stripe:Billing` | `stripe-secret-key`, `stripe-webhook-secret` | `billing-stripe` (Worker without the secret) | the premium prompt |
| `Email:Sender` | `email-api-key` | `email-sender` | the notifications prompt |
| `Ads:FrameUrl` | the page every ad slot frames, `https://…` on a domain of its own (not a secret) | — (`Ads__FrameUrl` on Commerce and the gateway) | RP.4.7 |
| `Seo:Indexing` | none (not a secret) | — (`SSR_INDEXING` on the SSR host) | RP.1.12 |
| `Seo:CanonicalOrigin` | the public origin, `https://pantrycooks.com` (not a secret) | — (`SSR_CANONICAL_ORIGIN`) | RP.1.12 |

Stripe is **test mode only**: the API refuses a live key unless `Billing:Stripe:AllowLiveMode` is set, which is the
owner's call. Webhooks reach a local run through the gateway (`stripe listen --forward-to
https://localhost:<gateway port>/api/v1/webhooks/stripe`).

Add a row here, in the same change, whenever a prompt adds a switch.

The dashboard prompt needs an interactive session; it does not appear under `aspire run --non-interactive` or in CI.
If a prompt is lost after a browser reload of the single-use login URL, stop `aspire run` and start it again, or set
the value directly:

```
dotnet user-secrets set "Parameters:<name>" "<value>" --project src/PantryCooks.AppHost
```

`ops-api-key` stays unset by default (a clean clone has no ops credential).

A deployment also supplies, as secrets: Identity's and Household's `mail` connection string (`Endpoint=smtp://host:port;Username=...;
Password=...`, TLS required with credentials), and `DataProtection:KeyEncryptionCertificate` (a base64 PFX) for
Identity and the gateway, which refuse to start outside Development without it (RP.0.5, PC-38). Neither is generated
locally: Mailpit needs no credentials, and a local key ring stays on the developer's machine.
