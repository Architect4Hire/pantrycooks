using PantryCooks.BuildingBlocks.Io;

namespace PantryCooks.BuildingBlocks.Tests.Io;

/// <summary>
/// Reading bytes nobody has promised the length of (<c>.claude/rules/media.md</c>): the limit is measured over what
/// actually arrives, and nothing over it is kept.
/// </summary>
public class BoundedCopyTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stream_inside_the_limit_is_read_whole()
    {
        var bytes = new byte[1024];
        Random.Shared.NextBytes(bytes);

        var read = await BoundedCopy.ReadAsync(new MemoryStream(bytes), 2048, Cancel);

        Assert.False(read.Exceeded);
        Assert.Equal(bytes, read.Bytes);
    }

    [Fact]
    public async Task A_stream_exactly_at_the_limit_is_read_whole()
    {
        var bytes = new byte[4096];

        var read = await BoundedCopy.ReadAsync(new MemoryStream(bytes), 4096, Cancel);

        Assert.False(read.Exceeded);
        Assert.Equal(4096, read.Bytes.Length);
    }

    [Fact]
    public async Task One_byte_over_the_limit_is_refused_and_nothing_is_kept()
    {
        var read = await BoundedCopy.ReadAsync(new MemoryStream(new byte[4097]), 4096, Cancel);

        // Said rather than truncated: a part of a file is not a smaller file.
        Assert.True(read.Exceeded);
        Assert.Empty(read.Bytes);
    }

    [Fact]
    public async Task An_empty_stream_is_read_as_nothing_rather_than_refused()
    {
        var read = await BoundedCopy.ReadAsync(new MemoryStream([]), 4096, Cancel);

        Assert.False(read.Exceeded);
        Assert.Empty(read.Bytes);
    }

    [Fact]
    public async Task A_stream_that_never_ends_is_refused_once_it_passes_the_limit()
    {
        // The case CopyToAsync has no answer to: the sender decides when to stop.
        var read = await BoundedCopy.ReadAsync(new EndlessStream(), 64 * 1024, Cancel);

        Assert.True(read.Exceeded);
        Assert.Empty(read.Bytes);
    }

    [Fact]
    public async Task A_stream_that_hands_over_a_few_bytes_at_a_time_is_still_read_whole()
    {
        var bytes = new byte[5000];
        Random.Shared.NextBytes(bytes);

        var read = await BoundedCopy.ReadAsync(new DribblingStream(bytes), 8192, Cancel);

        Assert.False(read.Exceeded);
        Assert.Equal(bytes, read.Bytes);
    }

    [Fact]
    public async Task A_limit_of_nothing_is_a_programming_error()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => BoundedCopy.ReadAsync(new MemoryStream([1]), 0, Cancel));
    }

    [Fact]
    public async Task Cancelling_the_request_stops_the_read()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => BoundedCopy.ReadAsync(new EndlessStream(), 1024 * 1024, cancelled.Token));
    }

    /// <summary>A sender that keeps going: what a limit exists for.</summary>
    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            buffer.Span.Fill(0x41);
            return ValueTask.FromResult(buffer.Length);
        }

        public override int Read(byte[] buffer, int offset, int count) => count;

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A network stream's shape: a few bytes per read, and a read of nothing only at the end.</summary>
    private sealed class DribblingStream(byte[] bytes) : Stream
    {
        private int at;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => bytes.Length;

        public override long Position
        {
            get => at;
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = Math.Min(Math.Min(7, buffer.Length), bytes.Length - at);
            bytes.AsSpan(at, count).CopyTo(buffer.Span);
            at += count;
            return ValueTask.FromResult(count);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
