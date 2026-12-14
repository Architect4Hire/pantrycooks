namespace PantryCooks.Ai.Domain.Managers.Generated;

/// <summary>
/// Which words a label uses, as <c>pc-generated-label</c> draws them
/// (<c>.claude/rules/design-system.md</c>): "Drafted by AI", "Made by AI", "Read by AI".
/// </summary>
/// <remarks>
/// The kind is the server's, not the page's. A feature that chose its own wording would be deciding how plainly a
/// cook is told a model was involved, and the one rule every AI surface shares is that they are told the same way
/// (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </remarks>
public enum AiGeneratedKind
{
    /// <summary>Never valid on an answer: an unlabelled AI output is the thing AI-09 forbids.</summary>
    Unspecified = 0,

    /// <summary>Text a model drafted that a person then edits — an adapted recipe, a summary.</summary>
    Drafted = 1,

    /// <summary>Something a model made whole — a picture, a generated variant.</summary>
    Made = 2,

    /// <summary>Something a model read and reported on — a receipt's figures, a moderation score.</summary>
    Read = 3,
}

/// <summary>
/// What produced one AI answer: the model, the exact prompt body, and whether a correction was spent.
/// </summary>
/// <remarks>
/// <para>
/// Every answer the AI service returns carries one, so <b>no feature invents a label or a provenance line</b>: the
/// page renders <c>pc-generated-label</c> with the <see cref="Kind"/> it was given, and the optional provenance line
/// beneath it from <see cref="Describe"/>. A badge or a sentence of a feature's own is a page-contract failure
/// (<c>.claude/rules/design-system.md</c>, the <c>generated</c> rule).
/// </para>
/// <para>
/// <b>No prompt body and no answer text.</b> <see cref="PromptBodyChecksum"/> names the body without reproducing it,
/// which is the whole reason a template carries a checksum: an answer can be explained — this template, this version,
/// this exact body — without a prompt ever being stored or logged (<c>.claude/rules/ai.md</c>).
/// </para>
/// </remarks>
/// <param name="Kind">Which words the label uses.</param>
/// <param name="ModelName">The model that answered, as the provider reported it.</param>
/// <param name="PromptTemplateId">The template, e.g. <c>recipe.adaptation</c>.</param>
/// <param name="PromptTemplateVersion">Its version, as <c>major.minor.patch</c>.</param>
/// <param name="PromptBodyChecksum">The <c>sha256:</c> of the exact body that was rendered.</param>
/// <param name="AnsweredAt">When the answer was accepted.</param>
/// <param name="WasCorrected">
/// Whether the accepted answer came after a correction. Provenance a record would otherwise misstate: a corrected
/// answer came from the template <em>plus</em> a message naming what was wrong with the first reply, and a claim that
/// the template alone produced it would be untrue.
/// </param>
public sealed record AiProvenance(
    AiGeneratedKind Kind,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    string PromptBodyChecksum,
    DateTimeOffset AnsweredAt,
    bool WasCorrected)
{
    /// <summary>
    /// The provenance line a page may show under the label: what answered and from which prompt version.
    /// </summary>
    /// <remarks>
    /// The model's name and the template's identity, never the prompt itself. A cook who wants to know why an answer
    /// changed between two attempts can see that the template moved; nobody reading a page is shown its text.
    /// </remarks>
    public string Describe() =>
        WasCorrected
            ? $"{ModelName}, prompt {PromptTemplateId} {PromptTemplateVersion}, corrected once"
            : $"{ModelName}, prompt {PromptTemplateId} {PromptTemplateVersion}";
}
