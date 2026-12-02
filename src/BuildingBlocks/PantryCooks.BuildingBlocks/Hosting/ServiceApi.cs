using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.BuildingBlocks.Hosting;

/// <summary>
/// The HTTP surface every service's Api shares: gateway-token authentication for its own audience, the problem
/// shape, and controllers behind the default policy. A service's <c>Program.cs</c> is then its own registrations
/// between <c>AddServiceDefaults</c> and these two calls.
/// </summary>
public static class ServiceApi
{
    /// <param name="builder">The service's host.</param>
    /// <param name="service">The service's name, lower case, e.g. <c>recipes</c>: its token audience.</param>
    public static WebApplicationBuilder AddServiceApi(this WebApplicationBuilder builder, string service)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddGatewayTokenAuthentication(service);
        builder.Services.AddServiceProblems();
        builder.Services.AddControllers()
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ProblemResults.MalformedRequest);

        return builder;
    }

    /// <summary>The middleware order every service uses, and its controllers behind the gateway-token policy.</summary>
    public static WebApplication UseServiceApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Problems for anything that escapes a controller (a concurrency conflict is a 409; everything else a 500
        // with no detail), and for a status with no body (a 401 from authentication).
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapAuthenticatedControllers();
        return app;
    }
}
