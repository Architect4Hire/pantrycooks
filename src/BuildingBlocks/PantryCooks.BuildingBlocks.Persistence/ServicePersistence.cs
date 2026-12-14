using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence.Idempotency;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence;

/// <summary>Which service a context belongs to and the schema it owns.</summary>
public sealed class ServicePersistenceOptions
{
    /// <summary>The service's name: the producer of its events, e.g. <c>Recipes</c>.</summary>
    public string ServiceName { get; set; } = string.Empty;

    public string Schema { get; set; } = string.Empty;
}

/// <summary>The service a host's persistence was registered for, as a singleton others can find at registration.</summary>
public sealed record ServiceRegistration(string ServiceName, string Schema);

public static class ServicePersistence
{
    /// <summary>The one database every service shares (<c>.claude/rules/aspire.md</c>).</summary>
    public const string DatabaseResourceName = "pantrycooks";

    /// <summary>The migration history table's name, kept inside each service's schema.</summary>
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    /// <summary>
    /// Registers a service's context on the shared database, in its own schema, with Aspire's health check,
    /// tracing and retry; and the outbox, idempotency store and concurrency-conflict handler that ride on it.
    /// </summary>
    /// <param name="builder">The service's host.</param>
    /// <param name="serviceName">The service's name, e.g. <c>Recipes</c>.</param>
    public static TBuilder AddServiceDbContext<TContext, TBuilder>(this TBuilder builder, string serviceName)
        where TContext : ServiceDbContext
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        var schema = SchemaOf<TContext>();

        builder.Services.AddDbContext<TContext>((provider, options) =>
        {
            options.UseServiceSqlServer(builder.Configuration.GetConnectionString(DatabaseResourceName), schema);
            options.AddInterceptors(
                provider.GetRequiredService<OutboxSignalInterceptor>(),
                provider.GetRequiredService<AdminAuditAppendOnlyInterceptor>());
        });

        // Health check, OpenTelemetry for SqlClient, and the retrying execution strategy.
        builder.EnrichSqlServerDbContext<TContext>();

        builder.Services.AddScoped<ServiceDbContext>(provider => provider.GetRequiredService<TContext>());
        AddServicePersistenceCore(builder.Services, builder.Configuration, serviceName, schema);

        // Only a host that serves requests writes what it records; the MigrationService and the tests do not.
        builder.Services.AddAnalyticsWriter();

