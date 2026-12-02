---
name: add-service
description: Create a new PantryCooks service (or split one) with its Api, Domain, Contracts and Tests projects, its own schema, outbox and inbox, Service Bus topology, gateway routes and AppHost wiring.
---

# Add a Service

A new service, or a split, needs an approved decision record first (`.claude/rules/services.md`). Read
`.claude/rules/services.md`, `.claude/rules/messaging.md` and `.claude/rules/aspire.md`.

1. **Name and boundary.** Add the service to the catalog in `.claude/rules/services.md`: schema name, what it owns,
   what it publishes. Confirm no data it owns is owned by another service; if it is, the decision record says how
   ownership moves and how the old owner's data migrates.
2. **Projects** under `src/Services/<Name>/`: `PantryCooks.<Name>.Api`, `.Domain`, `.Contracts`, `.Tests` (and
   `.Worker` only for long-running work). Reference BuildingBlocks and other services' `*.Contracts` only.
3. **Persistence.** `<Name>DbContext` derives from the BuildingBlocks schema-aware base: `HasDefaultSchema("<schema>")`,
   history table in the schema, outbox and inbox tables, query filters for household/account data. Add the first
   migration. Register the context with the MigrationService.
4. **Auth.** Validate the gateway-signed token for audience `pantrycooks-<service>`; add the service's
   `service-credential-<service>` parameter for service-to-service calls.
5. **Messaging.** Declare its topic `<service>-events`, any queue, and its subscriptions (with type filters) to the
   topics it consumes, in the AppHost. Add `events-v1.json` and `EventContractTests`.
6. **AppHost.** Add the project with references to the database, Service Bus, Redis and only the resources it uses;
   `WaitFor` the MigrationService, not other services. Add health checks through ServiceDefaults.
7. **Gateway.** Add its public route prefixes to the YARP table and to the route table in `.claude/rules/gateway.md`.
8. **Tests.** `OpenApiContractTests` and its `openapi-v1.json`, `SchemaOwnershipTests`, `ServiceBoundaryTests`,
   `EventContractTests`, `ProblemCatalogTests`, a two-household/two-account isolation test for its first owner-scoped
   entity, and one journey in `tests/PantryCooks.EndToEnd`.
9. **Account deletion.** If it stores account or household data, subscribe to `AccountDeletionRequested` and publish
   `AccountDataErased`.
10. Run `@service-boundary-auditor` and `@architecture-reviewer`.

## The building blocks to use (RP.0.3)

- **Context:** `<Name>DbContext : ServiceDbContext` with `Schema`, calling `base.OnModelCreating` first; a one-line
  `ServiceDesignTimeDbContextFactory<TContext>` in the Domain; `builder.AddServiceDbContext<TContext, …>("<Name>")`
  in the Api; `builder.AddMigrationTarget<TContext, …>()` and `migrations.Add<TContext>(schema)` in the
  MigrationService.
- **Api `Program.cs`:** `AddServiceDefaults()`, the Domain's registration, `AddServiceMessaging(...)`,
  `AddServiceIdentity("<name>")` and `AddInternalServiceClient<TClient>(callee, resource)` when it calls another
  service, `AddServiceApi("<name>")`; then `MapDefaultEndpoints()` and `UseServiceApi()`.
- **AppHost:** `builder.AddPantryService(platform, "<name>", path)` (database, Service Bus, gateway public key, its
  credential, the idempotency key, health check), then add it to the `services` array the gateway is wired from.
- **Tests:** the `ServiceBoundaryTests`, `SchemaOwnershipTests`, `EventContractTests`, `ProblemCatalogTests` and
  `OpenApiContractTests` classes over the helpers in `PantryCooks.BuildingBlocks.Testing` (Identity's
  `Architecture/GuardTests.cs` and `Api/AccountApiTests.cs` show each one), `ServiceTestHost<TContext>` for
  behaviour, and a `WebApplicationFactory` over the real Api on SQLite for its HTTP contract (Identity's
  `Support/IdentityApiFactory.cs`). `ServiceBoundaryShapeTests.Every_service_has_its_guard_tests` fails without the
  five classes or the two snapshots.
- **The gateway route:** give the service's YARP route `Metadata.Service` (its name), so the gateway attaches a user
  token for its audience (RP.0.5).
