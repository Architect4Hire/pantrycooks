using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.Catalog.Domain.Managers.Ingredients;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The catalogue's persistence operations. Each write is one repository call and one <c>SaveChanges</c>, so it is its
/// own transaction, version check included, and every ingredient it creates or changes is published as
/// <c>Catalog.IngredientChanged.v1</c> in that same save (<see cref="IIngredientEvents"/>, RP.1.8, PC-141).
/// </summary>
internal interface IIngredientDataLayer
{
    Task<IngredientRecord?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IngredientRecord?> FindByKeyAsync(string key, CancellationToken cancellationToken);

    Task<IReadOnlyList<IngredientRecord>> FindByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>
    /// Loads one version of the starter diet review: each ingredient gets its answers only if it still has none and is
    /// still at the version they were checked against, with its event, and the version is recorded — all in one save.
    /// </summary>
    Task<StarterImportResult> ImportStarterDietsAsync(
        string version, IReadOnlyList<(Guid Id, int Version, IReadOnlyList<DietAnswerRecord> Diets)> answers, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<StarterImportResult> ImportStarterMeasuresAsync(
        string version, IReadOnlyList<(Guid Id, int Version, string Measure)> answers, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<LookupHitRecord>> FindWordsAsync(string locale, IReadOnlyList<string> normalized, CancellationToken cancellationToken);

    Task<IReadOnlyList<LookupHitRecord>> SuggestAsync(string locale, string prefix, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<IngredientForServicesRecord>> ListForServicesAsync(string? afterKey, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<IngredientSummaryRecord>> ListAsync(
        string? status, string? normalizedQuery, string? afterKey, int take, string locale, CancellationToken cancellationToken);

    Task<IngredientWriteResult> CreateAsync(
        Guid id, string key, IngredientDraft draft, DateTimeOffset now, AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    Task<IngredientWriteResult> SaveAsync(
        Guid id, int expectedVersion, IngredientDraft draft, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    Task<IngredientWriteResult> SetStatusAsync(
        Guid id, int expectedVersion, string status, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    Task<IngredientWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, IngredientDraft targetDraft, DateTimeOffset now,
        AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    Task<StarterImportResult> ImportStarterAsync(
        string version, IReadOnlyList<(Guid Id, string Key, IngredientDraft Draft)> entries, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class IngredientDataLayer(IIngredientRepository ingredients, IAdminAuditLog audit) : IIngredientDataLayer
{
    public Task<IngredientRecord?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        ingredients.FindAsync(id, cancellationToken);

    public Task<IngredientRecord?> FindByKeyAsync(string key, CancellationToken cancellationToken) =>
        ingredients.FindByKeyAsync(key, cancellationToken);

    public Task<IReadOnlyList<IngredientRecord>> FindByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        ingredients.FindByKeysAsync(keys, cancellationToken);

    public Task<StarterImportResult> ImportStarterDietsAsync(
        string version, IReadOnlyList<(Guid Id, int Version, IReadOnlyList<DietAnswerRecord> Diets)> answers, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        ingredients.ImportStarterDietsAsync(version, answers, now, cancellationToken);

    public Task<StarterImportResult> ImportStarterMeasuresAsync(
        string version, IReadOnlyList<(Guid Id, int Version, string Measure)> answers, DateTimeOffset now, CancellationToken cancellationToken) =>
        ingredients.ImportStarterMeasuresAsync(version, answers, now, cancellationToken);

    public Task<IReadOnlyList<LookupHitRecord>> FindWordsAsync(string locale, IReadOnlyList<string> normalized, CancellationToken cancellationToken) =>
        ingredients.FindWordsAsync(locale, normalized, cancellationToken);

    public Task<IReadOnlyList<LookupHitRecord>> SuggestAsync(string locale, string prefix, int take, CancellationToken cancellationToken) =>
        ingredients.SuggestAsync(locale, prefix, take, cancellationToken);

    public Task<IReadOnlyList<IngredientForServicesRecord>> ListForServicesAsync(string? afterKey, int take, CancellationToken cancellationToken) =>
        ingredients.ListForServicesAsync(afterKey, take, cancellationToken);

    public Task<IReadOnlyList<IngredientSummaryRecord>> ListAsync(
        string? status, string? normalizedQuery, string? afterKey, int take, string locale, CancellationToken cancellationToken) =>
        ingredients.ListAsync(status, normalizedQuery, afterKey, take, locale, cancellationToken);

    public Task<IngredientWriteResult> CreateAsync(
        Guid id, string key, IngredientDraft draft, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        Record(recorded);
        return ingredients.CreateAsync(id, key, draft, now, cancellationToken);
    }

    public Task<IngredientWriteResult> SaveAsync(
        Guid id, int expectedVersion, IngredientDraft draft, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        Record(recorded);
        return ingredients.SaveAsync(id, expectedVersion, draft, now, cancellationToken);
    }

    public Task<IngredientWriteResult> SetStatusAsync(
        Guid id, int expectedVersion, string status, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        Record(recorded);
        return ingredients.SetStatusAsync(id, expectedVersion, status, now, cancellationToken);
    }

    /// <summary>
    /// Records the admin action Business decided, immediately before the write that commits it (RP.3.1, AD-09). Here
    /// rather than in Business because a write the repository refuses clears the change tracker, which is what makes
    /// a refused change record nothing.
    /// </summary>
    private void Record(AdminAuditEntryDraft recorded) => audit.Record(recorded);

    public Task<IngredientWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, IngredientDraft targetDraft, DateTimeOffset now,
        AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        Record(recorded);
        return ingredients.MergeAsync(sourceId, sourceVersion, targetId, targetVersion, targetDraft, now, cancellationToken);
    }

    public Task<StarterImportResult> ImportStarterAsync(
        string version, IReadOnlyList<(Guid Id, string Key, IngredientDraft Draft)> entries, DateTimeOffset now, CancellationToken cancellationToken) =>
        ingredients.ImportStarterAsync(version, entries, now, cancellationToken);
}
