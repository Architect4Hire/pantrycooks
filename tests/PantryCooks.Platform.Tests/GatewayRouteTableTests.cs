extern alias Gateway;

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gateway::PantryCooks.Gateway.Edge;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The gateway's YARP route table (<c>.claude/rules/gateway.md</c>, "Routing" and "Edge policy"). The table is
/// configuration, so the rules about it are read from the configuration rather than from the code that loads it.
/// </summary>
/// <remarks>
/// A route added to a service is added to this table in the same change, so these tests grow with it: each new
/// route has to strip the same client-supplied credentials and forwarding headers as the two that exist now.
/// </remarks>
public class GatewayRouteTableTests
{
    private const string ConfigurationPath = "src/Gateway/PantryCooks.Gateway/appsettings.json";

    /// <summary>
    /// Headers a caller may send that the edge replaces with trusted values, or drops outright, before
    /// anything is forwarded.
    /// </summary>
    private static readonly string[] HeadersEveryRouteRemoves =
    [
        "Authorization",
        "Cookie",
        "Forwarded",
        "X-Real-IP",
        "X-Forwarded-Port",
        "X-Forwarded-Prefix",
    ];

    private static JsonNode ReverseProxy => JsonNode.Parse(
        Repository.Read(ConfigurationPath),
        documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!["ReverseProxy"]!;

    public static TheoryData<string> RouteNames()
    {
        var data = new TheoryData<string>();
        foreach (var route in ReverseProxy["Routes"]!.AsObject())
        {
            data.Add(route.Key);
        }

        return data;
    }

    [Fact]
    public void There_is_at_least_one_route_and_every_one_names_a_cluster_that_exists()
    {
        var routes = ReverseProxy["Routes"]!.AsObject();
        var clusters = ReverseProxy["Clusters"]!.AsObject().Select(cluster => cluster.Key).ToList();

        Assert.NotEmpty(routes);

        foreach (var (name, route) in routes)
        {
            var clusterId = route!["ClusterId"]!.GetValue<string>();
            Assert.Contains(clusterId, clusters, StringComparer.Ordinal);
            Assert.NotNull(name);
        }
    }

    [Theory]
    [MemberData(nameof(RouteNames))]
    public void A_route_strips_every_credential_and_forwarding_header_a_caller_can_send(string routeName)
    {
        var transforms = Transforms(routeName);

        var removed = transforms
            .Where(transform => transform!["RequestHeaderRemove"] is not null)
            .Select(transform => transform!["RequestHeaderRemove"]!.GetValue<string>())
            .ToList();

        foreach (var header in HeadersEveryRouteRemoves)
        {
            Assert.Contains(header, removed, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [MemberData(nameof(RouteNames))]
    public void A_route_sets_the_forwarding_headers_it_sends_rather_than_appending_to_a_callers(string routeName)
    {
        // "Set" replaces; "Append" would let a caller's own value through in front of the trusted one.
        var forwarded = Assert.Single(Transforms(routeName), transform => transform!["X-Forwarded"] is not null);

        Assert.Equal("Set", forwarded!["X-Forwarded"]!.GetValue<string>());
        Assert.Equal("Set", forwarded["Proto"]!.GetValue<string>());
        Assert.Equal("Set", forwarded["Host"]!.GetValue<string>());
        Assert.Equal("Off", forwarded["Prefix"]!.GetValue<string>());
    }

    [Fact]
    public void The_public_route_sends_the_ssr_host_no_visitor_address()
    {
        // The SSR host renders public content and has no use for who asked (.claude/rules/gateway.md): it gets
        // the host and scheme it needs to write its own canonical URL, and nothing else.
        var forwarded = Assert.Single(Transforms("public"), transform => transform!["X-Forwarded"] is not null);

        Assert.Equal("Remove", forwarded!["For"]!.GetValue<string>());
    }

    [Fact]
    public void Every_api_route_names_the_service_it_belongs_to_and_limits_how_often_it_may_be_called()
    {
        // A route that belongs to a service names it in Metadata.Service, which is the audience of the user
        // token the gateway attaches; a route without one is given no token (.claude/rules/gateway.md,
        // "Routing"). An /api route with no rate-limit policy is unlimited, which no route should be.
        foreach (var (name, route) in ReverseProxy["Routes"]!.AsObject())
        {
            var path = route!["Match"]!["Path"]!.GetValue<string>();
            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var service = route["Metadata"]?["Service"]?.GetValue<string>();
            Assert.False(string.IsNullOrWhiteSpace(service), $"Route '{name}' ('{path}') names no service.");

            var policy = route["RateLimiterPolicy"]?.GetValue<string>();
            Assert.False(string.IsNullOrWhiteSpace(policy), $"Route '{name}' ('{path}') has no rate-limit policy.");
        }
    }

    [Fact]
    public void Every_rate_limit_policy_a_route_names_is_one_the_edge_registers()
    {
        // A route naming a policy the limiter does not have is a route with no limit at all, and the table is
        // configuration while the policies are code: only a test holds the two together.
        var registered = typeof(EdgePolicy)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(registered);

        foreach (var (name, route) in ReverseProxy["Routes"]!.AsObject())
        {
            if (route!["RateLimiterPolicy"]?.GetValue<string>() is { } policy)
            {
                Assert.Contains(policy, registered, StringComparer.Ordinal);
                Assert.NotNull(name);
            }
        }
    }

    [Fact]
    public void An_api_route_that_carries_a_session_strips_the_antiforgery_header_a_caller_sent()
    {
        // The gateway validates the token itself and forwards nothing: a service never sees X-XSRF-TOKEN.
        foreach (var (name, route) in ReverseProxy["Routes"]!.AsObject())
        {
            var path = route!["Match"]!["Path"]!.GetValue<string>();
            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var removed = Transforms(name)
                .Where(transform => transform!["RequestHeaderRemove"] is not null)
                .Select(transform => transform!["RequestHeaderRemove"]!.GetValue<string>())
                .ToList();

            Assert.Contains("X-XSRF-TOKEN", removed, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Every_api_route_carries_the_same_header_transforms_as_the_others()
    {
        // The transform block is copied per route, because YARP configures each route on its own. Copies drift:
        // a route added later can quietly keep one header the others strip. This holds them identical, so a
        // deliberate difference has to be made here as well as there.
        var apiRoutes = ReverseProxy["Routes"]!.AsObject()
            .Where(route => route.Value!["Match"]!["Path"]!.GetValue<string>()
                .StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(apiRoutes);

        var first = apiRoutes[0];
        var expected = Transforms(first.Key).Select(transform => transform!.ToJsonString()).ToList();

        foreach (var (name, _) in apiRoutes.Skip(1))
        {
            Assert.Equal(expected, Transforms(name).Select(transform => transform!.ToJsonString()).ToList());
        }
    }

    [Fact]
    public void No_route_sends_a_browser_to_an_internal_endpoint()
    {
        // Internal service-to-service routes are never routed from browsers (.claude/rules/gateway.md).
        foreach (var (name, route) in ReverseProxy["Routes"]!.AsObject())
        {
            var path = route!["Match"]!["Path"]!.GetValue<string>();

            Assert.False(
                path.StartsWith("/internal", StringComparison.OrdinalIgnoreCase),
                $"Route '{name}' matches '{path}'.");
        }
    }

    [Fact]
    public void Every_destination_is_resolved_by_service_discovery()
    {
        foreach (var (clusterName, cluster) in ReverseProxy["Clusters"]!.AsObject())
        {
            foreach (var (destinationName, destination) in cluster!["Destinations"]!.AsObject())
            {
                var address = destination!["Address"]!.GetValue<string>();

                Assert.True(
                    address.StartsWith("http://", StringComparison.Ordinal)
                    || address.StartsWith("https://", StringComparison.Ordinal)
                    || address.StartsWith("https+http://", StringComparison.Ordinal),
                    $"{clusterName}/{destinationName} is '{address}'.");

                // A resource name, not a host and port: the AppHost owns the address (.claude/rules/aspire.md).
                Assert.DoesNotContain(":", address.Split("//")[1], StringComparison.Ordinal);
            }
        }
    }

    private static List<JsonNode?> Transforms(string routeName) =>
        [.. ReverseProxy["Routes"]![routeName]!["Transforms"]!.AsArray()];
}
