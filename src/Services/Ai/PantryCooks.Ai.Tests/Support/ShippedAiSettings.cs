using System.Text.Json.Nodes;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// The <c>Ai</c> settings this build actually ships, read from the hosts' own <c>appsettings.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// A capability's per-call estimate and output ceiling are configuration, never code
/// (<c>.claude/rules/ai.md</c>, "Metering"), so a test that invented its own figures would prove the pipeline works
/// and say nothing about what a deployment does. These are read from the file the deployment reads.
/// </para>
/// <para>
/// Both files, because the Api and the Worker each have one and <b>the Worker's is the one that counts</b>: it runs
/// every task. <c>ShippedSettingsTests</c> holds the two to each other, so a figure changed in one and forgotten in
/// the other cannot ship.
/// </para>
/// </remarks>
public static class ShippedAiSettings
{
    /// <summary>The Api's <c>Ai</c> section.</summary>
    public static JsonObject Api { get; } = Section("PantryCooks.Ai.Api");

    /// <summary>The Worker's <c>Ai</c> section: what every run is actually metered and bounded by.</summary>
    public static JsonObject Worker { get; } = Section("PantryCooks.Ai.Worker");

    /// <summary>What the Worker estimates one provider call for <paramref name="kind"/> at.</summary>
    public static decimal EstimateFor(string kind) =>
        Worker["Quota"]?["TaskEstimates"]?[kind]?.GetValue<decimal>()
        ?? Worker["Quota"]!["DefaultTaskEstimate"]!.GetValue<decimal>();

    /// <summary>The Worker's output ceiling for <paramref name="kind"/>.</summary>
    public static int CeilingFor(string kind) =>
        Worker["Gateway"]?["MaxOutputTokensByKind"]?[kind]?.GetValue<int>()
        ?? Worker["Gateway"]!["MaxOutputTokens"]!.GetValue<int>();

    /// <summary>How many provider calls one admitted run reserves for.</summary>
    public static int CallsPerRun =>
        Worker["Quota"]!["EstimatedCallsPerRun"]!.GetValue<int>();

    private static JsonObject Section(string project)
    {
        var path = Path.Combine(
            Architecture.Repository.Root(), "src", "Services", "Ai", project, "appsettings.json");

        return JsonNode.Parse(File.ReadAllText(path))!["Ai"]!.AsObject();
    }
}
