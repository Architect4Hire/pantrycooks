using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Realtime;

namespace PantryCooks.Household.Api.Realtime;

/// <summary>
/// A household's open pages (SL-06, NF-05, RP.5.7): the one place a change to a shared list, the set of lists, or the
/// household's stores reaches every member's other devices.
/// </summary>
/// <remarks>
/// <para>
/// <b>The household is entered, exactly as a route enters it</b> (<c>.claude/rules/tenancy.md</c>, "Resolution"): the
/// slug in the path is resolved and the connecting account's membership confirmed through
/// <see cref="IHouseholdAccessFacade.EnterAsAsync"/> before the connection joins anything, and a caller who is not a
/// member is refused the same way an unknown household is. <b>The group is named from the household that was
/// entered</b> (<see cref="GroupFor"/>), never from the slug the client sent, which is what makes "another household
/// never receives an update" a property of this code rather than a rule to remember.
/// </para>
/// <para>
/// <b>Membership is checked again while the connection is open</b>, every
/// <see cref="HouseholdRealtimeOptions.RecheckSeconds"/>: a notice names a member by the name they chose here, so
/// somebody removed from the household must stop being told, and their page is not to be trusted to disconnect
/// itself. The check enters the household again, in its own scope, and aborts the connection when it is refused. The
/// connection is also closed outright after <see cref="HouseholdRealtimeOptions.ConnectionMinutes"/>, so the session
/// behind it is revalidated too; what a notice carries meanwhile is no part of the list itself
/// (<see cref="HouseholdLiveNotice"/>), and the read that follows one is refused.
/// </para>
/// <para>
/// The hub takes nothing from the client: it has no methods. A page connects, listens, and reads over HTTP.
/// </para>
/// </remarks>
[Authorize(GatewayTokenAuthentication.GatewayTokenPolicy)]
public sealed class HouseholdHub(
    IHouseholdAccessFacade access,
    IServiceScopeFactory scopes,
    IOptions<HouseholdRealtimeOptions> options,
    ILogger<HouseholdHub> logger) : Hub
{
    /// <summary>Where the browser connects. The household is a path segment, as it is on every household route.</summary>
    public const string Path = "/hubs/household/{householdSlug}";

    /// <summary>What the page listens for.</summary>
    public const string ChangedMethod = "listChanged";

    /// <summary>The route parameter naming the household, the same name a controller's route uses.</summary>
    private const string SlugParameter = "householdSlug";

    /// <summary>What every refused connection is told, and all it is told.</summary>
    private const string Refused = "There is no such household.";

    /// <summary>The group every connection of one household is in. Built from the entered household and nothing else.</summary>
    public static string GroupFor(Guid householdId) => $"household:{householdId:N}";

    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        var slug = http?.Request.RouteValues[SlugParameter] as string;

        // The account the gateway's own token names, as a controller reads it, and never anything the client sent.
        if (AccountOf(Context.User) is not { } accountId
            || await access.EnterAsAsync(slug, accountId, Context.ConnectionAborted).ConfigureAwait(false)
                is not { Succeeded: true, Value: var entered })
        {
            // One sentence for every refusal, as the route answers one 404 for a household that is not there and one
            // the caller is not in (.claude/rules/tenancy.md): a refusal must not say which it was.
            throw new HubException(Refused);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(entered.HouseholdId), Context.ConnectionAborted)
            .ConfigureAwait(false);
        logger.LogDebug("A page joined household {HouseholdId}.", entered.HouseholdId);

        var settings = options.Value;
        CloseLater(Context, TimeSpan.FromMinutes(settings.ConnectionMinutes));
        WatchMembership(Context, slug!, accountId, TimeSpan.FromSeconds(settings.RecheckSeconds));
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps checking that whoever this connection belongs to is still in the household, and closes it the moment they
    /// are not. Each check enters the household again in a scope of its own — the connection's own scope lives as long
    /// as the connection, and a context held open that long is not one to read with. A check that cannot be made at
    /// all leaves the connection alone and tries again: a database that is briefly away is not a removal.
    /// </summary>
    private void WatchMembership(HubCallerContext context, string slug, Guid accountId, TimeSpan every) =>
        _ = Task.Run(
            async () =>
            {
                while (!context.ConnectionAborted.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(every, context.ConnectionAborted).ConfigureAwait(false);
                        var scope = scopes.CreateAsyncScope();
                        await using var _ = scope.ConfigureAwait(false);
                        var entered = await scope.ServiceProvider.GetRequiredService<IHouseholdAccessFacade>()
                            .EnterAsAsync(slug, accountId, context.ConnectionAborted).ConfigureAwait(false);
                        if (!entered.Succeeded)
                        {
                            logger.LogInformation("A page is no longer in its household; its connection is closed.");
                            context.Abort();
                            return;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception problem)
                    {
                        logger.LogWarning(problem, "A connection's membership could not be checked; it stands until the next check.");
                    }
                }
            },
            CancellationToken.None);

    /// <summary>
    /// Closes the connection once its handshake's authorisation has stood long enough, so the page connects again and
    /// the session and the membership are checked afresh. A connection the cook closes first ends the wait.
    /// </summary>
    private static void CloseLater(HubCallerContext context, TimeSpan after) =>
        _ = Task.Delay(after, context.ConnectionAborted)
            .ContinueWith(
                _ => context.Abort(),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default);

    /// <summary>The subject of the connection's validated user token; null for anything else.</summary>
    private static Guid? AccountOf(ClaimsPrincipal? user) =>
        user?.FindFirst(GatewayTokenDefaults.TokenUseClaim)?.Value == GatewayTokenDefaults.UserTokenUse
        && Guid.TryParse(user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var account)
            ? account
            : null;
}
