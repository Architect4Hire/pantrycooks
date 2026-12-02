using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using PantryCooks.ServiceDefaults;
using PantryCooks.Web;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddOptions<SpaOptions>()
    .Bind(builder.Configuration.GetSection(SpaOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

var spa = builder.Configuration.GetSection(SpaOptions.SectionName).Get<SpaOptions>() ?? new SpaOptions();
var bundleDirectory = string.IsNullOrWhiteSpace(spa.BundlePath)
    ? Path.Combine(builder.Environment.ContentRootPath, "wwwroot")
    : Path.GetFullPath(spa.BundlePath, builder.Environment.ContentRootPath);

builder.Services.AddHealthChecks().AddTypeActivatedCheck<BundleHealthCheck>(
    "bundle",
    failureStatus: HealthStatus.Unhealthy,
    tags: ["bundle"],
    args: [Path.Combine(bundleDirectory, "index.html")]);

var app = builder.Build();

// The signed-in app is a document, not data.
app.UseSecurityHeaders(EdgeHardening.DocumentContentSecurityPolicy);

if (Directory.Exists(bundleDirectory))
{
    var bundle = new PhysicalFileProvider(bundleDirectory);

    // Hashed assets are immutable; index.html is revalidated so a new deployment's bundles load.
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = bundle,
        RequestPath = spa.BasePath,
        ContentTypeProvider = new FileExtensionContentTypeProvider(),
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
            context.File.Name.Equals("index.html", StringComparison.OrdinalIgnoreCase)
                ? "no-cache"
                : "public, max-age=31536000, immutable",
    });

    // Explicit, and it has to come after the static files: WebApplication otherwise inserts routing at the top
    // of the pipeline, the fallback below is then selected for /app/main-<hash>.js before static files run, and
    // the static file middleware stands aside for an already-selected endpoint — so every asset would be served
    // the shell's HTML and the app would never start. StaticAssetsBundleTests holds this order.
    app.UseRouting();

    app.MapDefaultEndpoints();

    // Deep links inside the signed-in app resolve to its shell; the browser router takes it from there.
    app.MapFallbackToFile($"{spa.BasePath}/{{**rest}}", "index.html", new StaticFileOptions
    {
        FileProvider = bundle,
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
    });
}
else
{
    app.MapDefaultEndpoints();

    // A clean clone that has not built the workspace yet. The readiness check already says so; this is what a
    // developer sees in the browser instead of a bare 404.
    app.MapGet($"{spa.BasePath}/{{**rest}}", (IOptions<SpaOptions> options) => Results.Text(
        "The signed-in app bundle has not been built. Run `npm ci && npm run build` in src/web, or start the "
        + "whole application with `aspire run`, which builds it. Expected it at "
        + $"{options.Value.BundlePath}.",
        "text/plain"));
}

app.Run();
