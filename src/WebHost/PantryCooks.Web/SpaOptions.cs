using System.ComponentModel.DataAnnotations;

namespace PantryCooks.Web;

/// <summary>
/// Where the signed-in Angular bundle is, and the path it is served under.
/// </summary>
/// <remarks>
/// The bundle is <c>wwwroot</c> in a deployment, where publish copies it (see <c>PublishSpaBundle</c>). For a
/// local <c>aspire run</c> the AppHost points this at the Angular workspace's build output instead, so nothing
/// has to be copied between a build and a run.
/// </remarks>
public sealed class SpaOptions
{
    public const string SectionName = "Spa";

    /// <summary>
    /// The directory holding <c>index.html</c>, absolute or relative to the content root. Empty means
    /// <c>wwwroot</c>.
    /// </summary>
    public string BundlePath { get; init; } = string.Empty;

    /// <summary>
    /// The path prefix the signed-in app is served under, matching the Angular build's base href and the
    /// gateway's <c>/app/**</c> route (<c>.claude/rules/gateway.md</c>).
    /// </summary>
    [RegularExpression("^/[A-Za-z0-9-]+$")]
    public string BasePath { get; init; } = "/app";
}
