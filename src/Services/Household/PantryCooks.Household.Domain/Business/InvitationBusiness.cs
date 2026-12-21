using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Gateways.Mail;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// Invitations into a shared household (PC-409): made by its owner, by email or as a link, each good for one person,
/// once, for a week.
/// </summary>
internal interface IInvitationBusiness
{
    Task<OperationResult<InvitationMadeServiceModel>> CreateAsync(CreateInvitationViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> CancelAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>What the token opens, for a signed-in account to decide about. Changes nothing.</summary>
    Task<OperationResult<InvitationPreviewServiceModel>> PreviewAsync(
        Guid accountId, InvitationTokenViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the account in the household and makes it the request's. An account already in it succeeds and leaves the
    /// invitation for somebody else, so a link opened twice is not a refusal.
    /// </summary>
    Task<OperationResult> AcceptAsync(Guid accountId, AcceptInvitationViewModel input, CancellationToken cancellationToken);

    /// <summary>Deletes what is past its use, a batch at a time. How many rows went.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}

internal sealed class InvitationBusiness(
    IInvitationDataLayer invitations,
    IHouseholdDataLayer households,
    IInvitationMailGateway mail,
    HouseholdContext household,
    IOptions<HouseholdOptions> options,
    IClock clock,
    ILogger<InvitationBusiness> logger) : IInvitationBusiness
{
    internal const int SweepBatch = 500;

    /// <summary>What the daily allowance is counted over.</summary>
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    public async Task<OperationResult<InvitationMadeServiceModel>> CreateAsync(
        CreateInvitationViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var scope = household.Require();
        if (scope.Role != HouseholdRoles.Owner)
        {
            return HouseholdProblems.OwnerOnly("invite people");
        }

        if (scope.Kind == HouseholdKinds.Personal)
        {
            return OperationError.Of(
                HouseholdErrorCodes.PersonalOnly, "Your personal household is yours alone. Create a household to share one.");
        }

        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null && HouseholdNames.EmailProblem(email) is { } problem)
        {
            return HouseholdProblems.Invalid("email", problem);
        }

        if (await households.ReadAsync(scope.HouseholdId, cancellationToken).ConfigureAwait(false) is not var (read, members))
        {
            return HouseholdProblems.NotFound();
        }

        if (members.Count >= options.Value.MaxMembers)
        {
            return Full();
        }

        var now = clock.UtcNow;
        var tally = await invitations.TallyAsync(scope.AccountId, now - Day, cancellationToken).ConfigureAwait(false);
        if (tally.Made >= options.Value.MaxInvitationsADay)
        {
            return Exhausted(tally);
        }

        var token = HouseholdSecrets.NewToken();
        var invitation = new HouseholdInvitation
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = scope.HouseholdId,
            TokenHash = HouseholdSecrets.Hash(token),
            InvitedEmail = email,
            InvitedByAccountId = scope.AccountId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(HouseholdLimits.InvitationDays),
        };

        switch (await invitations.AddAsync(
            scope, invitation, now - Day, options.Value.MaxInvitationsADay, cancellationToken).ConfigureAwait(false))
        {
            case AddOutcome.NotOwner:
                return HouseholdProblems.OwnerOnly("invite people");

            case AddOutcome.Exhausted:
                return Exhausted(await invitations.TallyAsync(scope.AccountId, now - Day, cancellationToken).ConfigureAwait(false));
        }

        // After the commit, so nobody is emailed a link that does not work. A mail server that is down costs the email
        // and not the invitation: the owner is given the link to pass on instead.
        var link = mail.LinkFor(token);
        var emailed = email is not null && await mail.SendAsync(
            new InvitationEmail(
                email, members.Single(member => member.Id == scope.MemberId).DisplayName, read.Name, link, invitation.ExpiresAt),
            cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Invitation {InvitationId} into household {HouseholdId} made; emailed: {Emailed}.",
            invitation.Id, scope.HouseholdId, emailed);
        return new InvitationMadeServiceModel(ToServiceModel(invitation), emailed, emailed ? null : link);
    }

    public async Task<OperationResult> CancelAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        if (household.Require().Role != HouseholdRoles.Owner)
        {
            return HouseholdProblems.OwnerOnly("cancel an invitation");
        }

        return await invitations.CancelAsync(invitationId, clock.UtcNow, cancellationToken).ConfigureAwait(false)
            ? OperationResult.Success
            : OperationError.Of(
                HouseholdErrorCodes.InvitationNotFound, "That invitation is no longer waiting: it was used, cancelled or has expired.");
    }

