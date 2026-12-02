using PantryCooks.Gateway.Edge;
using PantryCooks.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The gateway is the browser's only door (.claude/rules/gateway.md), so it reports unready while a host it
// fronts cannot answer. Neither is a liveness check: the gateway itself is alive either way.
builder.AddDownstreamHealthCheck("ssr");
builder.AddDownstreamHealthCheck("web");

builder.AddEdgePolicy();

// Routes, header transforms and the "https+http://ssr" destinations live in appsettings.json (ReverseProxy).
// Aspire service discovery resolves them; no host or port is configured here.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

app.UseEdgePolicy();

app.MapDefaultEndpoints();
app.MapUnroutedPaths();

app.MapReverseProxy();

app.Run();
