using System.Globalization;
using Yarp.ReverseProxy.Model;

namespace PantryCooks.Gateway.Edge;

/// <summary>
/// A route's own request-body limit, read from its YARP metadata. The gateway's endpoints are configuration, so they
/// carry no <c>[RequestSizeLimit]</c> attribute the way a service's action does; a route that fronts an upload names
/// its limit here instead.
/// </summary>
/// <remarks>
/// The same number is on the API action and on the route. <c>UploadRouteLimitDriftTests</c> fails when the two
/// disagree, because an edge that refuses at four megabytes in front of an action that accepts twenty would refuse
/// every real upload, and one that accepts more than the action would carry the bytes across the network to be
/// refused at the far end (<c>.claude/rules/media.md</c>).
/// </remarks>
public static class RouteBodyLimits
{
    /// <summary>The route metadata key: a positive number of bytes.</summary>
    public const string MetadataKey = "MaxRequestBodyBytes";

    /// <summary>The matched route's limit, or null when it does not raise one.</summary>
    public static long? For(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<RouteModel>()?.Config.Metadata;

        return metadata is not null
            && metadata.TryGetValue(MetadataKey, out var value)
            && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            && bytes > 0
                ? bytes
                : null;
    }
}
