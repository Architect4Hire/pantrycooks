using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PantryCooks.MigrationService;

/// <summary>
/// Applies every registered service's migrations, then stops the host. Run-once: the AppHost's other resources
/// use <c>WaitForCompletion</c> on it, so no service starts against a schema that has not been migrated
/// (<c>.claude/rules/aspire.md</c>, "Dependency order").
/// </summary>
internal sealed class MigrationRunner(
    IServiceProvider services,
    SchemaMigrations migrations,
    IHostApplicationLifetime lifetime,
    ILogger<MigrationRunner> logger) : BackgroundService
{
    internal const string ActivitySourceName = "PantryCooks.MigrationService";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var activity = ActivitySource.StartActivity("Apply migrations", ActivityKind.Internal);

        try
        {
            if (migrations.Registrations.Count == 0)
            {
                // The ordinary state until RP.0.5 creates the first service. Said plainly, so an empty run is
                // never read as a failed one.
                logger.LogInformation(
                    "No service migrations are registered. Nothing to apply; add a service's DbContext in Program.cs.");
            }

            foreach (var registration in migrations.Registrations)
            {
                await ApplyAsync(registration, stoppingToken).ConfigureAwait(false);
            }

            activity?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception exception)
        {
            activity?.AddException(exception);
            activity?.SetStatus(ActivityStatusCode.Error);
            logger.LogError(exception, "Applying migrations failed.");
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    private async Task ApplyAsync(SchemaMigrations.Registration registration, CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var context = (DbContext)scope.ServiceProvider.GetRequiredService(registration.ContextType);

        logger.LogInformation(
            "Applying migrations for {Context} into schema {Schema}.", registration.ContextType.Name, registration.Schema);

        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(
            context,
            static (dbContext, token) => dbContext.Database.MigrateAsync(token),
            cancellationToken).ConfigureAwait(false);
    }
}
