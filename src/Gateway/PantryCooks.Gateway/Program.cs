using PantryCooks.Gateway.Edge;
using PantryCooks.Gateway.InternalTokens;
using PantryCooks.Gateway.Sessions;
using PantryCooks.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The gateway is the browser's only door (.claude/rules/gateway.md), so it reports unready while a host it
// fronts cannot answer. Neither is a liveness check: the gateway itself is alive either way.
builder.AddDownstreamHealthCheck("ssr");
builder.AddDownstreamHealthCheck("web");

builder.AddEdgePolicy();

// The gateway owns the signing key and mints every token a service accepts (.claude/rules/auth.md). Service tokens
// are issued on a second, internal endpoint no browser reaches; user tokens are minted per request from the session.
builder.AddServiceTokenIssuance();

// The browser session (RP.0.5): a cookie over a Redis ticket, antiforgery, and Identity's session checks.
builder.AddBrowserSession();

// Routes, header transforms and the "https+http://…" destinations live in appsettings.json (ReverseProxy).
// Aspire service discovery resolves them; no host or port is configured here.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddUserTokenTransform()
    // A route whose answer changes what the session holds — the consent write — has the session read again before
    // its response is written (RP.0.11).
    .AddSessionRefreshTransform();

var app = builder.Build();

app.UseEdgePolicy();
app.UseBrowserSession();

app.MapDefaultEndpoints();
app.MapServiceTokenIssuance();
app.MapSessionEndpoints();
app.MapUnroutedPaths();

app.MapReverseProxy();

app.Run();
