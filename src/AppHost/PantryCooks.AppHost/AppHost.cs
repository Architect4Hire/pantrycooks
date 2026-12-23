using Microsoft.Extensions.Configuration;
using PantryCooks.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------------------------------------
// Secrets
//
// Generated and persisted to this machine's user secrets on first run — not prompted for. Neither value needs
// a human to choose it, and the Aspire dashboard's "unresolved parameter" prompt has a reproduced failure mode:
// its login URL carries a single-use token, and a browser reload after that token is spent can drop a pending
// prompt permanently (.claude/rules/aspire.md, "First run on a new machine").
//
// One service-credential-<service> per service is generated beside the service (PantryServices.AddPantryService),
// and every off-by-default provider switch arrives with its own integration prompt. Nothing here is ever a
// literal: if a key would be typed into this file or into appsettings.json, it is a parameter.
// ---------------------------------------------------------------------------------------------------------
var sqlPassword = builder.AddParameter("sql-password", new GenerateParameterDefault(), secret: true, persist: true);
var redisPassword = builder.AddParameter("redis-password", new GenerateParameterDefault(), secret: true, persist: true);

// The gateway's ECDSA P-256 signing key. Only the gateway holds it; every service is given the public half,
// derived from it at startup (PantryServices.DerivePublicKeyPem), so the pair cannot drift (auth.md, B-13).
var signingKey = builder.AddParameter(
    "internal-token-signing-key", new EcdsaP256PrivateKeyDefault(), secret: true, persist: true);

// The search engine's master key (RP.1.13, PC-176): what Search's Api and Worker authenticate to it with. Generated,
// never typed, like every other local secret.
var searchIndexKey = builder.AddParameter(
    "search-index-master-key", new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);

// Keys the HMAC of an idempotent request's fingerprint (.claude/rules/api-contract.md). Base64, 32 bytes.
var fingerprintKey = builder.AddParameter(
    "idempotency-fingerprint-key", new Base64KeyDefault(), secret: true, persist: true);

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

var blobs = storage.AddBlobs("blobs");

// The malware scanner every upload passes through before a byte is written (.claude/rules/media.md, RP.1.1).
// Required rather than optional: nothing is public before its scan, and a pipeline that stored files unscanned
// when the engine was missing would make that rule a comment. With Media:Scanner:Enabled false, the Media service
// registers a gateway that says so and refuses every upload — it never reports clean without looking.
//
// The versioned tag ships the virus database inside the image (a `_base` tag does not), so a clean clone needs no
// signature download; clamd still takes half a minute or so to load it into memory, during which an upload is
// refused with a 503 and retried. No health check: clamd speaks its own protocol on 3310, not HTTP, and the
// refusal is the honest report of a scanner that is not ready yet.
//
// clamd authenticates nothing and, with EnableShutdownCommand on, accepts SHUTDOWN from anyone who can reach the
// socket, so its own documentation says not to expose it to an untrusted network
// (https://docs.clamav.net/manual/Usage/Scanning.html). Here it is a container endpoint Aspire binds for this
// machine's own hosts; a deployment keeps it on the internal network and never publishes it.
var scanner = builder.AddContainer("clamav", "clamav/clamav", "1.5.5-debian13-slim")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithEndpoint(targetPort: 3310, name: "clamd", scheme: "tcp");

// The search engine (RP.1.13, PC-176): Meilisearch, MIT-licensed, with typo tolerance and synonyms built in. Only
// Search is given it. Pinned, as every container here is: the Community Toolkit's own default is older. The index is
// disposable — Search's Worker rebuilds it from Search's own copy in SQL when it finds it empty — so its volume is a
// convenience, not a store of record. Production uses Meilisearch Cloud or the same image behind the internal network.
var searchIndex = builder.AddMeilisearch("search-index", searchIndexKey)
    // Image and tag both named, and the search load test's workflow runs the same one (ApplicationModelTests holds them).
    .WithImage("getmeili/meilisearch", "v1.60.1")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithDataVolume("pantrycooks-search-data");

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
    // Ten deliveries before Service Bus dead-letters a message, and a one-minute lock the consumer host renews.
    messaging.AddCommandQueue(queue);
}

// Mailpit: a local mail server that accepts every message and keeps it to be read in its own page, so the
// account email Identity sends (a confirmation link, a reset link) can be opened on a developer's machine without
// any message leaving it (PC-33). It is a development stand-in: a deployment gives Identity a real mail server
// through the same `mail` connection string. Not externally reachable through the gateway; its page is opened
// from the dashboard.
var mail = builder.AddMailPit("mail");

