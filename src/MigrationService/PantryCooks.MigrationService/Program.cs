using PantryCooks.Ai.Domain;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Catalog.Domain;
using PantryCooks.Commerce.Domain;
using PantryCooks.Community.Domain;
using PantryCooks.Editorial.Domain;
using PantryCooks.Household.Domain;
using PantryCooks.Identity.Domain;
using PantryCooks.Media.Domain;
using PantryCooks.MigrationService;
using PantryCooks.Recipes.Domain;
using PantryCooks.Search.Domain;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var migrations = new SchemaMigrations();

// Each service's own prompt registers its context and the schema it owns here, and adds the ProjectReference to
// its Domain in this project's .csproj. AddMigrationTarget puts the context on "pantrycooks", the one database
// every service shares, with its migration history inside its own schema (.claude/rules/services.md).

builder.AddMigrationTarget<HouseholdDbContext, HostApplicationBuilder>();
migrations.Add<HouseholdDbContext>(HouseholdDbContext.SchemaName);

builder.AddMigrationTarget<IdentityDbContext, HostApplicationBuilder>();
migrations.Add<IdentityDbContext>(IdentityDbContext.SchemaName);

builder.AddMigrationTarget<AiDbContext, HostApplicationBuilder>();
migrations.Add<AiDbContext>(AiDbContext.SchemaName);

builder.AddMigrationTarget<CatalogDbContext, HostApplicationBuilder>();
migrations.Add<CatalogDbContext>(CatalogDbContext.SchemaName);

builder.AddMigrationTarget<CommerceDbContext, HostApplicationBuilder>();
migrations.Add<CommerceDbContext>(CommerceDbContext.SchemaName);

builder.AddMigrationTarget<CommunityDbContext, HostApplicationBuilder>();
migrations.Add<CommunityDbContext>(CommunityDbContext.SchemaName);

builder.AddMigrationTarget<EditorialDbContext, HostApplicationBuilder>();
migrations.Add<EditorialDbContext>(EditorialDbContext.SchemaName);

builder.AddMigrationTarget<MediaDbContext, HostApplicationBuilder>();
migrations.Add<MediaDbContext>(MediaDbContext.SchemaName);

builder.AddMigrationTarget<RecipesDbContext, HostApplicationBuilder>();
migrations.Add<RecipesDbContext>(RecipesDbContext.SchemaName);

builder.AddMigrationTarget<SearchDbContext, HostApplicationBuilder>();
migrations.Add<SearchDbContext>(SearchDbContext.SchemaName);

builder.Services.AddSingleton(migrations);
builder.Services.AddHostedService<MigrationRunner>();

builder.Build().Run();
