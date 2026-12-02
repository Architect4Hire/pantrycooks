using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.ServiceDefaults;

namespace PantryCooks.Gateway.Edge;

/// <summary>
/// The paths the edge answers itself because no service owns them yet, or because a browser may never reach
/// them (<c>.claude/rules/gateway.md</c>, "Routing").
/// </summary>
public static class UnroutedPaths
{
    /// <summary>
    /// Maps <c>/api/**</c> and <c>/internal/**</c> to 404.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>/internal/**</c> is permanent: internal service-to-service routes are never routed from browsers.
    /// </para>
    /// <para>
    /// <c>/api/**</c> is temporary. The route table is the service catalog's, and each service's own prompt adds
    /// its paths to it; until the first service exists there is nothing to forward to, and a catch-all that fell
    /// through to the SSR host would answer an API call with a public page. It is a 404 rather than a 503
    /// because the path does not exist, which is also what it will answer for an unknown path once services
    /// are routed.
    /// </para>
    /// </remarks>
    public static WebApplication MapUnroutedPaths(this WebApplication app)
    {
        app.Map("/api/{**rest}", NotFound);
        app.Map("/internal/{**rest}", NotFound);

        return app;

        static IResult NotFound() => Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Not found.",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = EdgeHardening.CodeForStatus(StatusCodes.Status404NotFound),
                [ProblemRetry.Extension] = ProblemRetry.None,
            });
    }
}
