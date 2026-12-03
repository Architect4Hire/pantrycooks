using System.Buffers;

namespace PantryCooks.BuildingBlocks.Io;

/// <summary>
/// Reads a stream whose length nobody has promised — an upload, an imported page, a receipt — into memory up to a
/// limit, and stops there (<c>.claude/rules/media.md</c>). <c>CopyToAsync</c> reads until the sender stops, so a
/// caller that declared one byte can send a gigabyte; this one never holds more than the limit it was given plus the
/// one byte that proves the limit was passed.
/// </summary>
/// <remarks>
/// A declared <c>Content-Length</c> is a claim, not a measurement, and the edge's request-body limit stops only what
/// Kestrel sees as one body. The limit here is the application's own, so the same bytes are bounded wherever they
/// arrive from.
/// </remarks>
public static class BoundedCopy
{
    /// <summary>Bytes read at a time. Rented, so a concurrent upload burst does not allocate per read.</summary>
    private const int ChunkBytes = 64 * 1024;

    /// <summary>
    /// Reads <paramref name="source"/> to its end, or until it has produced more than <paramref name="limitBytes"/>.
    /// </summary>
    /// <param name="source">The untrusted stream.</param>
    /// <param name="limitBytes">The most bytes the caller will accept, above zero.</param>
    /// <param name="cancellationToken">The request's token: a read that stalls is abandoned with it.</param>
    /// <returns>
    /// The bytes when the stream ended inside the limit; <see cref="BoundedReadResult.Exceeded"/> with no bytes at
    /// all when it did not, so nothing over the limit is ever passed on or written.
    /// </returns>
    public static async Task<BoundedReadResult> ReadAsync(Stream source, long limitBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(limitBytes, 1);

        var buffer = ArrayPool<byte>.Shared.Rent(ChunkBytes);
        try
        {
            // Capacity is never the caller's claim: it grows as bytes really arrive, bounded by the limit.
            using var held = new MemoryStream(capacity: (int)Math.Min(limitBytes, ChunkBytes));
            long total = 0;

            while (true)
            {
                var read = await source.ReadAsync(buffer.AsMemory(0, ChunkBytes), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return BoundedReadResult.Complete(held.ToArray());
                }

                total += read;
                if (total > limitBytes)
                {
                    // Said rather than truncated: a half file is not a smaller file, and a caller told its upload
                    // succeeded on bytes that were dropped would be lied to.
                    return BoundedReadResult.TooLarge;
                }

                held.Write(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

/// <summary>What a bounded read produced: the complete bytes, or the news that there were too many.</summary>
public sealed class BoundedReadResult
{
    private BoundedReadResult(byte[] bytes, bool exceeded)
    {
        Bytes = bytes;
        Exceeded = exceeded;
    }

    /// <summary>The stream's complete bytes, or empty when <see cref="Exceeded"/>.</summary>
    public byte[] Bytes { get; }

    /// <summary>Whether the stream produced more than the limit. Nothing was kept when it did.</summary>
    public bool Exceeded { get; }

    public static BoundedReadResult TooLarge { get; } = new([], exceeded: true);

    public static BoundedReadResult Complete(byte[] bytes) => new(bytes, exceeded: false);
}
