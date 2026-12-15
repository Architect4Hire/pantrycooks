using System.Net;
using System.Net.Http.Json;

namespace PantryCooks.Recipes.Contracts;

/// <summary>
/// One member's own draft recipe, as the service that was asked to read it over sees it (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>One read for all three capabilities.</b> Tagging needs the words and the terms on offer, the parse assist
/// needs the unread lines and their candidates, and the nutrition estimate needs the lines and the serving count.
/// Three reads would be three hops from one run, which <c>.claude/rules/services.md</c> does not allow; one shape
/// that answers all of it is one hop, made by a worker and never inside anybody's request.
/// </para>
/// <para>
/// <b>Candidates are Recipes' own.</b> For every line the deterministic parser was not sure of, Recipes runs its own
/// matcher over the line's words and offers what it found. The model picks from that list or from nothing: domain
/// code filters, the model ranks (<c>.claude/rules/ai.md</c>), and a closed list is a list the model is shown
/// (PC-303).
/// </para>
/// <para>
/// <b>It is a draft, so it is nobody's but its author's.</b> The route resolves the recipe inside the account named
/// on the request and answers 404 for a recipe that account did not write, exactly as the author's own routes do
/// (<c>.claude/rules/tenancy.md</c>, "Resolution"). <see cref="AuthorAccountId"/> comes back so the caller can
/// refuse an answer about somebody else's recipe as well — the guard that stands in for the prompt envelope's
/// cross-owner check when retrieval is by id rather than by owner.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe, as it was asked about.</param>
/// <param name="AuthorAccountId">The account that wrote it, which the caller checks against the run's own owner.</param>
/// <param name="Status">Its state, from Recipes' own vocabulary: <c>draft</c> for one still being written.</param>
/// <param name="Version">The version read, so the answer can say which reading it was made of.</param>
/// <param name="Title">The title, as its author wrote it. Untrusted text wherever it is read.</param>
/// <param name="Summary">The sentence or two under it, or null. Untrusted text likewise.</param>
/// <param name="Servings">How many it serves, or null when its author has not said.</param>
/// <param name="IngredientLines">Its ingredient lines across every group, in the author's order.</param>
/// <param name="Steps">Its method, in the author's order, as a cook reads it.</param>
/// <param name="TermsOffered">Every active taxonomy term a recipe may be given, by facet and key.</param>
/// <param name="TermsHeld">The facet and key of every term the recipe already has, so none is proposed twice.</param>
public sealed record RecipeAssistDraftV1(
    Guid RecipeId,
    Guid? AuthorAccountId,
    string Status,
    int Version,
    string Title,
    string? Summary,
    int? Servings,
    IReadOnlyList<RecipeAssistLineV1> IngredientLines,
    IReadOnlyList<RecipeAssistStepV1> Steps,
    IReadOnlyList<RecipeAssistTermV1> TermsOffered,
    IReadOnlyList<RecipeAssistTermV1> TermsHeld);

/// <summary>One ingredient line of a draft, with what the parser made of it and what it might name.</summary>
/// <param name="Id">The line, as Recipes named it. Stable for its life (PC-110).</param>
/// <param name="Text">The line as its author typed it, never rewritten. Untrusted text.</param>
/// <param name="ParseStatus">
/// <c>parsed</c>, <c>needs-review</c>, <c>confirmed</c>, or null for a line no save has parsed. Only a
/// <c>needs-review</c> line is ever offered candidates: the others are either settled or a person's own reading.
/// </param>
/// <param name="ParseReasons">The parser's own codes for why it was unsure, from <c>ParseReasons</c>.</param>
/// <param name="Candidates">
/// The canonical ingredients Recipes' matcher found for this line, best first; empty for a line that needs no help
/// or for one whose words matched nothing at all.
/// </param>
public sealed record RecipeAssistLineV1(
    Guid Id,
    string Text,
    string? ParseStatus,
    IReadOnlyList<string> ParseReasons,
    IReadOnlyList<RecipeAssistCandidateV1> Candidates);

