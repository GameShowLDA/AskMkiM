using Microsoft.Win32.SafeHandles;

namespace AskMkiM.Updater.Core;

/// <summary>Предоставляет ZIP как отдельный поток, не копируя его из EXE на диск.</summary>
internal sealed class EmbeddedArchiveStream(SafeFileHandle handle, long offset, long length) : Stream
{
  public override bool CanRead => true;
  public override bool CanSeek => true;
  public override bool CanWrite => false;
  public override long Length => length;
  public override long Position
  {
    get => _position;
    set => Seek(value, SeekOrigin.Begin);
  }
  private long _position;

  public override int Read(byte[] buffer, int index, int count) => Read(buffer.AsSpan(index, count));

  public override int Read(Span<byte> buffer)
  {
    int count = (int)Math.Min(buffer.Length, length - _position);
    if (count == 0) return 0;
    int read = RandomAccess.Read(handle, buffer[..count], offset + _position);
    _position += read;
    return read;
  }

  public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
  {
    cancellationToken.ThrowIfCancellationRequested();
    int count = (int)Math.Min(buffer.Length, length - _position);
    if (count == 0) return 0;
    int read = await RandomAccess.ReadAsync(handle, buffer[..count], offset + _position, cancellationToken).ConfigureAwait(false);
    _position += read;
    return read;
  }

  public override long Seek(long displacement, SeekOrigin origin)
  {
    long start = origin switch
    {
      SeekOrigin.Begin => 0,
      SeekOrigin.Current => _position,
      SeekOrigin.End => length,
      _ => throw new ArgumentOutOfRangeException(nameof(origin)),
    };
    if (displacement < -start || displacement > length - start)
      throw new IOException("Смещение выходит за границы встроенного ZIP.");

    return _position = start + displacement;
  }

  public override void Flush() { }
  public override void SetLength(long value) => throw new NotSupportedException();
  public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
