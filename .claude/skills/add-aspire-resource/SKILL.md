---
name: add-aspire-resource
description: >
  Add a new locally-orchestrated resource (database, cache, model deployment, message queue,
  container, or another project) to the PantryCooks Aspire AppHost and wire it into the services that
  use it. Use for requests like "add a Redis cache", "add a second model deployment", "add a
  background worker", "run this container alongside the API". Keeps everything local and driven
  through service discovery.
---

# Add an Aspire resource

Work primarily in `src/PantryCooks.AppHost/`. The goal: declare the resource, then reference it — never
hardcode connection details.

1. **Add the hosting package** if needed: `aspire add <resource>` (or add the
   `Aspire.Hosting.<Resource>` package). Confirm the exact package name at https://aspire.dev — some
   of these have been renamed recently (`Aspire.Hosting.Azure.AIFoundry` → `Aspire.Hosting.Foundry`).
2. **Declare the resource in the AppHost.** Keep resources as local containers or local runtimes.
3. **Wire it into consumers.** Add `.WithReference(x)` to the projects that use it, and `.WaitFor(x)`
   so they start after it's healthy. Use `.WaitForCompletion(x)` for a run-once resource like the
   migration service.
4. **Consume it in the service** via the matching Aspire client integration, keyed to the resource
   name — the connection is injected, not configured by hand.
5. **Verify.** Run `aspire run`, open the dashboard, and confirm the resource is healthy and the
   consuming service connected.

## The shapes this repo uses

**SQL Server** — the image tag is not optional, the 2022 default has no `VECTOR` type:
```csharp
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sql = builder.AddSqlServer("sql", sqlPassword)
                 .WithImageTag("2025-latest")
                 .WithLifetime(ContainerLifetime.Persistent)
                 .WithDataVolume();
var db = sql.AddDatabase("pantrycooksdb");
```
Each service consumes the one database with its own context —
`builder.AddSqlServerDbContext<RecipesDbContext>("pantrycooks")` — and works only in its own schema
(`Aspire.Microsoft.EntityFrameworkCore.SqlServer`). If the context is already registered by hand,
use `EnrichSqlServerDbContext<T>` instead of registering it twice.

**Redis**:
```csharp
var cache = builder.AddRedis("cache");
```
Consume with `builder.AddRedisDistributedCache("cache")`.

**The model deployments** — **not** an Aspire model resource. RP.3.3 declares none, by either name (PC-281):
`AddAzureOpenAI()` provisions a resource, which is not what a developer pointing at one they already own needs, and
`AddFoundry(...).RunAsFoundryLocal()` drives a Foundry CLI command that was renamed, so the resource never starts
(microsoft/aspire#20189). What the AppHost does instead is compose a connection string per deployment from
parameters, so the key is resolved at the point it reaches a resource and never read into the AppHost's own
configuration:
```csharp
// Gated on Models:AzureOpenAi, so a machine with no model account is never prompted.
var endpoint = builder.AddParameter("azure-openai-endpoint");            // .../openai/v1 — no api-version
var key      = builder.AddParameter("azure-openai-key", secret: true);
var chat     = builder.AddParameter("azure-openai-chat-deployment");

var resource = builder.AddConnectionString(
    "chat",
    ReferenceExpression.Create($"Endpoint={endpoint};Key={key};DeploymentId={chat}"));

ai.Api.WithReference(resource);
aiWorker.WithReference(resource);                                        // the Worker is what actually calls
```
Consumed by `PantryCooks.Ai.Provider.AddAiProvider()`, which parses the three fields and registers `IChatClient` and
`IEmbeddingGenerator` over the stock **OpenAI** client — one client for Azure OpenAI's `/openai/v1` route and for any
other OpenAI-compatible server. All three fields or none: a half-made connection string must read "not configured",
and outside Development a missing one is a startup failure rather than a fallback.

Chat and embeddings stay **separate named connections** so they can be sized, swapped and traced independently. This
wiring belongs in `PantryCooks.Ai.Provider`, the only assembly allowed to name a provider SDK; no other service
references a model.

**Another project**:
```csharp
var worker = builder.AddProject<Projects.PantryCooks_Worker>("worker")
                  .WithReference(db).WithReference(embeddings)
                  .WaitForCompletion(migrations);
```

**Azure Service Bus (emulator locally)** — one resource, topology declared here:
```csharp
var messaging = builder.AddAzureServiceBus("messaging").RunAsEmulator();
var recipesEvents = messaging.AddServiceBusTopic("recipes-events");
recipesEvents.AddServiceBusSubscription("recipes-events-search");   // filter rules per .claude/rules/messaging.md
var aiRequests = messaging.AddServiceBusQueue("ai-requests");
recipes.WithReference(messaging).WaitFor(messaging);
```
Confirm method names and emulator quotas against the installed Aspire version and Microsoft's emulator docs.

**The Angular SSR host** — a Node app serving public pages; the gateway routes public paths to it:
```csharp
var ssr = builder.AddJavaScriptApp("ssr", "../web", "serve:ssr")
                 .WithHttpEndpoint(env: "PORT")
                 .WithReference(api).WaitFor(api);
gateway.WithReference(ssr).WaitFor(ssr);
```
It receives the API's service endpoint for anonymous public reads and **no** session secret, signing key or
database reference. Confirm the integration method name against the installed Aspire version.

**A secret the resource needs** is a parameter, never a literal:
```csharp
var secret = builder.AddParameter("grocery-partner-client-secret", secret: true);
```
Set it with user secrets on the AppHost project. If you are about to type a key into `AppHost.cs` or
`appsettings.json`, stop — the `secret-guard` hook will block the write anyway.

## Rules
- Prefer local containers or emulators for development. Production bindings may use managed
  resources while preserving the same logical resource names and configuration shape.
- No connection strings, keys, or ports in application code; the AppHost + service discovery own that.
  Pin a host port only when a documented external tool requires it.
- The AppHost stays declarative — no business logic, no HTTP calls, no data shaping.

## Checklist before done
- [ ] Resource declared in the AppHost as a local container/runtime
- [ ] Consumers wired with `WithReference` + `WaitFor` (or `WaitForCompletion` for run-once)
- [ ] Service consumes it via the Aspire client integration (name-keyed, injected)
- [ ] Any credential is an `AddParameter(..., secret: true)`, not a literal
- [ ] SQL Server, if touched, still pins a 2025 image tag
- [ ] Dashboard shows the resource healthy and connected
