namespace PantryCooks.Ai.Domain.Managers.Envelope;

/// <summary>How much authority a segment's content carries.</summary>
public enum PromptSegmentTrust
{
    /// <summary>Written by PantryCooks. The only content a model may treat as instruction.</summary>
    Instruction = 1,

    /// <summary>
    /// The caller's own material — their recipe, their pantry, their preferences. Trusted as to provenance, and still
    /// data: a cook can paste an instruction into a headnote as easily as anyone else, and an imported recipe may
    /// carry one deliberately (<c>.claude/rules/ai.md</c>, "Grounding").
    /// </summary>
    OwnerData = 2,

    /// <summary>Published, retrieved, imported or user-supplied text. Data, and assumed hostile.</summary>
    Untrusted = 3,
}

/// <summary>
/// The kinds of segment an envelope can carry. The kind determines the trust level; a caller cannot choose it.
/// </summary>
/// <remarks>
/// That is the point of keeping them separate enums with a fixed mapping between them. If trust were a field on a
/// segment, the way to leak an injection into the instruction position would be one wrong argument at one call site —
/// and it would look entirely reasonable in review.
/// </remarks>
public enum PromptSegmentKind
{
    /// <summary>The rules, the declaration of the fence token, and the template's own safety caution. Always first.</summary>
    Policy = 1,

    /// <summary>The rendered prompt template body: task instructions only.</summary>
    Task = 2,

    /// <summary>
    /// The JSON Schema the answer must satisfy.
    /// </summary>
    /// <remarks>
    /// Its own segment rather than a sentence in the policy prose, because <c>.claude/rules/ai.md</c> requires that
    /// retrieved text cannot redefine the output schema — which needs the schema to be a distinguishable part of the
    /// envelope that a fence can protect.
    /// </remarks>
    OutputSchema = 3,

    /// <summary>
    /// The caller's stated preferences — units, diets, allergens, the cuisines they avoid.
    /// </summary>
    /// <remarks>
    /// The one segment that may carry a member's diets and allergens, and only for the call it is built for: they are
    /// Identity's and Household's to hold, and the AI service stores none of it
    /// (<c>.claude/rules/tenancy.md</c>, "Ownership across services"). It is never logged, because no segment's
    /// content is.
    /// </remarks>
    Preferences = 4,

    /// <summary>The recipe, pantry or plan the task is about, as the owning service serialized it.</summary>
    Source = 5,

    /// <summary>
    /// Retrieved reference material — another published recipe, a review, an article. Untrusted: published content is
    /// something a stranger wrote.
    /// </summary>
    References = 6,

    /// <summary>Text a person supplied or a page an import brought in. Untrusted.</summary>
    UntrustedText = 7,

    /// <summary>
    /// A closing restatement that everything above was data.
    /// </summary>
    /// <remarks>
    /// Instructions placed only at the start lose ground to recency on a long input, and a recipe snapshot plus a
    /// page of reviews is a long input. It costs a few dozen tokens and is the cheapest mitigation available.
    /// </remarks>
    Reminder = 8,
}

/// <summary>One fenced block of an envelope.</summary>
/// <param name="Kind">Which segment this is; determines <see cref="Trust"/>.</param>
/// <param name="Content">The content, carried through byte for byte.</param>
/// <param name="OwnerKey">
/// The account or household this content was read from. Required for every segment that is not
/// <see cref="PromptSegmentTrust.Instruction"/>, and checked against the envelope's owner at build time.
/// </param>
public sealed record PromptSegment(PromptSegmentKind Kind, string Content, PromptOwnerKey? OwnerKey = null)
{
    public PromptSegmentTrust Trust => PromptEnvelopePolicy.TrustOf(Kind);
}

/// <summary>Which zone a prompt is being built for, and whose row within it.</summary>
/// <remarks>
/// <para>
/// PantryCooks has two private zones, not one (<c>.claude/rules/tenancy.md</c>, "Data zones"): an account's own
/// recipe box, notes and variants, and a household's pantry, lists and plans. A prompt is grounded in one of them,
/// and material from the other — or from someone else's — is the leak the builder exists to catch. One type carrying
/// both the zone and the id is what makes "an account's data cannot be passed off as the household's" a type error
/// rather than a convention.
/// </para>
/// <para>
/// Published content is nobody's: it carries whichever key the envelope was built for, because what has to be checked
/// is that retrieval answered for <em>this</em> request and not a neighbour's. A published recipe is still fenced as
/// <see cref="PromptSegmentKind.References"/> and still untrusted.
/// </para>
/// </remarks>
/// <param name="Zone">Whether the id is an account's or a household's.</param>
/// <param name="Id">The resolved owner, from the session or the route and never from a request field or a model.</param>
public readonly record struct PromptOwnerKey(PromptOwnerZone Zone, Guid Id)
{
    /// <summary>An account's own data.</summary>
    public static PromptOwnerKey Account(Guid accountId) => new(PromptOwnerZone.Account, accountId);

    /// <summary>A household's data, which every member of that household may see.</summary>
    public static PromptOwnerKey Household(Guid householdId) => new(PromptOwnerZone.Household, householdId);

    /// <summary>What a failure message says, without being an identifier anybody can act on.</summary>
    public override string ToString() => $"{Zone.ToString().ToLowerInvariant()} {Id}";
}

/// <summary>The private zone a prompt is grounded in.</summary>
public enum PromptOwnerZone
{
    /// <summary>Never valid: an envelope with no resolved owner would disable the cross-owner check entirely.</summary>
    Unspecified = 0,

    Account = 1,

    Household = 2,
}

/// <summary>
/// An envelope that could not be built safely: a missing required segment, content from the wrong owner, or content
/// carrying this envelope's own fence token.
/// </summary>
/// <remarks>
/// An exception rather than a result type. Every one of these is a server-side assembly fault — the caller chose the
/// segments and loaded their content — and none is something a cook could cause or resolve.
/// </remarks>
public sealed class PromptEnvelopeException(string message) : InvalidOperationException(message);
