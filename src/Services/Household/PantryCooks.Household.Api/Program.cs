using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Household.Api.Consumers;
using PantryCooks.Household.Api.Hosting;
using PantryCooks.Household.Contracts;
using PantryCooks.Household.Domain;
using PantryCooks.Identity.Contracts;

// The Household service (AC-02, RP.5.1): households, who belongs to them, and the invitations into them. The household
// is the tenant for everything this service will own — shopping lists, meal plans and the pantry arrive with their own
// prompts — so what is here first is the scope they are all filtered to (.claude/rules/tenancy.md).
//
// It consumes two of Identity's events: AccountRegistered, which gives an account its personal household, and
// AccountDeletionRequested, which it answers with Household.AccountDataErased (PC-53), the one event it publishes. It
// calls no other service: a household's people are known by names they choose here, so nothing is asked of Identity.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddHouseholdDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountRegisteredV1, AccountRegisteredConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(HouseholdService.Name);
builder.Services.AddHostedService<InvitationSweep>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
