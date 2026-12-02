using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.MigrationService;
using PantryCooks.SampleConsumer.Domain;
using PantryCooks.SamplePublisher.Domain;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var migrations = new SchemaMigrations();

// Each service's own prompt registers its context and the schema it owns here, and adds the ProjectReference to
// its Domain in this project's .csproj. AddMigrationTarget puts the context on "pantrycooks", the one database
// every service shares, with its migration history inside its own schema (.claude/rules/services.md).

// THROWAWAY (RP.0.3): the two sample services, removed with them by the first real service (RP.0.5).
builder.AddMigrationTarget<SamplePublisherDbContext, HostApplicationBuilder>();
migrations.Add<SamplePublisherDbContext>(SamplePublisherDbContext.SchemaName);
builder.AddMigrationTarget<SampleConsumerDbContext, HostApplicationBuilder>();
migrations.Add<SampleConsumerDbContext>(SampleConsumerDbContext.SchemaName);

builder.Services.AddSingleton(migrations);
builder.Services.AddHostedService<MigrationRunner>();

builder.Build().Run();
