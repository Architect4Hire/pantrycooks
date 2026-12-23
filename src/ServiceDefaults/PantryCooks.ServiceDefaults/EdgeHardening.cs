using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.ServiceDefaults;

/// <summary>
/// Request-body limits and browser security headers shared by every HTTP host
/// (<c>.claude/rules/gateway.md</c>, "Edge policy").
/// </summary>
public static class EdgeHardening
{
    public const string MaxRequestBodyConfigurationKey = "Limits:MaxRequestBodyBytes";

    /// <summary>Default body limit for every route. Upload routes raise it with <c>[RequestSizeLimit]</c>.</summary>
    public const long DefaultMaxRequestBodyBytes = 4 * 1024 * 1024;

    public const string RequestTooLargeCode = ProblemCodes.RequestTooLarge;

    /// <summary>
    /// The stable code for a framework-generated problem (no application code), shared by every HTTP host so
    /// gateway- and service-generated problems look the same to a browser. Defined by
    /// <see cref="ProblemCodes.ForStatus"/> in BuildingBlocks, which services use directly.
    /// </summary>
    public static string CodeForStatus(int status) => ProblemCodes.ForStatus(status);

    /// <summary>
    /// Adds <see cref="CodeForStatus"/> and the status's <see cref="ProblemRetry"/> advice to problems that do
    /// not already carry them, and keeps exception text out of the body.
    /// </summary>
    public static void AddStandardExtensions(ProblemDetailsContext context)
    {
        var status = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;
        context.ProblemDetails.Extensions.TryAdd("code", CodeForStatus(status));
        context.ProblemDetails.Extensions.TryAdd(ProblemRetry.Extension, ProblemRetry.ForStatus(status));

        // A problem body never carries exception text, a provider body, a connection string, a storage path or
        // SQL (.claude/rules/api-contract.md, "Shapes").
        context.ProblemDetails.Detail = null;
        context.ProblemDetails.Extensions.Remove("exception");
    }

    /// <summary>
    /// Applies the configured body limit (or an endpoint's own <c>[RequestSizeLimit]</c>) to every request. A
    /// declared <c>Content-Length</c> over the limit is refused immediately with a 413 ProblemDetails; a body
    /// that grows past it while streaming is stopped by the server.
    /// </summary>
    /// <param name="app">The host.</param>
    /// <param name="perRoute">
    /// A host's own way of reading a raised limit off the route it matched, for a host whose endpoints carry no
    /// <c>[RequestSizeLimit]</c> — the gateway, whose routes are YARP configuration. An upload route's raised limit
    /// is set on both the API action and the gateway route, and <c>UploadRouteLimitDriftTests</c> fails when the two
    /// disagree (<c>.claude/rules/media.md</c>).
    /// </param>
    public static WebApplication UseRequestBodyLimit(this WebApplication app, Func<HttpContext, long?>? perRoute = null)
    {
        var limit = app.Configuration.GetValue<long?>(MaxRequestBodyConfigurationKey) ?? DefaultMaxRequestBodyBytes;
        if (limit <= 0)
        {
            throw new InvalidOperationException($"{MaxRequestBodyConfigurationKey} must be a positive number of bytes.");
        }

        app.Use(async (context, next) =>
        {
            var endpointLimit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
            var effective = endpointLimit is not null
                ? endpointLimit.MaxRequestBodySize
                : perRoute?.Invoke(context) ?? limit;

            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
            {
                feature.MaxRequestBodySize = effective;
            }

            if (effective is not null && context.Request.ContentLength > effective)
            {
                await WriteProblemAsync(context, StatusCodes.Status413PayloadTooLarge, RequestTooLargeCode,
                    $"The request body exceeds the {effective}-byte limit.");
                return;
            }

            await next(context);
        });

        return app;
    }

    /// <summary>
    /// Adds baseline browser security headers to every response (set as the response starts, so proxied
    /// responses are covered too) and HSTS outside Development.
    /// </summary>
    public static WebApplication UseSecurityHeaders(this WebApplication app, string contentSecurityPolicy) =>
        app.UseSecurityHeaders(_ => contentSecurityPolicy);

