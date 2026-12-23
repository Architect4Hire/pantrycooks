using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Api.Controllers;
using PantryCooks.Household.Api.Realtime;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Contracts;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Managers.DataRights;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Tests.Support;

namespace PantryCooks.Household.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Household",
            typeof(HouseholdsController).Assembly,
            typeof(HouseholdDbContext).Assembly,
            typeof(HouseholdService).Assembly));
}

/// <summary>Everything it stores is in <c>household</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<HouseholdDbContext>());
}

/// <summary>
/// Every table is on the account-data list: nearly all of what Household holds is about people.
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<HouseholdDbContext>(HouseholdAccountData.Tables));
}

/// <summary>
/// The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>, and what it consumes is what the
/// AppHost subscribes it to, filter by filter.
/// </summary>
public class EventContractTests
{
    [Fact]
    public void The_messages_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(HouseholdService).Assembly, HouseholdDomain.ServiceName));

    [Fact]
    public void Its_subscriptions_are_declared_in_the_app_host()
    {
        var appHost = Repository.AppHostWithoutComments();
        var compact = string.Concat(appHost.Where(character => !char.IsWhiteSpace(character)));

        // Its own topic, declared with Identity as its first subscriber: its one message is its answer to an account's
        // deletion.
        Assert.Contains(
            "AddEventTopic(\"household\",firstSubscriber:\"identity\",ordered:false,\"Household.AccountDataErased.v1\")",
            compact,
            StringComparison.Ordinal);

        // And its own subscription on Identity's topic, filtered to the two events it handles.
        Assert.Contains(
            "identityEvents.AddSubscriber(\"household\",ordered:false,\"Identity.AccountRegistered.v1\",\"Identity.AccountDeletionRequested.v1\")",
            compact,
            StringComparison.Ordinal);
    }
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>An owner who has not handed over yet: sending the same request again changes nothing.</summary>
    public static readonly string[] ReviewedStateConflicts = [HouseholdErrorCodes.OwnerMustHandOver];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(HouseholdErrorCodes).Assembly, ReviewedStateConflicts));
}

