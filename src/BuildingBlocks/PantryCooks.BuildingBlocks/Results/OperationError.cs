namespace PantryCooks.BuildingBlocks.Results;

/// <summary>
/// An expected failure a facade returns rather than throws: a stable machine-readable <see cref="Code"/>, a
/// message safe to show a user, and per-field errors for a form.
/// </summary>
/// <remarks>
/// <para>
/// Codes follow <c>area.reason</c>, and the reason's suffix decides the HTTP status (<c>.not_found</c> 404,
/// <c>.conflict</c> 409 and so on; <see cref="Problems.ProblemResults.StatusFor"/>). The code is the contract: a
/// client branches on it, so it never changes once shipped.
/// </para>
/// <para>
/// The message and the extensions are written to the response. Neither ever carries exception text, a provider
/// body, a connection string, a storage path, SQL, or anything that tells an inaccessible record from a missing
/// one (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </para>
/// </remarks>
public sealed record OperationError(
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]> FieldErrors,
    IReadOnlyDictionary<string, object?>? Extensions = null)
{
    private static readonly IReadOnlyDictionary<string, string[]> NoFieldErrors = new Dictionary<string, string[]>();

    /// <summary>An error about the request as a whole.</summary>
    public static OperationError Of(string code, string message) => new(code, message, NoFieldErrors);

    /// <summary>An error about one field of the request.</summary>
    public static OperationError ForField(string code, string message, string field, string fieldMessage) =>
        new(code, message, new Dictionary<string, string[]> { [field] = [fieldMessage] });
}
