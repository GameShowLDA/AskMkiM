using Ask.Core.Services.Extensions;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Ask.Engine.ControlCommandAnalyser.Testing;

public sealed record TranslationExpectedDiagnostic(string? Code, int LineNumber, bool IsWarning);
public sealed record TranslationRmPair(string OkPoint, string AskInput, string? Synonym = null, int? PartNumber = null);
public sealed record TranslationTestCase(Guid Id, string Name, string Source,
  TranslationExpectedDiagnostic[]? Expected = null, TranslationRmPair[]? ExpectedRmPairs = null);
public enum TranslationTestStatus { Passed, Mismatch, NoExpectation, Error }
public sealed record TranslationTestResult(TranslationTestCase TestCase, TranslationTestStatus Status,
  IReadOnlyList<SourceDiagnostic> Diagnostics, string? Error = null, IReadOnlyList<TranslationRmPair>? RmPairs = null);

/// <summary>Versioned APKTT test packages; kept separate from runnable control-program archives.</summary>
public static class TranslationTestCatalog
{
  public const string Extension = ".apktt";
  private const int MaxCases = 4000;
  private const int MaxEntryBytes = 2 * 1024 * 1024;
  private const int MaxTotalBytes = 64 * 1024 * 1024;
  private const string ManifestName = "manifest.json";
  private const string Kind = "ask.translation-tests";
  private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
  public static IReadOnlyList<string> Commands { get; } = Array.AsReadOnly(Enum.GetValues<OrganizationalComands>()
    .Select(command => command.GetCommandOrganizationalInfo()?.DisplayName)
    .Concat(Enum.GetValues<MeasurementTypeCommand>().Select(command => command.GetCommandDisplayInfo()?.DisplayName))
    .OfType<string>()
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .Where(CommandTranslationManager.IsSupportedMnemonic)
    .OrderBy(command => command, StringComparer.Ordinal)
    .ToArray());

  public static IReadOnlyList<TranslationTestCase> Read(string root, string command)
  {
    string path = PackagePath(root, command);
    if (!File.Exists(path)) return [];
    using var zip = ZipFile.OpenRead(path);
    if (zip.Entries.Count > MaxCases + 1 || zip.Entries.Sum(entry => entry.Length) > MaxTotalBytes)
      throw new InvalidDataException("Превышен размер набора автотестов.");
    var entries = zip.Entries.ToDictionary(entry => entry.FullName, StringComparer.OrdinalIgnoreCase);
    if (!entries.TryGetValue(ManifestName, out var manifestEntry))
      throw new InvalidDataException("В APKTT нет манифеста.");
    var manifest = JsonSerializer.Deserialize<Manifest>(ReadEntry(manifestEntry), JsonOptions);
    if (manifest == null || manifest.Kind != Kind || manifest.Version != 1 ||
        !string.Equals(manifest.Command, command, StringComparison.OrdinalIgnoreCase) ||
        manifest.Cases == null || manifest.Cases.Length > MaxCases || entries.Count != manifest.Cases.Length + 1)
      throw new InvalidDataException("Неизвестный формат APKTT или команда не соответствует имени архива.");

    var seen = new HashSet<Guid>();
    return manifest.Cases.Select(item =>
    {
      if (item == null || item.Id == Guid.Empty || !seen.Add(item.Id) || string.IsNullOrWhiteSpace(item.Name) ||
          !entries.TryGetValue(SourceEntry(item.Id), out var source))
        throw new InvalidDataException("В APKTT есть неполный или повторяющийся сценарий.");
      ValidateExpectation(item.Expected);
      return new TranslationTestCase(item.Id, item.Name, ReadEntry(source), item.Expected, item.ExpectedRmPairs);
    }).ToArray();
  }