// ---------------------------------------------------------------------------------------------------------
// Migrations
//
// Run-once: it applies every service's migrations into that service's own schema and exits, and every host
// that touches the database waits for it to complete (.claude/rules/aspire.md, "Dependency order"). Each service's
// context is registered with it in its own Program.cs.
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
// anonymous APIs, and a reference to one is added by the prompt for the page that needs it — Recipes' by RP.1.10,
// below, once Recipes is declared.
var ssr = builder.AddNodeApp("ssr", "../../web", "dist/pantry-cooks/server/server.mjs")
    // No installer of its own: `web-build` installs the workspace and ssr waits for it. Two installers in one
    // node_modules race, and the loser fails the run with ENOTEMPTY (seen in RP.0.3's first `aspire start`).
    .WithNpm(install: false)
    .WithHttpEndpoint(env: "PORT")
    // The hostnames the SSR host answers for. Angular refuses any other, forwarded or not, so a request
    // carrying someone else's host is never rendered as if it came from this site. A port is not part of the
    // check. Configuration, so a deployment names its own public hostnames (comma-separated) without a change
    // here; "localhost" is the default a local run wants.
    .WithEnvironment("SSR_ALLOWED_HOSTS", builder.Configuration.GetValue("Ssr:AllowedHosts", "localhost")!)
    // Search engines (RP.1.12, PC-171, PC-172). The canonical origin is the one address every canonical link,
    // og:url, structured-data URL and sitemap entry is written on (https://pantrycooks.com in production); unset, a
    // page uses the address it was asked on, which is what a local run wants. Indexing is opt-in: off, robots.txt
    // asks every crawler to stay out, so a staging deployment is never indexed by accident. Not secrets.
    .WithEnvironment("SSR_CANONICAL_ORIGIN", builder.Configuration.GetValue("Seo:CanonicalOrigin", string.Empty)!)
    .WithEnvironment("SSR_INDEXING", builder.Configuration.GetValue("Seo:Indexing", false) ? "allow" : "off")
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
//
// It owns the signing key, and mints service-to-service tokens on a second endpoint, `internal`, which is not
// external: services reach it by service discovery and a browser cannot reach it at all (.claude/rules/auth.md;
// the owner confirmed the gateway as issuer for RP.0.3). Declared before the services because each is given that
// endpoint; the gateway's references to the services follow them.
// ---------------------------------------------------------------------------------------------------------
var gateway = builder
    .AddDotnetProject("gateway", "../../Gateway/PantryCooks.Gateway/PantryCooks.Gateway.csproj")
    .WithExternalHttpEndpoints()
    .WithHttpEndpoint(name: "internal", env: "INTERNAL_HTTP_PORT")
    .WithEnvironment("InternalTokens__SigningKeyPem", signingKey)
    .WithHttpHealthCheck("/health")
    // The browser session (RP.0.5): its tickets and the Data Protection keys its cookie is protected with live in
    // Redis, so every gateway instance shares them and a restart signs nobody out (.claude/rules/auth.md).
    .WithReference(cache).WaitFor(cache)
    .WithReference(ssr).WaitFor(ssr)
    .WithReference(web).WaitFor(web);

var platform = new PantryPlatform(
    database, messaging, migrations, signingKey, fingerprintKey, gateway.GetEndpoint("internal"));

// ---------------------------------------------------------------------------------------------------------
// Services
//
// Each is declared with PantryServices.AddPantryService, and its topic with its first subscriber
// (.claude/rules/services.md, messaging.md).
// ---------------------------------------------------------------------------------------------------------

// Identity (RP.0.5): accounts, sign-up, email confirmation and password reset. Its account email goes to `mail`, and the
// links in it lead to the gateway, the only address a browser knows.
var identity = builder.AddPantryService(
    platform, "identity", "../../Services/Identity/PantryCooks.Identity.Api/PantryCooks.Identity.Api.csproj");
identity.Api
    .WithReference(mail).WaitFor(mail)
    .WithEnvironment("AccountMessages__LinkBaseUrl", gateway.GetEndpoint("https"));

// Catalog (RP.0.9): the canonical ingredient catalogue and the managed taxonomy (RP.1.6), platform reference data.
// Its topic exists because Recipes projects its taxonomy terms; IngredientChanged and IngredientsMerged arrive with
// their first subscriber (PC-60). It uses nothing beyond what every service is given.
var catalog = builder.AddPantryService(
    platform, "catalog", "../../Services/Catalog/PantryCooks.Catalog.Api/PantryCooks.Catalog.Api.csproj");

// Media (RP.1.1, NF-10): the photo pipeline. The only service given object storage and the scanner, and the first
// with a Worker of its own — rendering is CPU-bound and belongs off the request threads
// (.claude/rules/services.md). Its topic exists because Identity's deletion workflow subscribes to its answer.
var media = builder.AddPantryService(
    platform, "media", "../../Services/Media/PantryCooks.Media.Api/PantryCooks.Media.Api.csproj");
