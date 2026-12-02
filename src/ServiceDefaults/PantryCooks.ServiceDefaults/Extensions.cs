using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using PantryCooks.ServiceDefaults;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// The telemetry, health, resilience and service-discovery setup every PantryCooks host shares
/// (<c>.claude/rules/aspire.md</c>, "Configuration"). Referenced by the gateway, the web host, the migration
/// service and — from RP.0.5 onwards — every service's Api and Worker.
/// </summary>
public static class Extensions
{
    /// <summary>Readiness: every check must pass before the host is given traffic.</summary>
    public const string HealthEndpointPath = "/health";

    /// <summary>Liveness: the host is running and responsive. The uptime probe for NF-04.</summary>
    public const string AlivenessEndpointPath = "/alive";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        // Do not advertise the server implementation.
        EdgeHardening.ConfigureServerHeader(builder.Services);

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()

                    // The application's own meters, by prefix, so a service that adds one needs nothing here.
                    .AddMeter("PantryCooks.*");
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName)

                    // The application's own sources by prefix: the outbox dispatcher, the consumer host and
                    // anything a service adds, so one trace runs from the gateway through a request, its outbox
                    // message and every consumer (.claude/rules/aspire.md, "Verification").
                    .AddSource("PantryCooks.*")
                    .AddAspNetCoreInstrumentation(options =>
                        // Probes are polled constantly and say nothing about a request.
                        options.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath))
                    .AddHttpClientInstrumentation();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    /// <summary>
    /// Adds a readiness check that probes another host's liveness endpoint through service discovery, so a host
    /// that fronts others reports unready while one of them is down (NF-04). Not tagged <c>live</c>: this host
    /// being alive does not depend on its neighbours.
    /// </summary>
    /// <param name="builder">The host being configured.</param>
    /// <param name="resourceName">The Aspire resource name of the host to probe, as the AppHost declares it.</param>
    /// <param name="probePath">The path to probe on it. Defaults to <see cref="AlivenessEndpointPath"/>.</param>
    public static TBuilder AddDownstreamHealthCheck<TBuilder>(
        this TBuilder builder,
        string resourceName,
        string probePath = AlivenessEndpointPath)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

        var clientName = $"health:{resourceName}";

        // A two-second ceiling on the whole call. Every client gets the standard resilience handler from
        // AddServiceDefaults, whose own total timeout is half a minute; HttpClient.Timeout wraps that pipeline,
        // so the probe still answers quickly and a host that does not respond in two seconds is unready.
        builder.Services.AddHttpClient(clientName, client =>
        {
            client.BaseAddress = new Uri($"https+http://{resourceName}");
            client.Timeout = TimeSpan.FromSeconds(2);
        });

        builder.Services.AddHealthChecks().AddTypeActivatedCheck<DownstreamHealthCheck>(
            resourceName,
            failureStatus: HealthStatus.Unhealthy,
            tags: ["downstream"],
            args: [clientName, probePath]);

        return builder;
    }

    /// <summary>
    /// Maps the liveness and readiness probes. Mapped in <b>every</b> environment, unlike the Aspire template's
    /// development-only default: NF-04's 99.9% uptime needs something for an external monitor to poll, and the
    /// response is a status word with no component detail. Only the gateway's probes are reachable from outside
    /// (<c>.claude/rules/gateway.md</c>); every other host is internal.
    /// </summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(HealthEndpointPath).AllowAnonymous();

        app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("live"),
        }).AllowAnonymous();

        return app;
    }
}
