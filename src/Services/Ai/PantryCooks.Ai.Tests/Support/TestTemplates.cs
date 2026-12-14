using PantryCooks.Ai.Domain.Managers.Prompts;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// The templates this assembly embeds, loaded the way the host loads the service's own.
/// </summary>
/// <remarks>
/// <para>
/// The AI service ships no prompt template, because RP.3.3 builds no capability. These stand in for one, so the
/// loader, the checksum guard, the renderer and the envelope are proved against real embedded resources rather than
/// inline strings — which is the difference between testing the parser and testing what a host will actually do on
/// startup.
/// </para>
/// <para>
/// <see cref="Sound"/> loads <c>Prompts/Templates</c> only. <c>Prompts/Broken</c> holds deliberately malformed files
/// and is loaded on purpose, by a test that asserts the failure, which is what the loader's resource filter exists
/// for.
/// </para>
/// </remarks>
public static class TestTemplates
{
    /// <summary>The template the guardrail and envelope tests render.</summary>
    public const string GuardrailCheck = "test.guardrail-check";

    /// <summary>A template with no inputs and the least restrictive safety class.</summary>
    public const string Plain = "test.plain";

    private const string SoundFolder = ".Prompts.Templates.";
    private const string BrokenFolder = ".Prompts.Broken.";

    /// <summary>Every sound template this assembly embeds.</summary>
    public static EmbeddedPromptTemplateStore Sound { get; } = EmbeddedPromptTemplateStore.Load(
        name => name.Contains(SoundFolder, StringComparison.Ordinal), typeof(TestTemplates).Assembly);

    /// <summary>Loads the broken set, which is expected to throw.</summary>
    public static EmbeddedPromptTemplateStore LoadBroken() => EmbeddedPromptTemplateStore.Load(
        name => name.Contains(BrokenFolder, StringComparison.Ordinal), typeof(TestTemplates).Assembly);
}
