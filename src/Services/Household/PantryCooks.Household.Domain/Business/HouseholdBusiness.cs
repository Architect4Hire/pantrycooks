using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// Households and who belongs to them (AC-02, RP.5.1): what a household may be called, who may change it, and what
/// happens when somebody goes. Everything about one household works in the one the request entered.
/// </summary>
internal interface IHouseholdBusiness
{
    /// <summary>
    /// Resolves <paramref name="slug"/> to a household the account is in and makes it the request's. An address nobody
    /// has and a household the account is not in answer alike (<c>.claude/rules/tenancy.md</c>, "Resolution").
    /// </summary>
    Task<OperationResult<HouseholdScope>> EnterAsync(string? slug, Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdsServiceModel>> ListAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> CreateAsync(
        Guid accountId, CreateHouseholdViewModel input, CancellationToken cancellationToken);

    /// <summary>Gives the account its personal household unless it has one. False when the account has been erased.</summary>
    Task<bool> EnsurePersonalAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> ReadAsync(CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> RenameAsync(RenameHouseholdViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> RenameYourselfAsync(RenameYourselfViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> RemoveMemberAsync(Guid memberId, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> HandOverAsync(Guid memberId, CancellationToken cancellationToken);

    Task<OperationResult> LeaveAsync(CancellationToken cancellationToken);
}

internal sealed class HouseholdBusiness(
    IHouseholdDataLayer households,
    IInvitationDataLayer invitations,
    HouseholdContext household,
    IOptions<HouseholdOptions> options,
    IClock clock,
    ILogger<HouseholdBusiness> logger) : IHouseholdBusiness
{
    /// <summary>What a personal household is called until its account calls it something else.</summary>
    internal const string PersonalName = "My kitchen";

    public async Task<OperationResult<HouseholdScope>> EnterAsync(
        string? slug, Guid accountId, CancellationToken cancellationToken)
    {
        // Not the shape of an address: no need to ask the database whether it is one.
        if (slug is not { Length: HouseholdLimits.SlugLength }
            || await households.FindScopeAsync(slug, accountId, cancellationToken).ConfigureAwait(false) is not { } scope)
        {
            return HouseholdProblems.NotFound();
        }

        household.Enter(scope);
        return scope;
    }

    public async Task<OperationResult<HouseholdsServiceModel>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var mine = await households.ListOwnAsync(accountId, cancellationToken).ConfigureAwait(false);

        // An account from before this service existed, or one whose AccountRegistered is still on its way.
        if (!mine.Any(summary => summary.Kind == HouseholdKinds.Personal))
        {
            if (!await EnsurePersonalAsync(accountId, cancellationToken).ConfigureAwait(false))
            {
                return HouseholdProblems.NotFound();
            }

            mine = await households.ListOwnAsync(accountId, cancellationToken).ConfigureAwait(false);
        }

        return new HouseholdsServiceModel(mine, mine.Count < options.Value.MaxHouseholdsPerAccount);
    }

    public async Task<OperationResult<HouseholdServiceModel>> CreateAsync(
        Guid accountId, CreateHouseholdViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var name = input.Name?.Trim() ?? string.Empty;
        var yourName = input.YourName?.Trim() ?? string.Empty;
        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        HouseholdProblems.AddTo(problems, "name", HouseholdNameProblem(name));
        HouseholdProblems.AddTo(problems, "yourName", HouseholdProblems.MemberNameProblem(yourName));
        if (problems.Count > 0)
        {
            return HouseholdProblems.Invalid(problems);
        }

        var mine = await households.ListOwnAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (mine.Count >= options.Value.MaxHouseholdsPerAccount)
        {
            return HouseholdProblems.TooMany(options.Value.MaxHouseholdsPerAccount);
        }

        var (made, owner) = NewHousehold(accountId, name, HouseholdKinds.Shared, yourName);
        if (!await households.CreateAsync(made, owner, cancellationToken).ConfigureAwait(false))
        {
            return HouseholdProblems.NotFound();
        }

        logger.LogInformation("Created household {HouseholdId}.", made.Id);
        household.Enter(new HouseholdScope(made.Id, made.Slug, made.Kind, accountId, owner.Id, owner.Role));
        return await ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> EnsurePersonalAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var (made, owner) = NewHousehold(accountId, PersonalName, HouseholdKinds.Personal, null);
        return households.EnsurePersonalAsync(made, owner, cancellationToken);
    }

    public async Task<OperationResult<HouseholdServiceModel>> ReadAsync(CancellationToken cancellationToken)
    {
        var scope = household.Require();
        if (await households.ReadAsync(scope.HouseholdId, cancellationToken).ConfigureAwait(false) is not var (read, members)
            || members.SingleOrDefault(member => member.AccountId == scope.AccountId) is not { } you)
        {
            // Closed, or the caller was taken out of it, since the request entered.
            return HouseholdProblems.NotFound();
        }

        // Who has been asked is the owner's to know: a member would otherwise read an address nobody gave them.
        var waiting = you.Role == HouseholdRoles.Owner
            ? await invitations.WaitingAsync(scope.HouseholdId, clock.UtcNow, cancellationToken).ConfigureAwait(false)
            : [];

        return new HouseholdServiceModel(
            read.Slug,
            read.Name,
            read.Kind,
            you.Role,
            read.Version,
            read.Kind == HouseholdKinds.Personal ? 1 : options.Value.MaxMembers,
            [.. members.Select(member => new HouseholdMemberServiceModel(
                member.Id, member.DisplayName, member.Role, member.Id == you.Id, member.JoinedAt))],
            [.. waiting.Select(InvitationBusiness.ToServiceModel)]);
    }

    public async Task<OperationResult<HouseholdServiceModel>> RenameAsync(
        RenameHouseholdViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var scope = household.Require();
        if (scope.Role != HouseholdRoles.Owner)
        {
            return HouseholdProblems.OwnerOnly("rename this household");
        }

        var name = input.Name?.Trim() ?? string.Empty;
        if (HouseholdNameProblem(name) is { } problem)
        {
            return HouseholdProblems.Invalid("name", problem);
        }

        return await households.RenameAsync(scope, input.Version, name, cancellationToken).ConfigureAwait(false)
            ? await ReadAsync(cancellationToken).ConfigureAwait(false)
            : OperationError.Of(
                HouseholdErrorCodes.Stale,
                "This household was renamed since you opened it. Read it again; what you typed is still here.");
    }

    public async Task<OperationResult<HouseholdServiceModel>> RenameYourselfAsync(
        RenameYourselfViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var name = input.Name?.Trim() ?? string.Empty;
        if (HouseholdProblems.MemberNameProblem(name) is { } problem)
        {
            return HouseholdProblems.Invalid("name", problem);
        }

        return await households.RenameMemberAsync(household.Require(), name, cancellationToken).ConfigureAwait(false)
            ? await ReadAsync(cancellationToken).ConfigureAwait(false)
            : HouseholdProblems.NotFound();
    }

    public async Task<OperationResult<HouseholdServiceModel>> RemoveMemberAsync(
        Guid memberId, CancellationToken cancellationToken)
    {
        var scope = household.Require();
        if (scope.Role != HouseholdRoles.Owner)
        {
            return HouseholdProblems.OwnerOnly("remove somebody");
        }

        if (memberId == scope.MemberId)
        {
            return HouseholdProblems.MustHandOver();
        }

        if (!await households.RemoveMemberAsync(scope, memberId, cancellationToken).ConfigureAwait(false))
        {
            return HouseholdProblems.MemberNotFound();
        }

        logger.LogInformation("Removed a member from household {HouseholdId}.", scope.HouseholdId);
        return await ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<HouseholdServiceModel>> HandOverAsync(
        Guid memberId, CancellationToken cancellationToken)
    {
        var scope = household.Require();
        if (scope.Role != HouseholdRoles.Owner)
        {
            return HouseholdProblems.OwnerOnly("choose a new owner");
        }

        // Handing it to yourself would change nothing and cancel everybody you had invited.
        if (memberId == scope.MemberId || !await households.HandOverAsync(scope, memberId, cancellationToken).ConfigureAwait(false))
        {
            return HouseholdProblems.MemberNotFound();
        }

        logger.LogInformation("Household {HouseholdId} has a new owner.", scope.HouseholdId);
        return await ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult> LeaveAsync(CancellationToken cancellationToken)
    {
        var scope = household.Require();
        if (scope.Kind == HouseholdKinds.Personal)
        {
            return OperationError.Of(HouseholdErrorCodes.PersonalOnly, "Your personal household is always yours. There is nothing to leave.");
        }

        var outcome = await households.LeaveAsync(scope, cancellationToken).ConfigureAwait(false);
        if (outcome is LeaveOutcome.MustHandOver)
        {
            return HouseholdProblems.MustHandOver();
        }

        logger.LogInformation("Somebody left household {HouseholdId}: {Outcome}.", scope.HouseholdId, outcome);
        return OperationResult.Success;
    }

    private (HouseholdRoot Household, HouseholdMember Owner) NewHousehold(Guid accountId, string name, string kind, string? ownerName)
    {
        var now = clock.UtcNow;
        var made = new HouseholdRoot
        {
            Id = Guid.CreateVersion7(now),
            Slug = HouseholdSecrets.NewSlug(),
            Name = name,
            Kind = kind,
            PersonalAccountId = kind == HouseholdKinds.Personal ? accountId : null,
            MemberCount = 1,
            CreatedAt = now,
        };

        return (made, new HouseholdMember
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = made.Id,
            AccountId = accountId,
            Role = HouseholdRoles.Owner,
            DisplayName = ownerName,
            JoinedAt = now,
        });
    }

    private static string? HouseholdNameProblem(string name) =>
        HouseholdNames.Problem(name, HouseholdLimits.Name, "Give the household a name.");
}

/// <summary>Household's part of an account's deletion (PC-53).</summary>
internal interface IHouseholdErasureBusiness
{
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class HouseholdErasureBusiness(IHouseholdErasureDataLayer erasure) : IHouseholdErasureBusiness
{
    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        erasure.EraseAccountAsync(accountId, cancellationToken);
}

/// <summary>The refusals both Businesses give, in one set of words.</summary>
internal static class HouseholdProblems
{
    public static OperationError NotFound() =>
        OperationError.Of(HouseholdErrorCodes.NotFound, "There is no such household, or you are not in it.");

    public static OperationError MemberNotFound() =>
        OperationError.Of(HouseholdErrorCodes.MemberNotFound, "That person is not in this household any more.");

    public static OperationError OwnerOnly(string what) =>
        OperationError.Of(HouseholdErrorCodes.OwnerOnly, $"Only the household's owner can {what}.");

    public static OperationError MustHandOver() => OperationError.Of(
        HouseholdErrorCodes.OwnerMustHandOver,
        "You own this household and other people are in it. Make one of them the owner first, then leave.");

    public static OperationError TooMany(int most) => OperationError.Of(
        HouseholdErrorCodes.TooMany, $"You are in the most households an account can be in ({most}). Leave one first.");

    public static string? MemberNameProblem(string name) =>
        HouseholdNames.Problem(name, HouseholdLimits.MemberName, "Enter the name the others will see.");

    public static void AddTo(Dictionary<string, string[]> problems, string field, string? problem)
    {
        if (problem is not null)
        {
            problems[field] = [problem];
        }
    }

    public static OperationError Invalid(string field, string problem) =>
        Invalid(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [problem] });

    public static OperationError Invalid(IReadOnlyDictionary<string, string[]> problems) =>
        new(HouseholdErrorCodes.Invalid, "Check the highlighted fields.", problems);
}