/// <summary>One canonical ingredient a line might name, as Catalog publishes it.</summary>
/// <param name="Id">Catalog's ingredient id.</param>
/// <param name="Key">Its key — <c>red-onion</c>. This is what a model answers with.</param>
/// <param name="Name">Its name in the reading locale, for the words a page shows beside a proposal.</param>
public sealed record RecipeAssistCandidateV1(Guid Id, string Key, string Name);

/// <summary>One step of a draft's method.</summary>
/// <param name="Number">The number a cook reads, running across every group (PC-117).</param>
/// <param name="Text">What to do, as its author wrote it. Untrusted text.</param>
public sealed record RecipeAssistStepV1(int Number, string Text);

/// <summary>One taxonomy term, by the facet and key Catalog publishes.</summary>
/// <param name="Facet">One of Catalog's facets.</param>
/// <param name="Key">The term's key within it.</param>
public sealed record RecipeAssistTermV1(string Facet, string Key);

/// <summary>
/// The one piece of AI help a member asked for, as Recipes records it (AI-04, RP.3.6): the kind, where it stands,
/// and what came back.
/// </summary>
/// <remarks>
/// A state rather than a nullable answer, for <c>ModerationScoreStates</c>' reason: "nobody asked" and "a model read
/// it and proposed nothing" are opposite facts, and an absence must never read as an answer.
/// </remarks>
public static class RecipeAssistStates
{
    /// <summary>Nobody has asked. The form offers to.</summary>
    public const string NotRequested = "not-requested";

    /// <summary>Asked for; the answer has not arrived.</summary>
    public const string Requested = "requested";

    /// <summary>A model read the recipe and answered. Nothing is on the recipe yet.</summary>
    public const string Ready = "ready";

    /// <summary>The author took the proposal, and the recipe was saved with it.</summary>
    public const string Accepted = "accepted";

    /// <summary>The author read it and did not want it.</summary>
    public const string Dismissed = "dismissed";

    /// <summary>
    /// The AI service could not answer — no model configured, the allowance spent, the provider down. Said rather
    /// than left blank: an absence must not read as "there was nothing to suggest".
    /// </summary>
    public const string Unavailable = "unavailable";

    public static IReadOnlyList<string> All { get; } =
        [NotRequested, Requested, Ready, Accepted, Dismissed, Unavailable];
}

/// <summary>
/// The fingerprint of one ingredient line's text (AI-04, RP.3.6): what says a reading was made of the words the line
/// still has.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a fingerprint and not the text.</b> A reading of "2 cups flour or oat flour" accepted onto a line its
/// author has since rewritten to "1 cup almond milk" would confirm the wrong ingredient — and a confirmed parse is
/// what a recipe's allergen flags are computed from (PC-145, RP.1.9). So the reading has to be held to the words it
/// was made of. Carrying the words themselves would put a cook's text on the broker for no reason; a hash answers
/// the only question anybody asks of it, which is whether they have changed.
/// </para>
/// <para>
/// The same thing <c>RecipeTagOverride.LinesFingerprint</c> does for a moderator's permissive override, and for the
/// same reason: it holds only for the lines it was made against.
/// </para>
/// <para>
/// It lives in Contracts because both services compute it — the AI service over the text it was shown, Recipes over
/// the text the line has now — and two copies of the normalisation would be two answers to one question.
/// </para>
/// </remarks>
public static class RecipeAssistFingerprint
{
    /// <summary>The fingerprint of <paramref name="text"/>: trimmed, then <c>sha256:</c> and lower-case hex.</summary>
    /// <remarks>
    /// Trimmed and nothing else. Case, spelling and punctuation are all the author's words, and a reading of
    /// "Flour" is not a reading of "flour" as far as this is concerned: the cook changed the line, and they can ask
    /// again.
    /// </remarks>
    public static string Of(string? text) =>
        "sha256:" + Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes((text ?? string.Empty).Trim())));

    /// <summary>Whether a reading made against <paramref name="fingerprint"/> is a reading of <paramref name="text"/>.</summary>
    public static bool Matches(string? fingerprint, string? text) =>
        fingerprint is not null && string.Equals(fingerprint, Of(text), StringComparison.Ordinal);
}
