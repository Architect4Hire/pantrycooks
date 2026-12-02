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
        ["sql", "pantrycooks", "cache", "storage", "blobs", "messaging", .. CommandQueues];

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
    public void The_gateway_fronts_the_two_web_hosts_and_nothing_else_yet()
    {
        // It takes `cache` when it owns a browser session (RP.0.5) and a service when that service owns a
        // route; a resource waits only for what it uses (.claude/rules/aspire.md).
        Assert.Equal(["ssr", "web"], model.ReferencesOf("gateway").Order(StringComparer.Ordinal));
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
    public void Every_generated_credential_is_a_secret_parameter(string name)
    {
        var parameter = Assert.IsType<ParameterResource>(model.Resource(name));

        Assert.True(parameter.Secret, $"'{name}' must be declared secret.");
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
            "blobs", "cache", "gateway", "messaging", "migrations", "pantrycooks", "redis-password", "sql",
            "sql-password", "ssr", "storage", "web", "web-build", .. CommandQueues,
        ];

        Assert.Equal(expected.Order(StringComparer.Ordinal), declared);
    }
}
