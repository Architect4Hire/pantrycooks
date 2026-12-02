extern alias Gateway;
extern alias WebHost;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using PantryCooks.ServiceDefaults;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The document CSP and its per-response nonce (<c>DocumentNonce</c>, RP.0.4): inline scripts and style elements run
/// only when they carry the nonce the policy names, the gateway makes that nonce and no caller can choose it, and
/// the signed-in shell carries it where Angular reads it.
/// </summary>
public sealed partial class DocumentNonceTests : IAsyncLifetime
{
    private readonly string bundleDirectory = Path.Combine(
        Path.GetTempPath(), $"pantrycooks-nonce-{Guid.NewGuid():N}");

    private WebApplicationFactory<WebHost::Program>? web;
    private WebApplicationFactory<Gateway::Program>? gateway;

    private HttpClient Web => web?.CreateClient() ?? throw new InvalidOperationException("Not started.");

    private HttpClient Gateway => gateway?.CreateClient() ?? throw new InvalidOperationException("Not started.");

    public ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(bundleDirectory);
        File.WriteAllText(
            Path.Combine(bundleDirectory, "index.html"),
            "<!doctype html><html><head><title>PantryCooks</title></head><body><pc-root></pc-root></body></html>");

        web = new WebApplicationFactory<WebHost::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Spa:BundlePath", bundleDirectory);
            builder.UseSetting("Spa:BasePath", "/app");
        });
        gateway = GatewayFactory.Create();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (web is not null)
        {
            await web.DisposeAsync();
        }

        if (gateway is not null)
        {
            await gateway.DisposeAsync();
        }

        if (Directory.Exists(bundleDirectory))
        {
            Directory.Delete(bundleDirectory, recursive: true);
        }
    }

    [Fact]
    public void The_document_policy_names_the_nonce_for_scripts_and_style_elements_and_allows_nothing_else_inline()
    {
        var nonce = DocumentNonce.Generate();
        var policy = Directives(EdgeHardening.DocumentContentSecurityPolicyFor(nonce));

        Assert.Equal($"'self' 'nonce-{nonce}'", policy["script-src"]);
        Assert.Equal($"'self' 'nonce-{nonce}'", policy["style-src"]);
        Assert.Equal($"'self' 'nonce-{nonce}'", policy["style-src-elem"]);

        // A style attribute cannot carry a nonce, and a server-rendered page holds the ones Angular's bindings wrote.
        Assert.Equal("'unsafe-inline'", policy["style-src-attr"]);

        // The fonts are self-hosted: no font or style host is named.
        Assert.Equal("'self'", policy["font-src"]);
        Assert.DoesNotContain(policy.Values, value => value.Contains("googleapis", StringComparison.Ordinal));
        Assert.DoesNotContain(policy.Values, value => value.Contains("gstatic", StringComparison.Ordinal));
        Assert.Equal("'none'", policy["object-src"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==; script-src *")]
    public void A_policy_is_never_written_around_a_nonce_that_is_not_one(string nonce) =>
        Assert.Throws<ArgumentException>(() => EdgeHardening.DocumentContentSecurityPolicyFor(nonce));

    [Fact]
    public async Task The_gateway_gives_every_response_a_fresh_nonce()
    {
        var first = await Gateway.GetAsync("/alive", TestContext.Current.CancellationToken);
        var second = await Gateway.GetAsync("/alive", TestContext.Current.CancellationToken);

        var a = NonceIn(first);
        var b = NonceIn(second);

        Assert.True(DocumentNonce.IsWellFormed(a));
        Assert.True(DocumentNonce.IsWellFormed(b));
        Assert.NotEqual(a, b);
    }

    [Fact]
    public async Task A_caller_cannot_choose_the_gateways_nonce()
    {
        const string chosen = "AAAAAAAAAAAAAAAAAAAAAA==";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/alive");
        request.Headers.Add(DocumentNonce.HeaderName, chosen);

        var response = await Gateway.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.NotEqual(chosen, NonceIn(response));
    }

    [Theory]
    [InlineData("/app/")]
    [InlineData("/app/index.html")]
    [InlineData("/app/pantry")]
    public async Task The_shell_carries_the_nonce_its_policy_names_and_is_never_cached(string path)
    {
        var response = await Web.GetAsync(path, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"<pc-root ngCspNonce=\"{NonceIn(response)}\">", html, StringComparison.Ordinal);
        Assert.Contains("no-cache", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Behind_the_gateway_the_shell_takes_the_gateways_nonce()
    {
        var sent = DocumentNonce.Generate();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/app/");
        request.Headers.Add(DocumentNonce.HeaderName, sent);

        var response = await Web.SendAsync(request, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(sent, NonceIn(response));
        Assert.Contains($"ngCspNonce=\"{sent}\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not-a-nonce")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==\" onload=\"alert(1)")]
    public async Task A_nonce_that_is_not_well_formed_is_replaced_not_written_into_the_page(string sent)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/app/");
        request.Headers.TryAddWithoutValidation(DocumentNonce.HeaderName, sent);

        var response = await Web.SendAsync(request, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(sent, NonceIn(response));
        Assert.DoesNotContain("onload", html, StringComparison.Ordinal);
        Assert.Contains($"ngCspNonce=\"{NonceIn(response)}\"", html, StringComparison.Ordinal);
    }

    private static string NonceIn(HttpResponseMessage response)
    {
        var policy = string.Join(' ', response.Headers.GetValues("Content-Security-Policy"));
        return ScriptNonce().Match(policy).Groups[1].Value;
    }

    private static Dictionary<string, string> Directives(string policy) =>
        policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(directive => directive.Split(' ', 2))
            .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : string.Empty, StringComparer.Ordinal);

    [GeneratedRegex(@"script-src 'self' 'nonce-([^']+)'")]
    private static partial Regex ScriptNonce();
}
