using PantryCooks.MigrationService;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var migrations = new SchemaMigrations();

// Each service's own prompt registers its context and the schema it owns here, and adds the ProjectReference to
// its Domain in this project's .csproj. Nothing is registered yet: RP.0.5 creates the first service.
// "pantrycooks" is the one database every service shares (.claude/rules/aspire.md).
//
//   builder.AddSqlServerDbContext<IdentityDbContext>("pantrycooks");
//   migrations.Add<IdentityDbContext>("identity");

builder.Services.AddSingleton(migrations);
builder.Services.AddHostedService<MigrationRunner>();

builder.Build().Run();