media.Api
    .WithReference(blobs).WaitFor(blobs)
    .WithEnvironment("Media__Scanner__Endpoint", scanner.GetEndpoint("clamd"))
    .WaitFor(scanner);

var mediaWorker = builder.AddPantryWorker(
    platform, media, "../../Services/Media/PantryCooks.Media.Worker/PantryCooks.Media.Worker.csproj");
mediaWorker
    .WithReference(blobs).WaitFor(blobs)
    // Two renders at once, not the eight a consumer host takes by default. A decode at the pixel ceiling is
    // hundreds of megabytes, and eight of them would be the host's whole memory spent on one burst of uploads.
    .WithEnvironment("Messaging__MaxConcurrentCalls", "2");

// Recipes (RP.1.2, RC-01): the recipe library's aggregate root and its public read. It uses nothing beyond what
// every service is given — a recipe's pictures are Media's bytes, named by id, and the facts needed to draw them
// arrive on media-events; the taxonomy terms it is described by arrive on catalog-events (RP.1.6). Its topic exists
// because Identity's deletion workflow subscribes to its answer (PC-101).
var recipes = builder.AddPantryService(
    platform, "recipes", "../../Services/Recipes/PantryCooks.Recipes.Api/PantryCooks.Recipes.Api.csproj");

// The recipe page (RP.1.10) is rendered from Recipes' anonymous public read, called directly by service discovery
// rather than back through the gateway (.claude/rules/seo-ssr.md). A reference and nothing else: no credential, so
// the SSR host never holds a token, and no WaitFor, because a page whose service is down renders as unavailable
// (a 503) rather than the host refusing to start (.claude/rules/services.md, "Operation").
ssr.WithReference(recipes.Api);

// Community (RP.3.2, AD-02): the moderation queue. Nothing user-generated is public until a person has passed it
// here. Another service's things enter it by event — Recipes' RecipeSubmitted today — and it publishes
// Community.ModerationDecided, which the service that owns the thing acts on. It also owns the ratings and reviews
// (CM-03, RP.3.7), whose words it queues itself and whose figures it publishes as Community.RecipeRatingChanged. It
// uses nothing beyond what every service is given.
var community = builder.AddPantryService(
    platform, "community", "../../Services/Community/PantryCooks.Community.Api/PantryCooks.Community.Api.csproj");

// The recipe page reads a recipe's ratings and its published reviews from Community's anonymous read, beside
// Recipes' own (RP.3.7), as the search page reads Search's. A reference and nothing else: no credential, and no
// WaitFor, so a Community that is down renders a placeholder on the page rather than stopping the host
// (.claude/rules/seo-ssr.md, "Rendering").
ssr.WithReference(community.Api);

// Editorial (AD-01, RP.4.1): the CMS workflow. Everything the editorial desk publishes — an article, a curated menu,
// a hub's landing copy, a newsletter issue — moves through one state machine, and the four desk roles are separated
// on purpose: a writer cannot approve their own piece, an editor cannot publish one, and a publisher cannot write
// one. Its topic exists because Identity's deletion workflow subscribes to its answer: it holds who wrote each piece.
//
// It uses nothing beyond what every service is given. Its Worker publishes a piece when its scheduled instant arrives
// — a schedule is a clock and publishing is a write, so neither belongs on a request thread — and it consumes
// nothing: Editorial accepts no commands on a queue of its own, and Identity's deletion is the Api's to answer.
var editorial = builder.AddPantryService(
    platform, "editorial", "../../Services/Editorial/PantryCooks.Editorial.Api/PantryCooks.Editorial.Api.csproj");

var editorialWorker = builder.AddPantryWorker(
    platform, editorial, "../../Services/Editorial/PantryCooks.Editorial.Worker/PantryCooks.Editorial.Worker.csproj");

// No Messaging__MaxConcurrentCalls: that figure is the Service Bus consumer host's, and this Worker registers no
// consumer — Editorial accepts no commands. What keeps two hosts from publishing one piece twice is the version's
// own concurrency token, which refuses the losing pass's whole batch (PC-364).

// A contributor's public page renders from Editorial's anonymous read (ED-09, RP.4.3) — the page a byline links to,
// and Editorial's first public read of any kind. A reference and nothing else, as Recipes', Search's and Community's
// are: no credential, so the host never mints or holds a token, and no WaitFor, so an Editorial that is down is a
// 503 page rather than a host that will not start.
ssr.WithReference(editorial.Api);

// Commerce (GR-09, RP.4.6): affiliate links for equipment and specialty ingredients, the first thing it owns. It uses
// nothing beyond what every service is given: a link is an address an editor wrote, and no affiliate programme is
// called. Its topic exists because Identity's deletion workflow subscribes to its answer — its audit log names who
// changed a link.
var commerce = builder.AddPantryService(
    platform, "commerce", "../../Services/Commerce/PantryCooks.Commerce.Api/PantryCooks.Commerce.Api.csproj");

