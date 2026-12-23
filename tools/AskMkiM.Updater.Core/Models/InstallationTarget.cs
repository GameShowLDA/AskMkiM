namespace AskMkiM.Updater.Core.Models;

/// <summary>Режим действия автономного пакета.</summary>
public enum InstallationMode
{
  Update,
  FreshInstall,
}

/// <summary>Адрес установки и обнаруженная версия, если система уже установлена.</summary>
public sealed record InstallationTarget(string ExecutablePath, ApplicationVersionInfo? CurrentVersion)
{
  public string DirectoryPath => Path.GetDirectoryName(ExecutablePath)!;
  public InstallationMode Mode => CurrentVersion is null ? InstallationMode.FreshInstall : InstallationMode.Update;

  /// <summary>Проверяет путь, не создавая каталоги и не меняя файлы.</summary>
  public static InstallationTarget Resolve(string path)
  {
    string trimmed = path.Trim();
    if (string.IsNullOrWhiteSpace(trimmed) || !Path.IsPathFullyQualified(trimmed))
      throw new ArgumentException("Укажите полный путь к каталогу AskMkiM или файлу AskMkiM.exe.");

    string fullPath = Path.GetFullPath(trimmed);
    string fileName = Path.GetFileName(fullPath);
    bool isDirectory = Directory.Exists(fullPath) || Path.EndsInDirectorySeparator(fullPath);
    bool isExecutable = !isDirectory && fileName.Equals(ApplicationVersionReader.ExecutableName, StringComparison.OrdinalIgnoreCase);
    if (!isDirectory && !isExecutable && (File.Exists(fullPath) || Path.GetExtension(fullPath).Equals(".exe", StringComparison.OrdinalIgnoreCase)))
      throw new InvalidDataException("Выберите каталог установки или файл AskMkiM.exe.");

    string executable = isExecutable ? fullPath : Path.Combine(fullPath, ApplicationVersionReader.ExecutableName);
    string root = Path.GetDirectoryName(executable)!;
    if (File.Exists(executable))
      return new InstallationTarget(executable, ApplicationVersionReader.Read(executable));

    if (File.Exists(root) || Directory.Exists(executable))
      throw new IOException("В выбранном расположении путь занят файлом или каталогом.");
    if (Path.TrimEndingDirectorySeparator(root).Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("Для чистой установки выберите отдельную папку, а не корень диска.");

    EnsureNoReparseDirectories(root);
    if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
      throw new InvalidOperationException("AskMkiM не найден, но каталог не пуст. Выберите новую или пустую папку, чтобы не затронуть посторонние файлы.");

    return new InstallationTarget(executable, null);
  }

  internal static void EnsureNoReparseDirectories(string root)
  {
    for (DirectoryInfo? directory = new(root); directory is not null; directory = directory.Parent)
    {
      if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
        throw new IOException("Чистая установка в перенаправленный каталог запрещена. Выберите обычную папку.");
    }
  }
}