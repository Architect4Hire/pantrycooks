using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Commerce.Domain.Gateways.Catalog;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Data;

/// <summary>Keeping and reading the projection of Catalog's equipment and ingredients.</summary>
internal interface ICatalogSubjectDataLayer
{
    /// <summary>
    /// Applies each update that is newer than what is held, in one save. A race with another writer of the same row
    /// throws, and the caller — a delivery or the backfill — tries again from what is held then.
    /// </summary>
    /// <returns>How many changed something.</returns>
    Task<int> ApplyAsync(IReadOnlyCollection<SubjectUpdate> updates, CancellationToken cancellationToken);

    /// <summary>Every equipment term, read from Catalog.</summary>
    Task<IReadOnlyList<SubjectUpdate>> ReadCatalogEquipmentAsync(CancellationToken cancellationToken);

    /// <summary>One page of the ingredients, read from Catalog.</summary>
    Task<(IReadOnlyList<SubjectUpdate> Subjects, string? Next)> ReadCatalogIngredientsAsync(
        string? after, CancellationToken cancellationToken);

    Task<List<CatalogSubject>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<List<CatalogSubject>> FindByKeyAsync(string kind, IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    Task<List<CatalogSubject>> NamedAsync(string kind, string state, string? words, int take, CancellationToken cancellationToken);
}

internal sealed class CatalogSubjectDataLayer(
    CommerceDbContext context, ICatalogSubjectRepository subjects, ICatalogSubjectGateway catalog) : ICatalogSubjectDataLayer
{
    public async Task<int> ApplyAsync(IReadOnlyCollection<SubjectUpdate> updates, CancellationToken cancellationToken)
    {
        var held = (await subjects.TrackAsync([.. updates.Select(update => update.Id)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(subject => subject.Id);
        var changed = 0;

        foreach (var update in updates)
        {
            held.TryGetValue(update.Id, out var subject);
            if (!ProjectionGuard.IsNewer(subject?.Version, update.Version))
            {
                continue;
            }

            if (subject is null)
            {
                subject = new CatalogSubject
                {
                    Id = update.Id,
                    Kind = update.Kind,
                    Key = update.Key,
                    Name = update.Name,
                    State = update.State,
                };
                subjects.Add(subject);
                held.Add(subject.Id, subject);
            }

            (subject.Kind, subject.Key, subject.Name, subject.State, subject.MergedIntoId, subject.Version) =
                (update.Kind, update.Key, update.Name, update.State, update.MergedIntoId, update.Version);
            changed++;
        }

        if (changed > 0)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }

    public Task<IReadOnlyList<SubjectUpdate>> ReadCatalogEquipmentAsync(CancellationToken cancellationToken) =>
        catalog.ListEquipmentAsync(cancellationToken);

    public Task<(IReadOnlyList<SubjectUpdate> Subjects, string? Next)> ReadCatalogIngredientsAsync(
        string? after, CancellationToken cancellationToken) => catalog.ListIngredientsAsync(after, cancellationToken);

    public Task<List<CatalogSubject>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        subjects.FindAsync(ids, cancellationToken);

    public Task<List<CatalogSubject>> FindByKeyAsync(
        string kind, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        subjects.FindByKeyAsync(kind, keys, cancellationToken);

    public Task<List<CatalogSubject>> NamedAsync(
        string kind, string state, string? words, int take, CancellationToken cancellationToken) =>
        subjects.NamedAsync(kind, state, words, take, cancellationToken);
}
