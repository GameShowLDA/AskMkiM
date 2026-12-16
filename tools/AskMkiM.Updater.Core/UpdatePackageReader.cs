using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AskMkiM.Updater.Core.Models;

namespace AskMkiM.Updater.Core;

/// <summary>
/// Извлекает пакет, присоединённый к автономному установщику.
/// </summary>
public static class UpdatePackageReader
{
  /// <summary>
  /// Открывает пакет из указанного исполняемого файла.
  /// </summary>
  public static async Task<OpenedUpdatePackage> OpenAsync(
    string executablePath,
    CancellationToken cancellationToken = default)
  {
    FileStream source = new(executablePath, FileMode.Open, FileAccess.Read, FileShare.Read,
      bufferSize: 4096, FileOptions.Asynchronous);
    try
    {
      if (source.Length < PackageConstants.TrailerSize)
      {
        throw new InvalidDataException("Файл не содержит пакет обновления.");
      }

      source.Seek(-PackageConstants.TrailerSize, SeekOrigin.End);
      var lengthBytes = new byte[sizeof(long)];
      await source.ReadExactlyAsync(lengthBytes, cancellationToken);
      var magicBytes = new byte[PackageConstants.TrailerMagic.Length];
      await source.ReadExactlyAsync(magicBytes, cancellationToken);
      if (!Encoding.ASCII.GetString(magicBytes).Equals(PackageConstants.TrailerMagic, StringComparison.Ordinal))
      {
        throw new InvalidDataException("Файл не является обновлением AskMkiM.");
      }

      long archiveLength = BitConverter.ToInt64(lengthBytes);
      long available = source.Length - PackageConstants.TrailerSize;
      if (archiveLength <= 0 || archiveLength > available)
      {
        throw new InvalidDataException("Повреждён размер встроенного пакета.");
      }

      long archiveOffset = available - archiveLength;
      using ZipArchive archive = OpenedUpdatePackage.OpenArchive(source, archiveOffset, archiveLength);
      UpdateManifest manifest = await ReadAndValidateManifestAsync(archive, cancellationToken).ConfigureAwait(false);
      return new OpenedUpdatePackage(source, archiveOffset, archiveLength, manifest);
    }
    catch
    {
      source.Dispose();
      throw;
    }
  }

  private static async Task<UpdateManifest> ReadAndValidateManifestAsync(
    ZipArchive archive,
    CancellationToken cancellationToken)
  {
    ZipArchiveEntry entry = archive.GetEntry(PackageConstants.ManifestEntryName)
      ?? throw new InvalidDataException("В пакете отсутствует манифест.");
    await using Stream stream = entry.Open();
    UpdateManifest manifest = await JsonSerializer.DeserializeAsync<UpdateManifest>(stream, cancellationToken: cancellationToken)
      ?? throw new InvalidDataException("Не удалось прочитать манифест обновления.");

    if (manifest.FormatVersion != 1
        || !string.Equals(manifest.Product, "AskMkiM", StringComparison.Ordinal)
        || string.IsNullOrWhiteSpace(manifest.Version)
        || manifest.Files.Count == 0)
    {
      throw new InvalidDataException("Манифест обновления имеет неподдерживаемый формат.");
    }

    var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (UpdateFileEntry file in manifest.Files)
    {
      cancellationToken.ThrowIfCancellationRequested();
      string normalized = PathSafety.NormalizeRelativePath(file.Path);
      if (ProtectedPathPolicy.IsProtected(normalized) || !paths.Add(normalized))
      {
        throw new InvalidDataException($"Недопустимый путь в манифесте: {file.Path}");
      }

      ZipArchiveEntry payloadEntry = archive.GetEntry(normalized)
        ?? throw new InvalidDataException($"В архиве отсутствует файл {normalized}.");
      if (payloadEntry.Length != file.Length)
      {
        throw new InvalidDataException($"Размер файла {normalized} не соответствует манифесту.");
      }
    }

    return manifest;
  }
}
