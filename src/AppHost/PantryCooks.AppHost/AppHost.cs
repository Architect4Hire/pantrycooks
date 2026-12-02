using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------------------------------------
// Secrets
//
// Generated and persisted to this machine's user secrets on first run — not prompted for. Neither value needs
// a human to choose it, and the Aspire dashboard's "unresolved parameter" prompt has a reproduced failure mode:
// its login URL carries a single-use token, and a browser reload after that token is spent can drop a pending
// prompt permanently (.claude/rules/aspire.md, "First run on a new machine").
//
// The rest of that table arrives with the prompt that needs it: internal-token-signing-key and
// idempotency-fingerprint-key with BuildingBlocks (RP.0.3), one service-credential-<service> per service as
// each service is created, and every off-by-default provider switch with its own integration prompt. Nothing
// here is ever a literal: if a key would be typed into this file or into appsettings.json, it is a parameter.
// ---------------------------------------------------------------------------------------------------------
var sqlPassword = builder.AddParameter("sql-password", new GenerateParameterDefault(), secret: true, persist: true);
var redisPassword = builder.AddParameter("redis-password", new GenerateParameterDefault(), secret: true, persist: true);

// ---------------------------------------------------------------------------------------------------------
// Data, cache, object storage and messaging
// ---------------------------------------------------------------------------------------------------------

// SQL Server 2025 for the native VECTOR type (recipe similarity and semantic search). The tag is pinned
// deliberately: the 2022 default has no VECTOR, and "latest" would move under the repository.
var sql = builder.AddSqlServer("sql", sqlPassword)
    .WithImageTag("2025-CU9-ubuntu-22.04")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithDataVolume("pantrycooks-sql-data");

// One database, one schema per service (.claude/rules/services.md, "Data ownership"). Every service consumes
// this one connection by this name and works only in its own schema.
var database = sql.AddDatabase("pantrycooks");

// Sessions, cache, and the backplane for shopping-list and pantry real-time sync.
var cache = builder.AddRedis("cache", password: redisPassword)
    .WithLifetime(ContainerLifetime.Persistent)
    .WithDataVolume("pantrycooks-redis-data");

// Media bytes. Metadata stays in SQL; the containers a service owns are declared by that service's prompt
// (.claude/rules/media.md). Azurite locally, blob storage behind a CDN in a deployment.
var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator(azurite => azurite
        .WithLifetime(ContainerLifetime.Persistent)
        .WithDataVolume("pantrycooks-storage-data"));

storage.AddBlobs("blobs");

// Azure Service Bus, the emulator locally so development uses the same topology as Azure. One queue per
// service that accepts commands, and one topic per publishing service, declared here and never created at
// runtime (.claude/rules/messaging.md, "Topology").
//
// The queues are declared now because nothing else is needed to declare one. The eleven event topics are not,
// and this is the emulator's constraint rather than a choice: it validates its generated configuration on
// startup and refuses a topic that has no subscription, exiting before the namespace exists. A subscription is
// named for its consumer and filtered to the event types that consumer handles, so there is no honest
// subscription to write until a consumer exists.
//
// So each topic is declared by the prompt that first gives it a subscriber, beside that subscription:
//
//   var recipesEvents = messaging.AddServiceBusTopic("recipes-events");
//   recipesEvents.AddServiceBusSubscription("search");   // with its SQL filter on EventType
//
// The eleven topics and their owners are the catalog in .claude/rules/messaging.md; this file does not keep a
// second copy of it. ApplicationModelTests holds the emulator's rule as a test, so a topic added without a
// subscription fails before anyone sees the emulator exit.
//
// The emulator needs Docker and its own SQL Server container, both started by Aspire.
var messaging = builder.AddAzureServiceBus("messaging").RunAsEmulator();

string[] commandQueues =
[
    "ai-requests",
    "media-requests",
    "notifications-requests",
    "search-indexing",
];

foreach (var queue in commandQueues)
{
    messaging.AddServiceBusQueue(queue);
}

// ---------------------------------------------------------------------------------------------------------
// Migrations
//
// Run-once: it applies every service's migrations into that service's own schema and exits, and every host
// that touches the database waits for it to complete (.claude/rules/aspire.md, "Dependency order"). No service
// is registered with it yet, so today it starts, says so and exits.
// ---------------------------------------------------------------------------------------------------------
var migrations = builder
    .AddDotnetProject("migrations", "../../MigrationService/PantryCooks.MigrationService/PantryCooks.MigrationService.csproj")
    .WithReference(database)
    .WaitFor(database);

// ---------------------------------------------------------------------------------------------------------
// The web
//
// One Angular workspace, two builds: the public half is server-rendered by the Node host, and the signed-in
// half is a browser bundle the .NET host serves under /app/ (src/web/README.md). The build runs once, before
// either host, so a clean clone needs nothing installed by hand.
// ---------------------------------------------------------------------------------------------------------
// Installs the workspace's packages, then builds both bundles, then exits; `web` and `ssr` wait for it to
// finish. `npm install` rather than `npm ci`: this runs on every `aspire run`, and `ci` deletes node_modules
// and reinstalls from scratch each time. The reproducible install belongs in CI, which does run `npm ci`, and a
// lock file this rewrites shows up in `git status` like any other change.
var webBuild = builder.AddJavaScriptApp("web-build", "../../web", "build")
    .WithNpm();

// The SSR host gets no database, cache, Service Bus, object-storage, signing-key or session reference, and it
// never acts as a user (.claude/rules/aspire.md, auth.md). It reads public data from the owning services'
// anonymous APIs, and a reference to one is added by the prompt for the page that needs it.
var ssr = builder.AddNodeApp("ssr", "../../web", "dist/pantry-cooks/server/server.mjs")
    .WithHttpEndpoint(env: "PORT")
    // The hostnames the SSR host answers for. Angular refuses any other, forwarded or not, so a request
    // carrying someone else's host is never rendered as if it came from this site. A port is not part of the
    // check. Configuration, so a deployment names its own public hostnames (comma-separated) without a change
    // here; "localhost" is the default a local run wants.
    .WithEnvironment("SSR_ALLOWED_HOSTS", builder.Configuration.GetValue("Ssr:AllowedHosts", "localhost")!)
    .WithHttpHealthCheck("/alive")
    .WaitForCompletion(webBuild);

var web = builder
    .AddDotnetProject("web", "../../WebHost/PantryCooks.Web/PantryCooks.Web.csproj")
    .WithEnvironment("Spa__BundlePath", "../../web/dist/pantry-cooks-app/browser")
    .WithHttpHealthCheck("/health")
    .WaitForCompletion(webBuild);

// ---------------------------------------------------------------------------------------------------------
// The gateway
//
// The only externally reachable resource: the browser reaches everything through it, and the web is served
// through it alone (.claude/rules/gateway.md). API routes are added to it one service at a time.
// ---------------------------------------------------------------------------------------------------------
builder
    .AddDotnetProject("gateway", "../../Gateway/PantryCooks.Gateway/PantryCooks.Gateway.csproj")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(ssr).WaitFor(ssr)
    .WithReference(web).WaitFor(web);

// The gateway takes `cache` when it owns a browser session: Redis-backed session tickets and Data Protection
// keys (RP.0.5, .claude/rules/auth.md). A resource waits only for what it uses (.claude/rules/aspire.md), so
// the reference belongs to that prompt and not to this one.

builder.Build().Run();
