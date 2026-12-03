extern alias MediaWorker;

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Api.Controllers;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.DataRights;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Architecture;

/// <summary>The service's boundary, read from its compiled assemblies (<c>.claude/rules/services.md</c>).</summary>
public class ServiceBoundaryTests
{
    [Fact]
    public void The_service_references_only_building_blocks_its_own_projects_and_other_contracts() =>
        Assert.Empty(ServiceBoundary.Violations(
            "Media",
            typeof(MediaController).Assembly,
            typeof(MediaDbContext).Assembly,
            typeof(MediaService).Assembly,
            typeof(MediaWorker::PantryCooks.Media.Worker.Consumers.ProcessAssetConsumer).Assembly));
}

/// <summary>Everything it stores is in <c>media</c>, its migration history included.</summary>
public class SchemaOwnershipTests
{
    [Fact]
    public void Every_table_and_migration_is_in_the_services_own_schema() =>
        Assert.Empty(SchemaOwnership.Violations<MediaDbContext>());
}

/// <summary>
/// Every table is on the account-data list, and the three that hold an account's pictures are listed as deleted:
/// Media is the first service besides Identity to join the deletion workflow (PC-53).
/// </summary>
public class AccountDataCoverageTests
{
    [Fact]
    public void Every_table_is_on_the_account_data_list() =>
        Assert.Empty(AccountDataCoverage.Violations<MediaDbContext>(MediaAccountData.Tables));
}

/// <summary>The messages it owns match the reviewed <c>Api/Snapshots/events-v1.json</c>.</summary>
public class EventContractTests
{
    [Fact]
    public void The_published_events_match_the_reviewed_snapshot() =>
        Assert.Empty(EventContract.Differences(typeof(MediaService).Assembly, MediaDomain.ServiceName));
}

/// <summary>Every conflict code is classified (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public class ProblemCatalogTests
{
    /// <summary>
    /// None. Media has no conflict: an upload is accepted or refused on the spot, and the one state change a caller
    /// can race — the worker making an asset ready — is the worker's own and is idempotent.
    /// </summary>
    public static readonly string[] ReviewedStateConflicts = [];

    [Fact]
    public void Every_conflict_code_is_classified() =>
        Assert.Empty(ProblemCatalog.UnclassifiedConflicts(typeof(MediaErrorCodes).Assembly, ReviewedStateConflicts));
}

/// <summary>
/// The object store's boundary (<c>.claude/rules/media.md</c>): only a module's <c>*ObjectGateway</c> may take
/// <c>IPrivateObjectStore</c>, and object keys are built by <c>ObjectKeyGrammar</c> alone.
/// </summary>
/// <remarks>
/// Read from the source rather than from the compiled assemblies, because what it is about is which class is
/// allowed to name a type — a fact a constructor signature states and reflection over an interface cannot.
/// </remarks>
public partial class ObjectStoreBoundaryTests
{
    /// <summary>The files that may name the store: its own declaration, and the gateway that wraps it.</summary>
    private static readonly string[] MayTakeTheStore =
    [
        "src/Services/Media/PantryCooks.Media.Domain/Gateways/Storage/PrivateObjectStore.cs",
        "src/Services/Media/PantryCooks.Media.Domain/Gateways/Storage/MediaObjectGateway.cs",
        "src/Services/Media/PantryCooks.Media.Domain/MediaDomain.cs",
        "src/Services/Media/PantryCooks.Media.Tests/Support/Fakes.cs",
        "src/Services/Media/PantryCooks.Media.Tests/Support/MediaHost.cs",
        "src/Services/Media/PantryCooks.Media.Tests/Architecture/GuardTests.cs",
        "src/Services/Media/PantryCooks.Media.Tests/Support/MediaApiFactory.cs",
    ];

