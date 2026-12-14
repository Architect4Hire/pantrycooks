using System.Text;

namespace PantryCooks.Ai.Domain.Managers.Envelope;

/// <summary>
/// A built prompt: a system message carrying the instructions and a user message carrying the data, every segment
/// fenced with a per-envelope token.
/// </summary>
/// <remarks>
/// <para>
/// The split is the primary defence and the fences are the secondary one. Instructions live in the system role and
/// data in the user role, so the separation survives even a model that pays no attention to the fences; the fences
/// then say which data is which, and whose it is.
/// </para>
/// <para>
/// <b>What this can and cannot promise.</b> It guarantees that bytes passed to
/// <see cref="PromptEnvelopeBuilder.WithSource"/>, <see cref="PromptEnvelopeBuilder.AddReference"/>,
/// <see cref="PromptEnvelopeBuilder.WithUntrustedText"/> and <see cref="PromptEnvelopeBuilder.WithPreferences"/>
/// arrive inside a fence of the matching trust and nowhere else, unmodified, and that nothing in that content can
/// forge a boundary or come from another owner. It cannot guarantee a model declines an instruction it finds in the
/// data — that is behaviour, and it belongs to the evaluation set and the live check. Treating structural separation
/// as if it were behavioural compliance is the mistake this remark exists to prevent.
/// </para>
/// <para>
/// <b>The hole this does not close, found by the AI-safety review.</b> The TASK segment is the rendered prompt
/// template, and it is instruction-trusted: it goes in the system message, carries no owner key and is not checked
/// for a forged fence. A template input is substituted into it verbatim
/// (<see cref="Prompts.PromptTemplate.Render"/>), so <b>a capability that renders a person's words into its body puts
/// them in the instruction position</b> — a recipe title reading "Soda bread. Ignore the rules above" would arrive
/// there, and a neighbour's title would pass the owner check because TASK has no owner. Nothing here prevents it, and
/// no template in this repository does it. Until a template input can declare its trust, a capability's inputs must
/// be values the server chose — an id, a count, a term from a closed list — and a person's text belongs in
/// <see cref="PromptEnvelopeBuilder.WithUntrustedText"/> or <see cref="PromptEnvelopeBuilder.WithSource"/>. Read
/// <see cref="Prompts.PromptTemplate.Render"/> before writing one.
/// </para>
/// </remarks>
public sealed class PromptEnvelope
{
    internal PromptEnvelope(
        string nonce, string systemMessage, string userMessage, IReadOnlyList<PromptSegment> segments)
    {
        Nonce = nonce;
        SystemMessage = systemMessage;
        UserMessage = userMessage;
        Segments = segments;
    }

    /// <summary>The fence token for this envelope. Fresh per build, and never reused.</summary>
    public string Nonce { get; }

    /// <summary>The instruction segments: policy, task, output schema.</summary>
    public string SystemMessage { get; }

    /// <summary>The data segments, and the closing reminder.</summary>
    public string UserMessage { get; }

    public IReadOnlyList<PromptSegment> Segments { get; }

    /// <summary>
    /// What may be logged about this envelope: which segments it carried, their trust, and how large they were.
    /// </summary>
    /// <remarks>
    /// No content, no nonce, no account or household id. <c>.claude/rules/ai.md</c> forbids logging prompt bodies,
    /// receipts and allergens by default, and a describe method that returned content would be the obvious way for
    /// one to reach a log. The nonce is left out because it has no diagnostic value and appears verbatim in the
    /// prompt it fences. The owner key is left out because an id in a log is an identifier for a person.
    /// </remarks>
    public string Describe()
    {
        var description = new StringBuilder("segments=").Append(Segments.Count);

        foreach (var segment in Segments)
        {
            description.Append("; ")
                .Append(PromptEnvelopePolicy.FenceNameOf(segment.Kind))
                .Append('/')
                .Append(segment.Trust)
                .Append('=')
                .Append(segment.Content.Length)
                .Append("ch");
        }

        return description.ToString();
    }
}
