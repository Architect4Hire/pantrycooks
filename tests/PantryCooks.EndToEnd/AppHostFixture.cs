using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The whole application, started once for every journey: the AppHost's own model, with every container made
/// ephemeral so a run starts from empty data (<c>.claude/rules/aspire.md</c>, "Verification") and never touches a
/// developer's persistent volumes or containers.
/// </summary>
public sealed class AppHostFixture : IAsyncLifetime
{
    /// <summary>Generous: a clean run pulls images, installs the web workspace and builds both bundles.</summary>
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(10);

    private DistributedApplication? application;

    public DistributedApplication App => application ?? throw new InvalidOperationException("The application has not started.");

    public HttpClient Gateway { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        using var startup = new CancellationTokenSource(StartupTimeout);

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Program>(startup.Token);

        foreach (var container in builder.Resources.OfType<ContainerResource>())
        {
            // Session-scoped and without data volumes: an empty database and an empty namespace every run.
            foreach (var annotation in container.Annotations
                .Where(annotation => annotation is ContainerLifetimeAnnotation
                    || annotation is ContainerMountAnnotation { Type: ContainerMountType.Volume })
                .ToList())
            {
                container.Annotations.Remove(annotation);
            }
        }

        application = await builder.BuildAsync(startup.Token);
        await application.StartAsync(startup.Token);

        await application.ResourceNotifications.WaitForResourceHealthyAsync("gateway", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("samplepublisher-api", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("sampleconsumer-api", startup.Token);

        Gateway = application.CreateHttpClient("gateway", "https");
    }

    public async ValueTask DisposeAsync()
    {
        Gateway?.Dispose();
        if (application is not null)
        {
            await application.StopAsync();
            await application.DisposeAsync();
        }
    }

    public HttpClient Client(string resource) => App.CreateHttpClient(resource, "https");

    public async Task<string> ConnectionStringAsync(string resource) =>
        await App.GetConnectionStringAsync(resource, TestContext.Current.CancellationToken)
        ?? throw new InvalidOperationException($"{resource} has no connection string.");

    public T Service<T>() where T : notnull => App.Services.GetRequiredService<T>();
}

[CollectionDefinition(Name)]
public sealed class AppHostCollection : ICollectionFixture<AppHostFixture>
{
    public const string Name = "AppHost";
}