// Display ads (MN-01, RP.4.7): the one page every ad slot frames, on a domain of its own. Unset, which is the default,
// there are no slots at all. The same value goes to Commerce, which answers the slots with it, and to the gateway,
// whose document policy lets a public page frame that origin and nothing else. Not a secret: a page shows it.
var adFrameUrl = builder.Configuration.GetValue("Ads:FrameUrl", string.Empty)!;
commerce.Api.WithEnvironment("Ads__FrameUrl", adFrameUrl);
gateway.WithEnvironment("Ads__FrameUrl", adFrameUrl);

// The recipe page and an article's page read their ad slots and their affiliate links from Commerce's anonymous read. A reference and
// nothing else, as the others are: a Commerce that is down costs the links and never the page.
ssr.WithReference(commerce.Api);

// Search (RP.1.13, SR-01): full-text search over the published recipes. Its Api answers a search and keeps Search's
// copy of the recipes and of Catalog's words; its Worker writes the engine from that copy, from the commands on
// `search-indexing`, so an index update never runs on a request thread. Both are given the engine and nothing else
// beyond what every service is given.
var search = builder.AddPantryService(
    platform, "search", "../../Services/Search/PantryCooks.Search.Api/PantryCooks.Search.Api.csproj");
search.Api.WithReference(searchIndex).WaitFor(searchIndex);

var searchWorker = builder.AddPantryWorker(
    platform, search, "../../Services/Search/PantryCooks.Search.Worker/PantryCooks.Search.Worker.csproj");
searchWorker.WithReference(searchIndex).WaitFor(searchIndex);

// The search page renders from Search's anonymous read, as the recipe page does from Recipes': a reference and nothing
// else — no credential, and no WaitFor, so a search that cannot be answered is a 503 page, not a host that will not start.
ssr.WithReference(search.Api);

// AI (RP.3.3, AI-09): the gateway every model call goes through, the versioned prompt templates, the per-account
// allowance each call is held against, and the guardrails every capability uses. Its Api answers one route — an
// account's own allowance — and its Worker reads `ai-requests` and runs the work, because a model call takes seconds
// and sometimes tens of them and never belongs on a request thread. Its topic exists because Identity's deletion
// workflow subscribes to its answer: everything the `ai` schema holds is one account's own.
//
// Moderation pre-scoring is its first capability (AI-07, RP.3.4): Community writes to `ai-requests` when it queues an
// item, and the Worker reads the item back from Community and asks a model to score its title. The model deployments
// are given to both hosts below, where the deployment supplied one.
var ai = builder.AddPantryService(
    platform, "ai", "../../Services/Ai/PantryCooks.Ai.Api/PantryCooks.Ai.Api.csproj");

var aiWorker = builder.AddPantryWorker(
    platform, ai, "../../Services/Ai/PantryCooks.Ai.Worker/PantryCooks.Ai.Worker.csproj");

// One run at a time per host, not the eight a consumer host takes by default. A model call holds a connection for
// tens of seconds and spends an account's allowance; eight at once would be eight allowances in flight against
// periods that each need a contended write, and the queue is the right place for work to wait.
aiWorker.WithEnvironment("Messaging__MaxConcurrentCalls", "1");

