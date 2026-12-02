using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PantryCooks.ServiceDefaults;

namespace PantryCooks.Gateway.Edge;

/// <summary>
/// Everything the edge applies before a request is forwarded: problem shape, request-size limit, security
/// headers, rate limits and the correlation identifier (<c>.claude/rules/gateway.md</c>, "Edge policy").
/// </summary>
/// <remarks>
/// The gateway holds no business logic. It authenticates the browser session — from RP.0.5, when there is one to
/// authenticate — enforces this policy, and forwards.
/// </remarks>
public static class EdgePolicy
{
    /// <summary>The rate-limit policy anonymous reads of public pages go through.</summary>
    public const string PublicReadPolicy = "public-read";

    public static WebApplicationBuilder AddEdgePolicy(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<EdgePolicyOptions>()
            .Bind(builder.Configuration.GetSection(EdgePolicyOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.Services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = EdgeHardening.AddStandardExtensions);

        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PublicReadPolicy, context =>
            {
                var options = context.RequestServices.GetRequiredService<IOptions<EdgePolicyOptions>>().Value;

                // Partitioned by the connection's address. RP.13.2 replaces this with a trusted-proxy aware
                // partition; behind a proxy that does not set it, every caller shares one partition, which
                // refuses too early rather than too late.
                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = options.RateLimitPermitsPerWindow,
                        Window = TimeSpan.FromSeconds(options.RateLimitWindowSeconds),
                        QueueLimit = options.RateLimitQueueLimit,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    });
            });

            limiter.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests.",
                    },
                }).ConfigureAwait(false);

                _ = cancellationToken;
            };
        });

        return builder;
    }

    public static WebApplication UseEdgePolicy(this WebApplication app)
    {
        // First, so the identifier is on an error response too.
        app.UseCorrelationId();

        // Documents, not data: the gateway returns the SSR host's and the web host's own pages. The gateway makes
        // each response's nonce, forwards it to the host that renders the page, and names it in the policy, so the
        // page's inline styles and scripts run and nothing else inline does (DocumentNonce).
        app.UseDocumentNonceAtEdge();
        app.UseDocumentSecurityHeaders();

        // An error the gateway makes itself looks like every other PantryCooks error. Without these two, a
        // host that cannot be reached is answered with a bare 502 or 504 — no body, no content type, no error
        // code and no retry advice — and a client cannot tell "wait and try again" from "stop"
        // (.claude/rules/api-contract.md, "Shapes"). Both write ProblemDetails because AddProblemDetails is
        // registered above, so they carry the same `code` and `retry` extensions as any other problem.
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseRequestBodyLimit();
        app.UseRateLimiter();

        return app;
    }
}
