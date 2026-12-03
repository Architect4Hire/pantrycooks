using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Api;

/// <summary>
/// Media's HTTP surface over the real Api host: the statuses, the problem shapes and the cache headers a CDN in
/// front of it reads.
/// </summary>
public class MediaApiTests(MediaApiFactory api) : IClassFixture<MediaApiFactory>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_upload_answers_202_with_the_asset_and_where_to_read_it()
    {
        using var client = api.AsUser();
        using var form = MediaApiFactory.Upload(TestImages.Png(800, 600));

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var asset = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        var id = asset.GetProperty("id").GetGuid();

        Assert.Equal("scanned", asset.GetProperty("status").GetString());
        Assert.Equal("recipe-photo", asset.GetProperty("purpose").GetString());
        Assert.Equal(800, asset.GetProperty("width").GetInt32());
        Assert.Empty(asset.GetProperty("sources").EnumerateArray());

        // 202 names the operation's resource, so a page knows where to read the asset again.
        Assert.Contains(id.ToString(), response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_visitor_who_is_not_signed_in_cannot_upload()
    {
        using var client = api.Anonymous();
        using var form = MediaApiFactory.Upload(TestImages.Png(400, 300));

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_service_token_cannot_reach_a_product_route()
    {
        // Product routes accept only token_use=user (.claude/rules/auth.md).
        using var client = api.AsService("recipes");
        using var form = MediaApiFactory.Upload(TestImages.Png(400, 300));

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_upload_with_no_file_is_a_400_naming_the_field()
    {
        using var client = api.AsUser();
        using var form = new MultipartFormDataContent { { new StringContent("recipe-photo"), "purpose" } };

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("media.upload.invalid", problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task A_file_that_is_not_a_picture_is_a_400_that_says_which_rule_it_broke()
    {
        using var client = api.AsUser();
        using var form = MediaApiFactory.Upload("#!/bin/sh\n"u8.ToArray());

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("media.upload.unreadable", problem.GetProperty("code").GetString());
        Assert.Equal("signature", problem.GetProperty("imageRejection").GetString());
    }

    [Fact]
    public async Task An_infected_file_is_a_422_that_says_nothing_about_what_was_found()
    {
        api.Scanner.Verdict = MalwareScanVerdict.Infected;
        try
        {
            using var client = api.AsUser();
            using var form = MediaApiFactory.Upload(TestImages.Png(400, 300));

            using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);

            Assert.Equal("media.upload.infected.unprocessable", problem.GetProperty("code").GetString());

            // The engine's signature name is an operator's business, not a response's
            // (.claude/rules/api-contract.md, "Shapes").
            Assert.DoesNotContain("Eicar", problem.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.False(problem.TryGetProperty("detail", out var detail) && detail.ValueKind != JsonValueKind.Null);
        }
        finally
        {
            api.Scanner.Verdict = MalwareScanVerdict.Clean;
        }
    }

    [Fact]
    public async Task An_upload_nothing_can_scan_is_a_503_that_advises_trying_later()
    {
        api.Scanner.Verdict = MalwareScanVerdict.Unavailable;
        try
        {
            using var client = api.AsUser();
            using var form = MediaApiFactory.Upload(TestImages.Png(400, 300));

            using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);

            Assert.Equal("media.upload.scan_unavailable.unavailable", problem.GetProperty("code").GetString());
            Assert.Equal("later", problem.GetProperty("retry").GetString());
        }
        finally
        {
            api.Scanner.Verdict = MalwareScanVerdict.Clean;
        }
    }

    [Fact]
    public async Task An_asset_nobody_has_is_a_404_for_a_visitor_and_for_a_signed_in_person_alike()
    {
        var missing = Guid.NewGuid();

        foreach (var client in new[] { api.Anonymous(), api.AsUser() })
        {
            using (client)
            {
                using var response = await client.GetAsync($"/api/v1/media/assets/{missing}", Cancel);

                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
                Assert.Equal("media.asset.not_found", problem.GetProperty("code").GetString());
            }
        }
    }

    [Fact]
    public async Task A_rendition_nobody_has_is_a_404()
    {
        using var client = api.Anonymous();

        using var response = await client.GetAsync($"/api/v1/media/renditions/{Guid.NewGuid()}", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("media.rendition.not_found", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_rendition_is_served_immutable_and_answers_a_conditional_request_without_reading_storage()
    {
        using var client = api.AsUser();
        using var form = MediaApiFactory.Upload(TestImages.Png(600, 450));
        using var uploaded = await client.PostAsync("/api/v1/media/uploads", form, Cancel);
        var asset = await uploaded.Content.ReadFromJsonAsync<JsonElement>(Cancel);

        var renditionId = await api.RenderedRenditionIdAsync(asset.GetProperty("id").GetGuid());

        using var anonymous = api.Anonymous();
        using var served = await anonymous.GetAsync($"/api/v1/media/renditions/{renditionId:D}", Cancel);

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.True(served.Headers.CacheControl!.Public);
        Assert.Contains("immutable", served.Headers.CacheControl.ToString(), StringComparison.Ordinal);
        var tag = served.Headers.ETag!;

        // A rendition's bytes never change, so a caller that has them is told so before storage is touched.
        var before = api.Store.Reads;
        using var conditional = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/media/renditions/{renditionId:D}");
        conditional.Headers.IfNoneMatch.Add(tag);
        using var unchanged = await anonymous.SendAsync(conditional, Cancel);

        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.True(unchanged.Headers.CacheControl!.Public);
        Assert.Equal(before, api.Store.Reads);
    }

    [Fact]
    public async Task A_rendition_storage_cannot_answer_for_is_a_503_not_a_500_and_not_a_404()
    {
        using var client = api.AsUser();
        using var form = MediaApiFactory.Upload(TestImages.Png(600, 450));
        using var uploaded = await client.PostAsync("/api/v1/media/uploads", form, Cancel);
        var asset = await uploaded.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        var renditionId = await api.RenderedRenditionIdAsync(asset.GetProperty("id").GetGuid());

        api.Store.Unavailable = true;
        try
        {
            using var anonymous = api.Anonymous();
            using var response = await anonymous.GetAsync($"/api/v1/media/renditions/{renditionId:D}", Cancel);

            // A 404 would say the picture is gone; a 500 would say nothing. Neither is true.
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
            Assert.Equal("media.storage.unavailable", problem.GetProperty("code").GetString());
            Assert.Equal("later", problem.GetProperty("retry").GetString());
        }
        finally
        {
            api.Store.Unavailable = false;
        }
    }

    [Fact]
    public async Task The_upload_route_declares_the_bodies_it_accepts()
    {
        // The action's own [RequestSizeLimit]; the gateway route names the same number
        // (UploadRouteLimitDriftTests).
        using var client = api.AsUser();
        using var form = MediaApiFactory.Upload(TestImages.NoisyPng(100, 100));

        using var response = await client.PostAsync("/api/v1/media/uploads", form, Cancel);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}

/// <summary>The reviewed HTTP contract (<c>.claude/rules/api-contract.md</c>, "Compatibility").</summary>
public class OpenApiContractTests(MediaApiFactory api) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task The_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync(
            PantryCooks.BuildingBlocks.Hosting.ServiceApi.OpenApiDocumentPath.Replace("{documentName}", "v1"),
            TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
