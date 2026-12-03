using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.BuildingBlocks.Persistence.Analytics;

/// <summary>
/// How a service's funnel recording behaves (section <c>Analytics</c>). Every value has a default a service never
/// has to set; a deployment that wants longer measurement or a bigger buffer changes it by configuration.
/// </summary>
public sealed class AnalyticsOptions
{
    public const string SectionName = "Analytics";

    /// <summary>
    /// Whether events are kept at all. Off, the catalogue is still enforced at every call site — so a wrong call
    /// fails in a host that records nothing too — and nothing is written.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How many events may wait to be written before the oldest are dropped.</summary>
    public int BufferCapacity { get; set; } = 2_048;

    /// <summary>How many events one write pass saves.</summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>How long the writer waits for more events before looking again.</summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long the writer is given to save what is buffered when the host stops.</summary>
    public TimeSpan ShutdownGrace { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(6);

    /// <summary>How many rows one statement of the sweep touches, so a long-neglected table is cleared in steps.</summary>
    public int SweepBatchSize { get; set; } = 5_000;

    /// <summary>How many of those statements one sweep runs before leaving the rest to the next.</summary>
    public int SweepBatchesPerPass { get; set; } = 20;

    /// <summary>
    /// How long a row keeps the account that consented to it. After this the account is dropped and the row stays
    /// as an anonymous count, so measurement outlives the identity it was measured with.
    /// </summary>
    public TimeSpan SubjectRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>How long an anonymous count is kept. Longer than a year, so a season can be compared with the last.</summary>
    public TimeSpan RowRetention { get; set; } = TimeSpan.FromDays(400);
}

public static class ServiceAnalytics
{
    /// <summary>
    /// The funnel's recorder, its buffer and the A/B flags, for a service's host and for a test host alike
    /// (RP.0.11). The background writer is added by <c>AddServiceDbContext</c>, so the MigrationService and the
    /// tests, which have no running host, write nothing by themselves.
    /// </summary>
    public static IServiceCollection AddServiceAnalyticsCore(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddCurrentCaller();

        services.AddOptions<AnalyticsOptions>()
            .Bind(configuration.GetSection(AnalyticsOptions.SectionName))
            .Validate(options => options.BufferCapacity > 0, "Analytics:BufferCapacity must be positive.")
            .Validate(options => options.BatchSize > 0, "Analytics:BatchSize must be positive.")
            .Validate(options => options.SweepBatchSize > 0, "Analytics:SweepBatchSize must be positive.")
            .Validate(options => options.SweepBatchesPerPass > 0, "Analytics:SweepBatchesPerPass must be positive.")
            .Validate(options => options.SubjectRetention > TimeSpan.Zero, "Analytics:SubjectRetention must be positive.")
            .Validate(options => options.RowRetention >= options.SubjectRetention,
                "Analytics:RowRetention cannot be shorter than Analytics:SubjectRetention: a row would be deleted before its account was dropped.")
            .ValidateOnStart();

        services.AddOptions<ExperimentOptions>()
            .Configure<IConfiguration>((options, config) => options.Load(config.GetSection(ExperimentOptions.SectionName)))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ExperimentOptions>, ExperimentOptionsValidator>();

        // Anonymous counts until a service says it erases (PC-82). Not an option bound from configuration: a
        // deployment must not be able to switch identifying on for a service whose code cannot erase.
        services.TryAddSingleton(AnalyticsSubjectPolicy.Anonymous);

        services.AddSingleton<AnalyticsBuffer>();
        services.AddSingleton<AnalyticsWriter>();
        services.AddScoped<IAnalyticsSubject, AnalyticsSubject>();
        services.AddScoped<IAnalyticsLog, AnalyticsRecorder>();
        services.AddScoped<IExperiments, Experiments>();

        return services;
    }

    /// <summary>
    /// Declares that this service erases an account's analytics rows when that account is deleted, and may
    /// therefore name the account in a row it records (RP.0.11, PC-82). The method's name is the promise: without
    /// this call the service records **anonymous counts only**, whatever the caller consented to, because a row
    /// naming an account nobody erases would outlive the account.
    /// </summary>
    /// <remarks>
    /// A service erases either in its own deletion path, as Identity does, or by handling
    /// <c>AccountDeletionRequested</c> and answering with its own <c>AccountDataErased</c> (PC-53). Its account-data
    /// list says which, and its tests prove the rows are gone.
    /// </remarks>
    public static IServiceCollection ErasesAnalyticsAccounts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.RemoveAll<AnalyticsSubjectPolicy>();
        services.AddSingleton(new AnalyticsSubjectPolicy(MayNameAccounts: true));
        return services;
    }

    /// <summary>The background writer and its retention sweep, for a service that is actually serving requests.</summary>
    public static IServiceCollection AddAnalyticsWriter(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHostedService<AnalyticsWriterService>();
        return services;
    }
}

/// <summary>
/// The funnel's table, as a service's account-data list names it (RP.0.8, PC-52). Every service's context maps it,
/// so every service's list spreads these entries beside <c>TransportDataErasure.Tables</c>.
/// </summary>
public static class AnalyticsDataErasure
{
    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("AnalyticsEvents", AccountErasure.Delete,
            "Every row naming the account is deleted; a row that never named anyone is an anonymous count and stays. "
            + "A service that has not declared ErasesAnalyticsAccounts() names nobody in the first place (PC-82), so "
            + "there is nothing of its account's to delete.")
        {
            NotExportedBecause =
                "Counts of the account's own actions with no content — which event, when, and ids of what it was about. "
                + "Identity records none of them today, and a service that records an account's actions adds its own file "
                + "to the archive when it joins the export (PC-53).",
        },
    ];

    /// <summary>Deletes every analytics row that names <paramref name="accountId"/>.</summary>
    /// <returns>How many rows were deleted.</returns>
    public static Task<int> EraseAccountAsync(ServiceDbContext context, Guid accountId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.AnalyticsEvents
            .Where(row => row.AccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
