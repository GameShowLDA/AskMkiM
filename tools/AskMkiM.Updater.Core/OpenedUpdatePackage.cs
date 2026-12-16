using System.IO.Compression;
using AskMkiM.Updater.Core.Models;

namespace AskMkiM.Updater.Core;

/// <summary>Представляет проверенный манифест и открытый источник офлайн-пакета.</summary>
public sealed class OpenedUpdatePackage : IDisposable
{
  private readonly FileStream _source;
  private readonly long _archiveOffset;
  private readonly long _archiveLength;

  internal OpenedUpdatePackage(FileStream source, long archiveOffset, long archiveLength, UpdateManifest manifest)
  {
    _source = source;
    _archiveOffset = archiveOffset;
    _archiveLength = archiveLength;
    Manifest = manifest;
  }

  /// <summary>Манифест пакета.</summary>
  public UpdateManifest Manifest { get; }

  internal ZipArchive OpenArchive() => OpenArchive(_source, _archiveOffset, _archiveLength);

  internal static ZipArchive OpenArchive(FileStream source, long offset, long length)
  {
    var stream = new BufferedStream(new EmbeddedArchiveStream(source.SafeFileHandle, offset, length), 128 * 1024);
    try { return new ZipArchive(stream, ZipArchiveMode.Read); }
    catch { stream.Dispose(); throw; }
  }

  /// <inheritdoc />
  public void Dispose() => _source.Dispose();
}
