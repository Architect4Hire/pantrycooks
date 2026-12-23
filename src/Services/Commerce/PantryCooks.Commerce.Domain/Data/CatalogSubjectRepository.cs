using Microsoft.EntityFrameworkCore;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Data;

/// <summary>The projection's queries and writes, and nothing else.</summary>
internal interface ICatalogSubjectRepository
{
    /// <summary>The subjects with these ids, tracked, for a write.</summary>
    Task<List<CatalogSubject>> TrackAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The subjects with these ids, for a read.</summary>
    Task<List<CatalogSubject>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The subjects of a kind with these keys.</summary>
    Task<List<CatalogSubject>> FindByKeyAsync(string kind, IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>Everything merged into one of these, for a read.</summary>
    Task<List<CatalogSubject>> MergedIntoAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The subjects of a kind in a state whose name holds these words, in name order.</summary>
    Task<List<CatalogSubject>> NamedAsync(string kind, string state, string? words, int take, CancellationToken cancellationToken);

    void Add(CatalogSubject subject);
}

internal sealed class CatalogSubjectRepository(CommerceDbContext context) : ICatalogSubjectRepository
{
    public Task<List<CatalogSubject>> TrackAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.CatalogSubjects.Where(subject => ids.Contains(subject.Id)).ToListAsync(cancellationToken);

    public Task<List<CatalogSubject>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.CatalogSubjects.AsNoTracking().Where(subject => ids.Contains(subject.Id)).ToListAsync(cancellationToken);

    public Task<List<CatalogSubject>> FindByKeyAsync(
        string kind, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        context.CatalogSubjects.AsNoTracking()
            .Where(subject => subject.Kind == kind && keys.Contains(subject.Key))
            .ToListAsync(cancellationToken);

    public Task<List<CatalogSubject>> MergedIntoAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        context.CatalogSubjects.AsNoTracking()
            .Where(subject => subject.MergedIntoId != null && ids.Contains(subject.MergedIntoId.Value))
            .ToListAsync(cancellationToken);

    public Task<List<CatalogSubject>> NamedAsync(
        string kind, string state, string? words, int take, CancellationToken cancellationToken)
    {
        var rows = context.CatalogSubjects.AsNoTracking().Where(subject => subject.Kind == kind && subject.State == state);
        if (words is not null)
        {
            rows = rows.Where(subject => subject.Name.Contains(words));
        }

        return rows.OrderBy(subject => subject.Name).ThenBy(subject => subject.Id).Take(take).ToListAsync(cancellationToken);
    }

    public void Add(CatalogSubject subject) => context.CatalogSubjects.Add(subject);
}