    /// <summary>
    /// The security headers for a host that returns PantryCooks' documents: <see cref="DocumentContentSecurityPolicyFor"/>
    /// with this response's <see cref="DocumentNonce"/>. Put a <c>UseDocumentNonce…</c> middleware ahead of it.
    /// </summary>
    /// <param name="app">The host.</param>
    /// <param name="frameOrigin">
    /// The one origin a given response's document may frame, or null for none. The gateway names the ad frame's for a
    /// public page (MN-01, RP.4.7); every other document frames nothing.
    /// </param>
    public static WebApplication UseDocumentSecurityHeaders(this WebApplication app, Func<HttpContext, string?>? frameOrigin = null) =>
        app.UseSecurityHeaders(context => DocumentContentSecurityPolicyFor(DocumentNonce.For(context), frameOrigin?.Invoke(context)));

    /// <summary>
    /// Adds baseline browser security headers to every response, with a policy chosen per response, and HSTS
    /// outside Development.
    /// </summary>
    public static WebApplication UseSecurityHeaders(
        this WebApplication app,
        Func<HttpContext, string> contentSecurityPolicy)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(contentSecurityPolicy);

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = contentSecurityPolicy(context);
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Permissions-Policy"] =
                    "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
                headers.Remove("Server");
                headers.Remove("X-Powered-By");
                return Task.CompletedTask;
            });

            return next(context);
        });

        return app;
    }

    /// <summary>CSP for hosts that return data, never documents: nothing may load and nothing may frame it.</summary>
    public const string ApiContentSecurityPolicy =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// CSP for the hosts that return PantryCooks' own documents — the SSR host's public pages and the signed-in
    /// bundle — with this response's nonce (<see cref="DocumentNonce"/>). One origin serves everything through the
    /// gateway, so every source is <c>'self'</c>; Fredoka and DM Sans are self-hosted (RP.0.4), so no font host is
    /// named. Embedded video (ED-03) revisits it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Scripts and style <em>elements</em> load from this origin or carry the nonce: Angular's component styles and
    /// the server-rendered page's event-replay script do, and nothing else inline runs. There is no
    /// <c>'unsafe-inline'</c> for either.
    /// </para>
    /// <para>
    /// Style <em>attributes</em> are allowed inline (<c>style-src-attr 'unsafe-inline'</c>). A nonce cannot name an
    /// attribute, and a server-rendered page carries the ones Angular's style bindings wrote — a progress bar's
    /// width — which hydration does not write again. An attribute holds declarations for one element and no
    /// selectors, so it cannot read the page the way an injected style element can.
    /// </para>
    /// <para>
    /// A display ad is a frame from <paramref name="frameOrigin"/> (MN-01, RP.4.7, PC-404), so an ad network's script runs
    /// in a document of its own and <c>script-src</c> names nobody but us. Without one, nothing at all may be framed.
    /// </para>
    /// </remarks>
    /// <param name="nonce">This response's nonce.</param>
    /// <param name="frameOrigin">The one origin the document may frame, or null for none.</param>
    public static string DocumentContentSecurityPolicyFor(string nonce, string? frameOrigin = null)
    {
        if (!DocumentNonce.IsWellFormed(nonce))
        {
            throw new ArgumentException("A document nonce is 16 bytes of base64.", nameof(nonce));
        }

        return "default-src 'self'; "
            + $"script-src 'self' 'nonce-{nonce}'; "
            + $"style-src 'self' 'nonce-{nonce}'; "
            + $"style-src-elem 'self' 'nonce-{nonce}'; "
            + "style-src-attr 'unsafe-inline'; "
            + "font-src 'self'; "
            + "img-src 'self' data: blob:; "
            + "connect-src 'self'; "
            + $"frame-src {frameOrigin ?? "'none'"}; "
            + "object-src 'none'; "
            + "frame-ancestors 'none'; "
            + "base-uri 'self'; "
            + "form-action 'self'";
    }

    internal static void ConfigureServerHeader(IServiceCollection services) =>
        services.Configure<KestrelServerOptions>(options => options.AddServerHeader = false);

    private static Task WriteProblemAsync(HttpContext context, int status, string code, string title)
    {
        context.Response.StatusCode = status;
        var problems = context.RequestServices.GetService<IProblemDetailsService>();
        if (problems is null)
        {
            return Task.CompletedTask;
        }

        return problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = status, Title = title, Extensions = { ["code"] = code } },
        }).AsTask();
    }
}