    [Fact]
    public void Only_the_object_gateway_takes_the_private_store()
    {
        var offenders = SourceTree.MediaSources()
            .Where(file => File.ReadAllText(file.FullName).Contains("IPrivateObjectStore", StringComparison.Ordinal))
            .Select(SourceTree.Relative)
            .Where(path => !MayTakeTheStore.Contains(path, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>The grammar declares the container names, and its own tests name them to check it.</summary>
    private static readonly string[] MayNameAContainer =
    [
        "src/Services/Media/PantryCooks.Media.Domain/Managers/Storage/ObjectKeyGrammar.cs",
        "src/Services/Media/PantryCooks.Media.Tests/Storage/ObjectKeyGrammarTests.cs",
    ];

    [Fact]
    public void Only_the_grammar_names_a_container()
    {
        // A container name anywhere else would be a second way to address storage, outside the grammar's checks.
        var offenders = SourceTree.MediaSources()
            .Where(file => ContainerLiteral().IsMatch(File.ReadAllText(file.FullName)))
            .Select(SourceTree.Relative)
            .Where(path => !MayNameAContainer.Contains(path, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void No_object_key_is_built_by_string_concatenation()
    {
        // Every key comes from ObjectKeyGrammar's own methods. A path interpolated somewhere else is what would
        // let a file name, a header or a model's answer into a key (.claude/rules/media.md).
        var offenders = SourceTree.MediaSources()
            .Where(file => SourceTree.Relative(file)
                != "src/Services/Media/PantryCooks.Media.Domain/Managers/Storage/ObjectKeyGrammar.cs")
            .Where(file => InterpolatedKey().IsMatch(File.ReadAllText(file.FullName)))
            .Select(SourceTree.Relative)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(offenders);
    }

    [GeneratedRegex("\"media-(originals|renditions)\"")]
    private static partial Regex ContainerLiteral();

    /// <summary>An interpolated string that ends a segment with a slash and an extension: the shape of a key.</summary>
    [GeneratedRegex("\\$\"[^\"]*/\\{[^\"]*\\}\\.(png|jpg|jpeg|webp|gif|avif)\"")]
    private static partial Regex InterpolatedKey();
}

/// <summary>
/// The upload route's raised request-body limit, on the API action and on the gateway route, held to the
/// application's own limit (<c>.claude/rules/media.md</c>).
/// </summary>
/// <remarks>
/// Three numbers have to agree. The gateway refusing below the action's would refuse every real upload at the edge;
/// the gateway accepting above it would carry twenty megabytes across the network to be refused at the far end; and
/// either differing from <c>Media:MaxUploadBytes</c> would make the limit a person is told about not the limit that
/// applies.
/// </remarks>
public class UploadRouteLimitDriftTests
{
    private const string UploadPath = "/api/v1/media/uploads";

    [Fact]
    public void The_gateway_route_and_the_api_action_raise_the_same_limit()
    {
        var routes = JsonDocument.Parse(SourceTree.Read("src/Gateway/PantryCooks.Gateway/appsettings.json"))
            .RootElement.GetProperty("ReverseProxy").GetProperty("Routes");

        var upload = routes.EnumerateObject().Single(route =>
            route.Value.GetProperty("Match").GetProperty("Path").GetString() == UploadPath);

        var declared = upload.Value.GetProperty("Metadata").GetProperty("MaxRequestBodyBytes").GetString();

        Assert.Equal(
            MediaController.MaxUploadRequestBytes.ToString(CultureInfo.InvariantCulture),
            declared);
    }

    [Fact]
    public void The_action_accepts_the_file_limit_plus_what_a_multipart_envelope_costs()
    {
        // A multipart body is the file plus its boundaries, headers and text fields. An action limited to the file's
        // own size would refuse a picture of exactly that size for its envelope.
        Assert.Equal(
            MediaOptions.DefaultMaxUploadBytes + MediaOptions.MultipartOverheadBytes,
            MediaController.MaxUploadRequestBytes);

        Assert.True(
            MediaOptions.MultipartOverheadBytes > 0,
            "the allowance has to be something, or a maximum-size picture is refused at the edge");
    }

    [Fact]
    public void Configuration_may_hold_the_application_to_less_than_the_edge_accepts_but_never_to_more()
    {
        var validator = new MediaOptionsValidator();

        Assert.True(validator.Validate(null, new MediaOptions { MaxUploadBytes = 1024 * 1024 }).Succeeded);
        Assert.True(validator.Validate(null, new MediaOptions()).Succeeded);

        // Looser than the edge would be a limit that never applies: the gateway refuses first, naming a size nobody
        // configured.
        var looser = validator.Validate(null, new MediaOptions { MaxUploadBytes = MediaOptions.DefaultMaxUploadBytes + 1 });
        Assert.True(looser.Failed);
    }

    [Fact]
    public void The_gateway_route_for_uploads_goes_to_media_on_the_account_limit()
    {
        var routes = JsonDocument.Parse(SourceTree.Read("src/Gateway/PantryCooks.Gateway/appsettings.json"))
            .RootElement.GetProperty("ReverseProxy").GetProperty("Routes");

        var upload = routes.EnumerateObject().Single(route =>
            route.Value.GetProperty("Match").GetProperty("Path").GetString() == UploadPath).Value;

        Assert.Equal("media", upload.GetProperty("ClusterId").GetString());
        Assert.Equal("media", upload.GetProperty("Metadata").GetProperty("Service").GetString());

        // Uploading costs a scan, storage and a rendering; it is not a public read.
        Assert.Equal("account", upload.GetProperty("RateLimiterPolicy").GetString());
    }
}
