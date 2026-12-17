using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Managers.Profiles;

/// <summary>
/// What an account sends to write its own profile (<c>PUT /api/v1/me/profile</c>, CM-08, RP.3.9).
/// </summary>
/// <remarks>
/// <para>
/// A replace, and there is no create: an account has one profile, so the replace <b>is</b> the operation and sending
/// it twice leaves the same state (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </para>
/// <para>
/// <see cref="Handle"/> is read only when the account has no profile yet. It is the address strangers link to and is
/// fixed once chosen (the owner's decision for RP.3.9); a later request that sends a different one is refused rather
/// than quietly ignored, because silently keeping the old handle would leave a cook looking at a page that did not
/// take their change.
/// </para>
/// <para>
/// <b>Nothing here makes anything public.</b> A changed name, bio or picture is a new reading for a moderator; what
/// was passed stays on the public page meanwhile (RC-11's rule). There is no operation on this route that writes
/// <c>published</c>.
/// </para>
/// </remarks>
/// <param name="Handle">The public address, lower case; read on the first write only.</param>
/// <param name="DisplayName">The name strangers read.</param>
/// <param name="Bio">The sentence or two under it, or null for none.</param>
/// <param name="PictureAssetId">
/// A Media asset this account uploaded as a <c>profile-photo</c> and that Media has finished, or null for none
/// (PC-310's rule).
/// </param>
/// <param name="Visibility">
/// One of <c>ProfileVisibilities</c>, or null to keep what the profile has — the one thing this replace does not
/// replace (CM-13, RP.3.10). A new profile with none sent is <c>public</c>.
/// </param>
public sealed record WriteProfileViewModel(
    string? Handle, string? DisplayName, string? Bio, Guid? PictureAssetId, string? Visibility = null);

/// <summary>
/// Who wrote a review or a check-in, where they have a public profile (CM-08, RP.3.9): the byline PC-329 left to
/// this prompt.
/// </summary>
/// <remarks>
/// <para>
/// It is null wherever the author has no published profile, which is exactly what every review and every check-in
/// answered before this prompt: a name is shown because its owner chose to show one, never because Community holds
/// an account id (PC-329). An account whose profile is waiting, refused or deleted is as nameless as one that never
/// made a profile.
/// </para>
/// <para>
/// <b>The name and the handle, and no picture.</b> A byline draws <c>pc-avatar</c>, whose initials stand in for a
/// face; carrying every byline's picture would put a projection's renditions — three formats of several widths — on
/// the page once per review, for a 36-pixel circle. The picture is on the profile page, which is one picture.
/// </para>
/// </remarks>
/// <param name="Handle">Its public address.</param>
/// <param name="DisplayName">The name as a moderator passed it.</param>
/// <param name="Linked">
/// Whether the name is a link to that page (CM-13, RP.3.10). False for a cook whose profile is private: a private
/// profile shows nothing beyond the display name, so the name stays and there is nothing to visit. The server says
/// so, rather than a page working it out (<c>.claude/rules/frontend.md</c>).
/// </param>
public sealed record ProfileBylineServiceModel(string Handle, string DisplayName, bool Linked = true);

/// <summary>
/// What a profile has to show, in figures (CM-08, RP.3.9). Each is a count of what is <b>public</b>: a recipe nobody
/// may read, a review nobody passed and a check-in waiting for a moderator are in none of them.
/// </summary>
/// <param name="RecipeCount">Published recipes this account wrote that are still public.</param>
/// <param name="ReviewCount">Reviews of theirs whose words a moderator passed.</param>
/// <param name="MadeItCount">Check-ins of theirs the gallery shows.</param>
public sealed record ProfileFiguresServiceModel(int RecipeCount, int ReviewCount, int MadeItCount);