// ---------------------------------------------------------------------------------------------------------
// The model deployments (RP.3.3, .claude/rules/aspire.md, "First run on a new machine")
//
// Chat and embeddings are separate deployments, so they can be sized, swapped and traced independently — a cheap
// local chat model alongside a stable embedding model is the normal case, and re-embedding the recipe library is a
// far more expensive change than switching chat models. The Api and the Worker consume them as "chat" and
// "embeddings", which are the names PantryCooks.Ai.Provider's AiModelConnections reads them back under.
//
// Each is one connection string of three fields: Endpoint, Key and DeploymentId. Composed from parameters rather
// than from literals, so the key is resolved by Aspire at the point it is handed to a resource and is never read
// into this process's own configuration on the way past. AddConnectionString names a value the AppHost's own
// configuration supplies, so a key never reaches source control.
//
// Three states. A developer with an Azure OpenAI resource — the default, Models:AzureOpenAi — is prompted for it in
// the dashboard. One who has supplied the connection strings another way gets those passed through. With
// Models:AzureOpenAi off and nothing supplied, the Api and the Worker register the model clients that report
// "not configured" instead, and `aspire run` starts with no model account at all.
//
// No Aspire model resource is declared at all, by either name. AddAzureOpenAI() provisions a resource, and
// AddFoundry().RunAsFoundryLocal() drives the Foundry CLI's `foundry service` command, which the CLI renamed to
// `foundry server`, so that resource fails to start and everything waiting on it stalls (microsoft/aspire#20189).
// An endpoint, a key and a deployment name are three values; asking for them is cheaper than either, and the same
// pass-through reaches any other OpenAI-compatible server — a local model included — without a second code path.
if (builder.Configuration.GetValue("Models:AzureOpenAi", true) && !HasSuppliedDeployment())
{
    // These are real values — an endpoint, a key, two deployment names — so unlike the generated secrets above, a
    // person has to supply them; there is nothing to generate. The dashboard offers an "Enter values" form for
    // unresolved parameters with a "Save to user secret" box. Treat it as a convenience, not the primary path: a
    // browser reload after its single-use login token is spent can permanently drop a pending prompt
    // (.claude/rules/aspire.md). The reliable path reaches the same store:
    //   dotnet user-secrets set "Parameters:<name>" "<value>" --project src/AppHost/PantryCooks.AppHost
    //
    // where <name> is azure-openai-endpoint, azure-openai-key, azure-openai-chat-deployment or
    // azure-openai-embeddings-deployment.
    //
    // The endpoint is not marked secret because it is not one: masking it would only make the value harder to check
    // against the portal when a deployment name is wrong.
    var endpoint = builder.AddParameter("azure-openai-endpoint")
        .WithDescription(
            "The **v1** endpoint of your Azure OpenAI resource, including the `/openai/v1` path — "
            + "`https://<resource>.openai.azure.com/openai/v1`. Azure shows the host under *Keys and Endpoint*; add "
            + "the path yourself. A trailing slash is removed for you. That route carries no `api-version`, which is "
            + "why the stock OpenAI client reaches it (PC-281).",
            enableMarkdown: true);

    var key = builder.AddParameter("azure-openai-key", secret: true)
        .WithDescription(
            "**Key 1** or **Key 2** from the same *Keys and Endpoint* page. Tick *Save to user secret* so it is not "
            + "asked for again. It is never written to source control or returned by the API.",
            enableMarkdown: true);

    // Prompted rather than read from configuration. A deployment is named whatever it was called at creation —
    // `gpt-4o-mini` as often as `chat` — and a wrong name does not fail at startup: the connection string is not
    // exercised until the first model call, so it would surface as a 404 on a cook's request. Asking beside the
    // endpoint, with the portal open, is where that mistake is cheapest to avoid.
    AddDeployment("chat", "Chat deployment", "gpt-4o-mini");
    AddDeployment("embeddings", "Embedding deployment", "text-embedding-3-small");

    void AddDeployment(string connectionName, string label, string placeholder)
    {
        var deployment = builder.AddParameter($"azure-openai-{connectionName}-deployment")
            .WithDescription(
                $"The **deployment name** for {connectionName} as it appears under *Deployments* in the Azure "
                + "portal. This is the name given at creation, which is often the model name rather than "
                + $"`{connectionName}`.",
                enableMarkdown: true);

        var resource = builder.AddConnectionString(
            connectionName,
            ReferenceExpression.Create(
                $"Endpoint={endpoint};Key={key};DeploymentId={deployment}"));

        ai.Api.WithReference(resource);
        aiWorker.WithReference(resource);
    }
}
else
{
    // The names stay "chat" and "embeddings" whichever way they are supplied, because each is the configuration key
    // AiModelConnections reads it back under. Each is decided on its own: chat without embeddings is a real
    // intermediate state, and the provider registration falls back per deployment rather than all-or-nothing.
    AddSuppliedDeployment("chat");
    AddSuppliedDeployment("embeddings");

    void AddSuppliedDeployment(string connectionName)
    {
        if (builder.Configuration.GetConnectionString(connectionName) is null)
        {
            return;
        }

        var resource = builder.AddConnectionString(connectionName);
        ai.Api.WithReference(resource);
        aiWorker.WithReference(resource);
    }
}

// Whether a developer has already supplied a deployment some other way, in which case they are not asked for a
// second one.
bool HasSuppliedDeployment() =>
    builder.Configuration.GetConnectionString("chat") is not null
    || builder.Configuration.GetConnectionString("embeddings") is not null;

// Household (AC-02, RP.5.1): households, the people in them and the invitations into them, which is the scope every
// shopping list, meal plan and pantry will belong to. It sends its own invitation email through `mail`, as Identity
// sends account email (PC-33), until Notifications exists; the link in one leads to the gateway. It reads a recipe's lines
// from Recipes when a cook adds them to a list (RP.5.2), and is the one service with a real-time surface (SL-06, RP.5.7).
var household = builder.AddPantryService(
    platform, "household", "../../Services/Household/PantryCooks.Household.Api/PantryCooks.Household.Api.csproj");
household.Api
    .WithReference(mail).WaitFor(mail)
    // Redis is the backplane for the household's live lists (SL-06, NF-05, RP.5.7): one hub at /hubs/household/{slug},
    // and two instances of this service reaching one household's open pages. The only service given the cache; the
    // gateway has it for the browser session (RP.0.5), which is not a service.
    .WithReference(cache).WaitFor(cache)
    .WithEnvironment("InvitationMail__LinkBaseUrl", gateway.GetEndpoint("https"));

