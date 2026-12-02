using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Problems;
using StackExchange.Redis;

namespace PantryCooks.Gateway.Sessions;

/// <summary>
/// The browser session (<c>.claude/rules/auth.md</c>, "Browser session"; CreatorPantry's B-02/B-13 gateway session,
/// copied): an <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c> cookie holding only a session id, a ticket in
/// Redis, antiforgery on every unsafe request, and Identity asked every few minutes whether the session still holds.
/// The browser never sees a token.
/// </summary>
public static class BrowserSession
{
    /// <summary>The Redis resource the tickets and the Data Protection keys live in.</summary>
    public const string CacheResourceName = "cache";

    /// <summary>The Aspire resource the gateway reaches Identity by.</summary>
    public const string IdentityResourceName = "identity-api";

    public const string AntiforgeryInvalidCode = "antiforgery.invalid";

    public static WebApplicationBuilder AddBrowserSession(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;

        services.AddOptions<SessionOptions>()
            .Bind(builder.Configuration.GetSection(SessionOptions.SectionName))
            .Validate(SessionOptions.IsValid, SessionOptions.ValidationMessage)
            .ValidateOnStart();

        // Tickets and the key ring the cookie is protected with live in Redis, so every gateway instance shares them
        // and a restart signs nobody out.
        builder.AddRedisDistributedCache(CacheResourceName);
        services.AddDataProtection()
            .SetApplicationName("PantryCooks.Gateway")
            .ProtectKeysAtRest(builder.Configuration, builder.Environment);
        services.AddOptions<KeyManagementOptions>().Configure<IServiceProvider>((options, provider) =>
            options.XmlRepository = new RedisXmlRepository(
                () => provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase(), "gateway:data-protection-keys"));

        services.AddSingleton<ITicketStore, DistributedTicketStore>();
        services.AddScoped<SessionValidator>();

        // No retries: checking a password twice would count a wrong one twice toward lockout. RemoveAllResilienceHandlers
        // is experimental (EXTEXP0001); it is the supported way out of the defaults ServiceDefaults gives every client.
#pragma warning disable EXTEXP0001
        services.AddHttpClient<IdentitySessionClient>(client =>
            {
                client.BaseAddress = new Uri($"https+http://{IdentityResourceName}");
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = SessionOptions.CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Path = "/";
                options.Cookie.IsEssential = true;
                options.SlidingExpiration = true;

                // An API edge: a status, never a redirect to a sign-in page.
                options.Events.OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden);
                options.Events.OnValidatePrincipal = context =>
                    context.HttpContext.RequestServices.GetRequiredService<SessionValidator>().ValidateAsync(context);
            });
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<ITicketStore, IOptions<SessionOptions>>((cookie, store, session) =>
            {
                cookie.SessionStore = store;
                cookie.ExpireTimeSpan = session.Value.IdleTimeout;
            });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = SessionOptions.AntiforgeryHeaderName;
            options.Cookie.Name = SessionOptions.AntiforgeryCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });

        return builder;
    }

    /// <summary>
    /// Reads the session, and checks the antiforgery token, on the paths that use them: the API and the gateway's own
    /// session routes. A public page, a signed-in bundle or an asset is answered without touching the session at all.
    /// </summary>
    public static WebApplication UseBrowserSession(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseWhen(context => UsesSession(context.Request), branch =>
        {
            branch.UseAuthentication();

            // Every unsafe request to the API or the session routes carries the token the page was given. The cookie
            // is SameSite=Strict as well; this is the second lock (.claude/rules/auth.md, "Browser session").
            branch.Use(async (context, next) =>
            {
                if (RequiresAntiforgery(context.Request))
                {
                    try
                    {
                        await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context).ConfigureAwait(false);
                    }
                    catch (AntiforgeryValidationException)
                    {
                        await SessionEndpoints.Problem(StatusCodes.Status400BadRequest, AntiforgeryInvalidCode,
                            "The request is missing a valid antiforgery token. Reload the page and try again.", ProblemRetry.Reread)
                            .ExecuteAsync(context).ConfigureAwait(false);
                        return;
                    }
                }

                await next(context).ConfigureAwait(false);
            });
        });

        return app;
    }

    internal static bool UsesSession(HttpRequest request) =>
        request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        || request.Path.StartsWithSegments(SessionEndpoints.Prefix, StringComparison.OrdinalIgnoreCase);

    private static bool RequiresAntiforgery(HttpRequest request) =>
        !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)
            || HttpMethods.IsOptions(request.Method) || HttpMethods.IsTrace(request.Method));

    private static Task SetStatus(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
