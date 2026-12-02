using PantryCooks.Gateway.Edge;
using PantryCooks.Gateway.InternalTokens;
using PantryCooks.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The gateway is the browser's only door (.claude/rules/gateway.md), so it reports unready while a host it
// fronts cannot answer. Neither is a liveness check: the gateway itself is alive either way.
builder.AddDownstreamHealthCheck("ssr");
builder.AddDownstreamHealthCheck("web");

builder.AddEdgePolicy();

// The gateway owns the signing key and mints every token a service accepts (.claude/rules/auth.md). Service tokens
// are issued on a second, internal endpoint no browser reaches; user tokens arrive with sessions in RP.0.5.
builder.AddServiceTokenIssuance();

// Routes, header transforms and the "https+http://ssr" destinations live in appsettings.json (ReverseProxy).
// Aspire service discovery resolves them; no host or port is configured here.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

app.UseEdgePolicy();

app.MapDefaultEndpoints();
app.MapServiceTokenIssuance();
app.MapUnroutedPaths();

app.MapReverseProxy();

app.Run();
