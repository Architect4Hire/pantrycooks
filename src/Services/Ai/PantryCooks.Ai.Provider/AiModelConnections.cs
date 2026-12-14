namespace PantryCooks.Ai.Provider;

/// <summary>The Aspire resource names of the model deployments, as <c>PantryCooks.AppHost</c> declares them.</summary>
/// <remarks>
/// Chat and embeddings are separate deployments rather than one resource with two uses, so they can be sized, priced,
/// swapped and traced independently — a cheap local chat model alongside a stable embedding model is the normal case,
/// and re-embedding the recipe library is a far more expensive change than switching chat models. Each name is also
/// the configuration key the deployment's connection string arrives under.
/// </remarks>
public static class AiModelConnections
{
    /// <summary>The chat/completion deployment.</summary>
    public const string Chat = "chat";

    /// <summary>The text-embedding deployment behind recipe similarity and semantic search.</summary>
    public const string Embeddings = "embeddings";
}

/// <summary>
/// One model deployment's connection string, as the AppHost composes it:
/// <c>Endpoint=…;Key=…;DeploymentId=…</c>.
/// </summary>
/// <remarks>
/// Parsed here rather than by an Aspire client integration, because this service pins Aspire's hosting packages at a
/// version whose matching AI client integration is still a preview on an older line. The shape is three fields and
/// the parse is a dozen lines; taking a preview dependency to avoid them would be the larger risk.
/// </remarks>
/// <param name="Endpoint">The base address the provider serves on, with no trailing slash.</param>
/// <param name="Key">The API key. Never logged, never returned, never written to configuration this project owns.</param>
/// <param name="DeploymentId">The deployment or model name requests are made against.</param>
public sealed record AiModelConnection(Uri Endpoint, string Key, string DeploymentId)
{
    /// <summary>Reads one, or null when the host was given nothing usable.</summary>
    /// <remarks>
    /// Null rather than throwing: a developer with no model account is the ordinary case, and the host registers the
    /// unconfigured clients instead so everything else still starts. Outside Development the registration refuses to
    /// start rather than falling back.
    /// </remarks>
    public static AiModelConnection? TryParse(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        string? endpoint = null;
        string? key = null;
        string? deployment = null;

        foreach (var part in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);

            if (separator <= 0)
            {
                continue;
            }

            var name = part[..separator].Trim();
            var value = part[(separator + 1)..].Trim();

            if (name.Equals("Endpoint", StringComparison.OrdinalIgnoreCase))
            {
                endpoint = value.TrimEnd('/');
            }
            else if (name.Equals("Key", StringComparison.OrdinalIgnoreCase))
            {
                key = value;
            }
            else if (name.Equals("DeploymentId", StringComparison.OrdinalIgnoreCase))
            {
                deployment = value;
            }
        }

        // All three or none. A half-made connection string is the failure mode .claude/rules/aspire.md names: it must
        // read "not configured" rather than becoming a host that starts and then 404s on a cook's first request.
        return endpoint is not null
            && key is not null
            && deployment is not null
            && Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
                ? new AiModelConnection(uri, key, deployment)
                : null;
    }
}
