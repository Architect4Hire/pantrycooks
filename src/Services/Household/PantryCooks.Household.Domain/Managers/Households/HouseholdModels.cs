using System.ComponentModel.DataAnnotations;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Household.Domain.Managers.Households;

/// <summary>What a member may do. <see cref="Owner"/> is one person at a time (PC-411).</summary>
public static class HouseholdRoles
{
    /// <summary>Invites people, removes them, renames the household and hands it over.</summary>
    public const string Owner = "owner";

    /// <summary>Shares everything the household has.</summary>
    public const string Member = "member";
}

public static class HouseholdKinds
{
    /// <summary>The one every account has. Its account's alone: nobody is invited, and nobody leaves (PC-407).</summary>
    public const string Personal = "personal";

    /// <summary>One somebody made to share.</summary>
    public const string Shared = "shared";
}

/// <summary>What <see cref="HouseholdActivity"/> records.</summary>
public static class HouseholdActivityKinds
{
    public const string Created = "created";
    public const string Joined = "joined";
    public const string Left = "left";
    public const string Removed = "removed";

    /// <summary>The owner made this person the owner.</summary>
    public const string HandedOver = "handed-over";

    /// <summary>The owner's account was deleted, and this person had been in the household longest.</summary>
    public const string Inherited = "inherited";
}

/// <summary>The bounds that are part of the columns; the ones a deployment decides are <see cref="HouseholdOptions"/>.</summary>
public static class HouseholdLimits
{
    public const int SlugLength = 12;
    public const int Name = 60;
    public const int MemberName = 50;
    public const int Email = 254;

    /// <summary>How long an invitation is good for (PC-409). Not configuration: the owner's page says "a week".</summary>
    public const int InvitationDays = 7;
}

/// <summary>How big a household gets and how freely people are invited (section <c>Households</c>).</summary>
public sealed class HouseholdOptions
{
    public const string SectionName = "Households";

    [Range(2, 100)]
    public int MaxMembers { get; set; } = 12;

    /// <summary>How many households one account may be in, its personal one included.</summary>
    [Range(1, 100)]
    public int MaxHouseholdsPerAccount { get; set; } = 10;

    /// <summary>How many invitations one account makes in a rolling day, over all its households.</summary>
    [Range(1, 1000)]
    public int MaxInvitationsADay { get; set; } = 20;
}

/// <summary>A new shared household, and what its maker is called in it.</summary>
public sealed record CreateHouseholdViewModel(string? Name, string? YourName);

/// <summary>A household's new name, from the version it was read at.</summary>
public sealed record RenameHouseholdViewModel(int Version, string? Name);

/// <summary>What the caller is called in this household from now on.</summary>
public sealed record RenameYourselfViewModel(string? Name);

/// <summary>An invitation for one person: emailed when <c>email</c> is given, otherwise a link to pass on.</summary>
public sealed record CreateInvitationViewModel(string? Email);

/// <summary>An invitation's token, in the body because a URL is written to logs.</summary>
public sealed record InvitationTokenViewModel(string? Token);

/// <summary>Joining a household, and what the caller is called in it.</summary>
public sealed record AcceptInvitationViewModel(string? Token, string? YourName);

/// <param name="Slug">The household's address.</param>
/// <param name="Name">What its people call it.</param>
/// <param name="Kind"><c>personal</c> or <c>shared</c>.</param>
/// <param name="Role">What the caller is in it: <c>owner</c> or <c>member</c>.</param>
/// <param name="MemberCount">How many people are in it, the caller included.</param>
public sealed record HouseholdSummaryServiceModel(string Slug, string Name, string Kind, string Role, int MemberCount);

/// <param name="Households">The caller's personal household first, then the shared ones by name.</param>
/// <param name="MayAddMore">Whether the caller may make or join another.</param>
public sealed record HouseholdsServiceModel(IReadOnlyList<HouseholdSummaryServiceModel> Households, bool MayAddMore);

/// <summary>A person in the household, as the others know them: never an account id, never an email address.</summary>
/// <param name="Id">Names this member in a request to this household.</param>
/// <param name="Name">What they chose to be called here. Null only in a personal household.</param>
/// <param name="Role"><c>owner</c> or <c>member</c>.</param>
/// <param name="IsYou">Whether this is the caller.</param>
/// <param name="JoinedAt">When they joined.</param>
public sealed record HouseholdMemberServiceModel(Guid Id, string? Name, string Role, bool IsYou, DateTimeOffset JoinedAt);

/// <summary>An invitation nobody has used yet. Only the owner is told of any.</summary>
/// <param name="Id">Names it, to cancel it.</param>
/// <param name="Email">Where it was emailed, or null for a link.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ExpiresAt">When it stops working.</param>
public sealed record HouseholdInvitationServiceModel(Guid Id, string? Email, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <param name="Slug">The household's address.</param>
/// <param name="Name">What its people call it.</param>
/// <param name="Kind"><c>personal</c> or <c>shared</c>.</param>
/// <param name="Role">What the caller is in it.</param>
/// <param name="Version">The name's version, which a rename sends back.</param>
/// <param name="MaxMembers">How many people it can hold.</param>
/// <param name="Members">The owner first, then in the order they joined.</param>
/// <param name="Invitations">What is waiting, newest first. Empty for a member who is not the owner.</param>
public sealed record HouseholdServiceModel(
    string Slug,
    string Name,
    string Kind,
    string Role,
    int Version,
    int MaxMembers,
    IReadOnlyList<HouseholdMemberServiceModel> Members,
    IReadOnlyList<HouseholdInvitationServiceModel> Invitations);

/// <summary>An invitation just made.</summary>
/// <param name="Invitation">The invitation as the household's page lists it.</param>
/// <param name="Emailed">Whether the email was handed to the mail server.</param>
/// <param name="Link">
/// The link to pass on. This is the only time it is said, because only its hash is kept. Null when it was emailed.
/// </param>
public sealed record InvitationMadeServiceModel(HouseholdInvitationServiceModel Invitation, bool Emailed, string? Link);

/// <summary>What an invitation is to, said to whoever holds it before they decide.</summary>
/// <param name="HouseholdName">The household's name.</param>
/// <param name="InvitedBy">What the owner is called there.</param>
/// <param name="ExpiresAt">When the invitation stops working.</param>
/// <param name="JoinedSlug">The household's address when the caller is already in it; null otherwise.</param>
public sealed record InvitationPreviewServiceModel(
    string HouseholdName, string? InvitedBy, DateTimeOffset ExpiresAt, string? JoinedSlug);

public static class HouseholdErrorCodes
{
    /// <summary>No such household, or none of the caller's: one answer for both.</summary>
    public const string NotFound = "household.not_found";

    public const string Invalid = "household.invalid";

    /// <summary>The caller is in the household and is not its owner.</summary>
    public const string OwnerOnly = "household.owner_only.forbidden";

    /// <summary>A personal household has one person in it, always.</summary>
    public const string PersonalOnly = "household.personal.unprocessable";

    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "household.stale.conflict";

    /// <summary>The owner cannot leave, or be removed, while other people are in the household.</summary>
    public const string OwnerMustHandOver = "household.owner_must_hand_over.conflict";

    public const string MemberNotFound = "household.member.not_found";

    public const string Full = "household.full.unprocessable";

    public const string TooMany = "household.too_many.unprocessable";

    /// <summary>
    /// Never made, already used, cancelled or expired. One answer for all four: whoever holds a dead link is told how to
    /// get a live one, and nothing about the household.
    /// </summary>
    public const string InvitationNotFound = "household.invitation.not_found";

    public const string InvitationsExhausted = "household.invitations.exhausted";
}
