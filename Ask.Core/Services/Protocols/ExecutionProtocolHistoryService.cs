using Ask.Core.Services.App;
using Ask.Core.Services.FilesUtility;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.Core.Shared.Metadata.Static;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text;

namespace Ask.Core.Services.Protocols;

/// <summary>Содержимое архива одного запуска после расшифровки.</summary>
public sealed record ExecutionRunArchiveContent(
  string MetadataJson,
  string? ControlProgramText,
  string? InputParametersText,
  string ExecutionProtocolText,
  string? InspectionProtocolText);

/// <summary>
/// Предоставляет методы для сохранения протоколов выполнения в общий каталог истории.
/// </summary>
public static class ExecutionProtocolHistoryService
{
  private const string DefaultProtocolName = "protocol";
  private const long MaximumArchiveEntryBytes = 128L * 1024 * 1024;
  private static readonly UTF8Encoding Utf8NoBom = new(false);

  /// <summary>Читает расшифрованное содержимое архива одного запуска.</summary>
  public static ExecutionRunArchiveContent ReadRunArchive(string archivePath)
  {
    if (!string.Equals(Path.GetExtension(archivePath), ProtocolFileExtensions.RunArchive, StringComparison.OrdinalIgnoreCase))
      throw new InvalidDataException("Файл не является архивом запуска ASK.");
    if (!FileEncryptionManager.IsFileEncrypted(archivePath))
      throw new InvalidDataException("Архив запуска не зашифрован или имеет неподдерживаемый формат.");

    byte[] archiveBytes = FileEncryptionManager.ReadEncryptedFileBytes(archivePath);
    using var archiveStream = new MemoryStream(archiveBytes, writable: false);
    using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
    if (archive.Entries.Count is < 3 or > 4 || archive.Entries.Any(entry => entry.Length > MaximumArchiveEntryBytes))
      throw new InvalidDataException("Состав архива запуска не соответствует формату.");

    string metadata = ReadRequiredEntry(archive, "metadata.json");
    using (var json = JsonDocument.Parse(metadata))
    {
      if (!json.RootElement.TryGetProperty("SchemaVersion", out var version)
          || version.GetInt32() != 1)
        throw new InvalidDataException("Версия формата архива запуска не поддерживается.");
    }

    var program = archive.GetEntry("program.opk");
    var parameters = archive.GetEntry("input-parameters.txt");
    if ((program == null) == (parameters == null))
      throw new InvalidDataException("В архиве должен быть исходник программы контроля или снимок параметров.");

    var traceEntry = archive.Entries.SingleOrDefault(entry =>
      string.Equals(Path.GetExtension(entry.FullName), ProtocolFileExtensions.Trace, StringComparison.OrdinalIgnoreCase));
    if (traceEntry == null)
      throw new InvalidDataException("В архиве отсутствует протокол выполнения.");

    var inspectionEntry = archive.Entries.SingleOrDefault(entry =>
      ProtocolFileExtensions.IsSummary(Path.GetExtension(entry.FullName)));

    return new ExecutionRunArchiveContent(
      metadata,
      program == null ? null : ReadEntry(program),
      parameters == null ? null : ReadEntry(parameters),
      ReadEntry(traceEntry),
      inspectionEntry == null ? null : ReadEntry(inspectionEntry));
  }

