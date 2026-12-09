namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A request body the server refuses while it is read, as Kestrel refuses one past the request's
/// <c>MaxRequestBodySize</c>: every read, synchronous or not, throws a <see cref="BadHttpRequestException"/> with the
/// status given.
/// </summary>
internal sealed class RefusedBody(int status) : Stream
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

    public override void Flush()
    {
    }

    public override int Read(
        byte[] buffer,
        int offset,
        int count) => throw Refusal();

    public override int Read(Span<byte> buffer) => throw Refusal();

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken) =>
        Task.FromException<int>(Refusal());

    public override ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromException<int>(Refusal());

    public override long Seek(
        long offset,
        SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(
        byte[] buffer,
        int offset,
        int count) => throw new NotSupportedException();

    private BadHttpRequestException Refusal() => new(
        status == StatusCodes.Status413PayloadTooLarge ? "Request body too large." : "Bad chunk size data.",
        status);
}
