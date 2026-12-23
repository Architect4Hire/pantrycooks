using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Microsoft.Extensions.Logging.Abstractions;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// What the AppHost declares (<c>.claude/rules/aspire.md</c>). The application model is the single source of
/// truth for the running system, so these are the tests that say the resource graph is the one the rules
/// describe — not a comment claiming it is.
/// </summary>
public class ApplicationModelTests(ApplicationModelFixture model) : IClassFixture<ApplicationModelFixture>
{
    /// <summary>One queue per service that accepts commands.</summary>
    private static readonly string[] CommandQueues =
    [
        "ai-requests",
        "media-requests",
        "notifications-requests",
        "search-indexing",
    ];

    [Theory]
    [InlineData("sql")]
    [InlineData("pantrycooks")]
    [InlineData("cache")]
    [InlineData("storage")]
    [InlineData("blobs")]
    [InlineData("messaging")]
    [InlineData("migrations")]
    [InlineData("web-build")]
    [InlineData("ssr")]
    [InlineData("web")]
    [InlineData("gateway")]
    [InlineData("identity-api")]
    [InlineData("catalog-api")]
    [InlineData("media-api")]
    [InlineData("media-worker")]
    [InlineData("recipes-api")]
    [InlineData("editorial-api")]
    [InlineData("editorial-worker")]
    [InlineData("commerce-api")]
    [InlineData("household-api")]
    [InlineData("clamav")]
    [InlineData("mail")]
    [InlineData("internal-token-signing-key")]
    [InlineData("idempotency-fingerprint-key")]
    public void The_resource_is_declared(string name) => Assert.NotNull(model.Resource(name));

    [Fact]
    public void There_is_one_database_and_every_service_will_share_it()
    {
        // One database, one schema per service (.claude/rules/services.md). A second database here would be a
        // service owning its own, which is a decision record, not a line in the AppHost.
        Assert.Equal(["pantrycooks"], model.NamesOf<SqlServerDatabaseResource>());
    }