/// <summary>
/// One recipe on a profile (CM-08, RP.3.9), drawn from Community's own copy of Recipes' publications and its own
/// rating figures.
/// </summary>
/// <remarks>
/// <b>No picture, no time and no difficulty.</b> Community's copy holds a published recipe's id, title, slug and
/// whether it has left the public (PC-327), which is what a rating is allowed against; it is not a search document.
/// The card draws the library's panel where a picture would be, and the prompt that wants one widens the copy.
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Title">Its title, as Recipes published it.</param>
/// <param name="Slug">The slug its page is read by.</param>
/// <param name="PublishedAt">When it first became public.</param>
/// <param name="Rating">Its average, rounded in the one place averages are worked out, or null when nobody has rated it.</param>
/// <param name="RatingCount">How many have rated it.</param>
public sealed record ProfileRecipeServiceModel(
    Guid RecipeId, string Title, string Slug, DateTimeOffset PublishedAt, decimal? Rating, int RatingCount);

/// <summary>One of a profile's published reviews (CM-08, RP.3.9): the stars, the words a moderator passed, and the
/// recipe they are about.</summary>
/// <param name="Id">Community's id for the review.</param>
/// <param name="RecipeId">The recipe rated.</param>
/// <param name="RecipeTitle">Its title, from Community's copy.</param>
/// <param name="RecipeSlug">Its slug, so the page links to it.</param>
/// <param name="Stars">One to five, as its author gave them.</param>
/// <param name="Body">The words the public reads.</param>
/// <param name="PublishedAt">When they became public.</param>
public sealed record ProfileReviewServiceModel(
    Guid Id,
    Guid RecipeId,
    string RecipeTitle,
    string RecipeSlug,
    int Stars,
    string Body,
    DateTimeOffset PublishedAt);

/// <summary>One of a profile's published check-ins (CM-08, RP.3.9), as the recipe page's gallery draws it, with the
/// recipe it is of beside it.</summary>
/// <param name="Id">Community's id for the check-in.</param>
/// <param name="RecipeId">The recipe made.</param>
/// <param name="RecipeTitle">Its title, from Community's copy.</param>
/// <param name="RecipeSlug">Its slug, so the page links to it.</param>
/// <param name="MadeOn">The day it was made, in UTC.</param>
/// <param name="Note">The note a moderator published, or null for one that shows photographs alone.</param>
/// <param name="PublishedAt">When the content reached the gallery.</param>
/// <param name="Photos">Its photographs, in the author's own order.</param>
public sealed record ProfileMadeItServiceModel(
    Guid Id,
    Guid RecipeId,
    string RecipeTitle,
    string RecipeSlug,
    DateOnly MadeOn,
    string? Note,
    DateTimeOffset PublishedAt,
    IReadOnlyList<MadeItPictureServiceModel> Photos);

/// <summary>One page of a profile's recipes, newest first.</summary>
/// <param name="Recipes">This page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record ProfileRecipesServiceModel(
    IReadOnlyList<ProfileRecipeServiceModel> Recipes, string? NextCursor);

/// <summary>One page of a profile's published reviews, most recently published first.</summary>
/// <param name="Reviews">This page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record ProfileReviewsServiceModel(
    IReadOnlyList<ProfileReviewServiceModel> Reviews, string? NextCursor);

/// <summary>One page of a profile's published check-ins, most recently published first.</summary>
/// <param name="MadeIts">This page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record ProfileMadeItsServiceModel(
    IReadOnlyList<ProfileMadeItServiceModel> MadeIts, string? NextCursor);

/// <summary>
/// A cook's public profile as any visitor reads it (<c>GET /api/v1/profiles/{handle}</c>, CM-08, RP.3.9).
/// </summary>
/// <remarks>
/// <para>
/// <b>Only what the account chose to make public.</b> The name, the sentence and the picture are the reading a
/// moderator passed — never the author's latest, which may be waiting — and the three sections hold public content
/// only: published recipes still public, reviews whose words were passed, and check-ins the gallery shows. No email
/// address, no account id, no household, no diet and no platform role is in the answer, and there is no field any of
/// them could travel in.
/// </para>
/// <para>
/// The first page of each section is here, so the page renders in one read on the server
/// (<c>.claude/rules/seo-ssr.md</c>); "Load more" reads that section's own route in the browser.
/// </para>
/// </remarks>
/// <param name="Handle">The handle its address is read by.</param>
/// <param name="DisplayName">The name a moderator passed.</param>
/// <param name="Bio">The sentence under it, or null.</param>
/// <param name="Picture">The picture beside it, drawn as any other, or null.</param>
/// <param name="PublishedAt">When the profile first became public: what "sharing here since" reads from.</param>
/// <param name="Figures">What it has to show, in figures.</param>
/// <param name="Recipes">The first page of its recipes.</param>
/// <param name="Reviews">The first page of its reviews.</param>
/// <param name="MadeIts">The first page of its check-ins.</param>
public sealed record PublicProfileServiceModel(
    string Handle,
    string DisplayName,
    string? Bio,
    MadeItPictureServiceModel? Picture,
    DateTimeOffset PublishedAt,
    ProfileFiguresServiceModel Figures,
    ProfileRecipesServiceModel Recipes,
    ProfileReviewsServiceModel Reviews,
    ProfileMadeItsServiceModel MadeIts);