PantryService[] services = [identity, catalog, media, recipes, search, community, editorial, commerce, household, ai];

// ---------------------------------------------------------------------------------------------------------
// Topology
//
// Each topic is declared with its first subscription, because the emulator refuses one without any (PC-18). Both
// of these arrive together: they are the two halves of an account's deletion (PC-53), so neither is a topic with
// nothing to read it.
// ---------------------------------------------------------------------------------------------------------

// Identity tells every service that holds account data to erase it.
var identityEvents = messaging.AddEventTopic(
    "identity", firstSubscriber: "media", ordered: false, "Identity.AccountDeletionRequested.v1");

// Recipes holds a projection of the pictures an account uploaded, so it is a participant too (PC-101).
identityEvents.AddSubscriber("recipes", ordered: false, "Identity.AccountDeletionRequested.v1");

// And Catalog, which since RP.3.1 records who changed an ingredient (AD-09, PC-62) and so holds the one thing it has
// ever held about anyone: the actor of each recorded action.
identityEvents.AddSubscriber("catalog", ordered: false, "Identity.AccountDeletionRequested.v1");

// And Community, which holds who submitted each thing in the moderation queue and who decided about it (RP.3.2).
identityEvents.AddSubscriber("community", ordered: false, "Identity.AccountDeletionRequested.v1");

// And the AI service, whose every row — an allowance, the periods it is spent over, the holds and the provenance of
// each call — is one account's own (RP.3.3).
identityEvents.AddSubscriber("ai", ordered: false, "Identity.AccountDeletionRequested.v1");

// And Editorial, which holds who wrote each piece of editorial content and who took each recorded action on it
// (AD-01, RP.4.1).
identityEvents.AddSubscriber("editorial", ordered: false, "Identity.AccountDeletionRequested.v1");

// And Commerce, whose admin audit log names who changed each affiliate link (GR-09, RP.4.6).
identityEvents.AddSubscriber("commerce", ordered: false, "Identity.AccountDeletionRequested.v1");

// And Household, which holds the account's place in every household it is in (AC-02, RP.5.1). It is also the first to be
// told of an account being made, which is when it gives the account a personal household. Unordered: a registration
// delivered after its own account's deletion finds the tombstone and makes nothing.
identityEvents.AddSubscriber(
    "household", ordered: false, "Identity.AccountRegistered.v1", "Identity.AccountDeletionRequested.v1");

// Media answers, and Identity completes the deletion when every participant has.
var mediaEvents = messaging.AddEventTopic(
    "media", firstSubscriber: "identity", ordered: false, "Media.AccountDataErased.v1");

// Recipes reads a finished picture into the projection a recipe page draws its photographs from (RP.1.2). Its own
// subscription on the same topic, filtered to the one event it handles, so Identity's deletion messages are not
// delivered to it and its pictures are not delivered to Identity.
mediaEvents.AddSubscriber("recipes", ordered: false, "Media.MediaReady.v1");

// And Community reads a finished review photograph into the projection a recipe's made-it gallery draws from, and
// that a check-in's own pictures are checked against (CM-04, RP.3.8). Its own subscription, filtered to the same one
// event: each consumer keeps the projection it needs, and neither is delivered the other's.
mediaEvents.AddSubscriber("community", ordered: false, "Media.MediaReady.v1");

// And Recipes answers the deletion, which is what gives `recipes-events` its first subscriber.
var recipesEvents = messaging.AddEventTopic(
    "recipes", firstSubscriber: "identity", ordered: false, "Recipes.AccountDataErased.v1");

// Search copies every published recipe into its index (RP.1.13, PC-178), and the week's most-viewed recipes into the
// leaderboard its trending row is ranked from (RP.1.17, PC-202). Unordered: each message carries its own place —
// a recipe's revision, a snapshot's instant — so Search's copy orders them.
recipesEvents.AddSubscriber(
    "search", ordered: false,
    "Recipes.RecipeVersionPublished.v1", "Recipes.RecipeHidden.v1", "Recipes.RecipeViewsRanked.v1");

// And Community takes a submitted recipe into the moderation queue (RP.3.2, AD-02), and keeps a copy of the
// published recipes so that a rating is only ever written for a recipe that is public (CM-03, RP.3.7). One
// subscription of its own, filtered to the three events it handles.
recipesEvents.AddSubscriber(
    "community", ordered: false,
    "Recipes.RecipeSubmitted.v1", "Recipes.RecipeVersionPublished.v1", "Recipes.RecipeHidden.v1");

