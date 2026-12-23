namespace PantryCooks.Platform.Tests;

/// <summary>
/// The service boundaries, read from the project files (<c>.claude/rules/services.md</c>, "Boundaries").
/// </summary>
/// <remarks>
/// <para>
/// These hold from the first commit, before any service exists, which is the point: the rules they enforce
/// cannot be broken quietly as services arrive. They are a different check from RP.0.3's
/// <c>ServiceBoundaryTests</c> and <c>SchemaOwnershipTests</c>, which read compiled assemblies and EF models;
/// a project reference is refused here, at the file that declares it.
/// </para>
/// <para>
/// <see cref="Every_known_project_is_found"/> guards the rest: a discovery bug would otherwise make every test
/// in this class pass by finding nothing.
/// </para>
/// </remarks>
public class ServiceBoundaryShapeTests
{
    private static readonly string[] KnownProjects =
    [
        "src/AppHost/PantryCooks.AppHost/PantryCooks.AppHost.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Kitchen/PantryCooks.BuildingBlocks.Kitchen.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Mail/PantryCooks.BuildingBlocks.Mail.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Messaging/PantryCooks.BuildingBlocks.Messaging.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Persistence/PantryCooks.BuildingBlocks.Persistence.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Testing/PantryCooks.BuildingBlocks.Testing.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks.Tests/PantryCooks.BuildingBlocks.Tests.csproj",
        "src/BuildingBlocks/PantryCooks.BuildingBlocks/PantryCooks.BuildingBlocks.csproj",
        "src/Gateway/PantryCooks.Gateway/PantryCooks.Gateway.csproj",
        "src/MigrationService/PantryCooks.MigrationService/PantryCooks.MigrationService.csproj",
        "src/ServiceDefaults/PantryCooks.ServiceDefaults/PantryCooks.ServiceDefaults.csproj",
        "src/Services/Ai/PantryCooks.Ai.Api/PantryCooks.Ai.Api.csproj",
        "src/Services/Ai/PantryCooks.Ai.Contracts/PantryCooks.Ai.Contracts.csproj",
        "src/Services/Ai/PantryCooks.Ai.Domain/PantryCooks.Ai.Domain.csproj",
        "src/Services/Ai/PantryCooks.Ai.Provider/PantryCooks.Ai.Provider.csproj",
        "src/Services/Ai/PantryCooks.Ai.Tests/PantryCooks.Ai.Tests.csproj",
        "src/Services/Ai/PantryCooks.Ai.Worker/PantryCooks.Ai.Worker.csproj",
        "src/Services/Catalog/PantryCooks.Catalog.Api/PantryCooks.Catalog.Api.csproj",
        "src/Services/Catalog/PantryCooks.Catalog.Contracts/PantryCooks.Catalog.Contracts.csproj",
        "src/Services/Catalog/PantryCooks.Catalog.Domain/PantryCooks.Catalog.Domain.csproj",
        "src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/PantryCooks.Catalog.Schema.Contracts.csproj",
        "src/Services/Catalog/PantryCooks.Catalog.Tests/PantryCooks.Catalog.Tests.csproj",
        "src/Services/Commerce/PantryCooks.Commerce.Api/PantryCooks.Commerce.Api.csproj",
        "src/Services/Commerce/PantryCooks.Commerce.Contracts/PantryCooks.Commerce.Contracts.csproj",
        "src/Services/Commerce/PantryCooks.Commerce.Domain/PantryCooks.Commerce.Domain.csproj",
        "src/Services/Commerce/PantryCooks.Commerce.Tests/PantryCooks.Commerce.Tests.csproj",
        "src/Services/Community/PantryCooks.Community.Api/PantryCooks.Community.Api.csproj",
        "src/Services/Community/PantryCooks.Community.Contracts/PantryCooks.Community.Contracts.csproj",
        "src/Services/Community/PantryCooks.Community.Domain/PantryCooks.Community.Domain.csproj",
        "src/Services/Community/PantryCooks.Community.Tests/PantryCooks.Community.Tests.csproj",
        "src/Services/Editorial/PantryCooks.Editorial.Api/PantryCooks.Editorial.Api.csproj",
        "src/Services/Editorial/PantryCooks.Editorial.Contracts/PantryCooks.Editorial.Contracts.csproj",
        "src/Services/Editorial/PantryCooks.Editorial.Domain/PantryCooks.Editorial.Domain.csproj",
        "src/Services/Editorial/PantryCooks.Editorial.Tests/PantryCooks.Editorial.Tests.csproj",
        "src/Services/Editorial/PantryCooks.Editorial.Worker/PantryCooks.Editorial.Worker.csproj",
        "src/Services/Household/PantryCooks.Household.Api/PantryCooks.Household.Api.csproj",
        "src/Services/Household/PantryCooks.Household.Contracts/PantryCooks.Household.Contracts.csproj",
        "src/Services/Household/PantryCooks.Household.Domain/PantryCooks.Household.Domain.csproj",
        "src/Services/Household/PantryCooks.Household.Tests/PantryCooks.Household.Tests.csproj",
        "src/Services/Identity/PantryCooks.Identity.Api/PantryCooks.Identity.Api.csproj",
        "src/Services/Identity/PantryCooks.Identity.Contracts/PantryCooks.Identity.Contracts.csproj",
        "src/Services/Identity/PantryCooks.Identity.Domain/PantryCooks.Identity.Domain.csproj",
        "src/Services/Identity/PantryCooks.Identity.Tests/PantryCooks.Identity.Tests.csproj",
        "src/Services/Media/PantryCooks.Media.Api/PantryCooks.Media.Api.csproj",
        "src/Services/Media/PantryCooks.Media.Contracts/PantryCooks.Media.Contracts.csproj",
        "src/Services/Media/PantryCooks.Media.Domain/PantryCooks.Media.Domain.csproj",
        "src/Services/Media/PantryCooks.Media.Tests/PantryCooks.Media.Tests.csproj",
        "src/Services/Media/PantryCooks.Media.Worker/PantryCooks.Media.Worker.csproj",
        "src/Services/Recipes/PantryCooks.Recipes.Api/PantryCooks.Recipes.Api.csproj",
        "src/Services/Recipes/PantryCooks.Recipes.Contracts/PantryCooks.Recipes.Contracts.csproj",
        "src/Services/Recipes/PantryCooks.Recipes.Domain/PantryCooks.Recipes.Domain.csproj",
        "src/Services/Recipes/PantryCooks.Recipes.Tests/PantryCooks.Recipes.Tests.csproj",
        "src/Services/Search/PantryCooks.Search.Api/PantryCooks.Search.Api.csproj",
        "src/Services/Search/PantryCooks.Search.Contracts/PantryCooks.Search.Contracts.csproj",
        "src/Services/Search/PantryCooks.Search.Domain/PantryCooks.Search.Domain.csproj",
        "src/Services/Search/PantryCooks.Search.Load/PantryCooks.Search.Load.csproj",
        "src/Services/Search/PantryCooks.Search.Tests/PantryCooks.Search.Tests.csproj",
        "src/Services/Search/PantryCooks.Search.Worker/PantryCooks.Search.Worker.csproj",

        "src/WebHost/PantryCooks.Web/PantryCooks.Web.csproj",
        "tests/PantryCooks.EndToEnd/PantryCooks.EndToEnd.csproj",
        "tests/PantryCooks.Platform.Tests/PantryCooks.Platform.Tests.csproj",
    ];