/// <summary>
/// The signed-in account's own profile (<c>GET</c>/<c>PUT /api/v1/me/profile</c>, CM-08, RP.3.9): what it last
/// wrote, where that is and why.
/// </summary>
/// <remarks>
/// <see cref="Handle"/> is null when this account has no profile yet, which is the editor's first-use state and not
/// an error: a read of your own profile is a question with an answer either way.
/// <see cref="Reason"/> is the moderator's own words, read here because Community holds both the profile and the
/// decision.
/// </remarks>
/// <param name="Handle">Its public address, or null when there is no profile yet.</param>
/// <param name="DisplayName">The name as this account last wrote it, or null.</param>
/// <param name="Bio">The sentence as it last wrote it, or null.</param>
/// <param name="Picture">The picture it last chose, drawn so the editor shows it, or null.</param>
/// <param name="ContentState">One of <c>ProfileContentStates</c>, or null when there is no profile yet.</param>
/// <param name="Reason">Why, in the moderator's words, for a refusal or a request for changes; null otherwise.</param>
/// <param name="PublishedDisplayName">The name the public page shows now, or null — which may be an earlier reading.</param>
/// <param name="PublishedAt">When the profile first became public, or null.</param>
/// <param name="UpdatedAt">When it last changed, or null.</param>
/// <param name="HandleEditable">
/// Whether the handle may still be chosen — true only before the first write. The server says so, rather than a page
/// working it out from a null (<c>.claude/rules/frontend.md</c>).
/// </param>
/// <param name="Visibility">
/// One of <c>ProfileVisibilities</c>, or null when there is no profile yet (CM-13, RP.3.10). A profile that is
/// <c>private</c> and <c>published</c> is a card a moderator passed with no page on it, which is a state its owner
/// chose and the editor says in those words.
/// </param>
public sealed record MyProfileServiceModel(
    string? Handle,
    string? DisplayName,
    string? Bio,
    MadeItPictureServiceModel? Picture,
    string? ContentState,
    string? Reason,
    string? PublishedDisplayName,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? UpdatedAt,
    bool HandleEditable,
    string? Visibility = null);

/// <summary>What the profiles' own module decides about a deployment (CM-08, RP.3.9).</summary>
public sealed class CommunityProfileOptions
{
    public const string SectionName = "Community:Profiles";

    /// <summary>
    /// How many readings of their profile one account may send for moderation in a rolling day.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A profile is one row, so there is no "how many profiles" to bound; what an account can do without limit is
    /// change it, and every change is a queue item. Without this an account could rewrite its name a hundred times
    /// in an afternoon and the queue would be that and nothing else, as it could with check-ins (PC-344).
    /// </para>
    /// <para>
    /// Counted from the account's own queue rows rather than a counter in memory a restart forgets, as a
    /// submission's allowance is (PC-307), a review's is (RP.3.7) and a check-in's is (PC-344). A write that changes
    /// nothing a moderator would read — the same name, the same bio, the same picture — costs nothing.
    /// </para>
    /// </remarks>
    public int MaxEditsADay { get; set; } = 10;
}

