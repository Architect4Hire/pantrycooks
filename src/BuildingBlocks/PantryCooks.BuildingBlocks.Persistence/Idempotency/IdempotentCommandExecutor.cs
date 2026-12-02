using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence.Idempotency;

/// <summary>
/// Runs a command at most once per (account, household, operation, key): the operation's writes and the record of
/// its result commit in one transaction on the service's <c>DbContext</c>, and a repeat of the same request
/// answers with the stored result.
/// </summary>
internal sealed class IdempotentCommandExecutor(
    ServiceDbContext context, IClock clock, IOptions<IdempotencyOptions> options) : IIdempotentCommandExecutor
{
    private const int MaxClaimAttempts = 3;

    private static readonly JsonSerializerOptions ResultJson = new(JsonSerializerDefaults.Web);

    public async Task<IdempotentOutcome<T>> ExecuteAsync<T>(
        IdempotentCommand command,
        Func<CancellationToken, Task<OperationResult<T>>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(operation);
        EnsureStorable(typeof(T));
        ArgumentException.ThrowIfNullOrWhiteSpace(command.AccountId);

        if (string.IsNullOrWhiteSpace(command.Operation) || command.Operation.Length > IdempotencyPolicy.OperationMaxLength)
        {
            throw new ArgumentException(
                $"Operation names are required and at most {IdempotencyPolicy.OperationMaxLength} characters.", nameof(command));
        }

        if (string.IsNullOrEmpty(command.Key))
        {
            return command.KeyRequired
                ? Failure<T>(IdempotencyPolicy.KeyRequiredCode, $"This request requires an {IdempotencyPolicy.KeyHeader} header.")
                : new IdempotentOutcome<T>(await operation(cancellationToken).ConfigureAwait(false), Replayed: false);
        }

        if (!IsValidKey(command.Key))
        {
            return Failure<T>(IdempotencyPolicy.KeyInvalidCode,
                $"{IdempotencyPolicy.KeyHeader} must be 1–{IdempotencyPolicy.KeyMaxLength} printable ASCII characters.");
        }

        var householdId = command.HouseholdId ?? IdempotencyPolicy.NoHousehold;
        var fingerprint = Fingerprint(command.Operation, command.Fingerprint);
        var now = clock.UtcNow;

        // A retrying execution strategy re-runs the whole unit, so each attempt starts from a clean tracker.
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

                await InScope(command.AccountId, householdId, command.Operation, command.Key)
                    .Where(record => record.ExpiresAt <= now)
                    .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

                var record = new IdempotencyRecord
                {
                    Id = Guid.CreateVersion7(now),
                    AccountId = command.AccountId,
                    HouseholdId = householdId,
                    Operation = command.Operation,
                    Key = command.Key,
                    FingerprintHash = fingerprint,
                    ResultJson = "{}", // a placeholder until the operation succeeds; never committed as it is
                    CreatedAt = now,
                    ExpiresAt = now + IdempotencyPolicy.Retention,
                };

                // Claims the scope. A concurrent request for the same scope blocks here until this one commits.
                context.IdempotencyRecords.Add(record);
                try
                {
                    await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    context.ChangeTracker.Clear();

                    var existing = await InScope(command.AccountId, householdId, command.Operation, command.Key)
                        .AsNoTracking()
                        .Select(row => new { row.FingerprintHash, row.ResultJson })
                        .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

                    if (existing is not null)
                    {
                        return Replay<T>(existing.FingerprintHash, existing.ResultJson, fingerprint);
                    }

                    // The conflicting record expired and was removed between the insert and the read: claim again.
                    if (attempt < MaxClaimAttempts)
                    {
                        continue;
                    }

                    throw new InvalidOperationException("The idempotency scope could not be claimed.");
                }

                var result = await operation(cancellationToken).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    // Nothing is remembered for a failure: its writes roll back, and a retry runs again.
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    context.ChangeTracker.Clear();
                    return new IdempotentOutcome<T>(result, Replayed: false);
                }

                // An operation may clear the tracker (a lost race it recovered from), detaching the claim with it.
                if (context.Entry(record).State == EntityState.Detached)
                {
                    context.IdempotencyRecords.Attach(record);
                }

                record.ResultJson = JsonSerializer.Serialize(result.Value, ResultJson);
                context.Entry(record).Property(row => row.ResultJson).IsModified = true;
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new IdempotentOutcome<T>(result, Replayed: false);
            }
        }).ConfigureAwait(false);
    }

    /// <summary>HMAC-SHA256 of the operation and a canonical (key-sorted) JSON form of the fingerprint.</summary>
    internal byte[] Fingerprint(string operation, object fingerprint)
    {
        var canonical = Canonicalize(JsonSerializer.SerializeToNode(fingerprint, fingerprint.GetType(), ResultJson));
        var key = Convert.FromBase64String(options.Value.FingerprintKey);
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(operation + "\n" + (canonical?.ToJsonString() ?? "null")));
    }

    private IQueryable<IdempotencyRecord> InScope(string accountId, Guid householdId, string operation, string key) =>
        context.IdempotencyRecords.Where(record =>
            record.AccountId == accountId
            && record.HouseholdId == householdId
            && record.Operation == operation
            && record.Key == key);

    private static IdempotentOutcome<T> Replay<T>(byte[] storedHash, string resultJson, byte[] fingerprint)
    {
        if (!CryptographicOperations.FixedTimeEquals(storedHash, fingerprint))
        {
            return Failure<T>(IdempotencyPolicy.KeyReusedCode, "This idempotency key was already used for a different request.");
        }

        var replayed = JsonSerializer.Deserialize<T>(resultJson, ResultJson)!;
        return new IdempotentOutcome<T>(OperationResult<T>.Success(replayed), Replayed: true);
    }

    private static JsonNode? Canonicalize(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj
            .OrderBy(property => property.Key, StringComparer.Ordinal)
            .Select(property => KeyValuePair.Create(property.Key, Canonicalize(property.Value)))),
        JsonArray array => new JsonArray([.. array.Select(Canonicalize)]),
        _ => node?.DeepClone(),
    };

    private static bool IsValidKey(string key) =>
        key.Length <= IdempotencyPolicy.KeyMaxLength && key.All(character => character is >= '!' and <= '~');

    /// <summary>Results are stored as JSON for replay; binary payloads are never stored.</summary>
    private static void EnsureStorable(Type type)
    {
        if (type == typeof(byte[]) || typeof(Stream).IsAssignableFrom(type) || type == typeof(ReadOnlyMemory<byte>)
            || type == typeof(Memory<byte>))
        {
            throw new NotSupportedException($"Idempotent results of type {type.Name} cannot be stored; return a ServiceModel.");
        }
    }

    private static IdempotentOutcome<T> Failure<T>(string code, string message) =>
        new(OperationResult<T>.Failure(OperationError.Of(code, message)), Replayed: false);
}
