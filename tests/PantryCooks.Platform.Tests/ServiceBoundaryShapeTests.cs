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
        "src/Gateway/PantryCooks.Gateway/PantryCooks.Gateway.csproj",
        "src/MigrationService/PantryCooks.MigrationService/PantryCooks.MigrationService.csproj",
        "src/ServiceDefaults/PantryCooks.ServiceDefaults/PantryCooks.ServiceDefaults.csproj",
        "src/WebHost/PantryCooks.Web/PantryCooks.Web.csproj",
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
