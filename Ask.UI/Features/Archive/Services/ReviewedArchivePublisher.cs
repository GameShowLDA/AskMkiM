using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Features.Archive.Services;

/// <summary>Publishes an entire freshly checked review package, leaving its source files intact.</summary>
internal static class ReviewedArchivePublisher
{
  internal const string PublishedSourcesDirectoryName = "ConversionReviewPublished";

  internal sealed record CheckedFile(string SourcePath, int ErrorCount, string? SourceDigest, string? OutputDigest);

  internal static CheckedFile CaptureResult(string sourcePath, int errors) => errors != 0
    ? new CheckedFile(sourcePath, errors, null, null)
    : new CheckedFile(sourcePath, 0, GetDigest(sourcePath), GetDigest(Path.ChangeExtension(sourcePath, ".opkw")));
  internal sealed record Publication(string ArchivePath, string PreservedSourcesPath);

  internal static string[] GetSources(string directory) =>
    Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
      .Where(IsSourceFile)
      .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
      .ToArray();

  internal static bool IsSourceFile(string filePath) =>
    Path.GetExtension(filePath).Equals(".pk", StringComparison.OrdinalIgnoreCase)
    || Path.GetExtension(filePath).Equals(".pkw", StringComparison.OrdinalIgnoreCase);

  internal static Publication Publish(
    string archiveRoot, string reviewRoot, string reviewDirectory, IReadOnlyList<CheckedFile> checkedFiles)
  {
    var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(archiveRoot));
    var queue = Path.TrimEndingDirectorySeparator(Path.GetFullPath(reviewRoot));
    var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(reviewDirectory));
    if (!string.Equals(Path.GetDirectoryName(queue), destination, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(Path.GetDirectoryName(source), queue, StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("Пакет должен находиться непосредственно в папке архивов на проверке.");

    RejectLink(queue);
    RejectLink(source);

    if (checkedFiles.Count == 0 || checkedFiles.Any(file => file.ErrorCount != 0))
      throw new InvalidOperationException("Публикация возможна только после успешной проверки всех файлов пакета.");

    var expectedSources = checkedFiles.Select(file => Path.GetFullPath(file.SourcePath)).ToArray();
    EnsureSameSources(source, expectedSources);
    var outputs = GetUniqueOutputs(expectedSources);
    foreach (var output in outputs)
    {
      RejectLink(output);
      if (new FileInfo(output).Length == 0)
        throw new InvalidDataException($"Файл трансляции пуст: {Path.GetFileName(output)}.");
    }

    var reviewName = Path.GetFileName(source);
    var archiveName = Regex.Replace(reviewName, @"_review(?:_\d+)?$", "", RegexOptions.IgnoreCase).TrimEnd('.', ' ');
    if (string.IsNullOrWhiteSpace(archiveName))
      archiveName = reviewName;

    var preservationRoot = Directory.CreateDirectory(Path.Combine(destination, PublishedSourcesDirectoryName)).FullName;
    RejectLink(preservationRoot);
    var staging = Directory.CreateDirectory(Path.Combine(destination, ".review-publish-" + Guid.NewGuid().ToString("N"))).FullName;
    var stagedPath = Path.Combine(staging, "package.apkw");
    try
    {
      new ArchiveCreationService().CreateInDirectory("package", staging);
      new ArchiveFileManager().AddFiles(stagedPath, outputs);

      using (var opened = new ArchiveOpeningService())
      {
        opened.Open(stagedPath);
        if (opened.IntegrityNotifications.Count != 0 ||
            !new HashSet<string>(opened.GetFileList(), StringComparer.OrdinalIgnoreCase)
              .SetEquals(outputs.Select(path => Path.GetFileName(path)!)))
          throw new InvalidDataException("Собранный архив не прошёл проверку целостности или состава файлов.");
      }

      // A new or removed source during translation must not silently produce a partial package.
      EnsureSameSources(source, expectedSources);
      if (checkedFiles.Any(file => file.SourceDigest != GetDigest(file.SourcePath) ||
          file.OutputDigest != GetDigest(Path.ChangeExtension(file.SourcePath, ".opkw"))))
        throw new IOException("Программа или файл трансляции изменились во время проверки. Перепроверьте архив.");

      var publishedPath = MoveFileWithoutOverwrite(stagedPath, destination, archiveName);
      try
      {
        var savedSources = MoveDirectoryWithoutOverwrite(source, preservationRoot, reviewName);
        return new Publication(publishedPath, savedSources);
      }
      catch
      {
        // Keep the original review package in the queue if we could not preserve it.
        try { File.Move(publishedPath, stagedPath); }
        catch (Exception rollbackError)
        {
          throw new IOException($"Архив сохранён как «{Path.GetFileName(publishedPath)}», но исходники остались на проверке. Повторно не публикуйте пакет.", rollbackError);
        }
        throw;
      }
    }
    finally
    {
      try
      {
        File.Delete(stagedPath);
        Directory.Delete(staging, recursive: false);
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        LogException("Не удалось убрать временный файл публикации архива.", exception);
      }
    }
  }

  internal static string[] GetUniqueOutputs(IEnumerable<string> sourcePaths)
  {
    var outputs = sourcePaths.Select(path => Path.ChangeExtension(path, ".opkw")).ToArray();
    if (outputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != outputs.Length)
      throw new InvalidOperationException("В пакете есть программы с одинаковым именем файла без расширения.");
    return outputs;
  }

  private static string GetDigest(string path)
  {
    RejectLink(path);
    using var stream = File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(stream));
  }

  internal static void RejectLink(string path)
  {
    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
      throw new IOException("Проверка и публикация через ссылки на файлы или папки не поддерживается.");
  }

  private static void EnsureSameSources(string source, string[] expected)
  {
    var actual = GetSources(source);
    if (actual.Length != expected.Length ||
        !new HashSet<string>(actual, StringComparer.OrdinalIgnoreCase).SetEquals(expected))
      throw new IOException("Набор программ в папке изменился. Запустите повторную проверку архива.");
  }

  private static string MoveFileWithoutOverwrite(string source, string directory, string name)
  {
    for (var suffix = 0; ; suffix++)
    {
      var candidate = Path.Combine(directory, (suffix == 0 ? name : $"{name}_{suffix}") + ".apkw");
      try
      {
        File.Move(source, candidate);
        return candidate;
      }
      catch (IOException) when (File.Exists(candidate) || Directory.Exists(candidate))
      {
        // An existing name belongs to another archive. Choose a new name.
      }
    }
  }

  private static string MoveDirectoryWithoutOverwrite(string source, string directory, string name)
  {
    for (var suffix = 0; ; suffix++)
    {
      var candidate = Path.Combine(directory, suffix == 0 ? name : $"{name}_{suffix}");
      try
      {
        Directory.Move(source, candidate);
        return candidate;
      }
      catch (IOException) when (Directory.Exists(candidate) || File.Exists(candidate))
      {
      }
    }
  }
}
