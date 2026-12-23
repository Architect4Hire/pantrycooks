using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Business;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Domain.Facade;

/// <summary>
/// The one way into a household (<c>.claude/rules/tenancy.md</c>, "Resolution"): every household route goes through it
/// before anything of the household is read, whichever feature the route belongs to.
/// </summary>
public interface IHouseholdAccessFacade
{
    /// <summary>
    /// Makes the household at <paramref name="slug"/> the request's, when the session's account is in it. Refused with
    /// <c>household.not_found</c> otherwise, whether or not there is such a household.
    /// </summary>
    Task<OperationResult> EnterAsync(string? slug, CancellationToken cancellationToken);

    /// <summary>
    /// The same, for work that has no HTTP request of its own to read the caller from: a real-time connection
    /// (<see cref="EnteredHousehold"/>, RP.5.7), a consumer or a job. <paramref name="accountId"/> is the account the
    /// connection's own validated token named, never a value anybody sent.
    /// </summary>
    Task<OperationResult<EnteredHousehold>> EnterAsAsync(string? slug, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// A household somebody has been let into, as little of it as a caller outside the domain needs: which household the
/// work acts in, and what that person is called there (PC-410). Not the scope, which stays inside.
/// </summary>
/// <param name="HouseholdId">What a live group is named from — the entered household, never a slug somebody sent.</param>
/// <param name="DisplayName">What this household calls the person; null in a personal household.</param>
public sealed record EnteredHousehold(Guid HouseholdId, string? DisplayName);

/// <summary>
/// Households and their members (AC-02, RP.5.1). The account is the session's and never an argument. Everything after
/// <see cref="CreateAsync"/> is about the household the request entered.
/// </summary>
public interface IHouseholdFacade
{
    /// <summary>The households the caller is in. Makes the personal one if the account has none yet.</summary>
    Task<OperationResult<HouseholdsServiceModel>> ListAsync(CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> CreateAsync(CreateHouseholdViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> GetAsync(CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> RenameAsync(RenameHouseholdViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> RenameYourselfAsync(RenameYourselfViewModel input, CancellationToken cancellationToken);

    /// <summary>The owner's alone.</summary>
    Task<OperationResult<HouseholdServiceModel>> RemoveMemberAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>The owner's alone: makes another member the owner.</summary>
    Task<OperationResult<HouseholdServiceModel>> HandOverAsync(Guid memberId, CancellationToken cancellationToken);

    Task<OperationResult> LeaveAsync(CancellationToken cancellationToken);
}

/// <summary>Invitations: the owner's side inside a household, and the invited person's before they are in it.</summary>
public interface IInvitationFacade
{
    Task<OperationResult<InvitationMadeServiceModel>> CreateAsync(CreateInvitationViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> CancelAsync(Guid invitationId, CancellationToken cancellationToken);

    Task<OperationResult<InvitationPreviewServiceModel>> PreviewAsync(InvitationTokenViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<HouseholdServiceModel>> AcceptAsync(AcceptInvitationViewModel input, CancellationToken cancellationToken);

    /// <summary>The sweep's: deletes invitations past their use, in every household.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}

/// <summary>What Household does when an account is made and when it is deleted. Called by consumers, with no caller.</summary>
public interface IHouseholdAccountFacade
{
    /// <summary>Gives a new account its personal household. False when the account is already gone.</summary>
    Task<bool> WelcomeAsync(string accountId, CancellationToken cancellationToken);

    /// <returns>How many households the account was in.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class HouseholdAccessFacade(IHouseholdBusiness households, ICurrentCaller caller) : IHouseholdAccessFacade
{
    public async Task<OperationResult> EnterAsync(string? slug, CancellationToken cancellationToken)
    {
        if (caller.SignedInAccount() is not { } account)
        {
            return HouseholdProblems.NotFound();
        }

        var entered = await households.EnterAsync(slug, account, cancellationToken).ConfigureAwait(false);
        return entered.Succeeded ? OperationResult.Success : entered.Error;
    }

    public async Task<OperationResult<EnteredHousehold>> EnterAsAsync(
        string? slug, Guid accountId, CancellationToken cancellationToken)
    {
        var entered = await households.EnterAsync(slug, accountId, cancellationToken).ConfigureAwait(false);
        return entered.Succeeded
            ? new EnteredHousehold(entered.Value.HouseholdId, entered.Value.DisplayName)
            : entered.Error;
    }
}

internal sealed class HouseholdFacade(IHouseholdBusiness households, ICurrentCaller caller) : IHouseholdFacade
{
    public async Task<OperationResult<HouseholdsServiceModel>> ListAsync(CancellationToken cancellationToken) =>
        caller.SignedInAccount() is { } account
            ? await households.ListAsync(account, cancellationToken).ConfigureAwait(false)
            : HouseholdProblems.NotFound();

    public async Task<OperationResult<HouseholdServiceModel>> CreateAsync(
        CreateHouseholdViewModel input, CancellationToken cancellationToken) =>
        caller.SignedInAccount() is { } account
            ? await households.CreateAsync(account, input, cancellationToken).ConfigureAwait(false)
            : HouseholdProblems.NotFound();

    public Task<OperationResult<HouseholdServiceModel>> GetAsync(CancellationToken cancellationToken) =>
        households.ReadAsync(cancellationToken);

    public Task<OperationResult<HouseholdServiceModel>> RenameAsync(
        RenameHouseholdViewModel input, CancellationToken cancellationToken) =>
        households.RenameAsync(input, cancellationToken);

    public Task<OperationResult<HouseholdServiceModel>> RenameYourselfAsync(
        RenameYourselfViewModel input, CancellationToken cancellationToken) =>
        households.RenameYourselfAsync(input, cancellationToken);

    public Task<OperationResult<HouseholdServiceModel>> RemoveMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        households.RemoveMemberAsync(memberId, cancellationToken);

    public Task<OperationResult<HouseholdServiceModel>> HandOverAsync(Guid memberId, CancellationToken cancellationToken) =>
        households.HandOverAsync(memberId, cancellationToken);

    public Task<OperationResult> LeaveAsync(CancellationToken cancellationToken) => households.LeaveAsync(cancellationToken);
}

internal sealed class InvitationFacade(
    IInvitationBusiness invitations, IHouseholdBusiness households, ICurrentCaller caller) : IInvitationFacade
{
    public Task<OperationResult<InvitationMadeServiceModel>> CreateAsync(
        CreateInvitationViewModel input, CancellationToken cancellationToken) =>
        invitations.CreateAsync(input, cancellationToken);

    public Task<OperationResult> CancelAsync(Guid invitationId, CancellationToken cancellationToken) =>
        invitations.CancelAsync(invitationId, cancellationToken);

    public async Task<OperationResult<InvitationPreviewServiceModel>> PreviewAsync(
        InvitationTokenViewModel input, CancellationToken cancellationToken) =>
        caller.SignedInAccount() is { } account
            ? await invitations.PreviewAsync(account, input, cancellationToken).ConfigureAwait(false)
            : HouseholdProblems.NotFound();

    public async Task<OperationResult<HouseholdServiceModel>> AcceptAsync(
        AcceptInvitationViewModel input, CancellationToken cancellationToken)
    {
        if (caller.SignedInAccount() is not { } account)
        {
            return HouseholdProblems.NotFound();
        }

        // Accepting enters the household, so what is read back is that one.
        var accepted = await invitations.AcceptAsync(account, input, cancellationToken).ConfigureAwait(false);
        return accepted.Succeeded
            ? await households.ReadAsync(cancellationToken).ConfigureAwait(false)
            : accepted.Error;
    }

    public Task<int> SweepAsync(CancellationToken cancellationToken) => invitations.SweepAsync(cancellationToken);
}

internal sealed class HouseholdAccountFacade(IHouseholdBusiness households, IHouseholdErasureBusiness erasure) : IHouseholdAccountFacade
{
    public Task<bool> WelcomeAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? households.EnsurePersonalAsync(account, cancellationToken)
            : Task.FromResult(false);

    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? erasure.EraseAccountAsync(account, cancellationToken)
            : Task.FromResult(0);
}

internal static class SignedInCaller
{
    /// <summary>The session's account. A service acting for somebody is not that person, so it has none here.</summary>
    public static Guid? SignedInAccount(this ICurrentCaller caller) =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var account) ? account : null;
}
