using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace GalArc.Models.Utils;

/// <summary>
/// A read-only, seekable view over a fixed window <c>[offset, offset + length)</c> of another stream.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// The view keeps its own cursor. Reading from it never depends on, and (for plain
/// synchronous file streams) never changes, the position of the base stream, so several views
/// over the same stream can be used in any order.
/// </item>
/// <item>
/// When the base stream is a synchronous, read-only-capable <see cref="FileStream"/> the data
/// is read with <see cref="RandomAccess"/> at absolute offsets: no seeking, no shared state,
/// safe for concurrent reads from different views. For any other base stream the view seeks the
/// base stream before every read, so the base position is unspecified afterwards and the view
/// must not be used concurrently.
/// </item>
/// <item>
/// The window is validated against the base stream when the view is created; a window that
/// does not fit is reported as <see cref="InvalidArchiveException"/> instead of being silently
/// truncated.
/// </item>
/// </list>
/// </remarks>
internal sealed class SubStream : Stream
{
    private readonly Stream _baseStream;
    private readonly SafeFileHandle _handle; // non-null: stateless random access fast path
    private readonly long _start;
    private readonly long _length;
    private readonly bool _leaveOpen;
    private long _position;
    private bool _disposed;

    /// <summary>
    /// Creates a view over <paramref name="length"/> bytes of <paramref name="baseStream"/>
    /// starting at <paramref name="offset"/>.
    /// </summary>
    /// <exception cref="InvalidArchiveException">The window exceeds the base stream.</exception>
    public SubStream(Stream baseStream, long offset, long length, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(baseStream);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (!baseStream.CanRead)
            throw new ArgumentException("Base stream must support reading.", nameof(baseStream));
        if (!baseStream.CanSeek)
            throw new ArgumentException("Base stream must support seeking.", nameof(baseStream));

        long baseLength = baseStream.Length;
        if (offset > baseLength || length > baseLength - offset)
        {
            throw new InvalidArchiveException(
                $"Data range [{offset:X}, +{length:X}) exceeds the stream length {baseLength:X}."
            );
        }

        _baseStream = baseStream;
        _leaveOpen = leaveOpen;
        _start = offset;
        _length = length;
        if (baseStream is FileStream { IsAsync: false, CanWrite: false } fileStream)
        {
            _handle = fileStream.SafeFileHandle;
        }
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => !_disposed;
    public override bool CanWrite => false;

    public override long Length
    {
        get
        {
            ThrowIfDisposed();
            return _length;
        }
    }

    /// <summary>
    /// Gets or sets the cursor relative to the start of the window. Positions past the end are
    /// allowed (reads there return 0), like <see cref="FileStream"/>.
    /// </summary>
    public override long Position
    {
        get
        {
            ThrowIfDisposed();
            return _position;
        }
        set
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <summary>
    /// Creates a view over a sub-window of this view. <paramref name="offset"/> is relative to
    /// this view. The result reads the base stream directly (views never chain) and does not
    /// own it, so it must not outlive the base stream.
    /// </summary>
    /// <exception cref="InvalidArchiveException">The window exceeds this view.</exception>
    public SubStream Slice(long offset, long length)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (offset > _length || length > _length - offset)
        {
            throw new InvalidArchiveException(
                $"Data range [{offset:X}, +{length:X}) exceeds the view length {_length:X}."
            );
        }
        return new SubStream(_baseStream, _start + offset, length, leaveOpen: true);
    }

    /// <summary>
    /// Creates a view over everything from <paramref name="offset"/> (relative to this view)
    /// to the end of this view.
    /// </summary>
    public SubStream Slice(long offset)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, _length);
        return Slice(offset, _length - offset);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => checked(_position + offset),
            SeekOrigin.End => checked(_length + offset),
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        if (target < 0)
        {
            throw new IOException(
                "An attempt was made to move the position before the beginning of the stream."
            );
        }
        _position = target;
        return target;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();
        buffer = LimitToWindow(buffer);
        if (buffer.IsEmpty)
        {
            return 0;
        }

        long absolute = _start + _position;
        int read;
        if (_handle is not null)
        {
            read = RandomAccess.Read(_handle, buffer, absolute);
        }
        else
        {
            if (_baseStream.Position != absolute)
            {
                _baseStream.Position = absolute;
            }
            read = _baseStream.Read(buffer);
        }
        _position += read;
        return read;
    }

    public override int ReadByte()
    {
        byte value = 0;
        return Read(new Span<byte>(ref value)) == 1 ? value : -1;
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default
    )
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        buffer = LimitToWindow(buffer);
        if (buffer.IsEmpty)
        {
            return 0;
        }

        long absolute = _start + _position;
        int read;
        if (_handle is not null)
        {
            read = await RandomAccess
                .ReadAsync(_handle, buffer, absolute, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            if (_baseStream.Position != absolute)
            {
                _baseStream.Position = absolute;
            }
            read = await _baseStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        _position += read;
        return read;
    }

    // The window is read-only.
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException();

    public override Task WriteAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    ) => Task.FromException(new NotSupportedException());

    public override ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer,
        CancellationToken cancellationToken = default
    ) => ValueTask.FromException(new NotSupportedException());

    public override void SetLength(long value) => throw new NotSupportedException();

    // Nothing is ever buffered or written by this stream.
    public override void Flush() { }

    public override Task FlushAsync(CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? Task.FromCanceled(cancellationToken)
            : Task.CompletedTask;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            if (!_leaveOpen)
            {
                _baseStream.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (!_leaveOpen)
            {
                await _baseStream.DisposeAsync().ConfigureAwait(false);
            }
        }
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private Span<byte> LimitToWindow(Span<byte> buffer)
    {
        long remaining = _length - _position;
        if (remaining <= 0)
            return [];
        return buffer.Length > remaining ? buffer[..(int)remaining] : buffer;
    }

    private Memory<byte> LimitToWindow(Memory<byte> buffer)
    {
        long remaining = _length - _position;
        if (remaining <= 0)
            return Memory<byte>.Empty;
        return buffer.Length > remaining ? buffer[..(int)remaining] : buffer;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
