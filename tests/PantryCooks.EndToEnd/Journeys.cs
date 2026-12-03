using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace PantryCooks.EndToEnd;

/// <summary>What every journey does on its way to what it is about: sign up, read an email, read a refusal's code.</summary>
internal static partial class Journeys
{
    public const string Password = "correct horse battery";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// A 400x300 PNG, encoded once and kept here, so this project needs no image library of its own. Its structure
    /// is what <c>ImageFileInspector</c> walks and its pixels are what the renderer scales. Two journeys upload it:
    /// the photo pipeline's (RP.1.1) and the recipe library's (RP.1.2).
    /// </summary>
    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAZAAAAEsAgMAAACQ2Q1RAAAAIGNIUk0AAHomAACAhAAA+gAAAIDoAAB1MAAA6mAAADqYAAAXcJy6"
        + "UTwAAAAJUExURS9PT/Xes/9FANMeVigAAAABYktHRAH/Ai3eAAAAB3RJTUUH6gwDEg8heB2rJAAAACV0RVh0ZGF0ZTpjcmVhdGUA"
        + "MjAyNi0xMi0wM1QxODoxNTozMyswMDowMBm6jtYAAAAldEVYdGRhdGU6bW9kaWZ5ADIwMjYtMTItMDNUMTg6MTU6MzMrMDA6MDBo"
        + "5zZqAAAAKHRFWHRkYXRlOnRpbWVzdGFtcAAyMDI2LTEyLTAzVDE4OjE1OjMzKzAwOjAwP/IXtQAAAIpJREFUeNrtzTERADAIBLA3"
        + "icmqrIHSiYlLDCT5qhGRSCQSiUQikUgkEolEIpFIJBKJRCKRSCQSiUQikUgkEolEIpFIJBKJRCKRSCQSiUQikUgkEolEIpFIJBKJ"
        + "RCKRSCQSiUQikUgkEolEIpFIJBLJ+uQ8SCQSiUQikUgkEolEIpFIJBKJRCJpkwuXQMy9ce71UgAAAABJRU5ErkJggg==";

    /// <summary>The same picture as bytes.</summary>
    public static byte[] PictureBytes => Convert.FromBase64String(PngBase64);

    /// <summary>One picture as a multipart form, the way a browser sends an upload.</summary>
    public static MultipartFormDataContent PictureForm(byte[]? bytes = null)
    {
        var file = new ByteArrayContent(bytes ?? PictureBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        return new MultipartFormDataContent
        {
            { file, "file", "picture.png" },
            { new StringContent("recipe-photo"), "purpose" },
            { new StringContent("A bowl of soup on a wooden table."), "altText" },
        };
    }

    /// <summary>Signs a new account up, confirms it from its email, and signs this browser in; its address.</summary>
    public static async Task<string> SignedUpAndInAsync(AppHostFixture app, Browser browser)
    {
        var email = await SignedUpAsync(app, browser);
        using var signedIn = await browser.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        return email;
    }

    /// <summary>Signs a new account up and confirms it from its email, without signing in; its address.</summary>
    public static async Task<string> SignedUpAsync(AppHostFixture app, Browser browser)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        using var registered = await browser.PostAsync("/api/v1/account/registrations", new { email, password = Password, displayName = "Sam" });
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);
        var (_, token) = await LinkFromEmailAsync(app, email, "confirm-email");
        using var confirmed = await browser.PostAsync("/api/v1/account/email-confirmations", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        return email;
    }

    /// <summary>The newest link of a kind Mailpit holds for an address, once it holds <paramref name="atLeast"/> of them.</summary>
    public static async Task<(string Email, string Token)> LinkFromEmailAsync(AppHostFixture app, string to, string page, int atLeast = 1)
    {
        using var mail = new HttpClient { BaseAddress = app.App.GetEndpoint("mail", "http") };

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var search = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}", Cancel);
            var links = new List<(string Email, string Token)>();

            // Mailpit lists the newest first.
            foreach (var message in search.GetProperty("messages").EnumerateArray())
            {
                var full = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/message/{message.GetProperty("ID").GetString()}", Cancel);
                var match = Link().Match(full.GetProperty("Text").GetString() ?? string.Empty);
                if (match.Success && match.Groups["page"].Value == page)
                {
                    links.Add((Uri.UnescapeDataString(match.Groups["email"].Value), Uri.UnescapeDataString(match.Groups["token"].Value)));
                }
            }

            if (links.Count >= atLeast)
            {
                return links[0];
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), Cancel);
        }

        throw new InvalidOperationException($"No {page} email reached Mailpit for {to}.");
    }

    public static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using (response)
        {
            return (await response.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel)).GetProperty("code").GetString();
        }
    }

    [GeneratedRegex(@"/app/account/(?<page>[a-z-]+)#email=(?<email>[^&\s]+)&token=(?<token>[^\s]+)")]
    private static partial Regex Link();
}

/// <summary>
/// A browser at the gateway: its own cookie jar, and the antiforgery token it was last given, sent with every unsafe
/// request as the signed-in app sends it.
/// </summary>
internal sealed class Browser : IDisposable
{
    private readonly HttpClientHandler handler;
    private string? requestToken;

    public Browser(AppHostFixture app)
    {
        handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            // The local development certificate; this test only ever talks to the AppHost on this machine.
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        Client = new HttpClient(handler) { BaseAddress = app.App.GetEndpoint("gateway", "https") };
    }

    public HttpClient Client { get; }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async Task<T> GetAsync<T>(string path) =>
        (await Client.GetFromJsonAsync<T>(path, Journeys.Json, Cancel))!;

    public Task<HttpResponseMessage> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body);

    /// <summary>Posts a multipart form, as a browser sends an upload.</summary>
    public async Task<HttpResponseMessage> PostFormAsync(string path, HttpContent form)
    {
        requestToken ??= (await GetAsync<Antiforgery>("/bff/antiforgery")).RequestToken;

        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", requestToken);
        return await Client.SendAsync(request, Cancel);
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
    {
        requestToken ??= (await GetAsync<Antiforgery>("/bff/antiforgery")).RequestToken;

        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-XSRF-TOKEN", requestToken);
        var response = await Client.SendAsync(request, Cancel);

        // A sign-in or sign-out changes who the token is bound to; the next request fetches a fresh one.
        if (path.StartsWith("/bff/sign-", StringComparison.Ordinal))
        {
            requestToken = null;
        }

        return response;
    }

    public void Dispose()
    {
        Client.Dispose();
        handler.Dispose();
    }

    private sealed record Antiforgery(string RequestToken);
}
