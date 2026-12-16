using Ask.Core.Services.FilesUtility;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Features.Archive.Services;

internal static class GeneratedArchiveFileSave
{
  internal enum Result { Added, Replaced, Cancelled }

  internal sealed class ArchiveChangedException : IOException
  {
    public ArchiveChangedException() : base("Архив изменился во время сохранения.") { }
  }

  internal static Result Save(string archivePath, string fileName, List<List<string>> sourceLines,
    Func<string, string, bool> confirmReplace, Action<bool, Action> publish)
  {
    var fullPath = Path.GetFullPath(archivePath);
    if (!Path.GetExtension(fullPath).Equals(".apkw", StringComparison.OrdinalIgnoreCase))
      throw new InvalidDataException("Неподдерживаемое расширение архива.");
    if (fileName != Path.GetFileName(fileName) || !Path.GetExtension(fileName).Equals(".opkw", StringComparison.OrdinalIgnoreCase))
      throw new InvalidDataException("В архив можно добавлять только файлы с расширением .opkw.");
    fileName = ArchiveManifestService.NormalizeEntryName(fileName);

    var staging = Path.Combine(Path.GetDirectoryName(fullPath)!, $".archive-save-{Guid.NewGuid():N}.tmp");
    try
    {
      File.Copy(fullPath, staging);
      byte[] originalDigest;
      using (var original = File.OpenRead(staging))
        originalDigest = SHA256.HashData(original);

      // The private copy has no readers and does not need a shared encryption session.
      FileEncryptionManager.DecryptFile(staging);
      string? existingName;
      using (var stream = File.OpenRead(staging))
      using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        existingName = MatchingEntries(archive, fileName).SingleOrDefault()?.FullName;

      var replacing = existingName != null;
      if (existingName != null)
      {
        FileEncryptionManager.EncryptFile(staging);
        if (!confirmReplace(existingName, Path.GetFileName(fullPath)))
          return Result.Cancelled;
        FileEncryptionManager.DecryptFile(staging);
      }

      using (var stream = new FileStream(staging, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
      using (var archive = new ZipArchive(stream, ZipArchiveMode.Update))
      {
        var entry = MatchingEntries(archive, fileName).SingleOrDefault()
          ?? archive.CreateEntry(fileName, CompressionLevel.Optimal);
        using (var target = entry.Open())
        {
          target.SetLength(0);
          using var writer = new StreamWriter(target, Encoding.UTF8, 65536);
          foreach (var row in sourceLines)
          {
            for (var i = 0; i < row.Count; i++)
            {
              if (i > 0)
                writer.Write('\n');
              writer.Write(row[i]);
            }
            writer.Write('\n');
          }
        }
        ArchiveManifestService.WriteManifest(archive, ArchiveManifestService.BuildManifestRecords(archive));
      }

      using (var stream = File.OpenRead(staging))
      using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
        if (ArchiveManifestService.ValidateArchive(archive).Count != 0)
          throw new InvalidDataException("Не удалось проверить целостность архива после записи.");

      FileEncryptionManager.EncryptFile(staging);

      publish(replacing, () =>
      {
        using var original = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (!SHA256.HashData(original).AsSpan().SequenceEqual(originalDigest))
          throw new ArchiveChangedException();
        File.Replace(staging, fullPath, destinationBackupFileName: null);
      });
      return replacing ? Result.Replaced : Result.Added;
    }
    finally
    {
      try { File.Delete(staging); }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
      {
        LogException("Не удалось удалить временную копию архива.", ex);
      }
    }
  }

  private static IEnumerable<ZipArchiveEntry> MatchingEntries(ZipArchive archive, string fileName) =>
    archive.Entries.Where(entry => ArchiveManifestService.IsArchiveFileEntry(entry) &&
      ArchiveManifestService.NormalizeEntryName(entry.FullName).Equals(fileName, StringComparison.OrdinalIgnoreCase));
}