using System.ClientModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OpenAI;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Models;

namespace PantryCooks.Ai.Provider;

/// <summary>
/// Wires <see cref="IChatClient"/> and <see cref="IEmbeddingGenerator{TInput,TEmbedding}"/> for a host, from whichever
/// model deployments the AppHost supplied.
/// </summary>
public static class AiProviderRegistration
{
    /// <summary>
    /// Registers the model abstractions: the configured deployment where the AppHost supplied one, the unconfigured
    /// fallback in development where it did not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each deployment is decided on its own, because they are independent resources. Chat without embeddings is a
    /// real intermediate state — a chat model is cheap to point at a local OpenAI-compatible server, embeddings are
    /// not useful until there is a vector column to fill — and one missing deployment must not take the other's
    /// client away.
    /// </para>
    /// <para>
    /// <b>Outside Development a missing deployment is a startup failure rather than a fallback.</b> The fallback
    /// exists so a host with no model account still starts; a deployment that silently went missing in a deployed
    /// environment is a misconfiguration, and discovering it when a cook's request throws is strictly worse than
    /// discovering it when the host refuses to start.
    /// </para>
    /// <para>
    /// The key is read out of the connection string the AppHost composed and set on the client. It is never written
    /// into this host's own configuration, never logged and never returned
    /// (<c>.claude/rules/external.md</c>, "Secrets and webhooks").
    /// </para>
    /// </remarks>
    public static IHostApplicationBuilder AddAiProvider(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var chat = Connection(builder, AiModelConnections.Chat);
        var embeddings = Connection(builder, AiModelConnections.Embeddings);

        if (chat is not null)
        {
            builder.Services.TryAddSingleton<IChatClient>(_ =>
                Client(chat).GetChatClient(chat.DeploymentId).AsIChatClient());

            // What the gateway records on every attempt, and the fallback model name for a provider that does not
            // name one in its reply.
            builder.Services.Configure<AiGatewayOptions>(options =>
            {
                options.ProviderName = "azure-openai";
                options.ModelName = chat.DeploymentId;
                options.ModelDeployment = chat.DeploymentId;
            });
        }
        else
        {
            RequireDevelopment(builder, AiModelConnections.Chat);
            builder.Services.AddUnconfiguredChatClient();
        }

        if (embeddings is not null)
        {
            builder.Services.TryAddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ =>
                Client(embeddings).GetEmbeddingClient(embeddings.DeploymentId).AsIEmbeddingGenerator());
        }
        else
        {
            RequireDevelopment(builder, AiModelConnections.Embeddings);
            builder.Services.AddUnconfiguredEmbeddingGenerator();
        }

        // Over the domain's conservative fallback, which is a TryAdd. Without this a safety block and a dropped
        // connection are indistinguishable, and the first would be retried.
        builder.Services.AddSingleton<IAiFailureClassifier, OpenAiFailureClassifier>();

        return builder;
    }

    private static AiModelConnection? Connection(IHostApplicationBuilder builder, string name) =>
        AiModelConnection.TryParse(builder.Configuration.GetConnectionString(name));

    private static OpenAIClient Client(AiModelConnection connection) =>
        new(new ApiKeyCredential(connection.Key), new OpenAIClientOptions { Endpoint = connection.Endpoint });

    /// <summary>
    /// Refuses to start outside Development when <paramref name="capability"/> has no deployment.
    /// </summary>
    /// <remarks>
    /// The same shape as the Media service's scanner switch and Identity's mail sender: a development stand-in is
    /// allowed to be absent, and a deployed host that is missing the real thing says so at startup rather than at the
    /// first request.
    /// </remarks>
    private static void RequireDevelopment(IHostApplicationBuilder builder, string capability)
    {
        if (!builder.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"No model deployment is configured for '{capability}'. A host outside Development will not start "
                + "without one: discovering a missing deployment when a cook's request fails is worse than "
                + "discovering it here. Supply the connection string, or run in Development, where the unconfigured "
                + "client is registered instead.");
        }
    }
}
