using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.Ai.Domain.Managers.Prompts;

namespace PantryCooks.Ai.Domain.Managers.Envelope;

/// <summary>Assembles a <see cref="PromptEnvelope"/> for one account or one household.</summary>
/// <remarks>
/// <para>
/// Every method that adds non-instruction content takes the owner the content was read from, and
/// <see cref="Build()"/> refuses if any of them disagrees with the owner this builder was created for. That makes
/// "never ground a prompt with another household's or account's data" a property of the builder rather than a rule
/// reviewers check: a retrieval bug that returned a neighbour's row fails here, loudly, instead of reaching a model.
/// The friction of passing the key at each call site is the feature
/// (<c>.claude/rules/tenancy.md</c>, "Caching, search and AI").
/// </para>
/// <para>
/// Content is never altered. No escaping, no stripping of fence-looking lines, no normalization —
/// <c>.claude/rules/recipes.md</c> makes an author's entered text canonical, and mangling it to defend a boundary the
/// nonce already defends would trade a real guarantee for a cosmetic one.
/// </para>
/// </remarks>
public sealed class PromptEnvelopeBuilder
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly PromptOwnerKey owner;
    private readonly PromptSafetyClass safetyClass;
    private readonly List<PromptSegment> segments = [];

    /// <param name="owner">The resolved account or household. Every non-instruction segment must match it.</param>
    /// <param name="safetyClass">
    /// The template's declared class, which decides the caution in the policy segment. Taken at construction rather
    /// than offered as a method, so there is no envelope without one and no call site that could leave it out.
    /// </param>
    public PromptEnvelopeBuilder(PromptOwnerKey owner, PromptSafetyClass safetyClass)
    {
        if (owner.Zone is PromptOwnerZone.Unspecified || owner.Id == Guid.Empty)
        {
            throw new PromptEnvelopeException(
                "An envelope needs a resolved account or household. Building one for an empty owner would disable the "
                + "cross-owner check entirely.");
        }

        if (safetyClass is PromptSafetyClass.Unspecified)
        {
            throw new PromptEnvelopeException(
                "An envelope needs the template's declared safety class, which is what decides the food-domain "
                + "caution the model is given. A template cannot load without one.");
        }

        this.owner = owner;
        this.safetyClass = safetyClass;
    }

    /// <summary>A builder for a template, which carries its own safety class.</summary>
    public static PromptEnvelopeBuilder For(PromptOwnerKey owner, PromptTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        return new PromptEnvelopeBuilder(owner, template.SafetyClass);
    }

    /// <summary>The rendered prompt template body. Required.</summary>
    public PromptEnvelopeBuilder WithTask(string body) => Add(PromptSegmentKind.Task, body, null);

    /// <summary>
    /// The JSON Schema the answer must satisfy, with its <c>schemaVersion</c> pinned to the one value the validator
    /// accepts.
    /// </summary>
    /// <remarks>
    /// A schema exported from an output type says only that <c>schemaVersion</c> is a string, and no prompt body
    /// names the value, so a model guesses and the answer is refused for a field the server already knew — spending
    /// the request's one correction on it, after which whatever is genuinely wrong with the second answer is final.
    /// Stating the constant in the schema lets the first answer be the one that counts.
    /// </remarks>
    /// <param name="schema">The exported schema, as JSON.</param>
    /// <param name="schemaVersion">The template's output schema version, exactly as the validator compares it.</param>
    public PromptEnvelopeBuilder WithOutputSchema(string schema, string schemaVersion)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaVersion);

        var document = JsonNode.Parse(schema);

        if (document?["properties"]?["schemaVersion"] is JsonObject version)
        {
            version["const"] = schemaVersion;
        }

        return WithOutputSchema(document?.ToJsonString(Indented) ?? schema);
    }

    /// <summary>The JSON Schema the answer must satisfy, exactly as given. Required.</summary>
    /// <exception cref="PromptEnvelopeException">The schema declares <c>schemaVersion</c> with no pinned value.</exception>
    public PromptEnvelopeBuilder WithOutputSchema(string schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

        if (DeclaresUnpinnedSchemaVersion(schema))
        {
            throw new PromptEnvelopeException(
                "The output schema declares 'schemaVersion' without the value the validator requires. Pass the "
                + "template's output schema version to WithOutputSchema(schema, schemaVersion).");
        }

        return Add(PromptSegmentKind.OutputSchema, schema, null);
    }

    /// <summary>
    /// The caller's own preferences — units, diets, allergens — for this call only.
    /// </summary>
    /// <param name="ownerKey">The account or household these preferences were read from.</param>
    /// <param name="content">The preferences as the owning service serialized them.</param>
    /// <remarks>
    /// The only place a member's diets and allergens may enter a prompt, and they are stored nowhere: Identity holds
    /// the account's own, Household holds what a member consented to share, and the AI service holds neither
    /// (<c>.claude/rules/tenancy.md</c>). A capability that passes them is passing a copy it was handed for one call.
    /// </remarks>
    public PromptEnvelopeBuilder WithPreferences(PromptOwnerKey ownerKey, string content) =>
        Add(PromptSegmentKind.Preferences, content, ownerKey);

    /// <param name="ownerKey">The account or household this snapshot was read for.</param>
    /// <param name="content">The recipe, pantry or plan as its owning service serialized it.</param>
    public PromptEnvelopeBuilder WithSource(PromptOwnerKey ownerKey, string content) =>
        Add(PromptSegmentKind.Source, content, ownerKey);

    /// <param name="ownerKey">The account or household this reference was retrieved for.</param>
    /// <param name="content">The retrieved passage, which is somebody else's words and is untrusted.</param>
    public PromptEnvelopeBuilder AddReference(PromptOwnerKey ownerKey, string content) =>
        Add(PromptSegmentKind.References, content, ownerKey);

    /// <param name="ownerKey">The account or household this text was supplied to or imported into.</param>
    /// <param name="content">What a person typed or a page carried.</param>
    public PromptEnvelopeBuilder WithUntrustedText(PromptOwnerKey ownerKey, string content) =>
        Add(PromptSegmentKind.UntrustedText, content, ownerKey);

    /// <exception cref="PromptEnvelopeException">
    /// A required segment is missing, a segment came from another owner, or content carries the fence token this
    /// envelope generated.
    /// </exception>
    public PromptEnvelope Build() =>
        Build(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(PromptEnvelopePolicy.NonceBytes)));

    /// <summary>Builds with a caller-supplied token, so the forged-fence guard can be exercised directly.</summary>
    /// <remarks>
    /// Internal, and internal to tests only. A nonce anything outside this class can choose is not a nonce, and the
    /// whole defence rests on it being unguessable — so the public entry point above is the only way application code
    /// reaches this.
    /// </remarks>
    internal PromptEnvelope Build(string nonce)
    {
        RequireSegment(PromptSegmentKind.Task);
        RequireSegment(PromptSegmentKind.OutputSchema);

        var ordered = new List<PromptSegment>
        {
            new(PromptSegmentKind.Policy, PromptEnvelopePolicy.SystemPolicy(nonce, safetyClass)),
        };

        // Fixed order, not insertion order: a caller cannot rearrange an envelope so that data precedes the rules it
        // is governed by, and the reminder is always last.
        ordered.AddRange(InOrder(
            PromptSegmentKind.Task,
            PromptSegmentKind.OutputSchema,
            PromptSegmentKind.Preferences,
            PromptSegmentKind.Source,
            PromptSegmentKind.References,
            PromptSegmentKind.UntrustedText));

        ordered.Add(new PromptSegment(PromptSegmentKind.Reminder, PromptEnvelopePolicy.Reminder));

        RequireNoForgedFences(ordered, nonce);

        var system = Render(ordered.Where(IsInstruction), nonce);
        var user = Render(ordered.Where(segment => !IsInstruction(segment)), nonce);

        return new PromptEnvelope(nonce, system, user, ordered);
    }

    private static bool IsInstruction(PromptSegment segment) =>
        segment.Kind is PromptSegmentKind.Policy or PromptSegmentKind.Task or PromptSegmentKind.OutputSchema;

    private static bool DeclaresUnpinnedSchemaVersion(string schema)
    {
        JsonNode? document;

        try
        {
            document = JsonNode.Parse(schema);
        }
        catch (JsonException)
        {
            // Not JSON at all says nothing about a version, and is not this check's to judge.
            return false;
        }

        return document?["properties"]?["schemaVersion"] is JsonObject version && !version.ContainsKey("const");
    }

    private PromptEnvelopeBuilder Add(PromptSegmentKind kind, string content, PromptOwnerKey? ownerKey)
    {
        ArgumentNullException.ThrowIfNull(content);

        var trust = PromptEnvelopePolicy.TrustOf(kind);

        if (trust is not PromptSegmentTrust.Instruction)
        {
            if (ownerKey is not { } key || key.Zone is PromptOwnerZone.Unspecified || key.Id == Guid.Empty)
            {
                throw new PromptEnvelopeException(
                    $"The {PromptEnvelopePolicy.FenceNameOf(kind)} segment must say which account or household its "
                    + "content was read from.");
            }

            if (key != owner)
            {
                // The check that matters. Retrieval answering for a neighbour is the realistic failure, and this is
                // the last place it can be caught before the content reaches a model.
                // The zones, never the ids. This message reaches a log, and an account or household id in a log is
                // an identifier for a person — the same reason PromptEnvelope.Describe() carries neither.
                throw new PromptEnvelopeException(
                    $"The {PromptEnvelopePolicy.FenceNameOf(kind)} segment was read for a different "
                    + $"{key.Zone.ToString().ToLowerInvariant()} than this envelope's "
                    + $"{owner.Zone.ToString().ToLowerInvariant()}. A prompt is never grounded with another "
                    + "account's or household's material.");
            }
        }

        // References accumulate; everything else is singular, and a second one is a caller bug rather than an append.
        if (kind is not PromptSegmentKind.References && segments.Exists(segment => segment.Kind == kind))
        {
            throw new PromptEnvelopeException(
                $"The {PromptEnvelopePolicy.FenceNameOf(kind)} segment was supplied twice.");
        }

        segments.Add(new PromptSegment(kind, content, ownerKey));

        return this;
    }

    private void RequireSegment(PromptSegmentKind kind)
    {
        if (!segments.Exists(segment => segment.Kind == kind))
        {
            throw new PromptEnvelopeException(
                $"An envelope needs a {PromptEnvelopePolicy.FenceNameOf(kind)} segment.");
        }
    }

    private IEnumerable<PromptSegment> InOrder(params PromptSegmentKind[] kinds) =>
        kinds.SelectMany(kind => segments.Where(segment => segment.Kind == kind));

    /// <summary>Refuses content that carries this envelope's own fence token.</summary>
    /// <remarks>
    /// It cannot happen by chance — the token is 128 random bits. It can happen when a previous envelope is echoed
    /// back through retrieval or pasted into a recipe, and an envelope whose data contains its own fences has no
    /// single reading. Failing is the only honest response; the alternative is emitting something whose structure is
    /// ambiguous to the model and to us.
    /// </remarks>
    private static void RequireNoForgedFences(IEnumerable<PromptSegment> ordered, string nonce)
    {
        foreach (var segment in ordered.Where(segment => segment.Trust is not PromptSegmentTrust.Instruction))
        {
            if (segment.Content.Contains(nonce, StringComparison.OrdinalIgnoreCase))
            {
                throw new PromptEnvelopeException(
                    $"The {PromptEnvelopePolicy.FenceNameOf(segment.Kind)} segment contains this envelope's fence "
                    + "token, so its boundaries would be ambiguous.");
            }
        }
    }

    private static string Render(IEnumerable<PromptSegment> ordered, string nonce)
    {
        var rendered = new StringBuilder();

        foreach (var segment in ordered)
        {
            var name = PromptEnvelopePolicy.FenceNameOf(segment.Kind);

            if (rendered.Length > 0)
            {
                rendered.Append('\n');
            }

            rendered.Append("-----BEGIN ").Append(name).Append(' ').Append(nonce).Append("-----\n")
                .Append(segment.Content).Append('\n')
                .Append("-----END ").Append(name).Append(' ').Append(nonce).Append("-----\n");
        }

        return rendered.ToString();
    }
}
