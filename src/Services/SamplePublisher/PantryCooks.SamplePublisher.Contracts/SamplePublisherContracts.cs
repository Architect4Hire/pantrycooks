using System.Net;
using System.Net.Http.Json;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.SamplePublisher.Contracts;

// THROWAWAY (RP.0.3): the sample publisher's contracts, deleted with it by the first real service (RP.0.5).

/// <summary>The sample publisher as other services address it.</summary>
public static class SamplePublisherService
{
    /// <summary>Its name: its audience, its schema and the prefix of its topic and resource.</summary>
    public const string Name = "samplepublisher";

    /// <summary>Its Aspire resource, which service discovery resolves.</summary>
    public const string ResourceName = "samplepublisher-api";
}

/// <summary>A ping was recorded. Carries the ping's id and its text, which is all the sample consumer projects.</summary>
[IntegrationEvent("SamplePublisher.Pinged", 1)]
public sealed record PingedV1(Guid PingId, string Message) : IIntegrationEvent;

/// <summary>A ping as the publisher's internal API returns it.</summary>
public sealed record InternalPingModel(Guid PingId, string Message, DateTimeOffset CreatedAt);

/// <summary>
/// The typed client for the publisher's <c>/internal/v1/</c> API. Registered by a caller with
/// <c>AddInternalServiceClient</c>, which attaches a service token, and used only from that caller's Gateway class.
/// </summary>
public sealed class SamplePublisherInternalClient(HttpClient http)
{
    /// <summary>The ping, or null when there is none.</summary>
    public async Task<InternalPingModel?> GetPingAsync(Guid pingId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(new Uri($"/internal/v1/sample/pings/{pingId}", UriKind.Relative), cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<InternalPingModel>(cancellationToken).ConfigureAwait(false);
    }
}
