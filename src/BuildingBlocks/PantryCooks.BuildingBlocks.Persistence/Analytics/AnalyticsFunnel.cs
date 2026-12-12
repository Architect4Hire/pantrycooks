using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace PantryCooks.BuildingBlocks.Persistence.Analytics;

/// <summary>How often one identifier was the subject of an event in the window asked about.</summary>
/// <param name="Id">The identifier the event's field carried.</param>
/// <param name="Count">How many rows carried it.</param>
public sealed record AnalyticsIdCount(Guid Id, int Count);

/// <summary>
/// What a service's own funnel says about one of its events over a window (RP.0.11, PC-81): the identifiers its
/// chosen field carried, most often first.
/// </summary>
/// <param name="Top">The identifiers, by count descending and then by id, at most as many as were asked for.</param>
/// <param name="RowsRead">How many rows were read to work it out.</param>
/// <param name="Capped">
/// Whether the read stopped at its row ceiling before the window was exhausted, so the counts are of the oldest
/// part of the window only. A caller that publishes them says so.
/// </param>
public sealed record AnalyticsIdCounts(IReadOnlyList<AnalyticsIdCount> Top, int RowsRead, bool Capped);

/// <summary>
/// Reading a service's **own** funnel (RP.0.11, PC-81). A service reads its own rows inside its own schema and
/// nothing else: the funnel table is mapped into each service's schema by <see cref="ServiceDbContext"/>, so this
/// reads through that context and no query ever crosses a schema (<c>SchemaOwnershipTests</c>).
/// </summary>
/// <remarks>
/// <para>
/// A row's fields are JSON, and the only identity a row may hold is an account that consented (PC-47), which this
/// never reads. The count is of actions, not of people: the same person viewing a recipe twice is two rows, and
/// that is what a "popular this week" figure is meant to be.
/// </para>
/// <para>
/// The rows are read and counted here rather than grouped by the database, because the field lives inside the
/// JSON document and a JSON path is the provider's dialect. Counting in the host keeps this the same code on SQL
/// Server and on the SQLite the tests run — and it is why there is a ceiling: a caller asks for a bounded number
/// of rows and is told when it was reached, instead of a sweep that grows without limit as the funnel does.
/// </para>
/// <para>
/// The read is on the funnel's own <c>(EventName, OccurredAt)</c> index, and it reads one column.
/// </para>
/// </remarks>
public static class AnalyticsFunnel
{
    /// <summary>How many rows one read counts before it answers with what it has.</summary>
    public const int DefaultMaxRows = 500_000;

    /// <summary>How many rows one database round trip brings back.</summary>
    private const int Page = 10_000;

    /// <summary>
    /// The identifiers <paramref name="fieldKey"/> carried on <paramref name="eventName"/> between
    /// <paramref name="from"/> and <paramref name="to"/>, both included, most often first.
    /// </summary>
    /// <param name="context">The recording service's own context.</param>
    /// <param name="eventName">The catalogue's event name, from <c>AnalyticsEventNames</c>.</param>
    /// <param name="fieldKey">The <c>Id</c> field to count by, as the catalogue declares it.</param>
    /// <param name="from">The start of the window, included.</param>
    /// <param name="to">
    /// The end of the window, <b>included</b>: a caller counting "the last seven days up to now" means to count a
    /// row recorded in this very instant. Each read is an independent snapshot of a window, never an increment on
    /// the last one, so an instant counted by two overlapping windows is counted once in each and double-counted in
    /// neither.
    /// </param>
    /// <param name="top">How many identifiers to answer with.</param>
    /// <param name="maxRows">The row ceiling; the answer says whether it was reached.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    public static async Task<AnalyticsIdCounts> TopIdsAsync(
        ServiceDbContext context,
        string eventName,
        string fieldKey,
        DateTimeOffset from,
        DateTimeOffset to,
        int top,
        int maxRows = DefaultMaxRows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(top);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);

        var counts = new Dictionary<Guid, int>();
        var read = 0;
        var capped = false;

        // Paged by the row's time-ordered id rather than streamed, so one long-running cursor is never held open
        // across a count of half a million rows.
        var after = Guid.Empty;
        while (read < maxRows)
        {
            var take = Math.Min(Page, maxRows - read);
            var page = await context.AnalyticsEvents.AsNoTracking()
                .Where(row => row.EventName == eventName
                    && row.OccurredAt >= from
                    && row.OccurredAt <= to
                    && row.Id.CompareTo(after) > 0)
                .OrderBy(row => row.Id)
                .Take(take)
                .Select(row => new { row.Id, row.Fields })
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            if (page.Count == 0)
            {
                break;
            }

            foreach (var row in page)
            {
                if (IdIn(row.Fields, fieldKey) is { } id)
                {
                    counts[id] = counts.GetValueOrDefault(id) + 1;
                }
            }

            read += page.Count;
            after = page[^1].Id;
            capped = read >= maxRows;
        }

        return new AnalyticsIdCounts(
            [.. counts
                .OrderByDescending(entry => entry.Value)
                .ThenBy(entry => entry.Key)
                .Take(top)
                .Select(entry => new AnalyticsIdCount(entry.Key, entry.Value))],
            read,
            capped);
    }

    /// <summary>
    /// The identifier one row's field carried, or null when the row did not carry that field or carried something
    /// that is not an identifier. A row the recorder wrote always carries a <c>"D"</c> GUID string for an
    /// <c>Id</c> field; anything else is a row from an older shape, skipped rather than guessed at.
    /// </summary>
    private static Guid? IdIn(string fields, string fieldKey)
    {
        try
        {
            using var document = JsonDocument.Parse(fields);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(fieldKey, out var value)
                && value.ValueKind == JsonValueKind.String
                && Guid.TryParse(value.GetString(), out var id)
                ? id
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
