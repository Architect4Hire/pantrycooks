using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PantryCooks.ServiceDefaults;

/// <summary>
/// Probes another host's liveness endpoint through service discovery. Registered by
/// <c>AddDownstreamHealthCheck</c>; the result is a status, never the other host's response body, so a host's
/// own probe discloses nothing about its neighbours beyond reachability.
/// </summary>
internal sealed class DownstreamHealthCheck(
    IHttpClientFactory httpClientFactory,
    string clientName,
    string probePath) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var client = httpClientFactory.CreateClient(clientName);

        try
        {
            using var response = await client.GetAsync(probePath, cancellationToken).ConfigureAwait(false);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus, $"Answered {(int)response.StatusCode}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Everything a probe can fail with is the same answer: not reachable. The reasons are many — a name
            // that resolves to nothing while the other host starts, a refused connection, a timeout, an open
            // circuit — and none of them belongs in a response an uptime monitor reads.
            return new HealthCheckResult(context.Registration.FailureStatus, "Did not answer.");
        }
    }
}