// Community tells the service that owns a thing what a moderator decided about it (RP.3.2, AD-02). Recipes is its
// first subscriber: a submitted recipe reaches `published` or `hidden` on this message and nowhere else, which is
// what gives `community-events` its topic. Unordered: a decision names the version it was made about, so Recipes
// refuses one about a recipe that has moved on, in whatever order deliveries arrive.
var communityEvents = messaging.AddEventTopic(
    "community", firstSubscriber: "recipes", ordered: false, "Community.ModerationDecided.v1");

// And Community answers the deletion, on its own subscription for Identity, filtered to that one event so a
// moderator's decisions are not delivered to Identity (RP.3.2, PC-53).
communityEvents.AddSubscriber("identity", ordered: false, "Community.AccountDataErased.v1");

// And Search reads a recipe's rating figures (CM-03, RP.3.7): the stars and the count every card draws, in the
// search results, the home feed and the hubs alike. Its own subscription, filtered to that one event, so a
// moderator's decisions are not delivered to Search.
//
// Unordered: every message carries the recipe's revision, so Search's copy applies one only when it is newer than
// what it holds, in whatever order deliveries arrive.
communityEvents.AddSubscriber("search", ordered: false, "Community.RecipeRatingChanged.v1");

// The AI service answers the deletion, which is what gives `ai-events` its first subscriber.
var aiEvents = messaging.AddEventTopic(
    "ai", firstSubscriber: "identity", ordered: false, "Ai.AccountDataErased.v1");

// And Community reads what a model found in the item it asked about, and the failure that says it could not be read
// (AI-07, RP.3.4) — the first subscriber to a capability's answer, which is what RP.3.3 had nobody for (PC-18).
// Ai.AiTaskCompleted still has none: a score travels on its own event, which says what the work found where the
// lifecycle event says only that it finished.
//
// Unordered: a score names the task it answers, and Community refuses one about an item it has since asked about
// again, in whatever order deliveries arrive.
aiEvents.AddSubscriber("community", ordered: false, "Ai.ModerationScored.v1", "Ai.AiTaskFailed.v1");

// And Recipes reads what a model proposed about a member's own draft — the tags, the readings of the lines its parser
// was unsure of, and the per-line nutrition estimate — and the failure that says there is none (AI-04, RP.3.6). Its
// own subscription, filtered to its own three answers, so a moderation score is not delivered to Recipes and these
// are not delivered to Community. Ai.AiTaskFailed is on both: each consumer ignores a kind that is not its own.
//
// Unordered: an answer names the task it was asked for, and Recipes refuses one about a recipe it has since read
// again, in whatever order deliveries arrive.
aiEvents.AddSubscriber(
    "recipes", ordered: false,
    "Ai.RecipeTagsProposed.v1", "Ai.RecipeLineParsesProposed.v1", "Ai.RecipeNutritionEstimated.v1",
    "Ai.AiTaskFailed.v1");

// Editorial answers the deletion, which is what gives `editorial-events` its first subscriber (AD-01, RP.4.1).
// Editorial.ArticlePublished is not declared: it is RP.4.4's, with the body an article has and the public page that
// reads it, and a topic's events are declared with the subscriber that reads them (PC-18).
var editorialEvents = messaging.AddEventTopic(
    "editorial", firstSubscriber: "identity", ordered: false, "Editorial.AccountDataErased.v1");

// And Recipes reads the test kitchen's verdict on a recipe (ED-01, RP.4.2): the mark, the date and the kitchen's
// notes, or their withdrawal. Only the service that owns the recipe changes its mark, so this message is the one way
// a recipe becomes tested. Its own subscription, filtered to that one event, so a deletion answer meant for Identity
// is not delivered to Recipes.
//
// Unordered: every verdict carries its revision, and Recipes applies one only when it is newer than the one in
// effect, in whatever order deliveries arrive.
editorialEvents.AddSubscriber("recipes", ordered: false, "Editorial.RecipeTested.v1");

// Commerce answers the deletion, which is what gives `commerce-events` its first subscriber (GR-09, RP.4.6).
var commerceEvents = messaging.AddEventTopic(
    "commerce", firstSubscriber: "identity", ordered: false, "Commerce.AccountDataErased.v1");

// Household answers the deletion, which is what gives `household-events` its first subscriber (AC-02, RP.5.1).
// Household.HouseholdMembershipChanged is not declared: its first subscriber is Commerce's grocery projection (PC-18).
var householdEvents = messaging.AddEventTopic(
    "household", firstSubscriber: "identity", ordered: false, "Household.AccountDataErased.v1");

// Recipes projects Catalog's managed taxonomy (RP.1.6), which is what gives `catalog-events` its first subscriber,
// and its canonical ingredients (RP.1.8), whose words the ingredient line parser matches against (PC-141).
// Unordered: each message is the whole term or ingredient with its version, so the projection's guard orders them.
var catalogEvents = messaging.AddEventTopic(
    "catalog", firstSubscriber: "recipes", ordered: false, "Catalog.TaxonomyTermChanged.v1", "Catalog.IngredientChanged.v1");

