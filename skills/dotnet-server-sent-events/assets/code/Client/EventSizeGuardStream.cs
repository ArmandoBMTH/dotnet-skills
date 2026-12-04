namespace MyApp.ServerSentEvents.Client;

/// <summary>
/// A read-only stream that fails when one server-sent event exceeds a size limit.
/// </summary>
/// <remarks>
/// <c>SseParser</c> accumulates the lines of an event without a limit, so a faulty or hostile server could make a client
/// buffer an unbounded event. This stream counts the bytes since the last blank line (the end of an event) and throws
/// <see cref="InvalidDataException"/> when the count exceeds the limit. Line terminators are LF, CRLF or CR.
/// </remarks>
public sealed class EventSizeGuardStream : Stream
{
    private readonly Stream _inner;
    private readonly int _maxEventBytes;
    private int _eventBytes;
    private bool _atLineStart = true;
    private bool _previousWasCarriageReturn;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventSizeGuardStream"/> class.
    /// </summary>
    /// <param name="inner">The response stream; it is disposed with this stream.</param>
    /// <param name="maxEventBytes">The maximum number of bytes of one event, excluding line terminators.</param>
    public EventSizeGuardStream(Stream inner, int maxEventBytes)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEventBytes, 1);
        _inner = inner;
        _maxEventBytes = maxEventBytes;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        int read = _inner.Read(buffer);
        Inspect(buffer[..read]);
        return read;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Inspect(buffer.Span[..read]);
        return read;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await _inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void Inspect(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            if (value == (byte)'\n' && _previousWasCarriageReturn)
            {
                // The LF of a CRLF pair: the CR already ended the line.
                _previousWasCarriageReturn = false;
                continue;
            }

            if (value is (byte)'\n' or (byte)'\r')
            {
                if (_atLineStart)
                {
                    // A blank line ends the event.
                    _eventBytes = 0;
                }

                _atLineStart = true;
                _previousWasCarriageReturn = value == (byte)'\r';
                continue;
            }

            _atLineStart = false;
            _previousWasCarriageReturn = false;
            if (++_eventBytes > _maxEventBytes)
            {
                throw new InvalidDataException($"A server-sent event exceeded the limit of {_maxEventBytes} bytes.");
            }
        }
    }
}
