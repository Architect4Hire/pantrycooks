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
    /// <summary>
    /// Generous: a clean run pulls images, installs the web workspace, builds both bundles, and waits for SQL
    /// Server, the Service Bus emulator, the storage emulator and ClamAV — which loads its signature database into
    /// memory before it answers. Twenty minutes, because ten was not enough once Media (RP.1.1) added two hosts and
    /// a scanner to the model, on a machine with other containers running.
    /// </summary>
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(20);

    private DistributedApplication? application;

    public DistributedApplication App => application ?? throw new InvalidOperationException("The application has not started.");

    public HttpClient Gateway { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        using var startup = new CancellationTokenSource(StartupTimeout);

        // No model account, and none needed: no journey here asks the AI service for anything. Models:AzureOpenAi
        // defaults to true (the AppHost's appsettings.json, PC-280), which declares azure-openai-endpoint, -key and
        // the two deployment names as parameters a person answers in the dashboard. There is nobody to answer them
        // here, so each fails to initialize with MissingParameterValueException, ai-api waits for parameter resources
        // that will never reach Running, and the gateway — which WaitFor's every service it routes to — never starts
        // either. The fixture then waits twenty minutes for a gateway that cannot come up and every journey fails in
        // this fixture. Off, the Api and the Worker register the model clients that report "not configured"
        // (.claude/rules/aspire.md), which is the state this suite wants: the whole application, minus an account
        // nobody here spends. The switch travels as a command-line argument because the AppHost reads its
        // configuration from DistributedApplication.CreateBuilder(args).
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Program>(
            ["--Models:AzureOpenAi=false"], startup.Token);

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

        var gateway = builder.Resources.Single(resource => resource.Name == "gateway");

        // The gateway checks each session with Identity on every request rather than every five minutes, so a journey
        // can see a password reset end a session signed in elsewhere without waiting the interval out.
        gateway.Annotations.Add(new EnvironmentCallbackAnnotation("Session__RevalidationInterval", () => "00:00:00"));

        // The `account` limit is thirty requests a minute per address and the sign-in limit is ten
        // (EdgePolicyOptions), which is right for a real deployment and wrong for this run: every journey here comes
        // from one address, so one run's sign-ups, confirmations, sign-ins, password resets and deletions share a
        // single window each. Six journeys exhaust the account limit and seven exhaust the sign-in one (RP.1.2), and
        // the run starts refusing itself with a 429 — a fact about the test host, not about the product.
        //
        // Raised rather than worked around, because the alternative is journeys that avoid signing up, signing in or
        // deleting, which is most of what they are for. What the limits themselves do is asserted by the platform
        // tests over the route table and by Identity's own abuse tests, neither of which this touches.
        gateway.Annotations.Add(new EnvironmentCallbackAnnotation("Edge__AccountPermitsPerMinute", () => "1000"));
        gateway.Annotations.Add(new EnvironmentCallbackAnnotation("Edge__SignInPermitsPerMinute", () => "1000"));

        // And the edge's own window, three hundred requests a minute: two journeys now poll a pipeline for up to
        // two minutes each while the rest of the run reads through the same client.
        gateway.Annotations.Add(new EnvironmentCallbackAnnotation("Edge__RateLimitPermitsPerWindow", () => "100000"));

        application = await builder.BuildAsync(startup.Token);
        await application.StartAsync(startup.Token);

        await application.ResourceNotifications.WaitForResourceHealthyAsync("gateway", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("identity-api", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("catalog-api", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("media-api", startup.Token);
        await application.ResourceNotifications.WaitForResourceHealthyAsync("recipes-api", startup.Token);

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
