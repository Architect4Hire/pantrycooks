using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PantryCooks.Web;

/// <summary>
/// Readiness: this host has a built Angular bundle to serve. Not a liveness check — the host answers its probes
/// either way, which is what lets the gateway stay up and say so while the bundle is still being built.
/// </summary>
internal sealed class BundleHealthCheck(string indexPath) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(indexPath)
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The signed-in app bundle has not been built."));
}
