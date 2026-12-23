extern alias Gateway;

using System.Text.Json;
using System.Text.Json.Nodes;
using Gateway::PantryCooks.Gateway.Edge;
using Microsoft.AspNetCore.Http;
using Gateway::PantryCooks.Gateway.Sessions;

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

    /// <summary>
    /// A route that writes the account's consent must ask for the session refresh, or the consent claim on the user
    /// tokens the gateway mints would stay out of date for up to the revalidation interval (RP.0.11, PC-76).
    /// </summary>
    [Fact]
    public void Every_route_that_writes_consent_asks_for_the_session_refresh()
    {
        var consentRoutes = ReverseProxy["Routes"]!.AsObject()
            .Where(route => route.Value!["Match"]!["Path"]!.GetValue<string>()
                .Contains("/consent", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(consentRoutes);

        foreach (var (name, route) in consentRoutes)
        {
            // The policy route is a public read of the words, not a write of anybody's answer.
            if (route!["Match"]!["Path"]!.GetValue<string>().Contains("consent-policy", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Null(route["Metadata"]?[SessionRefresh.MetadataKey]);
                continue;
            }

            Assert.Equal("true", route["Metadata"]?[SessionRefresh.MetadataKey]?.GetValue<string>());
        }
    }

    /// <summary>
    /// A hub's upgrade is authenticated at the edge (SL-06, RP.5.7): the gateway reads the session on its path, so the
    /// route's own transform has a principal to mint a user token from. Without this the hub refuses every page.
    /// </summary>
    [Fact]
    public void The_session_is_read_on_every_path_a_route_asks_for_a_user_token_on()
    {
        var paths = ReverseProxy["Routes"]!.AsObject()
            .Where(route => route.Value!["Metadata"]?["Service"] is not null)
            .Select(route => route.Value!["Match"]!["Path"]!.GetValue<string>())
            .ToList();

        Assert.NotEmpty(paths);
        Assert.All(paths, path => Assert.True(
            BrowserSession.UsesSession(new DefaultHttpContext { Request = { Path = path.Replace("{**catch-all}", "x", StringComparison.Ordinal) } }.Request),
            $"The gateway does not read the session on {path}, so the route's user token would be minted from nobody."));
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

    [Theory]
    [InlineData("identity-account", "/api/v1/account/{**catch-all}")]
    [InlineData("identity-preferences", "/api/v1/me/preferences/{**catch-all}")]
    [InlineData("identity-consent", "/api/v1/me/consent/{**catch-all}")]
    [InlineData("identity-data-exports", "/api/v1/me/data-exports/{**catch-all}")]
    [InlineData("identity-consent-policy", "/api/v1/account/consent-policy")]
    public void Identitys_routes_go_to_identity_with_a_user_token_for_it(string routeName, string path)
    {
        // .claude/rules/gateway.md: `/api/v1/me/preferences`, `/api/v1/me/consent`, `/api/v1/me/data-exports`,
        // `/api/v1/account/**` → Identity.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("identity", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("identity", route["Metadata"]!["Service"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("catalog", "/api/v1/catalog/{**catch-all}", "public-read")]
    [InlineData("catalog-admin", "/api/v1/admin/catalog/{**catch-all}", "account")]
    public void Catalogs_routes_go_to_catalog_with_a_user_token_for_it(string routeName, string path, string limit)
    {
        // .claude/rules/gateway.md: `/api/v1/catalog`, `/api/v1/admin/catalog` → Catalog (RP.0.9). The public reads are
        // anyone's, on the public-read limit; the editors' routes are on the account limit.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("catalog", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("catalog", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal(limit, route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://catalog-api", ReverseProxy["Clusters"]!["catalog"]!["Destinations"]!["catalog"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("media-uploads", "/api/v1/media/uploads", "account")]
    [InlineData("media", "/api/v1/media/{**catch-all}", "public-read")]
    public void Medias_routes_go_to_media_with_a_user_token_for_it(string routeName, string path, string limit)
    {
        // .claude/rules/gateway.md: `/api/v1/media` → Media (RP.1.1). Uploading costs a scan, storage and a
        // rendering, so it is on the account limit; a rendition is a public read a page makes many of.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("media", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("media", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal(limit, route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://media-api", ReverseProxy["Clusters"]!["media"]!["Destinations"]!["media"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("recipes", "/api/v1/recipes/{**catch-all}", "public-read")]
    [InlineData("recipes-admin", "/api/v1/admin/recipes/{**catch-all}", "account")]
    [InlineData("recipes-sitemaps", "/api/v1/sitemaps/recipes/{**catch-all}", "public-read")]
    public void Recipes_routes_go_to_recipes_with_a_user_token_for_it(string routeName, string path, string limit)
    {
        // .claude/rules/gateway.md: `/api/v1/recipes`, `/api/v1/admin/recipes`, `/api/v1/sitemaps/recipes` → Recipes
        // (RP.1.2, RP.1.12). A recipe page and the recipes' sitemap are public reads anyone makes; the editors'
        // routes are on the account limit.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("recipes", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("recipes", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal(limit, route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://recipes-api", ReverseProxy["Clusters"]!["recipes"]!["Destinations"]!["recipes"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("editorial-cms", "/api/v1/admin/cms/{**catch-all}", "account")]
    [InlineData("editorial-audit", "/api/v1/admin/editorial/{**catch-all}", "account")]
    [InlineData("editorial-contributors", "/api/v1/contributors/{**catch-all}", "public-read")]
    [InlineData("editorial-articles", "/api/v1/articles/{**catch-all}", "public-read")]
    [InlineData("editorial-sitemaps", "/api/v1/sitemaps/articles/{**catch-all}", "public-read")]
    public void Editorials_routes_go_to_editorial_with_a_user_token_for_it(string routeName, string path, string limit)
    {
        // .claude/rules/gateway.md: `/api/v1/admin/cms` and `/api/v1/admin/editorial/audit` → Editorial (AD-01,
        // RP.4.1), both the desk's own and both on the account limit; `/api/v1/contributors` (ED-09, RP.4.3),
        // `/api/v1/articles` and `/api/v1/sitemaps/articles` (ED-02, RP.4.4) are its public reads — a contributor's
        // page is what a byline links to and an article's page is what the desk publishes — so anyone reads them, on
        // the public-read limit.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("editorial", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("editorial", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal(limit, route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://editorial-api", ReverseProxy["Clusters"]!["editorial"]!["Destinations"]!["editorial"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("commerce-affiliates", "/api/v1/affiliates/{**catch-all}", "public-read")]
    [InlineData("commerce-ads", "/api/v1/ads/{**catch-all}", "public-read")]
    [InlineData("commerce-admin", "/api/v1/admin/commerce/{**catch-all}", "account")]
    public void Commerces_routes_go_to_commerce_with_a_user_token_for_it(string routeName, string path, string limit)
    {
        // .claude/rules/gateway.md: `/api/v1/affiliates` → Commerce (GR-09, RP.4.6), a public read a recipe's and an
        // article's page make; `/api/v1/admin/commerce`, the desk's links and the audit log, on the account limit.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("commerce", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("commerce", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal(limit, route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://commerce-api", ReverseProxy["Clusters"]!["commerce"]!["Destinations"]!["commerce"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("household", "/api/v1/households/{**catch-all}")]
    [InlineData("household-my-invitations", "/api/v1/me/household-invitations/{**catch-all}")]
    [InlineData("household-hub", "/hubs/household/{**catch-all}")]
    public void Households_routes_go_to_household_with_a_user_token_for_it(string routeName, string path)
    {
        // .claude/rules/gateway.md: `/api/v1/households/**`, the invitations a person holds, and `/hubs/household`,
        // the household's live lists (SL-06, RP.5.7) → Household (AC-02, RP.5.1). Nothing of a household is public, so
        // all three are on the account limit. The hub's upgrade is one request like any other, so it strips the same
        // client-supplied headers and carries the same user token for this service.
        var route = ReverseProxy["Routes"]![routeName]!;

        Assert.Equal(path, route["Match"]!["Path"]!.GetValue<string>());
        Assert.Equal("household", route["ClusterId"]!.GetValue<string>());
        Assert.Equal("household", route["Metadata"]!["Service"]!.GetValue<string>());
        Assert.Equal("account", route["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("https+http://household-api", ReverseProxy["Clusters"]!["household"]!["Destinations"]!["household"]!["Address"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("editorial-sitemaps", "/api/v1/sitemaps/articles")]
    [InlineData("recipes-sitemaps", "/api/v1/sitemaps/recipes")]
    public void A_sitemap_route_takes_the_bare_path_a_crawler_file_is_built_from(string routeName, string path)
    {
        // A catch-all matches no segment at all, so the bare path is the owning service's and never falls through to
        // the SSR host's catch-all. Articles answer one file (ED-02, RP.4.4); recipes page theirs (RP.1.12).
        var template = ReverseProxy["Routes"]![routeName]!["Match"]!["Path"]!.GetValue<string>();
        var matcher = new Microsoft.AspNetCore.Routing.Template.TemplateMatcher(
            Microsoft.AspNetCore.Routing.Template.TemplateParser.Parse(template),
            new Microsoft.AspNetCore.Routing.RouteValueDictionary());

        Assert.True(matcher.TryMatch(path, new Microsoft.AspNetCore.Routing.RouteValueDictionary()));
    }

    [Theory]
    [InlineData("/api/v1/sitemaps/recipes")]
    [InlineData("/api/v1/sitemaps/recipes/3")]
    public void The_recipes_sitemap_route_takes_its_index_as_well_as_its_pages(string path)
    {
        // RP.1.12: the index has no segment after the prefix. A catch-all matches none, so the bare path is Recipes'
        // too and never falls through to the SSR host's catch-all.
        var template = ReverseProxy["Routes"]!["recipes-sitemaps"]!["Match"]!["Path"]!.GetValue<string>();
        var matcher = new Microsoft.AspNetCore.Routing.Template.TemplateMatcher(
            Microsoft.AspNetCore.Routing.Template.TemplateParser.Parse(template),
            new Microsoft.AspNetCore.Routing.RouteValueDictionary());

        Assert.True(matcher.TryMatch(path, new Microsoft.AspNetCore.Routing.RouteValueDictionary()));
    }

    [Fact]
    public void A_services_own_routes_are_matched_before_the_catch_alls()
    {
        // YARP picks the most specific match, but the table's order is what a reader checks, and a route added
        // after the SPA's or the SSR host's catch-all reads as if it were unreachable.
        var names = ReverseProxy["Routes"]!.AsObject().Select(route => route.Key).ToList();

        Assert.Equal(names.Count - 2, names.IndexOf("app"));
        Assert.Equal(names.Count - 1, names.IndexOf("public"));
    }

    [Fact]
    public void Only_a_route_that_fronts_an_upload_raises_the_request_body_limit()
    {
        // The default limit is the whole point of having one, so a route that raises it is a deliberate exception;
        // UploadRouteLimitDriftTests holds the number to the action's.
        var raised = ReverseProxy["Routes"]!.AsObject()
            .Where(route => route.Value!["Metadata"]?[RouteBodyLimits.MetadataKey] is not null)
            .Select(route => route.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["media-uploads"], raised);
    }

    [Fact]
    public void The_consent_policy_every_visitor_reads_is_held_to_the_public_read_limit_not_the_account_one()
    {
        // The banner reads it on page loads of visitors who are not signed in (RP.0.8); the account limit is for the
        // few routes that send email or change an account.
        var routes = ReverseProxy["Routes"]!;

        Assert.Equal("public-read", routes["identity-consent-policy"]!["RateLimiterPolicy"]!.GetValue<string>());
        Assert.Equal("account", routes["identity-data-exports"]!["RateLimiterPolicy"]!.GetValue<string>());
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
