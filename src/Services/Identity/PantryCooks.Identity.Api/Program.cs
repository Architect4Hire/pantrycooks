using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;

// The Identity service (RP.0.5): local accounts, email confirmation, password reset and change, and the internal
// session checks the gateway signs browsers in with (.claude/rules/auth.md). It publishes no event yet.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddIdentityDomain();
builder.AddServiceMessaging();
builder.AddServiceApi(IdentityService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
