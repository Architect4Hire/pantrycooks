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

        // Session-scoped and without data volumes: an empty database and an empty namespace every run, and never a
        // developer's own containers or volumes. Every resource that runs as a container, not only ContainerResource:
        // the storage emulator is an Azure resource that runs one, and kept the developer's volume when only
        // ContainerResource was walked. Aspire 17 keeps a persistent lifetime apart from ContainerLifetimeAnnotation,
        // so removing that annotation left SQL persistent and its data carried from one run to the next (RP.0.5);
        // the session lifetime is now set outright.
        foreach (var container in builder.Resources.Where(resource => resource.IsContainer()).ToList())
        {
            foreach (var annotation in container.Annotations
                .Where(annotation => annotation is ContainerLifetimeAnnotation
                    || annotation is ContainerMountAnnotation { Type: ContainerMountType.Volume })
                .ToList())
            {
                container.Annotations.Remove(annotation);
            }

            // A resource that takes no lifetime of its own (the storage emulator) is session-scoped once its lifetime
            // annotation is gone. WithSessionLifetime is experimental in Aspire 17 (ASPIREPERSISTENCE001); test-only, and
            // the one API that says what this means.
            if (container is ContainerResource)
            {
#pragma warning disable ASPIREPERSISTENCE001
                builder.CreateResourceBuilder(container).WithSessionLifetime();
#pragma warning restore ASPIREPERSISTENCE001
            }
        }

        // The gateway checks each session with Identity on every request rather than every five minutes, so a journey
        // can see a password reset end a session signed in elsewhere without waiting the interval out.
        var gateway = builder.Resources.Single(resource => resource.Name == "gateway");
        gateway.Annotations.Add(new EnvironmentCallbackAnnotation("Session__RevalidationInterval", () => "00:00:00"));

        // The edge's per-minute limits are per client address, and every journey here is one address: the whole
        // suite shares the budget one browser would have, and journeys sign in, sign up and confirm far more often
        // in a minute than a person does. They are raised for the test run only — the limits themselves are what
        // EdgePolicyOptions says, and GatewayRouteTableTests holds every route to having one.
        foreach (var (setting, value) in new[]
        {
            ("Edge__SignInPermitsPerMinute", "200"),
            ("Edge__AccountPermitsPerMinute", "400"),
            ("Edge__AccountDataPermitsPerMinute", "400"),
            ("Edge__AccountExportPermitsPerMinute", "200"),
        })
        {
            gateway.Annotations.Add(new EnvironmentCallbackAnnotation(setting, () => value));
        }

        application = await builder.BuildAsync(startup.Token);
        await application.StartAsync(startup.Token);

        await application.ResourceNotifications.WaitForResourceHealthyAsync("gateway", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("identity-api", startup.Token);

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
