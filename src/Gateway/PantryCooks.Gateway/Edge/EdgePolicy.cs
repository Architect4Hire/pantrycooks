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

    /// <summary>
    /// The gateway's sign-in route (RP.0.5): a few attempts per address a minute, on top of Identity's own lockout of
    /// one account, so neither guessing one account's password nor trying one password on many accounts is cheap.
    /// </summary>
    public const string SignInPolicy = "sign-in";

    /// <summary>
    /// Identity's account routes (RP.0.5): sign-up and the two links that send email are anonymous, so each address
    /// may ask only so often.
    /// </summary>
    public const string AccountPolicy = "account";

    /// <summary>
    /// A signed-in account's own data (RP.0.7: <c>/api/v1/me/preferences</c>). Separate from
    /// <see cref="AccountPolicy"/> on purpose: sharing it would let a household saving its preferences spend the
    /// budget that keeps sign-up and the two link routes from being abused, and the two have nothing else in
    /// common.
    /// </summary>
    public const string AccountDataPolicy = "account-data";

    /// <summary>
    /// Asking for and downloading a data export (RP.0.8: <c>/api/v1/me/exports…</c>). Its own policy because the
    /// work is not like reading a record: each archive is built from the account's rows at the moment it is asked
    /// for, so it is the one route here that costs something to answer. The account's own daily cap is a separate
    /// bound, counted in Identity from the rows the work writes (<c>.claude/rules/backend.md</c>, "Limits");
    /// this one bounds a client.
    /// </summary>
    public const string AccountExportPolicy = "account-export";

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

            limiter.AddPolicy(SignInPolicy, context => PerAddress(context, options => options.SignInPermitsPerMinute));
            limiter.AddPolicy(AccountPolicy, context => PerAddress(context, options => options.AccountPermitsPerMinute));
            limiter.AddPolicy(AccountDataPolicy, context => PerAddress(context, options => options.AccountDataPermitsPerMinute));
            limiter.AddPolicy(AccountExportPolicy, context => PerAddress(context, options => options.AccountExportPermitsPerMinute));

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

    /// <summary>
    /// A fixed one-minute window per connection address, for the routes that need a tighter bound than public reads.
    /// The same partition caveat as <see cref="PublicReadPolicy"/>: RP.13.2 makes it trusted-proxy aware.
    /// </summary>
    private static RateLimitPartition<string> PerAddress(HttpContext context, Func<EdgePolicyOptions, int> permits)
    {
        var options = context.RequestServices.GetRequiredService<IOptions<EdgePolicyOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits(options),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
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