  /// <summary>Читает метаданные и проверяет наличие протоколов по записям архива.</summary>
  public static (string MetadataJson, bool HasExecution, bool HasInspection) ReadRunArchiveMetadata(string archivePath)
  {
    if (!string.Equals(Path.GetExtension(archivePath), ProtocolFileExtensions.RunArchive, StringComparison.OrdinalIgnoreCase))
      throw new InvalidDataException("Файл не является архивом запуска ASK.");
    if (!FileEncryptionManager.IsFileEncrypted(archivePath))
      throw new InvalidDataException("Архив запуска не зашифрован или имеет неподдерживаемый формат.");

    byte[] archiveBytes = FileEncryptionManager.ReadEncryptedFileBytes(archivePath);
    using var archiveStream = new MemoryStream(archiveBytes, writable: false);
    using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
    var entry = archive.GetEntry("metadata.json")
      ?? throw new InvalidDataException("В архиве отсутствуют метаданные запуска.");
    if (entry.Length > 1024 * 1024)
      throw new InvalidDataException("Размер метаданных запуска превышает допустимый.");
    string metadata = ReadEntry(entry);
    using var json = JsonDocument.Parse(metadata);
    if (!json.RootElement.TryGetProperty("SchemaVersion", out var version) || version.GetInt32() != 1)
      throw new InvalidDataException("Версия формата архива запуска не поддерживается.");
    bool hasExecution = archive.Entries.Any(entry =>
      string.Equals(Path.GetExtension(entry.FullName), ProtocolFileExtensions.Trace, StringComparison.OrdinalIgnoreCase));
    bool hasInspection = archive.Entries.Any(entry =>
      entry.Length > 0 && ProtocolFileExtensions.IsSummary(Path.GetExtension(entry.FullName)));
    return (metadata, hasExecution, hasInspection);
  }

  private static string ReadRequiredEntry(ZipArchive archive, string entryName)
  {
    var entry = archive.GetEntry(entryName)
      ?? throw new InvalidDataException($"В архиве отсутствует файл {entryName}.");
    return ReadEntry(entry);
  }

  private static string ReadEntry(ZipArchiveEntry entry)
  {
    using var stream = entry.Open();
    using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
    return reader.ReadToEnd();
  }