/// <summary>
/// A route that names a household enters it, whichever controller a later prompt puts it on
/// (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public class HouseholdRouteTests
{
    [Fact]
    public void Every_action_whose_route_names_a_household_enters_it()
    {
        using var api = new HouseholdApiFactory();
        var actions = api.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .ToList();
        var named = actions
            .Where(action => action.AttributeRouteInfo!.Template!.StartsWith("api/v1/households/", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(named);
        Assert.All(named, action =>
        {
            Assert.StartsWith(HouseholdRouteAttribute.Prefix, action.AttributeRouteInfo!.Template, StringComparison.Ordinal);
            Assert.Contains(action.FilterDescriptors, filter => filter.Filter is HouseholdRouteAttribute);
        });

        // Never by any other way of saying which household or whose account.
        Assert.DoesNotContain(actions.SelectMany(action => action.Parameters), parameter =>
            parameter.Name.Contains("householdId", StringComparison.OrdinalIgnoreCase)
            || parameter.Name.Contains("accountId", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The household's real-time surface (SL-06, NF-05, RP.5.7): one hub, which enters its household exactly as a route
/// does, names its group from the household it entered, and takes nothing at all from a client.
/// </summary>
public class HouseholdHubTests
{
    [Fact]
    public void The_hub_enters_its_household_from_the_route_and_takes_nothing_from_a_client()
    {
        var hub = typeof(HouseholdHub);

        // The household is a path segment, as it is on every household route, and nothing else names one.
        Assert.StartsWith("/hubs/household/{", HouseholdHub.Path, StringComparison.Ordinal);
        Assert.EndsWith("{" + HouseholdRouteAttribute.SlugParameter + "}", HouseholdHub.Path, StringComparison.Ordinal);

        // It reaches one facade and nothing below it: no DataLayer, no repository, no context of its own.
        Assert.Equal(
            [typeof(IHouseholdAccessFacade), typeof(IServiceScopeFactory), typeof(IOptions<HouseholdRealtimeOptions>), typeof(ILogger<HouseholdHub>)],
            Assert.Single(hub.GetConstructors()).GetParameters().Select(parameter => parameter.ParameterType));

        // The group names the household and nothing else, so two households can never share one and a slug cannot
        // choose which one a connection joins.
        var (a, b) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        Assert.Equal($"household:{a:N}", HouseholdHub.GroupFor(a));
        Assert.NotEqual(HouseholdHub.GroupFor(a), HouseholdHub.GroupFor(b));
        Assert.Contains(a.ToString("N"), HouseholdHub.GroupFor(a), StringComparison.Ordinal);

        // A client may call nothing: a page connects, listens, and reads over HTTP.
        Assert.Equal(
            [nameof(HouseholdHub.OnConnectedAsync)],
            hub.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(method => method.Name));

        // Behind the same policy every route is: a page with no gateway token of its own gets no connection.
        var policy = Assert.IsType<AuthorizeAttribute>(Assert.Single(hub.GetCustomAttributes(typeof(AuthorizeAttribute), false)));
        Assert.Equal(GatewayTokenAuthentication.GatewayTokenPolicy, policy.Policy);
    }
}

/// <summary>
/// The files that read past the household filter, each with its reason (<c>.claude/rules/tenancy.md</c>,
/// "Persistence"). A new one is a decision a reviewer makes here.
/// </summary>
public class BulkOperationBoundaryTests
{
    /// <summary>Each file, how many times it does it, and why. The count is what makes one more a reviewed change.</summary>
    public static readonly IReadOnlyDictionary<string, (int Times, string Why)> Exemptions = new Dictionary<string, (int, string)>(StringComparer.Ordinal)
    {
        ["HouseholdErasureDataLayer.cs"] = (12, "Erasure: the person was in several households, and nobody is asking."),
        ["HouseholdDataLayer.cs"] = (1,
            "Whether one named account has its personal household, which a consumer asks with no caller at all."),
        ["InvitationDataLayer.cs"] = (5,
            "The one invitation a token opens, whose holder is not in the household yet; and the sweep of expired ones."),
    };

    [Fact]
    public void Only_the_listed_files_read_past_the_household_filter()
    {
        var domain = Path.Combine(Repository.Root(), "src", "Services", "Household", "PantryCooks.Household.Domain");
        var found = Directory.EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(file => (Name: Path.GetFileName(file), Times: File.ReadAllText(file).Split("IgnoreQueryFilters(").Length - 1))
            .Where(file => file.Times > 0)
            .OrderBy(file => file.Name, StringComparer.Ordinal);

        Assert.Equal(Exemptions.Select(file => (file.Key, file.Value.Times)).OrderBy(file => file.Key, StringComparer.Ordinal), found);
    }
}

/// <summary>
/// Another service's types stop at the Gateway that calls it (<c>.claude/rules/backend.md</c>, "Repository and Gateway"):
/// nothing in Business, Facade, Data or Managers names Recipes' contract, or Catalog's (RP.5.4).
/// </summary>
public class GatewayBoundaryTests
{
    [Fact]
    public void Only_a_gateway_names_another_services_contract()
    {
        var domain = Path.Combine(Repository.Root(), "src", "Services", "Household", "PantryCooks.Household.Domain");
        var offenders = new[] { "Business", "Facade", "Data", "Managers" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(domain, folder), "*.cs", SearchOption.AllDirectories))
            .Where(file => File.ReadAllText(file) is var text
                && (text.Contains("PantryCooks.Recipes.Contracts", StringComparison.Ordinal)
                    || text.Contains("PantryCooks.Catalog.Contracts", StringComparison.Ordinal)))
            .Select(Path.GetFileName);

        Assert.Empty(offenders);
    }
}

internal static class Repository
{
    public static string AppHostWithoutComments() =>
        string.Join(
            '\n',
            File.ReadAllText(Path.Combine(Root(), "src", "AppHost", "PantryCooks.AppHost", "AppHost.cs"))
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    public static string Root([System.Runtime.CompilerServices.CallerFilePath] string path = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(path)!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PantryCooks.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