    [Fact]
    public void Sql_server_pins_an_image_with_vector_support()
    {
        var image = Assert.Single(model.Resource("sql").Annotations.OfType<ContainerImageAnnotation>());

        // 2025 for the native VECTOR type. The 2022 default has none, and an unpinned tag would move under us.
        Assert.StartsWith("2025-", image.Tag, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_command_queue_the_rules_name_is_declared()
    {
        Assert.Equal(CommandQueues, model.NamesOf<AzureServiceBusQueueResource>());
    }

    [Fact]
    public void No_topic_is_declared_without_a_subscription()
    {
        // The Service Bus emulator validates its configuration on startup and refuses a topic that has no
        // subscription: it exits, the namespace never exists, and everything waiting on messaging waits for
        // ever. A subscription is named for its consumer and filtered to what that consumer handles
        // (.claude/rules/messaging.md), so a topic belongs to the change that gives it a subscriber.
        var bare = model.Model.Resources
            .OfType<AzureServiceBusTopicResource>()
            .Where(topic => !model.Model.Resources.OfType<AzureServiceBusSubscriptionResource>()
                .Any(subscription => subscription.Parent == topic))
            .Select(topic => topic.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(bare);
    }

    [Fact]
    public void Only_the_gateway_is_reachable_from_outside()
    {
        // The browser reaches everything through the gateway (.claude/rules/gateway.md). A service or a web
        // host with an external endpoint would be a second door.
        var external = model.Model.Resources
            .Where(resource => resource.Annotations.OfType<EndpointAnnotation>().Any(endpoint => endpoint.IsExternal))
            .Select(resource => resource.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["gateway"], external);
    }

    /// <summary>
    /// The resources a host that renders public pages, or serves a static bundle, has no business holding.
    /// </summary>
    private static readonly string[] PrivateResources =
        ["sql", "pantrycooks", "cache", "storage", "blobs", "messaging", "mail", "clamav", .. CommandQueues];

    [Theory]
    [InlineData("ssr")]
    [InlineData("web")]
    public void Neither_web_host_is_given_a_private_resource(string name)
    {
        // No database, cache, Service Bus, object storage, signing key or session. The SSR host renders public
        // content and never acts as a user; the web host serves a bundle, and everything the signed-in app
        // reads it reads through the gateway (.claude/rules/aspire.md, auth.md, seo-ssr.md).
        Assert.Empty(model.ReferencesOf(name).Intersect(PrivateResources, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ssr")]
    [InlineData("web")]
    public async Task Neither_web_host_is_handed_a_private_value_in_its_environment(string name)
    {
        // The reference test above reads the model's relationships, and a value put straight into the
        // environment creates none: `WithEnvironment("ConnectionStrings__pantrycooks", database)` would pass it
        // and hand over the database anyway. So the environment is resolved and read as well. In publish mode a
        // value that comes from another resource is still an expression naming that resource, so this says
        // where each value comes from without resolving a single secret.
        var resolved = await ExecutionConfigurationBuilder.Create(model.Resource(name))
            .WithEnvironmentVariablesConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish),
                NullLogger.Instance,
                TestContext.Current.CancellationToken);

        var offenders = resolved.EnvironmentVariables
            .Where(variable => PrivateResources.Any(resource =>
                variable.Value.Contains($"{{{resource}.", StringComparison.OrdinalIgnoreCase))
                || variable.Value.Contains("password", StringComparison.OrdinalIgnoreCase)
                || variable.Value.Contains("connectionstring", StringComparison.OrdinalIgnoreCase)
                || variable.Value.Contains("signingkey", StringComparison.OrdinalIgnoreCase))
            .Select(variable => $"{variable.Key}={variable.Value}")
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_ssr_host_reads_recipes_and_search_directly_and_waits_for_neither()
    {
        // The recipe page (RP.1.10) renders from Recipes' anonymous public read, found by service discovery and
        // called directly, not back through the gateway (.claude/rules/seo-ssr.md). A reference only: no service
        // credential, so the host never mints or holds a token, and no wait, because a page whose service is down
        // is a 503 rather than a host that will not start (.claude/rules/services.md, "Operation"). A page that
        // renders another service's read adds that service here in its own prompt: the search page (RP.1.13) reads
        // Search's, the recipe page reads Community's ratings and published reviews (CM-03, RP.3.7), and a
        // contributor's page reads Editorial's (ED-09, RP.4.3), and a recipe's and an article's affiliate links are
        // Commerce's (GR-09, RP.4.6).
        var parameters = model.NamesOf<ParameterResource>();
        Assert.Equal(
            ["commerce-api", "community-api", "editorial-api", "recipes-api", "search-api"],
            model.ReferencesOf("ssr").Except(parameters, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(
            model.ReferencesOf("ssr"),
            name => name.StartsWith("service-credential-", StringComparison.Ordinal));
        var waits = model.Resource("ssr").Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name).ToList();
        Assert.DoesNotContain("recipes-api", waits);
        Assert.DoesNotContain("search-api", waits);
        Assert.DoesNotContain("community-api", waits);
        Assert.DoesNotContain("editorial-api", waits);
        Assert.DoesNotContain("commerce-api", waits);
    }

    [Fact]
    public async Task A_clean_clone_is_not_indexable_and_names_no_canonical_origin()
    {
        // RP.1.12 (PC-171, PC-172): indexing is opt-in, so robots.txt asks every crawler to stay out of anything
        // that has not turned it on, and with no canonical origin a page uses the address it was asked on.
        var environment = await EnvironmentOf("ssr");

        Assert.Equal("off", environment["SSR_INDEXING"]);
        Assert.Equal(string.Empty, environment["SSR_CANONICAL_ORIGIN"]);
    }

    [Fact]
    public async Task A_clean_clone_has_no_ads_and_both_hosts_that_act_on_the_address_are_given_one_value()
    {
        // MN-01, RP.4.7: Commerce answers the slots with it and the gateway's policy allows its origin, so two values
        // would be slots the browser refuses to fill.
        Assert.Equal(string.Empty, (await EnvironmentOf("commerce-api"))["Ads__FrameUrl"]);
        Assert.Equal(string.Empty, (await EnvironmentOf("gateway"))["Ads__FrameUrl"]);
    }

    /// <summary>Every service Api the AppHost declares, by the <c>-api</c> suffix every one carries.</summary>
    private IReadOnlyList<string> ServiceApis => model.Model.Resources
        .Select(resource => resource.Name)
        .Where(name => name.EndsWith("-api", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .ToList();

    [Fact]
    public void The_gateway_fronts_the_two_web_hosts_and_every_service_and_keeps_its_sessions_in_the_cache()
    {
        // `cache` holds the browser session's tickets and the key ring its cookie is protected with (RP.0.5,
        // .claude/rules/auth.md); nothing else private is the gateway's.
        Assert.NotEmpty(ServiceApis);
        // Parameters handed to it (the signing key, each service's credential) are references too; this is about
        // the hosts it routes to.
        var parameters = model.NamesOf<ParameterResource>();
        Assert.Equal(
            new[] { "cache", "ssr", "web" }.Concat(ServiceApis).Order(StringComparer.Ordinal),
            model.ReferencesOf("gateway").Except(parameters, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Contains("cache", model.Resource("gateway").Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name));
    }

    [Fact]
    public async Task Only_identity_and_household_are_given_the_mail_server_and_their_links_lead_to_the_gateway()
    {
        // Until the Notifications service exists, account email is Identity's (PC-33) and an invitation is Household's
        // (AC-02, RP.5.1, PC-412), and nobody else sends anything. A link in an email can only lead somewhere a browser
        // can reach: the gateway.
        var givenMail = model.Model.Resources
            .Select(resource => resource.Name)
            .Where(name => model.ReferencesOf(name).Contains("mail", StringComparer.Ordinal))
            .ToList();

        Assert.Equal(["household-api", "identity-api"], givenMail.Order(StringComparer.Ordinal));
        Assert.Contains("{gateway.bindings.https.", (await EnvironmentOf("identity-api"))["AccountMessages__LinkBaseUrl"], StringComparison.Ordinal);
        Assert.Contains("{gateway.bindings.https.", (await EnvironmentOf("household-api"))["InvitationMail__LinkBaseUrl"], StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_gateway_and_household_are_given_the_cache()
    {
        // The gateway keeps the browser session's tickets and its cookie's key ring there (RP.0.5); Household uses it as
        // the backplane for a household's live lists, so two instances of that service reach one household's open pages
        // (SL-06, NF-05, RP.5.7, `.claude/rules/aspire.md`). No other service holds a cache of its own yet, and one that
        // does arrives with its own prompt.
        var givenCache = model.Model.Resources
            .Select(resource => resource.Name)
            .Where(name => model.ReferencesOf(name).Contains("cache", StringComparer.Ordinal))
            .ToList();

        Assert.Equal(["gateway", "household-api"], givenCache.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_gateways_token_endpoint_is_internal()
    {
        // Services fetch service tokens from it; a browser must not be able to reach it at all
        // (.claude/rules/auth.md). Only its public endpoints are external.
        var endpoints = model.Resource("gateway").Annotations.OfType<EndpointAnnotation>().ToList();
        var internalEndpoint = Assert.Single(endpoints, endpoint => endpoint.Name == "internal");

        Assert.False(internalEndpoint.IsExternal);
        Assert.Contains(endpoints, endpoint => endpoint.IsExternal);
    }

    [Fact]
    public void Every_service_waits_for_its_data_and_messaging_and_never_for_another_service()
    {
        // A service starts degraded and recovers rather than waiting on a neighbour (.claude/rules/aspire.md,
        // "Dependency order").
        foreach (var service in ServiceApis)
        {
            var waits = model.Resource(service).Annotations.OfType<WaitAnnotation>()
                .Select(wait => wait.Resource.Name).ToList();

            Assert.Contains("migrations", waits);
            Assert.Contains("pantrycooks", waits);
            Assert.Contains("messaging", waits);
            Assert.DoesNotContain(waits, wait => wait.EndsWith("-api", StringComparison.Ordinal) || wait == "gateway");
            Assert.NotEmpty(model.Resource(service).Annotations.OfType<HealthCheckAnnotation>());
        }
    }

    [Fact]
    public async Task Only_the_gateway_holds_the_signing_key_and_every_service_its_own_credential()
    {
        foreach (var name in new[] { "gateway", "ssr", "web" }.Concat(ServiceApis))
        {
            var environment = await EnvironmentOf(name);
            var holdsSigningKey = environment.Values.Any(value =>
                value.Contains("{internal-token-signing-key.", StringComparison.Ordinal));

            Assert.Equal(name == "gateway", holdsSigningKey);
        }

        foreach (var service in ServiceApis)
        {
            var credential = $"service-credential-{service[..^"-api".Length]}";
            var environment = await EnvironmentOf(service);

            Assert.Equal($"{{{credential}.value}}", environment["ServiceIdentity__Secret"]);
            Assert.DoesNotContain(environment, variable =>
                variable.Value.Contains("{service-credential-", StringComparison.Ordinal) && variable.Key != "ServiceIdentity__Secret");
        }
    }

    [Fact]
    public async Task The_gateway_mints_service_tokens_only_along_the_calls_the_app_host_declares()
    {
        // Each declared edge is both a reference (service discovery) and an allowed audience at the gateway; a
        // reference without an allowance would fail at runtime, and an allowance without one would be unused trust.
        var allowed = (await EnvironmentOf("gateway"))
            .Where(variable => variable.Key.StartsWith("InternalTokens__AllowedAudiences__", StringComparison.Ordinal))
            .Select(variable => $"{variable.Key.Split("__")[2]}->{variable.Value}")
            .Order(StringComparer.Ordinal)
            .ToList();

        var referenced = ServiceApis
            .SelectMany(caller => model.ReferencesOf(caller)
                .Where(reference => reference.EndsWith("-api", StringComparison.Ordinal))
                .Select(callee => $"{caller[..^"-api".Length]}->{callee[..^"-api".Length]}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Recipes reads Catalog's taxonomy and ingredients when it starts, to backfill its projections (RP.1.6, PC-130);
        // Search reads Catalog's for the same reason, and Recipes' published recipes while its copy is empty (RP.1.13,
        // PC-179); the AI service reads the queued item it was asked to score from Community (AI-07, RP.3.4) and the
        // member's own draft it was asked to read over from Recipes (AI-04, RP.3.6); and Community reads Recipes'
        // published recipes to fill the copy a rating is allowed against (CM-03, RP.3.7); and Editorial reads which
        // recipe a slug names, for the test kitchen's desk (ED-01, RP.4.2). Commerce reads Catalog's equipment and
        // ingredients when it starts, which is what an affiliate link is for (GR-09, RP.4.6). Household reads a recipe's
        // lines as the cook's page showed them, when a cook adds them to a shopping list (SL-01, RP.5.2).
        Assert.Equal(
            [
                "ai->community", "ai->recipes", "commerce->catalog", "community->recipes", "editorial->recipes",
                "household->catalog", "household->recipes", "recipes->catalog",
                "search->catalog", "search->recipes",
            ],
            allowed);

        Assert.Equal(allowed, referenced);

        // And the AI service's hops are made by its Worker, which is where the work arrives: the edge is the
        // service's, which is what the gateway mints against — a Worker carries its Api's credential — but discovery
        // has to reach the host that actually calls (AI-07, RP.3.4; AI-04, RP.3.6).
        Assert.Contains("community-api", model.ReferencesOf("ai-worker"), StringComparer.Ordinal);
        Assert.Contains("recipes-api", model.ReferencesOf("ai-worker"), StringComparer.Ordinal);
    }

    private async Task<IReadOnlyDictionary<string, string>> EnvironmentOf(string name)
    {
        var resolved = await ExecutionConfigurationBuilder.Create(model.Resource(name))
            .WithEnvironmentVariablesConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish),
                NullLogger.Instance,
                TestContext.Current.CancellationToken);

        return resolved.EnvironmentVariables.ToDictionary(variable => variable.Key, variable => variable.Value);
    }

    [Fact]
    public void Every_subscription_is_its_consumers_own_and_filtered_to_the_types_it_handles()
    {
        // One subscription per consuming service, named for it, with a correlation rule per event type
        // (.claude/rules/messaging.md, "Topology"), and Service Bus's own dead-lettering after ten deliveries.
        var subscriptions = model.Model.Resources.OfType<AzureServiceBusSubscriptionResource>().ToList();

        foreach (var subscription in subscriptions)
        {
            Assert.Equal($"{subscription.Parent.Name}-{subscription.SubscriptionName}", subscription.Name);
            Assert.Contains(subscription.SubscriptionName + "-api", ServiceApis);
            Assert.EndsWith("-events", subscription.Parent.TopicName, StringComparison.Ordinal);
            Assert.Equal(10, subscription.MaxDeliveryCount);
            Assert.True(subscription.DeadLetteringOnMessageExpiration);
            Assert.NotEmpty(subscription.Rules);
            Assert.All(subscription.Rules, rule =>
            {
                Assert.Equal(AzureServiceBusFilterType.CorrelationFilter, rule.FilterType);
                Assert.Matches(
                    @"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.v\d+$",
                    rule.CorrelationFilter!.Properties["EventType"].ToString());
            });
        }
    }

    [Fact]
    public async Task Only_media_is_given_object_storage_and_the_malware_scanner()
    {
        // Media owns every byte of every picture (.claude/rules/media.md), and it is the one service that scans
        // what arrives. Another host holding either would be a second way to the bytes.
        var givenBlobs = model.Model.Resources
            .Select(resource => resource.Name)
            .Where(name => model.ReferencesOf(name).Contains("blobs", StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["media-api", "media-worker"], givenBlobs);

        var scanner = (await EnvironmentOf("media-api"))["Media__Scanner__Endpoint"];
        Assert.Contains("{clamav.bindings.clamd.", scanner, StringComparison.Ordinal);

        foreach (var name in new[] { "gateway", "ssr", "web", "identity-api", "catalog-api", "media-worker" })
        {
            Assert.DoesNotContain(
                (await EnvironmentOf(name)).Values,
                value => value.Contains("{clamav.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_worker_shares_its_services_identity_and_serves_no_requests()
    {
        // A Worker is the same service, so it presents the same credential; it has no endpoint, because it answers
        // no request (.claude/rules/services.md).
        var worker = model.Resource("media-worker");

        Assert.Empty(worker.Annotations.OfType<EndpointAnnotation>());
        Assert.Contains("pantrycooks", model.ReferencesOf("media-worker"), StringComparer.Ordinal);
        Assert.Contains("messaging", model.ReferencesOf("media-worker"), StringComparer.Ordinal);
        Assert.Contains("service-credential-media", model.ReferencesOf("media-worker"), StringComparer.Ordinal);

        var waits = worker.Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name).ToList();
        Assert.Contains("migrations", waits);
        Assert.DoesNotContain(waits, wait => wait.EndsWith("-api", StringComparison.Ordinal) || wait == "gateway");
    }

    [Fact]
    public void Every_subscription_is_named_for_its_consumer_and_filtered_to_what_that_consumer_handles()
    {
        // Identity tells the services that hold account data to erase it and completes the deletion on their
        // answers (PC-53: Media, Recipes, Catalog since the admin audit log names who changed an ingredient (RP.3.1),
        // Community since the moderation queue names who submitted and who decided (RP.3.2), and the AI service,
        // whose every row is one account's own (RP.3.3)); Recipes reads a
        // finished picture (RP.1.2) and Catalog's taxonomy terms (RP.1.6) into its own projections, and acts on
        // Community's decisions (RP.3.2); and Editorial answers the deletion too, because it holds who wrote each piece
        // of editorial content (AD-01, RP.4.1) and Recipes reads the test kitchen's verdict on a recipe from it
        // (ED-01, RP.4.2). No topic exists without a subscriber (PC-18), and no subscription receives an event its
        // consumer does not handle.
        var subscriptions = model.Model.Resources.OfType<AzureServiceBusSubscriptionResource>()
            .Select(subscription => $"{subscription.Parent.TopicName}/{subscription.SubscriptionName}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            [
                "ai-events/community", "ai-events/identity", "ai-events/recipes",
                "catalog-events/commerce", "catalog-events/household", "catalog-events/identity", "catalog-events/recipes",
                "catalog-events/search",
                "commerce-events/identity",
                "community-events/identity", "community-events/recipes", "community-events/search",
                "editorial-events/identity", "editorial-events/recipes",
                "household-events/identity",
                "identity-events/ai", "identity-events/catalog", "identity-events/commerce", "identity-events/community",
                "identity-events/editorial", "identity-events/household", "identity-events/media",
                "identity-events/recipes",
                "media-events/community", "media-events/identity", "media-events/recipes",
                "recipes-events/community", "recipes-events/identity", "recipes-events/search",
            ],
            subscriptions);

        foreach (var (topic, consumer, eventTypes) in new (string Topic, string Consumer, string[] EventTypes)[]
        {
            // Every service that holds an account's data is told to erase it, and every one answers (PC-53, PC-101,
            // and Catalog since RP.3.1's audit log names who changed an ingredient).
            ("identity-events", "media", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "recipes", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "catalog", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "community", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "ai", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "editorial", ["Identity.AccountDeletionRequested.v1"]),
            ("identity-events", "commerce", ["Identity.AccountDeletionRequested.v1"]),
            ("commerce-events", "identity", ["Commerce.AccountDataErased.v1"]),

            // Household is told of an account being made as well, which is when it gives the account its personal
            // household (AC-02, RP.5.1).
            ("identity-events", "household", ["Identity.AccountDeletionRequested.v1", "Identity.AccountRegistered.v1"]),
            ("household-events", "identity", ["Household.AccountDataErased.v1"]),

            // And Commerce reads what an affiliate link is for: Catalog's equipment and ingredients (GR-09, RP.4.6).
            ("catalog-events", "commerce", ["Catalog.IngredientChanged.v1", "Catalog.TaxonomyTermChanged.v1"]),

            // And Household keeps an ingredient's aisle, which a shopping list groups by (SL-04, RP.5.4).
            ("catalog-events", "household", ["Catalog.IngredientChanged.v1"]),
            ("media-events", "identity", ["Media.AccountDataErased.v1"]),
            ("recipes-events", "identity", ["Recipes.AccountDataErased.v1"]),
            ("editorial-events", "identity", ["Editorial.AccountDataErased.v1"]),

            // And the test kitchen's verdict goes to Recipes alone, on its own subscription, so a deletion answer
            // meant for Identity is not delivered to Recipes and a verdict is not delivered to Identity (ED-01,
            // RP.4.2).
            ("editorial-events", "recipes", ["Editorial.RecipeTested.v1"]),

            // Catalog's answer goes to Identity alone, on its own subscription, so Catalog's reference data is not
            // delivered to Identity and its erasure answers are not delivered to Recipes or Search (RP.3.1).
            ("catalog-events", "identity", ["Catalog.AccountDataErased.v1"]),

            // And Community's, likewise: a moderator's decisions are not delivered to Identity, and Identity's
            // deletion messages are not delivered to Recipes on Community's own topic (RP.3.2).
            ("community-events", "identity", ["Community.AccountDataErased.v1"]),

            // And the AI service's answer, which is the only thing on `ai-events` with a subscriber: its two task
            // events have none until the first capability's asking service reads them (RP.3.3, RP.3.4).
            ("ai-events", "identity", ["Ai.AccountDataErased.v1"]),

            // Community's first subscriber: a submitted recipe is published or hidden on its decision, and only the
            // service that owns the recipe changes its state (RP.3.2, AD-02).
            ("community-events", "recipes", ["Community.ModerationDecided.v1"]),

            // And the moderation queue's own way in: a recipe its author submitted (RP.3.2), with the publications
            // and removals Community's copy of the public recipes is kept by (CM-03, RP.3.7).
            ("recipes-events", "community",
                ["Recipes.RecipeHidden.v1", "Recipes.RecipeSubmitted.v1", "Recipes.RecipeVersionPublished.v1"]),

            // And every card's stars: Community's rating figures, which Search copies and indexes (CM-03, RP.3.7).
            ("community-events", "search", ["Community.RecipeRatingChanged.v1"]),

            // Recipes' own subscription on Media's topic, so Media's pictures are not delivered to Identity and
            // Media's erasure answers are not delivered to Recipes.
            ("media-events", "recipes", ["Media.MediaReady.v1"]),

            // And Community's, for the photographs on an "I made it" check-in (CM-04, RP.3.8): the same one event,
            // on a subscription of its own, because each consumer keeps the projection it needs and neither is
            // delivered the other's.
            ("media-events", "community", ["Media.MediaReady.v1"]),

            // Catalog's first subscriber: Recipes' projections of the managed taxonomy (RP.1.6) and of the canonical
            // ingredients its parser matches against (RP.1.8, PC-141). One correlation rule per type, ORed.
            ("catalog-events", "recipes", ["Catalog.IngredientChanged.v1", "Catalog.TaxonomyTermChanged.v1"]),

            // Search's index (RP.1.13): every published recipe as it now stands (PC-178), and Catalog's terms (a recipe's
            // tags) and ingredients (the synonyms, PC-180). The view leaderboard the trending row is ranked from is
            // Recipes' too (RP.1.17, PC-202), on the same subscription.
            // RecipeHidden is on the same subscription since RP.3.2: a recipe that has left the public leaves the
            // index, the hubs and the home feed with it.
            ("recipes-events", "search",
                ["Recipes.RecipeHidden.v1", "Recipes.RecipeVersionPublished.v1", "Recipes.RecipeViewsRanked.v1"]),
            ("catalog-events", "search", ["Catalog.IngredientChanged.v1", "Catalog.TaxonomyTermChanged.v1"]),

            // The AI service's capabilities answer their own asking service, each on its own subscription, so a
            // moderation score is not delivered to Recipes and a cook's proposals are not delivered to Community.
            // Ai.AiTaskFailed is on both: each consumer ignores a kind that is not its own (AI-07, RP.3.4; AI-04,
            // RP.3.6).
            ("ai-events", "community", ["Ai.AiTaskFailed.v1", "Ai.ModerationScored.v1"]),
            ("ai-events", "recipes",
                [
                    "Ai.AiTaskFailed.v1", "Ai.RecipeLineParsesProposed.v1", "Ai.RecipeNutritionEstimated.v1",
                    "Ai.RecipeTagsProposed.v1",
                ]),
        })
        {
            var subscription = model.Model.Resources.OfType<AzureServiceBusSubscriptionResource>()
                .Single(candidate => candidate.Parent.TopicName == topic && candidate.SubscriptionName == consumer);

            Assert.Equal(
                eventTypes,
                subscription.Rules
                    .Select(rule => rule.CorrelationFilter!.Properties["EventType"].ToString()!)
                    .Order(StringComparer.Ordinal));

            // None is ordered: an account is deleted once, an answer is one fact, a picture becomes ready once, and a
            // term or an ingredient carries its own version for the projection to order by.
            Assert.False(subscription.RequiresSession);
        }
    }

    [Fact]
    public void Every_command_queue_dead_letters_after_ten_deliveries()
    {
        foreach (var queue in model.Model.Resources.OfType<AzureServiceBusQueueResource>())
        {
            Assert.Equal(10, queue.MaxDeliveryCount);
            Assert.True(queue.DeadLetteringOnMessageExpiration);
        }
    }

    [Fact]
    public void Only_a_service_or_the_migration_service_is_given_the_database()
    {
        // Every service works in its own schema of this one database (.claude/rules/services.md), and the
        // migration service is what applies their migrations. The gateway and the two web hosts never hold it:
        // the browser's requests reach data through a service's API. Stated as the rule rather than as today's
        // list, so adding Identity in RP.0.5 does not fail this test.
        var offenders = model.Model.Resources
            .Where(resource => model.ReferencesOf(resource.Name).Contains("pantrycooks", StringComparer.Ordinal))
            .Select(resource => resource.Name)
            .Where(name => name != "migrations" && !name.EndsWith("-api", StringComparison.Ordinal)
                && !name.EndsWith("-worker", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(offenders);
        Assert.Contains("pantrycooks", model.ReferencesOf("migrations"), StringComparer.Ordinal);
    }

    [Fact]
    public void Every_project_the_app_host_names_exists()
    {
        // Aspire 17 names projects by path rather than by a generated type (PC-15), so a typo is a string the
        // compiler cannot catch. The build resource collects every path the application model names.
        var paths = model.Model.Resources
            .SelectMany(resource => resource.Annotations.OfType<IProjectMetadata>()
                .Select(metadata => (resource.Name, metadata.ProjectPath)))
            .ToList();

        Assert.NotEmpty(paths);

        foreach (var (resourceName, path) in paths)
        {
            Assert.True(File.Exists(path), $"Resource '{resourceName}' names '{path}', which does not exist.");
        }
    }

    [Theory]
    [InlineData("gateway")]
    [InlineData("web")]
    [InlineData("ssr")]
    public void Every_http_host_is_health_checked(string name) =>
        Assert.NotEmpty(model.Resource(name).Annotations.OfType<HealthCheckAnnotation>());

    [Theory]
    [InlineData("web")]
    [InlineData("ssr")]
    public void Neither_web_host_starts_before_the_bundle_is_built(string name)
    {
        var waits = model.Resource(name).Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name);

        Assert.Contains("web-build", waits);
    }

    [Theory]
    [InlineData("sql-password")]
    [InlineData("redis-password")]
    [InlineData("internal-token-signing-key")]
    [InlineData("idempotency-fingerprint-key")]
    [InlineData("service-credential-identity")]
    [InlineData("service-credential-catalog")]
    [InlineData("service-credential-media")]
    [InlineData("service-credential-recipes")]
    public void Every_generated_credential_is_a_secret_parameter(string name)
    {
        var parameter = Assert.IsType<ParameterResource>(model.Resource(name));

        Assert.True(parameter.Secret, $"'{name}' must be declared secret.");
    }

    [Fact]
    public void The_search_load_test_runs_the_engine_the_app_host_pins()
    {
        // The budget (RP.1.14) is measured on the engine production runs: one image, named in two places, held equal.
        var image = model.Resource("search-index").Annotations.OfType<ContainerImageAnnotation>().Single();
        var workflow = Repository.Read(".github/workflows/search-load.yml");

        Assert.Equal("getmeili/meilisearch", image.Image);
        Assert.Contains($"MEILISEARCH_IMAGE: {image.Image}:{image.Tag}\n", workflow.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_is_declared_that_the_rules_do_not_name()
    {
        // The counterpart to the per-resource tests: a resource added without a prompt behind it shows up here.
        // Aspire's own bookkeeping resources are left out — the installers, rebuilders, the project build and
        // the Azure environment are machinery, not architecture.
        var declared = model.Model.Resources
            .Select(resource => resource.Name)
            .Where(name => !name.EndsWith("-installer", StringComparison.Ordinal)
                && !name.EndsWith("-rebuilder", StringComparison.Ordinal)
                && !name.StartsWith("__", StringComparison.Ordinal)
                && name != "azure-environment"
                && name != "messaging-mssql")
            .Order(StringComparer.Ordinal)
            .ToList();

        string[] expected =
        [
            "blobs", "cache", "gateway", "idempotency-fingerprint-key", "internal-token-signing-key", "messaging",
            "migrations", "pantrycooks", "redis-password", "sql", "sql-password", "ssr", "storage", "web", "web-build",
            .. CommandQueues,

            // Identity (RP.0.5), its credential, and the local mail server its account email goes to (PC-33).
            "identity-api", "mail", "service-credential-identity",

            // Catalog (RP.0.9) and its credential: nothing beyond what every service is given.
            "catalog-api", "service-credential-catalog",

            // Media (RP.1.1): the photo pipeline, the first service with a Worker of its own, the only one given
            // object storage, and the malware scanner every upload passes through (.claude/rules/media.md).
            "media-api", "media-worker", "service-credential-media", "clamav",

            // Recipes (RP.1.2) and its credential: the recipe library, using nothing beyond what every service is
            // given. A recipe's pictures are Media's bytes, named by id.
            "recipes-api", "service-credential-recipes",

            // Search (RP.1.13): its Api, its Worker, its credential, and the engine only it is given, with the master key
            // its two hosts authenticate with (PC-176).
            "search-api", "search-worker", "service-credential-search", "search-index", "search-index-master-key",

            // Community (RP.3.2) and its credential: the moderation queue, using nothing beyond what every service is
            // given. What it judges stays in the service that owns it; the queue holds only what a row shows.
            "community-api", "service-credential-community",

            // Editorial (AD-01, RP.4.1): its Api, its Worker — scheduled publishing is a clock and a write, and
            // neither belongs on a request thread — and its credential. Nothing beyond what every service is given.
            "editorial-api", "editorial-worker", "service-credential-editorial",

            // Commerce (GR-09, RP.4.6) and its credential: affiliate links, using nothing beyond what every service is
            // given. No affiliate programme is called, so there is no key and no switch.
            "commerce-api", "service-credential-commerce",

            // Household (AC-02, RP.5.1) and its credential: beyond what every service is given, the mail server its
            // invitations go through, and the cache, which is the backplane for its live lists (SL-06, RP.5.7).
            "household-api", "service-credential-household",

            // The AI service (RP.3.3): its Api, its Worker — a model call takes seconds and never belongs on a request
            // thread — its credential, and the two model deployments both hosts are given, each one connection string
            // the AppHost composed from the parameters a developer supplied.
            "ai-api", "ai-worker", "service-credential-ai",
            "chat", "embeddings",
            "azure-openai-endpoint", "azure-openai-key", "azure-openai-chat-deployment",
            "azure-openai-embeddings-deployment",

            // Six topics, each with its first subscription (PC-18): an account's deletion, which Media, Recipes,
            // Catalog, Community and the AI service all erase for and all answer (PC-53, PC-101, RP.3.1, RP.3.2,
            // RP.3.3), Recipes' own subscription for a finished picture (RP.1.2), Catalog's taxonomy, which Recipes
            // projects (RP.1.6), Community's decisions, which Recipes acts on (RP.3.2), and the AI service's first
            // capability's answer, which Community stores beside the item it asked about (AI-07, RP.3.4).
            "identity-events", "identity-events-media", "identity-events-recipes", "identity-events-catalog",
            "identity-events-community", "identity-events-ai",
            "media-events", "media-events-identity", "media-events-recipes", "media-events-community",
            "recipes-events", "recipes-events-identity", "recipes-events-search", "recipes-events-community",
            "catalog-events", "catalog-events-recipes", "catalog-events-search", "catalog-events-identity",
            "community-events", "community-events-recipes", "community-events-identity", "community-events-search",
            "ai-events", "ai-events-identity", "ai-events-community",

            // And Recipes reads the three submission-assist answers, which is the second capability's asking service
            // (AI-04, RP.3.6).
            "ai-events-recipes",

            // And Editorial's own topic, with Identity as its first subscriber: it holds who wrote each piece, so it
            // answers an account's deletion (AD-01, RP.4.1). Editorial.ArticlePublished is RP.4.4's, with the public
            // page that reads it. Recipes' own subscription carries the test kitchen's verdict on a recipe, which is
            // the one way a recipe becomes tested (ED-01, RP.4.2).
            "editorial-events", "editorial-events-identity", "editorial-events-recipes", "identity-events-editorial",

            // And Commerce's (GR-09, RP.4.6): its answer to a deletion, and its copy of Catalog's equipment and
            // ingredients.
            "commerce-events", "commerce-events-identity", "identity-events-commerce", "catalog-events-commerce",

            // And Household's (AC-02, RP.5.1): its answer to a deletion, and Identity's word of an account made or
            // deleted.
            "household-events", "household-events-identity", "identity-events-household",

            // And its copy of Catalog's ingredients, whose aisles a shopping list groups by (SL-04, RP.5.4).
            "catalog-events-household",
        ];

        Assert.Equal(expected.Order(StringComparer.Ordinal), declared);
    }
}
