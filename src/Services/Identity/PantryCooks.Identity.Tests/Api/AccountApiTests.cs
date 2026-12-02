using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Api;

/// <summary>
/// The account and internal session routes over HTTP: which token each takes, the problem shape of a refusal, and
/// a whole sign-up as a browser's requests would make it once the gateway has forwarded them.
/// </summary>
public sealed class AccountApiTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private async Task<Guid> ConfirmedAccountAsync(string email)
    {
        using var anonymous = api.Anonymous();
        using var registered = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email, password = IdentityHost.Password, displayName = "Sam" }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var link = api.Messages.Last(AccountMessageKind.EmailConfirmation, email);
        using var confirmed = await anonymous.PostAsJsonAsync("/api/v1/account/email-confirmations",
            new { email, token = link.Token }, Cancel);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        return link.AccountId;
    }

    [Fact]
    public async Task A_visitor_signs_up_confirms_and_the_gateway_signs_them_in()
    {
        var email = UniqueEmail();
        var accountId = await ConfirmedAccountAsync(email);

        using var gateway = api.AsService(IdentityService.SessionCaller);
        using var verified = await gateway.PostAsJsonAsync(
            "/" + IdentitySessionRoutes.VerifyCredentials, new VerifyCredentialsRequest(email, IdentityHost.Password), Cancel);

        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var session = (await verified.Content.ReadFromJsonAsync<SessionAccount>(Json, Cancel))!;
        Assert.Equal(accountId, session.AccountId);

        using var user = api.AsUser(accountId);
        using var own = await user.GetAsync("/api/v1/account", Cancel);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(email, (await own.Content.ReadFromJsonAsync<AccountServiceModel>(Json, Cancel))!.Email);
    }

    [Fact]
    public async Task Sign_up_answers_202_and_the_same_body_whether_or_not_the_address_has_an_account()
    {
        var email = UniqueEmail();
        await ConfirmedAccountAsync(email);

        using var anonymous = api.Anonymous();
        using var again = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email, password = IdentityHost.Password, displayName = "Someone else" }, Cancel);
        using var fresh = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email = UniqueEmail(), password = IdentityHost.Password, displayName = "Sam" }, Cancel);

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal(await fresh.Content.ReadAsStringAsync(Cancel), await again.Content.ReadAsStringAsync(Cancel));
    }

    [Fact]
    public async Task A_refused_sign_up_is_a_problem_with_its_code_its_retry_advice_and_the_field_it_is_about()
    {
        using var anonymous = api.Anonymous();
        using var refused = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email = "not-an-address", password = IdentityHost.Password, displayName = "Sam" }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel);
        Assert.Equal(AccountErrorCodes.RegistrationInvalid, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Reading_or_changing_an_account_needs_a_signed_in_user()
    {
        using var anonymous = api.Anonymous();
        using var read = await anonymous.GetAsync("/api/v1/account", Cancel);
        using var change = await anonymous.PostAsJsonAsync("/api/v1/account/password-changes",
            new { currentPassword = IdentityHost.Password, newPassword = "a brand new passphrase" }, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);
    }

    [Fact]
    public async Task A_service_token_is_not_a_user_on_an_account_route()
    {
        var accountId = await ConfirmedAccountAsync(UniqueEmail());

        using var service = api.AsService(IdentityService.SessionCaller, onBehalfOf: accountId);
        using var read = await service.GetAsync("/api/v1/account", Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
    }

    [Fact]
    public async Task The_internal_session_routes_refuse_a_visitor_a_user_and_any_service_but_the_gateway()
    {
        var email = UniqueEmail();
        var accountId = await ConfirmedAccountAsync(email);
        var request = new VerifyCredentialsRequest(email, IdentityHost.Password);
        var path = "/" + IdentitySessionRoutes.VerifyCredentials;

        using var anonymous = api.Anonymous();
        using var user = api.AsUser(accountId);
        using var recipes = api.AsService("recipes");

        using var byVisitor = await anonymous.PostAsJsonAsync(path, request, Cancel);
        using var byUser = await user.PostAsJsonAsync(path, request, Cancel);
        using var byAnotherService = await recipes.PostAsJsonAsync(path, request, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, byVisitor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byUser.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byAnotherService.StatusCode);
        Assert.DoesNotContain(accountId.ToString(), await byAnotherService.Content.ReadAsStringAsync(Cancel), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_refused_sign_in_says_nothing_but_its_code()
    {
        var email = UniqueEmail();
        await ConfirmedAccountAsync(email);

        using var gateway = api.AsService(IdentityService.SessionCaller);
        using var refused = await gateway.PostAsJsonAsync("/" + IdentitySessionRoutes.VerifyCredentials,
            new VerifyCredentialsRequest(email, "not the password at all"), Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadAsStringAsync(Cancel);
        Assert.Contains(AccountErrorCodes.SignInFailed, body, StringComparison.Ordinal);
        Assert.DoesNotContain(email, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
    }
}

/// <summary>
/// The reviewed HTTP contract, <c>Api/Snapshots/openapi-v1.json</c> (<c>.claude/rules/api-contract.md</c>,
/// "Compatibility"): regenerate it with <c>UPDATE_OPENAPI_SNAPSHOT=1</c> and read the diff.
/// </summary>
public sealed class OpenApiContractTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