  /// <summary>Сохраняет архив запуска вместе с исходными данными и протоколами.</summary>
  public static async Task<string> SaveRunArchiveAsync(
    string? protocolName,
    IEnumerable<ShowMessageModel> messages,
    ExecutionProtocolEnvironmentSnapshot? environment,
    IReadOnlyList<ExecutionLogEntry>? logs,
    string? inspectionText,
    CheckType checkType,
    DateTime startedAt,
    TimeSpan duration,
    string? controlProgramSource,
    IReadOnlyList<string> inputParameters,
    string? controlObjectCode,
    string? controlObjectName,
    string completionStatus)
  {
    string historyDirectory = GetHistoryDirectory();
    string dateDirectory = Path.Combine(historyDirectory, DateTime.Now.ToString("yyyy-MM-dd"));
    Directory.CreateDirectory(dateDirectory);

    string? extension = Path.GetExtension(protocolName);
    string? runName = ProtocolFileExtensions.IsProtocol(extension)
      || string.Equals(extension, ProtocolFileExtensions.RunArchive, StringComparison.OrdinalIgnoreCase)
      ? Path.GetFileNameWithoutExtension(protocolName)
      : protocolName;
    string baseName = GetSafeBaseName(runName);
    string archivePath = BuildUniqueFilePath(dateDirectory, baseName, ProtocolFileExtensions.RunArchive);
    string temporaryPath = Path.Combine(dateDirectory, $".{Guid.NewGuid():N}.tmp");

    try
    {
      using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
      using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false))
      {
        string sourceEntryName;
        if (checkType == CheckType.ControlProgram)
        {
          sourceEntryName = "program.opk";
          WriteEntry(archive, sourceEntryName, controlProgramSource ?? string.Empty);
        }
        else
        {
          sourceEntryName = "input-parameters.txt";
          WriteEntry(archive, sourceEntryName, string.Join(Environment.NewLine, inputParameters));
        }

        var traceEntry = archive.CreateEntry($"{baseName}{ProtocolFileExtensions.Trace}", CompressionLevel.SmallestSize);
        await using (var entryStream = traceEntry.Open())
        await using (var writer = new StreamWriter(entryStream, Utf8NoBom))
        {
          foreach (string line in ExecutionProtocolDiagnosticFormatter.FormatProtocolForStorage(messages, environment, logs))
            await writer.WriteLineAsync(line);
        }

        string? inspectionExtension = null;
        if (!string.IsNullOrWhiteSpace(inspectionText))
        {
          inspectionExtension = checkType == CheckType.ControlProgram
            ? ProtocolFileExtensions.Report
            : ProtocolFileExtensions.Result;
          var buildInfo = ApplicationBuildInfo.Current;
          var lines = new[]
          {
            $"Версия ПО: {buildInfo.BuildIdentifier}",
            $"Ревизия ПО: {buildInfo.GitCommit}{(buildInfo.IsDirty ? " (изменённая рабочая копия)" : string.Empty)}",
            string.Empty
          }.Concat(inspectionText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
          var inspectionEntry = archive.CreateEntry($"{baseName}{inspectionExtension}", CompressionLevel.SmallestSize);
          await using var entryStream = inspectionEntry.Open();
          await using var writer = new StreamWriter(entryStream, Utf8NoBom);
          foreach (string line in lines) await writer.WriteLineAsync(line);
        }

        var metadata = new
        {
          SchemaVersion = 1,
          Name = baseName,
          ProcessName = environment?.ProcessName ?? baseName,
          CheckType = checkType.ToString(),
          Mode = environment?.Mode,
          StartedAt = startedAt == default ? environment?.CapturedAt ?? DateTime.Now : startedAt,
          FinishedAt = environment?.CapturedAt ?? DateTime.Now,
          Duration = duration.ToString("c"),
          CompletionStatus = completionStatus,
          ControlObjectCode = controlObjectCode,
          ControlObjectName = controlObjectName,
          SourceEntry = sourceEntryName,
          ExecutionProtocolEntry = $"{baseName}{ProtocolFileExtensions.Trace}",
          InspectionProtocolEntry = inspectionExtension == null ? null : $"{baseName}{inspectionExtension}",
          ApplicationVersion = environment?.ApplicationVersion ?? ApplicationBuildInfo.Current.BuildIdentifier
        };
        WriteEntry(archive, "metadata.json", JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }));
      }

      FileEncryptionManager.EncryptFile(temporaryPath);
      File.Move(temporaryPath, archivePath);
      return Path.GetFullPath(archivePath);
    }
    finally
    {
      if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
    }
  }

  private static void WriteEntry(ZipArchive archive, string entryName, string content)
  {
    var entry = archive.CreateEntry(entryName, CompressionLevel.SmallestSize);
    using var stream = entry.Open();
    using var writer = new StreamWriter(stream, Utf8NoBom);
    writer.Write(content);
  }

  /// <summary>
  /// Сохраняет протокол выполнения в общий каталог истории,
  /// шифрует сохранённый файл и возвращает путь к нему.
  /// </summary>
  /// <param name="protocolName">Имя протокола.</param>
  /// <param name="messages">Коллекция сообщений, формирующих содержимое протокола.</param>
  /// <returns>
  /// Полный путь к сохранённому и зашифрованному файлу протокола.
  /// </returns>
  public static async Task<string> SaveAsync(
    string? protocolName,
    IEnumerable<ShowMessageModel> messages,
    ExecutionProtocolEnvironmentSnapshot? environment = null,
    IReadOnlyList<ExecutionLogEntry>? logs = null)
  {
    var lines = ExecutionProtocolDiagnosticFormatter.FormatProtocolForStorage(messages, environment, logs);

    return await SaveLinesAsync(protocolName, lines, ProtocolFileExtensions.Trace);
  }

  /// <summary>
  /// Сохраняет итоговый протокол рядом с протоколом выполнения.
  /// </summary>
  /// <param name="protocolName">Имя протокола.</param>
  /// <param name="protocolText">Текст итогового протокола.</param>
  /// <param name="checkType">Тип завершённой проверки.</param>
  /// <param name="executionProtocolPath">Путь к связанному протоколу выполнения.</param>
  /// <returns>Полный путь к сохранённому и зашифрованному файлу итогового протокола.</returns>
  public static Task<string> SaveInspectionAsync(
    string? protocolName,
    string protocolText,
    CheckType checkType,
    string? executionProtocolPath = null)
  {
    var buildInfo = ApplicationBuildInfo.Current;
    var lines = new[]
      {
        $"Версия ПО: {buildInfo.BuildIdentifier}",
        $"Ревизия ПО: {buildInfo.GitCommit}{(buildInfo.IsDirty ? " (изменённая рабочая копия)" : string.Empty)}",
        string.Empty
      }
      .Concat(protocolText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));

    string extension = checkType == CheckType.ControlProgram
      ? ProtocolFileExtensions.Report
      : ProtocolFileExtensions.Result;

    string? inspectionProtocolPath = string.IsNullOrWhiteSpace(executionProtocolPath)
      ? null
      : Path.ChangeExtension(executionProtocolPath, extension);

    return SaveLinesAsync(protocolName, lines, extension, inspectionProtocolPath);
  }

  /// <summary>
  /// Возвращает абсолютный путь к каталогу хранения протоколов выполнения.
  /// </summary>
  /// <returns>Абсолютный путь к каталогу <c>History</c>.</returns>
  public static string GetHistoryDirectory() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", FileLocations.DataSaveDirectory));

  /// <summary>
  /// Возвращает путь к последнему сохранённому протоколу
  /// из каталога истории.
  /// </summary>
  /// <returns>
  /// Полный путь к последнему сохранённому протоколу
  /// либо <see langword="null"/>, если протоколы отсутствуют.
  /// </returns>
  public static string? ResolveLatestProtocolPath()
  {
    string historyDirectory = GetHistoryDirectory();
    if (!Directory.Exists(historyDirectory))
    {
      return null;
    }

    return Directory
      .EnumerateFiles(historyDirectory, "*.*", SearchOption.AllDirectories)
      .Where(static file => ProtocolFileExtensions.IsTrace(Path.GetExtension(file)))
      .OrderByDescending(File.GetLastWriteTimeUtc)
      .FirstOrDefault();
  }

  /// <summary>
  /// Формирует уникальный путь к файлу протокола в указанном каталоге.
  /// </summary>
  /// <param name="dateDirectory">Каталог, в котором будет сохранён протокол.</param>
  /// <param name="baseName">Подготовленное имя протокола без расширения файла.</param>
  /// <param name="extension">Расширение файла протокола.</param>
  /// <returns>Полный путь к файлу, не совпадающий с уже существующими файлами.</returns>
  private static string BuildUniqueFilePath(string dateDirectory, string baseName, string extension)
  {
    string timestamp = DateTime.Now.ToString("HH-mm-ss");
    string fileName = $"{baseName}_{timestamp}{extension}";
    string filePath = Path.Combine(dateDirectory, fileName);

    int copyIndex = 1;
    while (File.Exists(filePath))
    {
      fileName = $"{baseName}_{timestamp}_{copyIndex}{extension}";
      filePath = Path.Combine(dateDirectory, fileName);
      copyIndex++;
    }

    return filePath;
  }

  private static async Task<string> SaveLinesAsync(
    string? protocolName,
    IEnumerable<string> lines,
    string extension,
    string? targetPath = null)
  {
    string historyDirectory = GetHistoryDirectory();
    string dateDirectory = Path.Combine(historyDirectory, DateTime.Now.ToString("yyyy-MM-dd"));
    Directory.CreateDirectory(dateDirectory);

    string filePath = string.IsNullOrWhiteSpace(targetPath)
      ? BuildUniqueFilePath(dateDirectory, GetSafeBaseName(Path.GetFileNameWithoutExtension(protocolName)), extension)
      : Path.GetFullPath(targetPath);
    await File.WriteAllLinesAsync(filePath, lines, Utf8NoBom);
    FileEncryptionManager.EncryptFile(filePath);
    return Path.GetFullPath(filePath);
  }

  private static string GetSafeBaseName(string? name)
  {
    string baseName = SanitizeFileName(name);
    return string.IsNullOrWhiteSpace(baseName) ? DefaultProtocolName : baseName;
  }

  /// <summary>
  /// Преобразует строку в корректное имя файла,
  /// заменяя недопустимые символы символом подчёркивания.
  /// </summary>
  /// <param name="value">Исходное имя файла.</param>
  /// <returns>
  /// Строка, пригодная для использования в качестве имени файла.
  /// Если исходное значение отсутствует или содержит только пробельные символы,
  /// возвращается пустая строка.
  /// </returns>
  private static string SanitizeFileName(string? value)
  {
    if (string.IsNullOrWhiteSpace(value))
    {
      return string.Empty;
    }

    var invalidChars = Path.GetInvalidFileNameChars();
    var builder = new StringBuilder(value.Length);

    foreach (char c in value.Trim())
    {
      builder.Append(invalidChars.Contains(c) ? '_' : c);
    }

    return builder.ToString();
  }

}