  public static void Save(string root, string command, IReadOnlyList<TranslationTestCase> cases)
  {
    string path = PackagePath(root, command);
    if (cases.Count > MaxCases || cases.Any(c => c.Id == Guid.Empty || string.IsNullOrWhiteSpace(c.Name)) ||
        cases.Select(c => c.Id).Distinct().Count() != cases.Count)
      throw new InvalidDataException("Недопустимое количество сценариев или повтор идентификаторов.");

    foreach (var item in cases) ValidateExpectation(item.Expected);
    string manifest = JsonSerializer.Serialize(new Manifest(Kind, 1, command,
      cases.Select(item => new CaseManifest(item.Id, item.Name, item.Expected, item.ExpectedRmPairs)).ToArray()), JsonOptions);
    if (cases.Sum(item => (long)Utf8.GetByteCount(item.Source)) + Utf8.GetByteCount(manifest) > MaxTotalBytes)
      throw new InvalidDataException("Превышен размер набора автотестов.");

    Directory.CreateDirectory(root);
    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
      {
        foreach (var item in cases) WriteEntry(zip, SourceEntry(item.Id), item.Source);
        WriteEntry(zip, ManifestName, manifest);
      }
      File.Move(temp, path, overwrite: true);
    }
    finally
    {
      File.Delete(temp);
    }
  }

  public static TranslationTestResult Run(TranslationTestCase item, CancellationToken token = default, string? command = null)
  {
    try
    {
      token.ThrowIfCancellationRequested();
      if (string.IsNullOrWhiteSpace(item.Source))
        throw new InvalidDataException("Исходный текст программы пуст.");
      bool isRm = item.ExpectedRmPairs != null || string.Equals(command, "РМ", StringComparison.OrdinalIgnoreCase);
      TranslationRmPair[]? rmPairs = isRm ? [] : null;
      var analyzer = isRm ? CommandTranslationManager.CreateRmRegressionAnalyzer() : new CommandTranslationManager();
      var diagnostics = analyzer.AnalyzeSourceCore(item.Source, !isRm ? null : models =>
      {
        rmPairs = models.OfType<Model.RmCommandModel>().SelectMany(model => model.Pairs)
          .Select(pair => new TranslationRmPair(pair.OkPoint, pair.AskInput, pair.Synonym, pair.PartNumber)).ToArray();
      }, token);
      if (item.Expected == null && item.ExpectedRmPairs == null)
        return new(item, TranslationTestStatus.NoExpectation, diagnostics, RmPairs: rmPairs);

      bool diagnosticsMatch = item.Expected == null || Sort(item.Expected).SequenceEqual(Sort(ToExpected(diagnostics)));
      bool rmMatches = item.ExpectedRmPairs == null || item.ExpectedRmPairs.SequenceEqual(rmPairs!);
      return new(item, diagnosticsMatch && rmMatches ? TranslationTestStatus.Passed : TranslationTestStatus.Mismatch, diagnostics, RmPairs: rmPairs);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      return new(item, TranslationTestStatus.Error, [], ex.Message);
    }
  }

  public static TranslationExpectedDiagnostic[] ToExpected(IEnumerable<SourceDiagnostic> diagnostics) =>
    diagnostics.Select(d => new TranslationExpectedDiagnostic(d.Code, d.LineNumber, d.IsWarning)).ToArray();

  private static string PackagePath(string root, string command)
  {
    string valid = Commands.FirstOrDefault(item => string.Equals(item, command, StringComparison.OrdinalIgnoreCase))
      ?? throw new ArgumentException("Неизвестная команда.", nameof(command));
    return Path.Combine(root, valid + Extension);
  }

  private static string SourceEntry(Guid id) => "cases/" + id.ToString("N") + ".pkw";

  private static string ReadEntry(ZipArchiveEntry entry)
  {
    if (entry.Length > MaxEntryBytes) throw new InvalidDataException("Запись APKTT превышает допустимый размер.");
    using var stream = entry.Open();
    using var buffer = new MemoryStream();
    var chunk = new byte[8192];
    for (int read; (read = stream.Read(chunk)) > 0;)
    {
      if (buffer.Length + read > MaxEntryBytes) throw new InvalidDataException("Запись APKTT превышает допустимый размер.");
      buffer.Write(chunk, 0, read);
    }
    return Utf8.GetString(buffer.ToArray());
  }

  private static void WriteEntry(ZipArchive zip, string name, string text)
  {
    if (Utf8.GetByteCount(text) > MaxEntryBytes) throw new InvalidDataException("Запись APKTT превышает допустимый размер.");
    using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), Utf8);
    writer.Write(text);
  }

  private static void ValidateExpectation(TranslationExpectedDiagnostic[]? expected)
  {
    if (expected?.Any(item => item == null || item.LineNumber < 1) == true)
      throw new InvalidDataException("У диагностики эталона должен быть номер строки от 1.");
  }

  private static IOrderedEnumerable<TranslationExpectedDiagnostic> Sort(IEnumerable<TranslationExpectedDiagnostic> diagnostics) =>
    diagnostics.OrderBy(item => item.LineNumber).ThenBy(item => item.Code, StringComparer.Ordinal).ThenBy(item => item.IsWarning);

  private sealed record Manifest(string Kind, int Version, string Command, CaseManifest[] Cases);
  private sealed record CaseManifest(Guid Id, string Name, TranslationExpectedDiagnostic[]? Expected, TranslationRmPair[]? ExpectedRmPairs);
}