        return builder;
    }

    /// <summary>
    /// A service's context for the MigrationService alone: the database, the schema's history table, and Aspire's
    /// health check and retry — none of the outbox, idempotency or HTTP wiring a running service needs.
    /// </summary>
    public static TBuilder AddMigrationTarget<TContext, TBuilder>(this TBuilder builder)
        where TContext : ServiceDbContext
        where TBuilder : IHostApplicationBuilder
    {
        var schema = SchemaOf<TContext>();
        builder.Services.AddDbContext<TContext>(options =>
            options.UseServiceSqlServer(builder.Configuration.GetConnectionString(DatabaseResourceName), schema));
        builder.EnrichSqlServerDbContext<TContext>();
        return builder;
    }

    /// <summary>
    /// The parts that do not depend on the provider: the outbox, the idempotency store, the analytics recorder and
    /// the conflict handler.
    /// Tests call it beside their own SQLite context.
    /// </summary>
    public static IServiceCollection AddServicePersistenceCore(
        IServiceCollection services, IConfiguration configuration, string serviceName, string schema)
    {
        services.AddApplicationTime();
        services.AddHttpContextAccessor();

        services.AddSingleton(new ServiceRegistration(serviceName, schema));
        services.AddOptions<ServicePersistenceOptions>().Configure(options =>
        {
            options.ServiceName = serviceName;
            options.Schema = schema;
        });

        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<OutboxSignalInterceptor>();
        services.AddSingleton<AdminAuditAppendOnlyInterceptor>();
        services.AddSingleton<IMessageCorrelation, MessageCorrelation>();
        services.AddScoped<IOutbox, Outbox.Outbox>();

        services.AddOptions<IdempotencyOptions>()
            .Bind(configuration.GetSection(IdempotencyOptions.SectionName))
            .Validate(options => IdempotencyOptions.IsValidKey(options.FingerprintKey),
                "Idempotency:FingerprintKey must be a base64 secret of at least 32 bytes.")
            .ValidateOnStart();
        services.AddScoped<IIdempotentCommandExecutor, IdempotentCommandExecutor>();

        // The funnel's recorder and the A/B flags (RP.0.11): every service records through them, and the rows land
        // in its own schema.
        services.AddServiceAnalyticsCore(configuration);

        // The admin audit log (RP.3.1, AD-09): the recorder every service writes its admin actions with, and the
        // read view's seam, which the building blocks own end to end so a service adds only its route.
        services.AddScoped<IAdminAuditLog, AdminAuditRecorder>();
        services.AddScoped<IAdminAuditFacade, AdminAuditFacade>();
        services.AddScoped<IAdminAuditBusiness, AdminAuditBusiness>();
        services.AddScoped<IAdminAuditDataLayer, AdminAuditDataLayer>();
        services.AddScoped<IAdminAuditRepository, AdminAuditRepository>();

        services.AddExceptionHandler<ConcurrencyConflictHandler>();

        return services;
    }

    /// <summary>
    /// SQL Server in the service's schema: the migration history table lives in it, so each service's migrations
    /// are its own and the MigrationService can apply eleven sets into one database without collision.
    /// </summary>
    public static DbContextOptionsBuilder UseServiceSqlServer(
        this DbContextOptionsBuilder options, string? connectionString, string schema)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        return connectionString is null
            ? options.UseSqlServer(sql => sql.MigrationsHistoryTable(MigrationsHistoryTable, schema))
            : options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable(MigrationsHistoryTable, schema));
    }

    /// <summary>A context's schema, read from a throwaway instance with no connection.</summary>
    public static string SchemaOf<TContext>() where TContext : ServiceDbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().UseSqlServer().Options;
        using var context = (TContext)Activator.CreateInstance(typeof(TContext), options)!;
        return context.Schema;
    }
}

/// <summary>Wakes the outbox dispatcher once a save or a transaction that wrote outbox rows has committed.</summary>
internal sealed class OutboxSignalInterceptor(OutboxSignal signal) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is ServiceDbContext { OutboxRowsAdded: true } context
            && context.Database.CurrentTransaction is null)
        {
            context.OutboxRowsAdded = false;
            signal.Notify();
        }

        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _ = SavedChangesAsync(eventData, result);
        return result;
    }

    public Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        TransactionCommitted(transaction, eventData);
        return Task.CompletedTask;
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (eventData.Context is ServiceDbContext { OutboxRowsAdded: true } context)
        {
            context.OutboxRowsAdded = false;
            signal.Notify();
        }
    }

    public Task TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        TransactionRolledBack(transaction, eventData);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (eventData.Context is ServiceDbContext context)
        {
            context.OutboxRowsAdded = false;
        }
    }
}

/// <summary>
/// A write that lost an optimistic-concurrency check no Business caught is a 409 the caller cures by reading again
/// — not a 500. The safety net under a path that should have refused with its own code.
/// </summary>
internal sealed class ConcurrencyConflictHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The record changed while it was being saved. Read it again.",
                Extensions = { [ProblemCodes.Extension] = ProblemResults.ConcurrencyConflictCode },
            },
        }).ConfigureAwait(false);
    }
}

/// <summary>
/// The design-time factory <c>dotnet ef</c> uses to add a migration to one service: SQL Server, no connection, the
/// history table in the service's schema. A service's Domain declares one line:
/// <code>internal sealed class DesignTimeFactory : ServiceDesignTimeDbContextFactory&lt;RecipesDbContext&gt;;</code>
/// </summary>
public abstract class ServiceDesignTimeDbContextFactory<TContext> : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<TContext>
    where TContext : ServiceDbContext
{
    public TContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TContext>()
            .UseServiceSqlServer(connectionString: null, ServicePersistence.SchemaOf<TContext>())
            .Options;

        return (TContext)Activator.CreateInstance(typeof(TContext), options)!;
    }
}
