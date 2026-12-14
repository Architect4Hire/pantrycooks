using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.Ai.Domain.Gateways;

namespace PantryCooks.Ai.Domain.Managers.Models;

/// <summary>The <see cref="IChatClient"/> a development host registers when no chat deployment is configured.</summary>
/// <remarks>
/// <para>
/// It exists so a host with no model account still starts, so that <c>aspire run</c>, the endpoint tests and a
/// <c>WebApplicationFactory</c> do not require a model deployment to exercise anything else. Every call throws
/// <see cref="AiProviderNotConfiguredException"/>.
/// </para>
/// <para>
/// It deliberately does <em>not</em> return canned text. A stub that answered would put fabricated prose on the same
/// path a cook's accepted answer travels, and the only thing distinguishing it from a real generation would be a
/// configuration value nobody reads at review time. Failing loudly keeps the unconfigured host honest.
/// </para>
/// </remarks>
public sealed class UnconfiguredChatClient : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw Unconfigured();

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) => throw Unconfigured();

    /// <summary>Advertises no underlying provider service, which is the accurate answer here.</summary>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        return serviceType.IsInstanceOfType(this) && serviceKey is null ? this : null;
    }

    public void Dispose()
    {
    }

    private static AiProviderNotConfiguredException Unconfigured() => new("chat");
}

/// <summary>The embedding generator a development host registers when no embedding deployment is configured.</summary>
/// <remarks>
/// Every call throws. Returning zero or random vectors would be worse than failing: they would persist into a vector
/// column as real embeddings, and nothing later could tell a meaningless neighbour from a meaningful one.
/// </remarks>
public sealed class UnconfiguredEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default) => throw Unconfigured();

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        return serviceType.IsInstanceOfType(this) && serviceKey is null ? this : null;
    }

    public void Dispose()
    {
    }

    private static AiProviderNotConfiguredException Unconfigured() => new("embeddings");
}

/// <summary>Registers the clients a host uses when the AppHost supplied no model deployment.</summary>
public static class UnconfiguredModelClients
{
    /// <summary>The chat client that reports it is not configured rather than answering.</summary>
    public static IServiceCollection AddUnconfiguredChatClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IChatClient, UnconfiguredChatClient>();
        return services;
    }

    /// <inheritdoc cref="AddUnconfiguredChatClient"/>
    public static IServiceCollection AddUnconfiguredEmbeddingGenerator(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IEmbeddingGenerator<string, Embedding<float>>, UnconfiguredEmbeddingGenerator>();
        return services;
    }
}
