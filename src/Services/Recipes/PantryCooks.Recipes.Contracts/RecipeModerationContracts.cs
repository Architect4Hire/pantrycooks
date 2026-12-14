using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Recipes.Contracts;

/// <summary>
/// An account has sent a recipe for moderation (RP.3.2, AD-02): what the moderation queue needs to show the row and
/// to say which recipe, and which version of it, is being judged.
/// </summary>
/// <remarks>
/// <para>
/// Nothing public: a submitted recipe is the account's own until moderation publishes it
/// (<c>.claude/rules/tenancy.md</c>, "Data zones"), and this event carries no part of its method, its lines or its
/// pictures. The queue links to the recipe; its own service answers for its content (PC-259).
/// </para>
/// <para>
/// <b>No producer yet.</b> Recipes has no route that submits a recipe: the guided submission form is RP.3.5's
/// (CM-01), and the contract is here now because the queue that consumes it is (PC-255). Until that prompt, the
/// subscription is a path with nothing travelling on it.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Version">
/// The editors' version of the recipe as it was submitted. A decision about it names this version, so a recipe that
/// has changed since is not published on the strength of a reading of an older one.
/// </param>
/// <param name="Title">The title as its author wrote it, so the queue says what the row is about.</param>
/// <param name="AuthorAccountId">Who wrote it, or null once that account has been deleted.</param>
/// <param name="SubmittedAt">When the author sent it.</param>
[IntegrationEvent("Recipes.RecipeSubmitted", 1)]
public sealed record RecipeSubmittedV1(
    Guid RecipeId, int Version, string Title, string? AuthorAccountId, DateTimeOffset SubmittedAt) : IIntegrationEvent;

/// <summary>
/// A recipe has left the public (RP.3.2): moderation refused it, or took it down. The one message that says a recipe
/// a consumer holds must stop being shown — Search removes its document, so a hidden recipe leaves the search, the
/// hubs and the home feed (RP.1.13, PC-178's counterpart).
/// </summary>
/// <remarks>
/// <para>
/// Hidden content is 404 publicly and stays visible to its author with the reason
/// (<c>.claude/rules/community.md</c>, "Moderation"). The reason is Community's; this event says only that the recipe
/// is no longer public.
/// </para>
/// <para>
/// A consumer applies it by the revision, as it applies <c>RecipeVersionPublished</c>: the two are one sequence about
/// one recipe, so a publication delivered after a hiding cannot put a hidden recipe back.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Revision">This message's place in the recipe's sequence; higher is newer.</param>
/// <param name="Slug">The slug it was read by, so a consumer can clear what it cached under it.</param>
/// <param name="State">The state it is now in: <c>hidden</c>, or <c>retired</c> when a prompt makes that reachable.</param>
/// <param name="HiddenAt">When it left the public.</param>
[IntegrationEvent("Recipes.RecipeHidden", 1)]
public sealed record RecipeHiddenV1(
    Guid RecipeId, long Revision, string Slug, string State, DateTimeOffset HiddenAt) : IIntegrationEvent;
