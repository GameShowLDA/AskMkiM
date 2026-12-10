using Ask.Core.Services.FilesUtility;
using System.IO;
using System.IO.Compression;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Features.Archive.Services
{
  /// <summary>
  /// Сервис создания архивов APKW.
  /// </summary>
  public class ArchiveCreationService
  {
    /// <summary>
    /// Расширение файлов архивов APKW.
    /// </summary>
    private const string ArchiveExtension = ".apkw";

    /// <summary>
    /// Создаёт новый архив, записывает манифест и выполняет шифрование файла.
    /// </summary>
    /// <param name="archiveName">Имя создаваемого архива.</param>
    /// <returns>Полный путь к созданному архиву.</returns>
    public string Create(string archiveName) =>
      CreateInDirectory(archiveName, ArchiveDirectoryService.ResolveArchivesRootPath());

    internal string CreateInDirectory(string archiveName, string archivesDirectoryPath)
    {
      var normalizedArchiveName = NormalizeArchiveName(archiveName);
      var archivePath = Path.Combine(archivesDirectoryPath, normalizedArchiveName + ArchiveExtension);

      if (File.Exists(archivePath))
      {
        var message = $"Архив '{Path.GetFileName(archivePath)}' уже существует.";
        LogError(message);
        throw new InvalidOperationException(message);
      }

      using (var archiveStream = new FileStream(archivePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
      using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Update, leaveOpen: false))
      {
        ArchiveManifestService.WriteManifest(archive, new List<ArchiveManifestFileRecord>());
      }

      FileEncryptionManager.EncryptFile(archivePath);

      return archivePath;
    }

    /// <summary>
    /// Нормализует имя архива, удаляет расширение и заменяет недопустимые символы.
    /// </summary>
    /// <param name="archiveName">Исходное имя архива.</param>
    /// <returns>Корректное имя архива для файловой системы.</returns>
    private static string NormalizeArchiveName(string archiveName)
    {
      if (string.IsNullOrWhiteSpace(archiveName))
      {
        var message = "Требуется указать имя архива";
        LogError(message);
        throw new ArgumentException(message, nameof(archiveName));
      }

      var normalizedName = Path.GetFileNameWithoutExtension(archiveName.Trim());

      foreach (var invalidChar in Path.GetInvalidFileNameChars())
      {
        normalizedName = normalizedName.Replace(invalidChar, '_');
      }

      if (string.IsNullOrWhiteSpace(normalizedName))
      {
        var message = "Имя архива содержит только недопустимые символы.";
        LogError(message);
        throw new ArgumentException(message, nameof(archiveName));
      }

      return normalizedName;
    }
  }
}
