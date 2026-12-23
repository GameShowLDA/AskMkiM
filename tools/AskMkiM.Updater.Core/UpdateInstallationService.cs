using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.Json;
using AskMkiM.Updater.Core.Models;

namespace AskMkiM.Updater.Core;

/// <summary>
/// Проверяет и устанавливает автономное обновление с резервным копированием и откатом.
/// </summary>
public sealed class UpdateInstallationService
{
  private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

  private sealed record BackupRecord(string TargetPath, string? BackupPath, bool Existed);

  /// <summary>
  /// Проверяет, запущен ли обновляемый экземпляр AskMkiM.
  /// </summary>
  public static bool IsApplicationRunning(string executablePath)
  {
    string expected = Path.GetFullPath(executablePath);
    foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(expected)))
    {
      using (process)
      {
        try
        {
          if (string.Equals(process.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase))
          {
            return true;
          }
        }
        catch
        {
          // Если путь процесса недоступен, безопаснее считать приложение запущенным.
          return true;
        }
      }
    }

    return false;
  }

  /// <summary>
  /// Устанавливает пакет в каталог выбранного экземпляра AskMkiM.
  /// </summary>
  public async Task<UpdateInstallationResult> InstallAsync(
    OpenedUpdatePackage package,
    string targetExecutablePath,
    IProgress<string>? progress = null,
    CancellationToken cancellationToken = default,
    InstallationMode? expectedMode = null)
  {
    InstallationTarget target = InstallationTarget.Resolve(targetExecutablePath);
    if (expectedMode is not null && target.Mode != expectedMode)
      throw new InvalidOperationException("Состояние каталога изменилось. Проверьте выбранный путь и повторите операцию.");

    if (target.CurrentVersion is null)
      return await InstallFreshAsync(package, target, progress, cancellationToken).ConfigureAwait(false);

    ApplicationVersionInfo currentVersion = target.CurrentVersion;
    string blockingReason = ApplicationVersionComparer.GetBlockingReason(currentVersion, package.Manifest);
    if (!string.IsNullOrEmpty(blockingReason))
      throw new InvalidOperationException(blockingReason);
    string targetRoot = Path.GetDirectoryName(currentVersion.ExecutablePath)!;
    if (IsApplicationRunning(currentVersion.ExecutablePath))
    {
      throw new InvalidOperationException("Закройте AskMkiM перед установкой обновления.");
    }

    EnsureWritable(targetRoot);
    string stagingDirectory = Path.Combine(targetRoot, $".update-staging-{Guid.NewGuid():N}");
    string backupDirectory = CreateBackupDirectory(targetRoot, currentVersion.Version, package.Manifest.Version);
    var backupRecords = new Dictionary<string, BackupRecord>(StringComparer.OrdinalIgnoreCase);
    var appliedFiles = new List<BackupRecord>();
    int replacedFiles = 0;
    int removedFiles = 0;

    try
    {
      var phase = Stopwatch.StartNew();
      progress?.Report("Проверка файлов обновления...");
      Directory.CreateDirectory(stagingDirectory);
      IReadOnlyList<UpdateFileEntry> changedFiles = await VerifyAndStageAsync(
        package, targetRoot, stagingDirectory, progress, cancellationToken).ConfigureAwait(false);

      cancellationToken.ThrowIfCancellationRequested();
      IReadOnlyList<string> obsoleteFiles = ReadObsoleteManagedFiles(targetRoot, package.Manifest);

      progress?.Report($"Проверка завершена за {phase.Elapsed.TotalSeconds:F1} с. Файлов к замене: {changedFiles.Count}.");
      phase.Restart();
      progress?.Report("Создание резервной копии...");
      Directory.CreateDirectory(backupDirectory);
      BackupProtectedData(targetRoot, backupDirectory);

      foreach (UpdateFileEntry file in changedFiles)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string targetPath = PathSafety.CombineInsideRoot(targetRoot, file.Path);
        backupRecords[targetPath] = BackupFile(targetRoot, backupDirectory, targetPath);
      }

      foreach (string relativePath in obsoleteFiles)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string targetPath = PathSafety.CombineInsideRoot(targetRoot, relativePath);
        backupRecords[targetPath] = BackupFile(targetRoot, backupDirectory, targetPath);
      }

      string installedManifestPath = Path.Combine(targetRoot, PackageConstants.InstalledManifestName);
      backupRecords[installedManifestPath] = BackupFile(targetRoot, backupDirectory, installedManifestPath);

      progress?.Report($"Резервная копия создана за {phase.Elapsed.TotalSeconds:F1} с.");
      phase.Restart();
      progress?.Report("Замена программных файлов...");
      var renameByDirectory = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
      foreach (UpdateFileEntry file in changedFiles)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string sourcePath = PathSafety.CombineInsideRoot(stagingDirectory, file.Path);
        string targetPath = PathSafety.CombineInsideRoot(targetRoot, file.Path);
        ReplaceFile(targetRoot, sourcePath, targetPath, renameByDirectory);
        appliedFiles.Add(backupRecords[targetPath]);
        replacedFiles++;
      }

      foreach (string relativePath in obsoleteFiles)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string targetPath = PathSafety.CombineInsideRoot(targetRoot, relativePath);
        if (File.Exists(targetPath))
        {
          File.Delete(targetPath);
          appliedFiles.Add(backupRecords[targetPath]);
          removedFiles++;
        }
      }

      cancellationToken.ThrowIfCancellationRequested();
      WriteJsonAtomically(installedManifestPath, package.Manifest);
      appliedFiles.Add(backupRecords[installedManifestPath]);
      WriteBackupMetadata(backupDirectory, currentVersion, package.Manifest, changedFiles, obsoleteFiles);
      progress?.Report($"Обновление установлено. Замена файлов: {phase.Elapsed.TotalSeconds:F1} с.");
      return new UpdateInstallationResult(
        currentVersion,
        package.Manifest,
        backupDirectory,
        replacedFiles,
        removedFiles);
    }
    catch (Exception installationException)
    {
      progress?.Report("Ошибка установки. Восстановление предыдущих файлов...");
      IReadOnlyList<Exception> rollbackErrors = Rollback(appliedFiles);
      if (rollbackErrors.Count > 0)
      {
        throw new AggregateException(
          $"Не удалось полностью восстановить предыдущую версию. Резервная копия: {backupDirectory}",
          new[] { installationException }.Concat(rollbackErrors));
      }

      throw;
    }
    finally
    {
      TryDeleteDirectory(stagingDirectory);
    }
  }

  /// <summary>
  /// Устанавливает новую копию в пустой каталог. Не использует предыдущий манифест,
  /// не создаёт резервную копию и никогда не перезаписывает существующие файлы.
  /// </summary>
  private static async Task<UpdateInstallationResult> InstallFreshAsync(
    OpenedUpdatePackage package,
    InstallationTarget target,
    IProgress<string>? progress,
    CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    if (!package.Manifest.Files.Any(file => string.Equals(PathSafety.NormalizeRelativePath(file.Path),
      ApplicationVersionReader.ExecutableName, StringComparison.OrdinalIgnoreCase)))
      throw new InvalidDataException("Пакет не содержит AskMkiM.exe и не подходит для чистой установки.");

    if (package.Manifest.Files.Any(file => string.Equals(PathSafety.NormalizeRelativePath(file.Path),
      PackageConstants.InstalledManifestName, StringComparison.OrdinalIgnoreCase)))
      throw new InvalidDataException("Пакет содержит зарезервированный манифест установленной версии.");

    string root = target.DirectoryPath;
    Directory.CreateDirectory(root);
    // Повторная проверка непосредственно перед созданием временного каталога.
    if (InstallationTarget.Resolve(target.ExecutablePath).Mode != InstallationMode.FreshInstall)
      throw new InvalidOperationException("Каталог уже содержит установку AskMkiM.");

    string staging = Path.Combine(root, $".update-staging-{Guid.NewGuid():N}");
    var applied = new List<BackupRecord>();
    var createdDirectories = new List<string>();
    int installedFiles = 0;
    try
    {
      progress?.Report("Проверка файлов для чистой установки...");
      Directory.CreateDirectory(staging);
      IReadOnlyList<UpdateFileEntry> files = await VerifyAndStageAsync(
        package, root, staging, progress, cancellationToken).ConfigureAwait(false);

      cancellationToken.ThrowIfCancellationRequested();
      InstallationTarget.EnsureNoReparseDirectories(root);
      // Каталог может измениться, пока пакет проверяется. Не смешиваем его
      // содержимое с установкой. Сам временный каталог принадлежит нам.
      if (Directory.EnumerateFileSystemEntries(root).Any(path =>
        !path.Equals(staging, StringComparison.OrdinalIgnoreCase)) || files.Count != package.Manifest.Files.Count)
        throw new IOException("Во время подготовки в каталоге появились файлы. Выберите пустую папку.");

      progress?.Report("Установка программных файлов...");
      foreach (UpdateFileEntry file in files)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string sourcePath = PathSafety.CombineInsideRoot(staging, file.Path);
        string targetPath = PathSafety.CombineInsideRoot(root, file.Path);
        CreateFreshDirectories(root, Path.GetDirectoryName(targetPath)!, createdDirectories);
        // Не перезаписываем файл даже при появлении после проверки каталога.
        File.Move(sourcePath, targetPath, overwrite: false);
        applied.Add(new BackupRecord(targetPath, null, false));
        installedFiles++;
      }

      cancellationToken.ThrowIfCancellationRequested();
      string installedManifest = Path.Combine(root, PackageConstants.InstalledManifestName);
      WriteJsonAtomically(installedManifest, package.Manifest, overwrite: false);
      applied.Add(new BackupRecord(installedManifest, null, false));
      progress?.Report("AskMkiM установлен. База данных и настройки будут созданы при первом запуске.");
      return new UpdateInstallationResult(null, package.Manifest, null, installedFiles, 0);
    }
    catch (Exception installationException)
    {
      progress?.Report("Ошибка установки. Удаление только новых программных файлов...");
      IReadOnlyList<Exception> rollbackErrors = Rollback(applied);
      foreach (string directory in createdDirectories.AsEnumerable().Reverse())
      {
        try
        {
          // Никогда не удаляем каталог рекурсивно: в нём могли появиться чужие файлы.
          if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
      }
      if (rollbackErrors.Count > 0)
        throw new AggregateException("Не удалось полностью удалить файлы неудачной установки.",
          new[] { installationException }.Concat(rollbackErrors));
      throw;
    }
    finally
    {
      TryDeleteDirectory(staging);
    }
  }

  private static void CreateFreshDirectories(string root, string destination, List<string> created)
  {
    InstallationTarget.EnsureNoReparseDirectories(destination);
    if (destination.Equals(root, StringComparison.OrdinalIgnoreCase)) return;
    if (Directory.Exists(destination))
    {
      if (!created.Contains(destination, StringComparer.OrdinalIgnoreCase))
        throw new IOException($"Во время установки появился посторонний каталог: {destination}");
      return;
    }

    CreateFreshDirectories(root, Path.GetDirectoryName(destination)!, created);
    Directory.CreateDirectory(destination);
    created.Add(destination);
  }

  private static async Task<IReadOnlyList<UpdateFileEntry>> VerifyAndStageAsync(
    OpenedUpdatePackage package,
    string targetRoot,
    string stagingDirectory,
    IProgress<string>? progress,
    CancellationToken cancellationToken)
  {
    using ZipArchive archive = package.OpenArchive();
    var changed = new List<UpdateFileEntry>();
    var reportTimer = Stopwatch.StartNew();
    int verified = 0;
    byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
    try
    {
      foreach (UpdateFileEntry file in package.Manifest.Files)
      {
        cancellationToken.ThrowIfCancellationRequested();
        string relativePath = PathSafety.NormalizeRelativePath(file.Path);
        if (ProtectedPathPolicy.IsProtected(relativePath))
          throw new InvalidDataException($"Пакет пытается изменить защищённый файл: {relativePath}");

        ZipArchiveEntry entry = archive.GetEntry(relativePath)
          ?? throw new InvalidDataException($"В пакете отсутствует файл {relativePath}.");
        if (entry.Length != file.Length)
          throw new InvalidDataException($"Размер файла {relativePath} не соответствует манифесту.");

        string targetPath = PathSafety.CombineInsideRoot(targetRoot, relativePath);
        bool needsReplacement = await IsDifferentAsync(targetPath, file, cancellationToken).ConfigureAwait(false);
        await using Stream input = entry.Open();
        // Неизменённые файлы тоже проверяются по содержимому ZIP, но не пишутся на диск.
        await using FileStream? output = needsReplacement ? CreateStagedFile(stagingDirectory, relativePath) : null;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long remaining = file.Length;
        while (true)
        {
          int read = await input.ReadAsync(buffer.AsMemory(0, 128 * 1024), cancellationToken).ConfigureAwait(false);
          if (read == 0) break;
          if (read > remaining) throw new InvalidDataException($"Размер файла {relativePath} не соответствует манифесту.");
          remaining -= read;
          hash.AppendData(buffer, 0, read);
          if (output is not null)
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        if (remaining != 0 || !Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException($"Контрольная сумма файла {relativePath} не совпадает.");

        if (needsReplacement) changed.Add(file);
        verified++;
        if (reportTimer.ElapsedMilliseconds >= 350)
        {
          progress?.Report($"Проверено файлов: {verified}/{package.Manifest.Files.Count}.");
          reportTimer.Restart();
        }
      }

      return changed;
    }
    finally
    {
      ArrayPool<byte>.Shared.Return(buffer);
    }
  }

  private static FileStream CreateStagedFile(string stagingDirectory, string relativePath)
  {
    string path = PathSafety.CombineInsideRoot(stagingDirectory, relativePath);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024,
      FileOptions.Asynchronous | FileOptions.SequentialScan);
  }

  private static IReadOnlyList<string> ReadObsoleteManagedFiles(
    string targetRoot,
    UpdateManifest newManifest)
  {
    string path = Path.Combine(targetRoot, PackageConstants.InstalledManifestName);
    if (!File.Exists(path)) return Array.Empty<string>();

    try
    {
      UpdateManifest? previous = JsonSerializer.Deserialize<UpdateManifest>(File.ReadAllText(path));
      if (previous is null) return Array.Empty<string>();
      var currentPaths = new HashSet<string>(
        newManifest.Files.Select(file => PathSafety.NormalizeRelativePath(file.Path)),
        StringComparer.OrdinalIgnoreCase);
      return previous.Files
        .Select(file => PathSafety.NormalizeRelativePath(file.Path))
        .Where(path => !currentPaths.Contains(path) && !ProtectedPathPolicy.IsProtected(path))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
    }
    catch (Exception ex) when (ex is JsonException or InvalidDataException)
    {
      throw new InvalidDataException("Не удалось прочитать манифест установленной версии.", ex);
    }
  }

  private static async Task<bool> IsDifferentAsync(string targetPath, UpdateFileEntry file, CancellationToken cancellationToken)
  {
    if (!File.Exists(targetPath) || new FileInfo(targetPath).Length != file.Length) return true;
    await using var input = new FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.Read,
      128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
    byte[] hash = await SHA256.HashDataAsync(input, cancellationToken).ConfigureAwait(false);
    return !Convert.ToHexString(hash).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
  }

  private static BackupRecord BackupFile(
    string targetRoot,
    string backupRoot,
    string targetPath)
  {
    if (!File.Exists(targetPath)) return new BackupRecord(targetPath, null, false);
    string relativePath = Path.GetRelativePath(targetRoot, targetPath);
    string backupPath = PathSafety.CombineInsideRoot(Path.Combine(backupRoot, "ProgramFiles"), relativePath);
    Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
    File.Copy(targetPath, backupPath, true);
    return new BackupRecord(targetPath, backupPath, true);
  }

  private static void BackupProtectedData(string targetRoot, string backupRoot)
  {
    string dataRoot = Path.Combine(backupRoot, "DataSnapshot");
    foreach (string relativePath in new[] { "Resources/app.db", "Resources/role-auth.json" })
    {
      string source = PathSafety.CombineInsideRoot(targetRoot, relativePath);
      if (!File.Exists(source)) continue;
      string destination = PathSafety.CombineInsideRoot(dataRoot, relativePath);
      Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
      File.Copy(source, destination, true);
    }

    string settingsSource = Path.Combine(targetRoot, "Settings");
    if (!Directory.Exists(settingsSource)) return;
    foreach (string source in Directory.EnumerateFiles(settingsSource, "*", SearchOption.AllDirectories))
    {
      string relativePath = Path.GetRelativePath(targetRoot, source);
      string destination = PathSafety.CombineInsideRoot(dataRoot, relativePath);
      Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
      File.Copy(source, destination, true);
    }
  }

  private static void ReplaceFile(string targetRoot, string sourcePath, string targetPath,
    Dictionary<string, bool> renameByDirectory)
  {
    string targetDirectory = Path.GetDirectoryName(targetPath)!;
    Directory.CreateDirectory(targetDirectory);
    if (!renameByDirectory.TryGetValue(targetDirectory, out bool canRename))
    {
      canRename = !HasRedirectedDirectory(targetRoot, targetDirectory)
        && HaveMatchingDirectoryAccess(targetDirectory, Path.GetDirectoryName(sourcePath)!);
      renameByDirectory.Add(targetDirectory, canRename);
    }
    if (canRename)
    {
      // Staging is on the installation volume: rename, rather than recopy, the verified bytes.
      File.Move(sourcePath, targetPath, true);
      return;
    }

    // Preserve the original copy-and-replace behavior for redirected directories or differing ACLs.
    string temporaryPath = targetPath + $".update-{Guid.NewGuid():N}.tmp";
    try
    {
      File.Copy(sourcePath, temporaryPath, true);
      File.Move(temporaryPath, targetPath, true);
    }
    finally
    {
      if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
    }
  }

  private static bool HaveMatchingDirectoryAccess(string targetDirectory, string stagingDirectory)
  {
    try
    {
      const AccessControlSections section = AccessControlSections.Access;
      string target = new DirectoryInfo(targetDirectory).GetAccessControl(section).GetSecurityDescriptorSddlForm(section);
      string staged = new DirectoryInfo(stagingDirectory).GetAccessControl(section).GetSecurityDescriptorSddlForm(section);
      return target.Equals(staged, StringComparison.Ordinal);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
    {
      // FAT/exFAT do not support persistent ACLs; otherwise fall back to copying.
      try
      {
        string format = new DriveInfo(Path.GetPathRoot(targetDirectory)!).DriveFormat;
        return format is "FAT" or "FAT32" || format.Equals("exFAT", StringComparison.OrdinalIgnoreCase);
      }
      catch (Exception driveError) when (driveError is IOException or UnauthorizedAccessException or ArgumentException)
      {
        return false;
      }
    }
  }

  private static bool HasRedirectedDirectory(string targetRoot, string targetDirectory)
  {
    for (var directory = new DirectoryInfo(targetDirectory);
      !directory.FullName.Equals(targetRoot, StringComparison.OrdinalIgnoreCase);
      directory = directory.Parent ?? throw new IOException("Каталог замены находится вне установки."))
    {
      if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return true;
    }
    return false;
  }

  private static IReadOnlyList<Exception> Rollback(IEnumerable<BackupRecord> touchedFiles)
  {
    var errors = new List<Exception>();
    foreach (BackupRecord record in touchedFiles.Reverse())
    {
      try
      {
        if (record.Existed && record.BackupPath is not null && File.Exists(record.BackupPath))
        {
          Directory.CreateDirectory(Path.GetDirectoryName(record.TargetPath)!);
          File.Copy(record.BackupPath, record.TargetPath, true);
        }
        else if (!record.Existed && File.Exists(record.TargetPath))
        {
          File.Delete(record.TargetPath);
        }
      }
      catch (Exception ex)
      {
        errors.Add(new IOException($"Не удалось восстановить {record.TargetPath}.", ex));
      }
    }

    return errors;
  }

  private static void WriteBackupMetadata(
    string backupDirectory,
    ApplicationVersionInfo currentVersion,
    UpdateManifest manifest,
    IReadOnlyCollection<UpdateFileEntry> changedFiles,
    IReadOnlyCollection<string> obsoleteFiles)
  {
    var metadata = new
    {
      CreatedAt = DateTimeOffset.Now,
      PreviousVersion = currentVersion.Version,
      PreviousBuildIdentifier = currentVersion.BuildIdentifier,
      TargetVersion = manifest.Version,
      TargetBuildIdentifier = manifest.BuildIdentifier,
      ReplacedFiles = changedFiles.Select(file => file.Path).ToArray(),
      RemovedFiles = obsoleteFiles,
    };
    File.WriteAllText(
      Path.Combine(backupDirectory, "backup-manifest.json"),
      JsonSerializer.Serialize(metadata, JsonOptions));
  }

  private static void WriteJsonAtomically<T>(string path, T value, bool overwrite = true)
  {
    string temporaryPath = path + $".{Guid.NewGuid():N}.tmp";
    try
    {
      File.WriteAllText(temporaryPath, JsonSerializer.Serialize(value, JsonOptions));
      File.Move(temporaryPath, path, overwrite);
    }
    finally
    {
      if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
    }
  }

  private static string CreateBackupDirectory(string targetRoot, string oldVersion, string newVersion)
  {
    string safeOld = SanitizeFileName(oldVersion);
    string safeNew = SanitizeFileName(newVersion);
    string basePath = Path.Combine(
      targetRoot,
      "UpdateBackups",
      $"{DateTime.Now:yyyyMMdd_HHmmss}_{safeOld}_to_{safeNew}");
    string candidate = basePath;
    for (int suffix = 2; Directory.Exists(candidate); suffix++)
    {
      candidate = $"{basePath}_{suffix}";
    }

    return candidate;
  }

  private static string SanitizeFileName(string value)
  {
    foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
    return value;
  }

  private static void EnsureWritable(string targetRoot)
  {
    string probe = Path.Combine(targetRoot, $".write-probe-{Guid.NewGuid():N}");
    try
    {
      File.WriteAllText(probe, string.Empty);
    }
    catch (UnauthorizedAccessException ex)
    {
      throw new UnauthorizedAccessException(
        "Нет прав на изменение каталога AskMkiM. Выберите установку, доступную текущему пользователю.", ex);
    }
    finally
    {
      if (File.Exists(probe)) File.Delete(probe);
    }
  }

  private static void TryDeleteDirectory(string path)
  {
    try
    {
      if (Directory.Exists(path)) Directory.Delete(path, true);
    }
    catch
    {
      // Остаток временного каталога не влияет на установленную версию.
    }
  }
}