    public async Task<OperationResult<InvitationPreviewServiceModel>> PreviewAsync(
        Guid accountId, InvitationTokenViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await FindAsync(input.Token, cancellationToken).ConfigureAwait(false) is not { } held)
        {
            return Gone();
        }

        var joined = await households.FindScopeAsync(held.Slug, accountId, cancellationToken).ConfigureAwait(false);
        return new InvitationPreviewServiceModel(held.HouseholdName, held.OwnerName, held.ExpiresAt, joined?.Slug);
    }

    public async Task<OperationResult> AcceptAsync(
        Guid accountId, AcceptInvitationViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await FindAsync(input.Token, cancellationToken).ConfigureAwait(false) is not { } held)
        {
            return Gone();
        }

        if (await households.FindScopeAsync(held.Slug, accountId, cancellationToken).ConfigureAwait(false) is { } already)
        {
            household.Enter(already);
            return OperationResult.Success;
        }

        var name = input.YourName?.Trim() ?? string.Empty;
        if (HouseholdProblems.MemberNameProblem(name) is { } problem)
        {
            return HouseholdProblems.Invalid("yourName", problem);
        }

        var mine = await households.ListOwnAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (mine.Count >= options.Value.MaxHouseholdsPerAccount)
        {
            return HouseholdProblems.TooMany(options.Value.MaxHouseholdsPerAccount);
        }

        var now = clock.UtcNow;
        var member = new HouseholdMember
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = held.HouseholdId,
            AccountId = accountId,
            Role = HouseholdRoles.Member,
            DisplayName = name,
            JoinedAt = now,
        };

        household.Enter(new HouseholdScope(
            held.HouseholdId, held.Slug, HouseholdKinds.Shared, accountId, member.Id, HouseholdRoles.Member));

        switch (await invitations.JoinAsync(held, member, options.Value.MaxMembers, cancellationToken).ConfigureAwait(false))
        {
            case JoinOutcome.Joined:
                logger.LogInformation("Invitation {InvitationId} was used to join household {HouseholdId}.", held.Id, held.HouseholdId);
                return OperationResult.Success;

            case JoinOutcome.Full:
                return Full();

            case JoinOutcome.AccountErased:
                return HouseholdProblems.NotFound();

            default:
                return Gone();
        }
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var swept = 0;
        int batch;
        do
        {
            batch = await invitations.SweepAsync(now, now - Day, SweepBatch, cancellationToken).ConfigureAwait(false);
            swept += batch;
        }
        while (batch >= SweepBatch);

        return swept;
    }

    internal static HouseholdInvitationServiceModel ToServiceModel(HouseholdInvitation invitation) =>
        new(invitation.Id, invitation.InvitedEmail, invitation.CreatedAt, invitation.ExpiresAt);

    private async Task<HeldInvitation?> FindAsync(string? token, CancellationToken cancellationToken) =>
        // Nothing this service made is longer; anything that is, is not worth hashing.
        token?.Trim() is { Length: > 0 and <= 100 } presented
            ? await invitations.FindHeldAsync(HouseholdSecrets.Hash(presented), clock.UtcNow, cancellationToken).ConfigureAwait(false)
            : null;

    private static OperationError Gone() => OperationError.Of(
        HouseholdErrorCodes.InvitationNotFound,
        "This invitation has been used, was cancelled or has expired. Ask for a new one.");

    private OperationError Full() => OperationError.Of(
        HouseholdErrorCodes.Full, $"This household is full: it holds {options.Value.MaxMembers} people.");

    private OperationError Exhausted(InvitationTally tally) => new(
        HouseholdErrorCodes.InvitationsExhausted,
        $"You have made {tally.Made} invitations in the last day, which is as many as one account can. Try again later.",
        new Dictionary<string, string[]>(),
        new Dictionary<string, object?> { [ProblemResults.RetryAtExtension] = tally.OldestMadeAt + Day });
}
