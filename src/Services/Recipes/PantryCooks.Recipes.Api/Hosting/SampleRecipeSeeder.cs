using Microsoft.Extensions.Options;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Samples;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Fills an empty recipe library with <see cref="SampleRecipes"/> on a developer's own machine (RP.1.17), so the
/// loop a recipe takes can be watched end to end: published here, into Search's copy by its event, onto the home
/// page, and counted in the funnel each time its page is read.
/// </summary>
/// <remarks>
/// <para>
/// **Off unless a host turns it on** (<see cref="SampleRecipeOptions"/>), and the Development <c>appsettings</c> is
/// the only one that does. It writes nothing when the library already holds a recipe, so a second start changes
/// nothing and a database with real work in it is never touched.
/// </para>
/// <para>
/// Every recipe goes through the editors' own facade — create, save, publish, and the test kitchen's mark — so the
/// rules a real recipe passes these pass too, and the events a real publication raises these raise. Nothing here
/// writes a row behind the domain's back.
/// </para>
/// <para>
/// A recipe that is refused is logged and the rest go on: the likeliest refusal is a taxonomy term Recipes has not
/// yet projected from Catalog, which a later start will have.
/// </para>
/// </remarks>
internal sealed partial class SampleRecipeSeeder(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<SampleRecipeOptions> options,
    IHostEnvironment environment,
    ILogger<SampleRecipeSeeder> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Two switches, not one: the configuration says yes, and the host is a developer's. A deployment that ever
        // set the flag by accident still writes nothing.
        if (!options.Value.Enabled || !environment.IsDevelopment())
        {
            return;
        }

        try
        {
            await Task.Delay(options.Value.Delay, time, stoppingToken).ConfigureAwait(false);

            await using var scope = scopes.CreateAsyncScope();
            var editors = scope.ServiceProvider.GetRequiredService<IRecipeAdminFacade>();

            var existing = await editors.ListAsync(null, null, null, 1, stoppingToken).ConfigureAwait(false);
            if (!existing.Succeeded)
            {
                LogUnread(logger, existing.Error?.Code);
                return;
            }

            if (existing.Value.Items.Count > 0)
            {
                LogNotEmpty(logger);
                return;
            }

            var written = 0;
            foreach (var sample in SampleRecipes.All)
            {
                if (await WriteAsync(editors, sample, stoppingToken).ConfigureAwait(false))
                {
                    written++;
                }
            }

            LogWritten(logger, written, SampleRecipes.All.Count);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
#pragma warning disable CA1031 // Sample data is never a reason a service fails to start.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    /// <summary>One sample: the draft, its publication, and the test kitchen's mark where it carries one.</summary>
    private async Task<bool> WriteAsync(IRecipeAdminFacade editors, SampleRecipes.Sample sample, CancellationToken cancellationToken)
    {
        var created = await editors.CreateAsync(sample.Create, cancellationToken).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            LogRefused(logger, sample.Slug, created.Error?.Code);
            return false;
        }

        var published = await editors
            .PublishAsync(created.Value!.Id, created.Value.Version, cancellationToken).ConfigureAwait(false);
        if (!published.Succeeded)
        {
            LogRefused(logger, sample.Slug, published.Error?.Code);
            return false;
        }

        if (!sample.Tested)
        {
            return true;
        }

        // The interim route's facade (PC-138): only an editorial recipe is ever tested, which these are.
        var tested = await editors.MarkTestedAsync(
            published.Value!.Id, new TestKitchenViewModel(published.Value.Version, true), cancellationToken)
            .ConfigureAwait(false);
        if (!tested.Succeeded)
        {
            LogNotTested(logger, sample.Slug, tested.Error?.Code);
        }

        return true;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The recipe library was empty: {Written} of {Total} sample recipes were published (RP.1.17, development only).")]
    private static partial void LogWritten(ILogger logger, int written, int total);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The recipe library already holds recipes; no samples were written.")]
    private static partial void LogNotEmpty(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recipe library could not be read ({Code}); no samples were written.")]
    private static partial void LogUnread(ILogger logger, string? code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sample recipe {Slug} was refused ({Code}); the rest went on.")]
    private static partial void LogRefused(ILogger logger, string slug, string? code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sample recipe {Slug} could not be marked tested ({Code}).")]
    private static partial void LogNotTested(ILogger logger, string slug, string? code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sample recipes could not be written.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
