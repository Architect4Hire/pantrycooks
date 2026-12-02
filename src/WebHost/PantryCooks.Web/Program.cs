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

// The signed-in app is a document, not data: the gateway's nonce for this response (or this host's own, when it
// is reached directly), named in the policy and written onto the shell (SpaShell).
app.UseDocumentNonceBehindEdge();
app.UseDocumentSecurityHeaders();

if (Directory.Exists(bundleDirectory))
{
    var bundle = new PhysicalFileProvider(bundleDirectory);
    var shell = new SpaShell(Path.Combine(bundleDirectory, "index.html"));
    var shellFile = $"{spa.BasePath}/index.html";

    // The shell is written per response with its nonce, never served as a static file: a request for it by name
    // goes to the same place as the app's own routes.
    app.Use((context, next) =>
    {
        if (context.Request.Path.Equals(shellFile, StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = $"{spa.BasePath}/";
        }

        return next(context);
    });

    // Hashed assets are immutable; the shell is revalidated so a new deployment's bundles load.
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = bundle,
        RequestPath = spa.BasePath,
        ContentTypeProvider = new FileExtensionContentTypeProvider(),
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
            "public, max-age=31536000, immutable",
    });

    // Explicit, and it has to come after the static files: WebApplication otherwise inserts routing at the top
    // of the pipeline, the fallback below is then selected for /app/main-<hash>.js before static files run, and
    // the static file middleware stands aside for an already-selected endpoint — so every asset would be served
    // the shell's HTML and the app would never start. StaticAssetsBundleTests holds this order.
    app.UseRouting();

    app.MapDefaultEndpoints();

    // Deep links inside the signed-in app resolve to its shell; the browser router takes it from there.
    app.MapFallback($"{spa.BasePath}/{{**rest}}", (Delegate)shell.RenderAsync);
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
