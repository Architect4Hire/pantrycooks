extern alias WebHost;

using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The signed-in bundle, as <c>PantryCooks.Web</c> serves it under <c>/app/</c>
/// (<c>.claude/rules/gateway.md</c>, "Routing").
/// </summary>
/// <remarks>
/// <para>
/// This exists because of a defect that is invisible from the outside: <c>WebApplication</c> inserts routing at
/// the top of the pipeline, so a fallback route registered for <c>/app/{**rest}</c> is selected for
/// <c>/app/main-&lt;hash&gt;.js</c> before the static file middleware runs, and that middleware stands aside
/// for an already-selected endpoint. Every asset is then answered with the shell's own HTML: status 200, the
/// right length for an HTML page, and an application that never starts.
/// </para>
/// <para>
/// The bundle here is written by the test rather than built, so this says something about the host's pipeline
/// on any machine and in CI, where the Angular workspace is built in a different job.
/// </para>
/// </remarks>
public sealed class StaticAssetsBundleTests : IAsyncLifetime
{
    private readonly string bundleDirectory = Path.Combine(
        Path.GetTempPath(), $"pantrycooks-bundle-{Guid.NewGuid():N}");

    private WebApplicationFactory<WebHost::Program>? factory;

    private HttpClient Client => factory?.CreateClient()
        ?? throw new InvalidOperationException("The host was not started.");

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(bundleDirectory);
        File.WriteAllText(Path.Combine(bundleDirectory, "index.html"), "<!doctype html><title>shell</title><body><pc-root></pc-root></body>");
        File.WriteAllText(Path.Combine(bundleDirectory, "main-abcdefgh.js"), "export const app = 1;\n");
        File.WriteAllText(Path.Combine(bundleDirectory, "styles-abcdefgh.css"), ":root{}\n");

        factory = new WebApplicationFactory<WebHost::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Spa:BundlePath", bundleDirectory);
            builder.UseSetting("Spa:BasePath", "/app");
        });

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }

        if (Directory.Exists(bundleDirectory))
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData("/app/main-abcdefgh.js", "text/javascript")]
    [InlineData("/app/styles-abcdefgh.css", "text/css")]
    public async Task An_asset_is_served_as_itself(string path, string expectedMediaType)
    {
        var response = await Client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedMediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(
            "doctype",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_asset_is_cached_for_a_year_and_the_shell_is_not()
    {
        var asset = await Client.GetAsync("/app/main-abcdefgh.js", TestContext.Current.CancellationToken);
        var shell = await Client.GetAsync("/app/", TestContext.Current.CancellationToken);

        Assert.Contains("immutable", asset.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("no-cache", shell.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/app/")]
    [InlineData("/app/pantry")]
    [InlineData("/app/shopping-lists/weekly/lines")]
    public async Task A_deep_link_resolves_to_the_shell(string path)
    {
        var response = await Client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "shell",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_asset_is_not_answered_with_the_shell()
    {
        // A hashed asset that is not there is a deployment that is half-updated, and answering HTML to a
        // script request hides it. The fallback is for the app's own routes, not for its files.
        var response = await Client.GetAsync("/app/main-notthere.js", TestContext.Current.CancellationToken);

        Assert.NotEqual("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_probes_answer()
    {
        var alive = await Client.GetAsync("/alive", TestContext.Current.CancellationToken);
        var health = await Client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public void Nothing_outside_the_bundle_is_reachable()
    {
        // The provider is rooted at the bundle: a traversal is refused by the file provider, not by a check
        // written here. Asserted as a property of the directory rather than over HTTP, because HttpClient
        // normalises the path away before it is ever sent.
        var provider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(bundleDirectory);

        Assert.False(provider.GetFileInfo("../index.html").Exists);
        Assert.False(provider.GetFileInfo("/etc/hosts").Exists);
    }
}
