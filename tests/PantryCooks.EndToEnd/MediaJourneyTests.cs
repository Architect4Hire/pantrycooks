using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The photo pipeline (RP.1.1, NF-10) across the real stack: a cook signs in, uploads a picture through the gateway,
/// ClamAV scans it, Azurite holds the original, the worker writes the responsive renditions, and a visitor who is not
/// signed in is served one. The same cook's next upload is EICAR, which the engine refuses. Then the cook deletes
/// their account and every byte of it goes.
///
/// One journey rather than several, because every journey in the run shares one address and so one account
/// rate-limit window at the gateway.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed class MediaJourneyTests(AppHostFixture app)
{
    /// <summary>
    /// The EICAR test file: the one string every antivirus engine is required to report, and the only honest way to
    /// prove a scan really happens without putting malware in a repository.
    /// </summary>
    private const string Eicar =
        @"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cook_uploads_a_picture_a_visitor_is_served_it_and_deleting_the_account_removes_it()
    {
        using var cook = new Browser(app);
        await Journeys.SignedUpAndInAsync(app, cook);

        // ---- Upload -------------------------------------------------------------------------------------------
        using var form = Journeys.PictureForm();
        using var uploaded = await cook.PostFormAsync("/api/v1/media/uploads", form);

        // The scanner loads its signature database on a cold start; until it answers, an upload is refused with a
        // 503 rather than stored unscanned (.claude/rules/media.md).
        var accepted = uploaded.StatusCode == HttpStatusCode.Accepted
            ? uploaded
            : await EventuallyAcceptedAsync(cook);

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var asset = await accepted.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
        var assetId = asset.GetProperty("id").GetGuid();

        Assert.Equal("scanned", asset.GetProperty("status").GetString());
        Assert.Equal(400, asset.GetProperty("width").GetInt32());

        // ---- The worker renders it ---------------------------------------------------------------------------
        var ready = await EventuallyAsync(async () =>
        {
            var current = await cook.GetAsync<JsonElement>($"/api/v1/media/assets/{assetId}");
            return current.GetProperty("status").GetString() == "ready" ? current : (JsonElement?)null;
        });

        var sources = ready.GetProperty("sources").EnumerateArray().ToList();
        Assert.Equal(["avif", "webp", "jpeg"], [.. sources.Select(source => source.GetProperty("format").GetString())]);

        foreach (var source in sources)
        {
            var srcset = source.GetProperty("srcset").GetString()!;
            Assert.Contains("320w", srcset, StringComparison.Ordinal);
            Assert.Contains("400w", srcset, StringComparison.Ordinal);
        }

        // ---- A visitor who is not signed in is served a rendition ---------------------------------------------
        var avif = sources.Single(source => source.GetProperty("format").GetString() == "avif");
        var narrowest = avif.GetProperty("renditions").EnumerateArray().First();
        var renditionUrl = narrowest.GetProperty("url").GetString()!;

        using var visitor = new Browser(app);
        using var served = await visitor.Client.GetAsync(renditionUrl, Cancel);

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/avif", served.Content.Headers.ContentType!.MediaType);
        Assert.True(served.Headers.CacheControl!.Public);

        // A rendition's bytes never change, so a CDN may keep it for ever.
        Assert.Contains("immutable", served.Headers.CacheControl.ToString(), StringComparison.Ordinal);
        Assert.NotNull(served.Headers.ETag);
        Assert.NotEmpty(await served.Content.ReadAsByteArrayAsync(Cancel));

        // ---- The scan is a real engine, not a stub -------------------------------------------------------------
        //
        // In the same journey as the accepted upload, deliberately: the scanner has demonstrably answered by now, so
        // a refusal here is its verdict rather than a cold start — and a journey of its own would sign up a second
        // account, which pushes the whole run past the gateway's account limit for this address.
        //
        // EICAR is the string every engine is required to report, and the only honest way to prove a scan happens
        // without putting malware in a repository. It is given the shape of a picture so that what refuses it is the
        // scanner and not the inspector.
        var infected = Journeys.PictureBytes
            .Concat(System.Text.Encoding.ASCII.GetBytes(Eicar))
            .ToArray();

        using var infectedForm = Journeys.PictureForm(infected);
        using var refused = await cook.PostFormAsync("/api/v1/media/uploads", infectedForm);

        // Either reader refuses it; both refusals mean nothing of it was stored.
        Assert.Contains(refused.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });

        var refusal = await refused.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
        Assert.Contains(
            refusal.GetProperty("code").GetString(),
            new[] { "media.upload.unreadable", "media.upload.infected.unprocessable" });

        // Whatever the engine found, it is the engine's business and not the response's.
        Assert.DoesNotContain("EICAR", refusal.ToString(), StringComparison.OrdinalIgnoreCase);

        // ---- Deleting the account erases the picture ----------------------------------------------------------
        using var removal = await cook.PostAsync("/api/v1/account/deletions", new { currentPassword = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, removal.StatusCode);

        // Identity publishes, Media erases, and the rendition stops being served — eventually, because the two
        // services agree by event (.claude/rules/services.md, "Consistency").
        await EventuallyAsync<bool>(async () =>
        {
            using var gone = await visitor.Client.GetAsync(renditionUrl, Cancel);
            return gone.StatusCode == HttpStatusCode.NotFound ? true : null;
        });
    }

    /// <summary>Uploads until the scanner has finished loading its signatures.</summary>
    private static async Task<HttpResponseMessage> EventuallyAcceptedAsync(Browser cook) =>
        await EventuallyAsync(async () =>
        {
            using var form = Journeys.PictureForm();
            var response = await cook.PostFormAsync("/api/v1/media/uploads", form);
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                return response;
            }

            response.Dispose();
            return null;
        }, TimeSpan.FromMinutes(4));

    /// <summary>
    /// Reads until <paramref name="read"/> answers. Two services agreeing by event are eventually consistent, so a
    /// journey waits for the answer rather than assuming the next request has it
    /// (<c>.claude/rules/services.md</c>, "Consistency").
    /// </summary>
    private static async Task<T> EventuallyAsync<T>(Func<Task<T?>> read, TimeSpan? within = null)
        where T : struct
    {
        var deadline = DateTimeOffset.UtcNow + (within ?? TimeSpan.FromMinutes(2));
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await read() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        throw new TimeoutException("The pipeline did not get there in time.");
    }

    private static async Task<HttpResponseMessage> EventuallyAsync(
        Func<Task<HttpResponseMessage?>> read, TimeSpan within)
    {
        var deadline = DateTimeOffset.UtcNow + within;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await read() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), Cancel);
        }

        throw new TimeoutException("The malware scanner never became ready.");
    }
}
