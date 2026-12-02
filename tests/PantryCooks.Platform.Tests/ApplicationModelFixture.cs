using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The AppHost's application model, built once for the whole class and never started: these tests read what the
/// AppHost declares, so they need no Docker, no containers and no ports.
/// </summary>
public sealed class ApplicationModelFixture : IAsyncLifetime
{
    private DistributedApplication? application;

    public DistributedApplicationModel Model { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Program>(TestContext.Current.CancellationToken);
        application = await builder.BuildAsync(TestContext.Current.CancellationToken);
        Model = application.Services.GetRequiredService<DistributedApplicationModel>();
    }

    public async ValueTask DisposeAsync()
    {
        if (application is not null)
        {
            await application.DisposeAsync();
        }
    }

    public IResource Resource(string name) =>
        Model.Resources.SingleOrDefault(resource => resource.Name == name)
        ?? throw new InvalidOperationException(
            $"The application model declares no resource named '{name}'. It declares: "
            + string.Join(", ", Model.Resources.Select(resource => resource.Name).Order(StringComparer.Ordinal)));

    /// <summary>The resources <paramref name="name"/> was given a reference to.</summary>
    public IReadOnlyList<string> ReferencesOf(string name) => Resource(name)
        .Annotations
        .OfType<ResourceRelationshipAnnotation>()
        .Where(relationship => relationship.Type == "Reference")
        .Select(relationship => relationship.Resource.Name)
        .Distinct(StringComparer.Ordinal)
        .ToList();

    public IReadOnlyList<string> NamesOf<TResource>() where TResource : IResource => Model.Resources
        .OfType<TResource>()
        .Select(resource => resource.Name)
        .Order(StringComparer.Ordinal)
        .ToList();
}