    [Fact]
    public void Every_known_project_is_found()
    {
        var found = Repository.Projects.Select(project => project.RelativePath).ToList();

        Assert.Equal(KnownProjects.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_project_is_in_the_solution()
    {
        var solution = Repository.Read(Repository.SolutionFileName);

        foreach (var project in Repository.Projects)
        {
            Assert.Contains(project.RelativePath.Replace('/', '\\'), solution.Replace('/', '\\'), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void No_project_sets_its_own_target_framework()
    {
        // Directory.Build.props owns it, so .NET 10 is stated once (CLAUDE.md, "Stack").
        var offenders = Repository.Projects
            .Where(project => project.Property("TargetFramework") is not null || project.Property("TargetFrameworks") is not null)
            .Select(project => project.RelativePath)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_service_references_only_building_blocks_and_other_services_contracts()
    {
        var offenders = new List<string>();

        foreach (var project in ServiceProjects())
        {
            var owningService = ServiceOf(project.RelativePath);

            foreach (var reference in project.ReferencedProjects)
            {
                if (IsWithinService(reference, owningService)
                    || reference.StartsWith("PantryCooks.BuildingBlocks", StringComparison.Ordinal)
                    || reference == "PantryCooks.ServiceDefaults"
                    || reference.EndsWith(".Contracts", StringComparison.Ordinal))
                {
                    continue;
                }

                offenders.Add($"{project.RelativePath} references {reference}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Only_the_migration_service_references_a_services_domain()
    {
        var offenders = new List<string>();

        foreach (var project in Repository.Projects)
        {
            var owningService = ServiceOf(project.RelativePath);
            var isMigrationService = project.Name == "PantryCooks.MigrationService";

            foreach (var reference in project.ReferencedProjects.Where(IsServiceInternalAssembly))
            {
                if (isMigrationService && reference.EndsWith(".Domain", StringComparison.Ordinal))
                {
                    continue;
                }

                if (owningService is not null && IsWithinService(reference, owningService))
                {
                    continue;
                }

                offenders.Add($"{project.RelativePath} references {reference}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_contracts_project_depends_on_nothing_but_building_blocks_and_other_contracts()
    {
        // *.Contracts holds integration events, internal API models and a typed client — never entities,
        // repositories, validators or business rules (.claude/rules/services.md). It is the one assembly other
        // services reference, so a dependency from it on its own Domain or Api would carry a service's
        // internals across every boundary at once.
        var offenders = new List<string>();

        foreach (var project in Repository.Projects.Where(project =>
            project.Name.EndsWith(".Contracts", StringComparison.Ordinal)))
        {
            foreach (var reference in project.ReferencedProjects)
            {
                if (reference.StartsWith("PantryCooks.BuildingBlocks", StringComparison.Ordinal)
                    || reference.EndsWith(".Contracts", StringComparison.Ordinal))
                {
                    continue;
                }

                offenders.Add($"{project.RelativePath} references {reference}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_project_reaches_outside_itself_except_through_a_project_reference()
    {
        // Every boundary test here reads ProjectReference. A file compiled in from another project's folder, or
        // a dll referenced by path, would carry the same code across the same boundary and say nothing — so
        // those two ways in are refused outright.
        var offenders = new List<string>();

        foreach (var project in Repository.Projects)
        {
            foreach (var reference in project.Document.Descendants("Reference"))
            {
                if (reference.Descendants("HintPath").Any() || reference.Attribute("HintPath") is not null)
                {
                    offenders.Add($"{project.RelativePath}: Reference with a HintPath");
                }
            }

            foreach (var compile in project.Document.Descendants("Compile"))
            {
                var include = compile.Attribute("Include")?.Value ?? string.Empty;
                if (include.Contains("..", StringComparison.Ordinal))
                {
                    offenders.Add($"{project.RelativePath}: Compile Include '{include}'");
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Building_blocks_reference_no_service_and_no_host()
    {
        // BuildingBlocks is what every service shares and nothing a service owns (.claude/rules/services.md); a
        // reference from it to a service, or to ServiceDefaults, would make every service depend on that one.
        var offenders = Repository.Projects
            .Where(project => project.RelativePath.StartsWith("src/BuildingBlocks/", StringComparison.Ordinal))
            .SelectMany(project => project.ReferencedProjects
                .Where(reference => !reference.StartsWith("PantryCooks.BuildingBlocks", StringComparison.Ordinal))
                .Select(reference => $"{project.RelativePath} references {reference}"))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Only_building_blocks_messaging_names_the_service_bus_sdk()
    {
        // The outbox is the only way to publish (.claude/rules/messaging.md), and the sender behind it is
        // internal to BuildingBlocks.Messaging. A service with its own Service Bus package would have a second
        // way. ServiceBoundaryTests in each service also reads its compiled assemblies for the same thing.
        var offenders = Repository.Projects
            .Where(project => project.Name != "PantryCooks.BuildingBlocks.Messaging" && project.Name != "PantryCooks.AppHost"
                && project.Name != "PantryCooks.EndToEnd")
            .Where(project => project.Document.Descendants("PackageReference").Any(reference =>
                (reference.Attribute("Include")?.Value ?? string.Empty).Contains("Messaging.ServiceBus", StringComparison.Ordinal)))
            .Select(project => project.RelativePath)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_service_has_its_guard_tests()
    {
        // ServiceBoundaryTests, SchemaOwnershipTests, EventContractTests, ProblemCatalogTests and
        // OpenApiContractTests in every service's test project, and its reviewed events-v1.json and openapi-v1.json
        // beside them (.claude/rules/services.md, messaging.md, api-contract.md).
        var offenders = new List<string>();

        foreach (var tests in Repository.Projects.Where(project =>
            project.RelativePath.StartsWith("src/Services/", StringComparison.Ordinal)
            && project.Name.EndsWith(".Tests", StringComparison.Ordinal)))
        {
            var directory = tests.File.Directory!;
            var source = string.Join(Environment.NewLine, directory.EnumerateFiles("*.cs", SearchOption.AllDirectories)
                .Where(file => !file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Select(file => File.ReadAllText(file.FullName)));

            foreach (var guard in new[]
            {
                "class ServiceBoundaryTests", "class SchemaOwnershipTests", "class EventContractTests",
                "class ProblemCatalogTests", "class OpenApiContractTests",
            })
            {
                if (!source.Contains(guard, StringComparison.Ordinal))
                {
                    offenders.Add($"{tests.RelativePath} has no {guard["class ".Length..]}");
                }
            }

            foreach (var snapshot in new[] { "events-v1.json", "openapi-v1.json" })
            {
                if (!File.Exists(Path.Combine(directory.FullName, "Api", "Snapshots", snapshot)))
                {
                    offenders.Add($"{tests.RelativePath} has no Api/Snapshots/{snapshot}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_app_host_references_no_host_or_service_project()
    {
        // Aspire 17 names projects by path (AddDotnetProject), so the application model composes every host
        // without the AppHost becoming a build dependency of all of them.
        var appHost = Repository.Projects.Single(project => project.Name == "PantryCooks.AppHost");

        Assert.Empty(appHost.ReferencedProjects);
    }

    private static IEnumerable<Repository.Project> ServiceProjects() =>
        Repository.Projects.Where(project => project.RelativePath.StartsWith("src/Services/", StringComparison.Ordinal));

    /// <summary>The service a project belongs to, from <c>src/Services/&lt;Name&gt;/…</c>, or null.</summary>
    private static string? ServiceOf(string relativePath)
    {
        if (!relativePath.StartsWith("src/Services/", StringComparison.Ordinal))
        {
            return null;
        }

        var segments = relativePath.Split('/');
        return segments.Length > 2 ? segments[2] : null;
    }

    private static bool IsWithinService(string referencedProjectName, string? service) =>
        service is not null
        && referencedProjectName.StartsWith($"PantryCooks.{service}.", StringComparison.Ordinal);

    private static bool IsServiceInternalAssembly(string referencedProjectName) =>
        referencedProjectName.StartsWith("PantryCooks.", StringComparison.Ordinal)
        && (referencedProjectName.EndsWith(".Api", StringComparison.Ordinal)
            || referencedProjectName.EndsWith(".Domain", StringComparison.Ordinal)
            || referencedProjectName.EndsWith(".Worker", StringComparison.Ordinal));
}
