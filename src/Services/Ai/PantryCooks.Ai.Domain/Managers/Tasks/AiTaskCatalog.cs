using PantryCooks.Ai.Domain.Managers.Prompts;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

/// <summary>
/// Which AI capabilities this deployment offers, and what each one needs (RP.3.3).
/// </summary>
/// <remarks>
/// <para>
/// <b>An allow-list, and it is empty.</b> RP.3.3 builds the foundation every capability plugs into and no capability,
/// so the catalogue is the shape with nothing in it: a kind that is not registered is refused before a hold is taken
/// and before a template is looked for. Moderation pre-scoring (AI-07, RP.3.4) registers the first entry, beside its
/// handler, its prompt template and its per-call estimate in <c>Ai:Quota:TaskEstimates</c>.
/// </para>
/// <para>
/// Registration is the host's, in <c>AddAiDomain</c>'s capability hook, rather than a static list here: a capability
/// is a handler plus a template plus an estimate, and a catalogue entry that could be declared without its handler
/// would let a deployment accept work nothing can do.
/// </para>
/// </remarks>
public sealed class AiTaskCatalog
{
    private readonly Dictionary<string, AiTaskDescriptor> byKind = new(StringComparer.Ordinal);

    /// <summary>Every kind this deployment offers.</summary>
    public IReadOnlyCollection<AiTaskDescriptor> All => byKind.Values;

    /// <summary>Declares one capability.</summary>
    /// <exception cref="InvalidOperationException">The kind is already declared.</exception>
    public AiTaskCatalog Add(AiTaskDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (!byKind.TryAdd(descriptor.Kind, descriptor))
        {
            throw new InvalidOperationException(
                $"The AI task kind '{descriptor.Kind}' is declared twice. One kind is one capability.");
        }

        return this;
    }

    /// <summary>The capability for <paramref name="kind"/>, or null when this deployment does not offer it.</summary>
    public AiTaskDescriptor? Find(string? kind) =>
        kind is not null && byKind.TryGetValue(kind, out var descriptor) ? descriptor : null;

    /// <summary>Whether this deployment offers <paramref name="kind"/>.</summary>
    public bool Offers(string? kind) => Find(kind) is not null;
}

/// <summary>What the AI service knows about one capability before it runs.</summary>
/// <param name="Kind">The published kind from <c>AiTaskKinds</c>, which an asking service names.</param>
/// <param name="PromptTemplateId">
/// The template its handler renders. Named here so a deployment that is missing it fails at startup rather than when a
/// cook asks (<c>.claude/rules/ai.md</c>: a missing template fails before provider invocation).
/// </param>
/// <param name="GeneratedKind">
/// Which words the label uses for this capability's output, so a page never chooses them
/// (<c>.claude/rules/design-system.md</c>, <c>pc-generated-label</c>).
/// </param>
/// <param name="SafetyClass">
/// The caution the template declares, copied here so startup can check that the two agree. A capability whose
/// descriptor claims one class while its template declares another is a disagreement about how carefully a model is
/// instructed, and it fails the host.
/// </param>
public sealed record AiTaskDescriptor(
    string Kind,
    string PromptTemplateId,
    Generated.AiGeneratedKind GeneratedKind,
    PromptSafetyClass SafetyClass);
