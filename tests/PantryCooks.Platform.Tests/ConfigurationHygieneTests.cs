using System.Text.RegularExpressions;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// What may and may not appear in configuration: no credential, and no host or port the AppHost should be
/// resolving (<c>.claude/rules/aspire.md</c>, "Configuration"; <c>.claude/rules/external.md</c>, "Secrets").
/// </summary>
public partial class ConfigurationHygieneTests
{
    /// <summary>
    /// Every kind of file a credential could be typed into: configuration, launch profiles, the application
    /// model and the rest of the code, and the pipeline. Secrets are Aspire secret parameters or a deployment's
    /// secret store, and never source control (<c>.claude/rules/external.md</c>, "Secrets and webhooks").
    /// </summary>
    public static TheoryData<string> CredentialBearingPatterns() =>
        new() { "appsettings*.json", "launchSettings.json", "*.cs", "*.yml", "*.yaml", "*.ts", "*.props", "*.csproj" };

    [Theory]
    [MemberData(nameof(CredentialBearingPatterns))]
    public void No_file_holds_a_credential(string searchPattern)
    {
        var offenders = new List<string>();

        foreach (var file in Repository.Files(searchPattern))
        {
            foreach (var match in CredentialAssignment().Matches(File.ReadAllText(file.FullName)).Cast<Match>())
            {
                offenders.Add($"{Repository.RelativePath(file)}: {match.Value}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_appsettings_file_names_a_host_or_port()
    {
        // Resources are reached by service discovery, never by a literal address (.claude/rules/aspire.md).
        // An address is a scheme, or a host with a port, or a bare IP; a hostname on its own is not one — the
        // SSR host's allowed-hosts list says which names it answers for and names no address. launchSettings
        // files are excluded by the search pattern: a launch profile's own URLs are how a host is started.
        var offenders = new List<string>();

        foreach (var file in Repository.Files("appsettings*.json"))
        {
            foreach (var match in LiteralAddress().Matches(File.ReadAllText(file.FullName)).Cast<Match>())
            {
                offenders.Add($"{Repository.RelativePath(file)}: {match.Value}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Build_output_and_installed_packages_are_ignored_by_git()
    {
        var root = Repository.Read(".gitignore");
        var web = Repository.Read("src/web/.gitignore");

        Assert.Contains("[Oo]bj/", root, StringComparison.Ordinal);
        Assert.Contains("[Bb]in/", root, StringComparison.Ordinal);
        Assert.Contains("node_modules/", root, StringComparison.Ordinal);
        Assert.Contains("/dist", web, StringComparison.Ordinal);
        Assert.Contains("/.angular", web, StringComparison.Ordinal);
    }

    [Fact]
    public void No_project_runs_without_globalization_data()
    {
        // InvariantGlobalization strips the ICU data Microsoft.Data.SqlClient needs: with it on, every SQL
        // connection from the host fails and the AppHost's SQL health checks never go healthy, while the
        // server itself is reachable and the logs say nothing. It also contradicts NF-12, which asks for a
        // product built ready for locales. Cheap to set by accident, expensive to find.
        var offenders = Repository.Projects
            .Where(project => project.Property("InvariantGlobalization")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true)
            .Select(project => project.RelativePath)
            .ToList();

        Assert.Empty(offenders);
        Assert.DoesNotContain("InvariantGlobalization", Repository.Read("Directory.Build.props"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_aspire_config_points_at_the_app_host()
    {
        Assert.Contains(
            "src/AppHost/PantryCooks.AppHost/PantryCooks.AppHost.csproj",
            Repository.Read("aspire.config.json"),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// A key whose name says credential, assigned a non-empty literal. A parameter name
    /// (<c>"sql-password"</c> as a value, or a key with an empty string) is not one.
    /// </summary>
    /// <remarks>
    /// Neither the name nor the value may run over a line end, because a JSON string cannot: without that, the
    /// <c>[^"]*</c> spans crossed newlines and matched a stretch of C# between two unrelated quotes that happened
    /// to hold the word "token" and a colon — which is how this test came to fail on
    /// <c>SearchIndexGateway.cs</c>, a file with no credential in it. The key and the value may still sit on
    /// separate lines, as a wrapped configuration file writes them.
    /// </remarks>
    [GeneratedRegex(
        """"(?i)"[^"\r\n]*(password|secret|apikey|api_key|accountkey|connectionstring|signingkey|token)[^"\r\n]*"\s*:\s*"[^"\r\n]+"""",
        RegexOptions.None)]
    private static partial Regex CredentialAssignment();

    [GeneratedRegex(
        """(?i)(https?://(localhost|127\.0\.0\.1|0\.0\.0\.0|\[::1\])|(localhost|\[::1\]):\d+|\b\d{1,3}(\.\d{1,3}){3}\b)""",
        RegexOptions.None)]
    private static partial Regex LiteralAddress();
}
