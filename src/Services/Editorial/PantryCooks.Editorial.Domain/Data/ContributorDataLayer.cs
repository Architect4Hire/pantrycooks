using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>A write to a contributor's page, and the contributor as they stand afterwards.</summary>
internal sealed record ContributorWrite(EditorialWriteOutcome Outcome, ContributorRow? Contributor)
{
    public static ContributorWrite Refused(EditorialWriteOutcome outcome) => new(outcome, null);
}

/// <summary>
/// The contributors' complete persistence operations and the transactions they belong in (ED-09, RP.4.3).
/// </summary>
/// <remarks>
/// A contributor's page is an editorial item, so a write here writes two rows — the piece and the body hanging off
/// it — and its audit row, all in one transaction. There is no state in which one exists without the other, which is
/// what makes "a profile with no origin" impossible rather than merely unlikely.
/// </remarks>
internal interface IContributorDataLayer
{
    /// <summary>One contributor, whatever state their page is in.</summary>
    Task<ContributorRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>The contributor whose published page is read at that address, or null.</summary>
    Task<ContributorRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken);

    /// <summary>One page of the desk's contributors, newest change first, and whether there is another.</summary>
    Task<(IReadOnlyList<ContributorRow> Contributors, bool More)> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Creates a contributor's page as a draft, with its body and its audit row, in one transaction.</summary>
    Task<ContributorWrite> CreateAsync(
        string name, string slug, string? bio, string origin, string? externalUrl, Guid? accountId,
        Guid writerAccountId, AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a contributor's page from the version the caller read, with its audit row. Writes nothing unless the
    /// answer is <see cref="EditorialWriteOutcome.Written"/>.
    /// </summary>
    Task<ContributorWrite> SaveAsync(
        Guid itemId, int version, string name, string? slug, string? bio, string origin, string? externalUrl,
        Guid? accountId, AdminAuditEntryDraft audit, CancellationToken cancellationToken);
}

internal sealed class ContributorDataLayer(
    EditorialDbContext context,
    IEditorialItemRepository items,
    IContributorRepository contributors,
    IAdminAuditLog audit,
    IClock clock) : EditorialWrites(context, audit), IContributorDataLayer
{
    public Task<ContributorRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken) =>
        contributors.ReadAsync(itemId, cancellationToken);

    public Task<ContributorRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken) =>
        contributors.ReadPublishedAsync(slug, cancellationToken);

    public async Task<(IReadOnlyList<ContributorRow> Contributors, bool More)> PageAsync(
        string? state, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var page = await contributors.PageAsync(state, after, take + 1, cancellationToken).ConfigureAwait(false);
        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<ContributorWrite> CreateAsync(
        string name, string slug, string? bio, string origin, string? externalUrl, Guid? accountId,
        Guid writerAccountId, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var write = ContributorWrite.Refused(EditorialWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            if (await items
                .SlugTakenAsync(EditorialKinds.Contributor, slug, exceptId: null, ct)
                .ConfigureAwait(false))
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            var now = clock.UtcNow;
            var item = new EditorialItem
            {
                Id = Guid.CreateVersion7(now),
                Kind = EditorialKinds.Contributor,
                State = EditorialStates.Draft,
                Title = name,
                Slug = slug,
                Summary = bio,
                WriterAccountId = writerAccountId,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 1,
            };

            var body = new EditorialContributor
            {
                ItemId = item.Id,
                AccountId = accountId,
                Origin = origin,
                ExternalUrl = externalUrl,
                CreatedAt = now,
                UpdatedAt = now,
            };

            // Recorded immediately before the write and inside its transaction (RP.3.1, AD-09). The Business decided
            // the action and this layer decides the id, so the subject it keyed by the slug is rewritten with the
            // page's own id — without it, the one row that says a profile was created is the row an administrator
            // could not find by asking for that page's history.
            Audit.Record(recorded with { Subject = AdminAuditSubject.Of(item.Id, slug) });

            items.Add(item);
            contributors.Add(body);

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException)
            {
                // Two members of the desk chose one address at the same instant, and the unique index over
                // (kind, slug) refused the second. The same refusal the check above would have given.
                write = ContributorWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            write = new ContributorWrite(EditorialWriteOutcome.Written, new ContributorRow(item, body));
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<ContributorWrite> SaveAsync(
        Guid itemId, int version, string name, string? slug, string? bio, string origin, string? externalUrl,
        Guid? accountId, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var write = ContributorWrite.Refused(EditorialWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            Audit.Record(recorded);

            var item = await items.FindAsync(itemId, ct).ConfigureAwait(false);
            var body = await contributors.FindBodyAsync(itemId, ct).ConfigureAwait(false);

            if (item is null || body is null || !string.Equals(
                item.Kind, EditorialKinds.Contributor, StringComparison.Ordinal))
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.NotFound);
                return false;
            }

            if (item.Version != version)
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }

            // Only a draft's fields may change, as on every other piece: a profile further on is changed by an
            // editor sending it back. Checked again under the transaction, because the Business read it before this
            // call; what settles a race is the version's own token on the UPDATE below.
            if (!string.Equals(item.State, EditorialStates.Draft, StringComparison.Ordinal))
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.WrongState);
                return false;
            }

            var wanted = slug ?? item.Slug;

            if (!string.Equals(wanted, item.Slug, StringComparison.Ordinal)
                && await items
                    .SlugTakenAsync(EditorialKinds.Contributor, wanted, item.Id, ct)
                    .ConfigureAwait(false))
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            var now = clock.UtcNow;

            item.Title = name;
            item.Slug = wanted;
            item.Summary = bio;
            item.UpdatedAt = now;
            item.Version++;

            body.AccountId = accountId;
            body.Origin = origin;
            body.ExternalUrl = externalUrl;
            body.UpdatedAt = now;

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }
            catch (DbUpdateException)
            {
                write = ContributorWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            write = new ContributorWrite(EditorialWriteOutcome.Written, new ContributorRow(item, body));
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }
}
