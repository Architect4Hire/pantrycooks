using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>
/// Refuses to start a service that maps an internal route — <c>/internal/**</c> or <c>/api/v1/internal/**</c> —
/// that is anonymous, or that carries no authorization at all (a minimal-API endpoint mapped without
/// <c>RequireAuthorization</c>). Internal routes accept only service tokens (<c>.claude/rules/auth.md</c>), so the
/// mistake is caught at startup rather than by a caller who should not have been let in.
/// </summary>
internal sealed class InternalRouteGuard(EndpointDataSource endpoints) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var offenders = UnprotectedInternalRoutes(endpoints).ToList();
        if (offenders.Count > 0)
        {
            throw new InvalidOperationException(
                "Internal routes accept only service tokens and must require the gateway-token policy: "
                + string.Join(", ", offenders));
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    internal static IEnumerable<string> UnprotectedInternalRoutes(EndpointDataSource source) =>
        from endpoint in source.Endpoints.OfType<RouteEndpoint>()
        let pattern = "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/')
        where IsInternal(pattern)
            && (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || !endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any())
        select pattern;

    private static bool IsInternal(string pattern) =>
        pattern.StartsWith(GatewayTokenAuthentication.InternalPathPrefix + "/", StringComparison.OrdinalIgnoreCase)
        || pattern.StartsWith(GatewayTokenAuthentication.InternalSessionPathPrefix + "/", StringComparison.OrdinalIgnoreCase);
}