/// <summary>
/// What a queue row says a profile is about (CM-08, RP.3.9).
/// </summary>
/// <remarks>
/// The display name, which is the thing a stranger reads first and the thing most often worth refusing. The bio and
/// the picture are on the moderators' detail read, drawn from Community's own store (PC-339's rule).
/// </remarks>
internal static class ModerationProfileTitles
{
    public static string For(string displayName, string handle)
    {
        var said = string.IsNullOrWhiteSpace(displayName) ? handle : displayName.Trim();

        return said.Length <= ModerationLengths.Title ? said : said[..ModerationLengths.Title];
    }
}

/// <summary>How a profile's rows become what a reader reads (CM-08, RP.3.9).</summary>
internal static class ProfileMapping
{
    /// <summary>
    /// The byline for an author with a published profile, or null for one without.
    /// </summary>
    /// <remarks>
    /// A private profile still has a byline — the name a moderator passed, with nothing to visit, which is the whole
    /// of what "a private profile shows nothing beyond the display name" leaves (CM-13, RP.3.10, PC-355).
    /// </remarks>
    public static ProfileBylineServiceModel? Byline(CommunityProfile? profile) =>
        profile is { PublishedDisplayName: { } name }
            ? new ProfileBylineServiceModel(
                profile.Handle,
                name,
                Linked: string.Equals(profile.Visibility, ProfileVisibilities.Public, StringComparison.Ordinal))
            : null;

    /// <summary>The account's own profile, or the empty answer when it has none.</summary>
    public static MyProfileServiceModel ToMyModel(
        CommunityProfile? profile, MadeItPictureServiceModel? picture) => new(
        profile?.Handle,
        profile?.DisplayName,
        profile?.Bio,
        picture,
        profile?.ContentState,
        profile?.ContentReason,
        profile?.PublishedDisplayName,
        profile?.PublishedAt,
        profile?.UpdatedAt,
        HandleEditable: profile is null,
        profile?.Visibility);

    /// <summary>
    /// Whether a write changes what a moderator would read: the name, the bio or the picture.
    /// </summary>
    public static bool ContentChanged(
        CommunityProfile profile, string displayName, string? bio, Guid? pictureAssetId)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return !string.Equals(profile.DisplayName, displayName, StringComparison.Ordinal)
            || !string.Equals(profile.Bio, bio, StringComparison.Ordinal)
            || profile.PictureAssetId != pictureAssetId;
    }
}

/// <summary>
/// What a moderator's decision does to a profile (CM-08, RP.3.9). A policy, pure, so the moderators' Business and the
/// profile's own agree about it without either calling the other — as <c>ReviewModeration</c> and
/// <c>MadeItModeration</c> are.
/// </summary>
internal static class ProfileModeration
{
    /// <summary>Whether a queued item is one of Community's own profiles.</summary>
    public static bool IsOwnProfile(string kind, string subjectService) =>
        string.Equals(kind, ModerationKinds.Profile, StringComparison.Ordinal)
        && string.Equals(subjectService, ModerationSubjectServices.Community, StringComparison.Ordinal);

    /// <summary>
    /// What <paramref name="decision"/> does to the queued item, or null when the item is not one of Community's own
    /// profiles.
    /// </summary>
    public static ProfileDecision? DecisionFor(
        string kind, string subjectService, Guid subjectId, int subjectVersion, string decision, string? reason)
    {
        if (!IsOwnProfile(kind, subjectService))
        {
            return null;
        }

        var state = decision switch
        {
            ModerationDecisions.Approved => ProfileContentStates.Published,
            ModerationDecisions.Rejected => ProfileContentStates.Rejected,
            ModerationDecisions.ChangesRequested => ProfileContentStates.ChangesRequested,
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "That is not a decision."),
        };

        return new ProfileDecision(
            subjectId,
            subjectVersion,
            state,
            Publish: decision == ModerationDecisions.Approved,
            reason,

            // Anything but an approval takes down the reading it was taken about, where that reading is the one the
            // public reads — which is what a report brings about, and the only way a published reading is ever judged
            // twice (CM-13, RP.3.10, PC-358). Changes asked of a reading that is *public* take it down while its
            // author fixes it: "nothing becomes public" cannot mean "and what is public stays there" (PC-362).
            Withdraw: decision != ModerationDecisions.Approved);
    }
}