// And Catalog answers the deletion, on its own subscription for Identity, filtered to that one event so Catalog's
// reference data is not delivered to Identity (RP.3.1, PC-53).
catalogEvents.AddSubscriber("identity", ordered: false, "Catalog.AccountDataErased.v1");

// Search projects the same two (RP.1.13): a term's name is a recipe's tag, and an ingredient's words are the index's
// synonyms (PC-180).
catalogEvents.AddSubscriber("search", ordered: false, "Catalog.TaxonomyTermChanged.v1", "Catalog.IngredientChanged.v1");

// And Commerce projects the same two (GR-09, RP.4.6): a piece of equipment or an ingredient is what an affiliate link
// is for. Every term is delivered and only the equipment kept: a subscription filters on the event's type.
catalogEvents.AddSubscriber("commerce", ordered: false, "Catalog.TaxonomyTermChanged.v1", "Catalog.IngredientChanged.v1");

// And Household keeps the ingredients alone (SL-04, RP.5.4): an ingredient's aisle is where a shopping list puts it.
catalogEvents.AddSubscriber("household", ordered: false, "Catalog.IngredientChanged.v1");

// The synchronous reads services make of one another: each is the one hop .claude/rules/services.md allows, and the
// gateway mints a service token only along an edge declared here. The gateway's own calls to Identity's internal
// session routes are not one of these: the gateway mints its own token for them, in process.
(PantryService Caller, PantryService Callee)[] internalCalls =
[
    // Recipes reads every taxonomy term (RP.1.6, PC-130) and every canonical ingredient (RP.1.8, PC-141) from Catalog
    // when it starts, to backfill its projections. Never inside a request, and never a second hop.
    (recipes, catalog),

    // Search reads Recipes' published recipes while its copy is empty (PC-179), and Catalog's ingredients and terms, when
    // it starts, to fill its copies. Never inside a request, and never a second hop.
    (search, recipes),
    (search, catalog),

    // The AI service reads the queued item it was asked to score from Community (AI-07, RP.3.4). Made by its Worker,
    // after a hold has been taken and before a model is asked anything, and it is the only hop that run makes.
    (ai, community),

    // And the member's own draft it was asked to read over, from Recipes (AI-04, RP.3.6). Its Worker's too, by the
    // same rule: one hop, after the hold, before the model. All three assist capabilities share it.
    (ai, recipes),

    // Community fills its copy of the published recipes from Recipes when it starts (CM-03, RP.3.7), as Search fills
    // its own (PC-179): the copy is what says whether a recipe may be rated. Never inside a request.
    (community, recipes),

    // Editorial reads which recipe a slug names from Recipes, for the test kitchen's desk (ED-01, RP.4.2): one hop,
    // made when a member of the desk looks a recipe up or records a verdict about it, and never on a list.
    (editorial, recipes),

    // Household reads a recipe's lines as the cook's page showed them, when a cook adds the recipe to a shopping list
    // (SL-01, RP.5.2): one hop, inside that request, because Recipes owns the arithmetic that scales and converts them.
    (household, recipes),

    // And Household fills its copy of Catalog's ingredients and aisles when it starts (SL-04, RP.5.4), as Recipes, Search
    // and Commerce fill theirs. Never inside a request.
    (household, catalog),

    // Commerce reads Catalog's equipment and ingredients when it starts, to fill the copy an affiliate link is for
    // (GR-09, RP.4.6), as Recipes and Search do. Never inside a request.
    (commerce, catalog),
];

foreach (var service in services)
{
    // Every service's credential, so the gateway can check who is asking for a token and mint only for a
    // PantryCooks service's audience; and a route to each, once it is up.
    gateway
        .WithEnvironment($"InternalTokens__ServiceCredentials__{service.Name}", service.Credential)
        .WithReference(service.Api).WaitFor(service.Api);
}

foreach (var calls in internalCalls.GroupBy(call => call.Caller))
{
    var index = 0;
    foreach (var (caller, callee) in calls)
    {
        caller.Api.WithReference(callee.Api);
        gateway.WithEnvironment($"InternalTokens__AllowedAudiences__{caller.Name}__{index++}", callee.Name);
    }
}

// The AI service's hop is its Worker's, not its Api's: the work arrives on `ai-requests` and the Api answers no
// request that makes it (AI-07, RP.3.4). The loop above declares the edge for the service, which is what the gateway
// mints a token against — a Worker carries its Api's credential because it is the same service — and this is the
// discovery the host that actually calls needs. No WaitFor: a Worker that cannot reach Community fails the task with
// a reason the asking service is told, rather than being a host that will not start.
aiWorker.WithReference(community.Api);
aiWorker.WithReference(recipes.Api);

builder.Build().Run();
