using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using System.Globalization;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Ask.Engine.ControlCommandAnalyser.Testing;

public sealed record TranslationExpectedDiagnostic(string? Code, int LineNumber, bool IsWarning);
public sealed record TranslationRmPair(string OkPoint, string AskInput, string? Synonym = null, int? PartNumber = null);
public sealed record TranslationSiSnapshot(double? Voltage, double? Resistance, double? Time, string Keys, string? Scheme);
public sealed record TranslationPiSnapshot(string Mode, double? Voltage, double? Time, string Keys,
  double? Primary, string? Alternatives, string? Scheme, TranslationSiSnapshot? Insulation);
public sealed record TranslationBpSnapshot(string Command, string Operand, int? TargetLine, string? TargetMnemonic, string? Direction, bool GeneratedTarget = false);
public sealed record TranslationTestCase(Guid Id, string Name, string Source,
  TranslationExpectedDiagnostic[]? Expected = null, TranslationRmPair[]? ExpectedRmPairs = null, TranslationSiSnapshot[]? ExpectedSi = null, int? ExpectedErrorLine = null, TranslationPiSnapshot[]? ExpectedPi = null, TranslationBpSnapshot[]? ExpectedBp = null);
public enum TranslationTestStatus { Passed, Mismatch, NoExpectation, Error }
public sealed record TranslationTestResult(TranslationTestCase TestCase, TranslationTestStatus Status,
  IReadOnlyList<SourceDiagnostic> Diagnostics, string? Error = null, IReadOnlyList<TranslationRmPair>? RmPairs = null, IReadOnlyList<TranslationSiSnapshot>? Si = null, IReadOnlyList<TranslationPiSnapshot>? Pi = null, IReadOnlyList<TranslationBpSnapshot>? Bp = null);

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
    if (manifest == null || manifest.Kind != Kind || manifest.Version is not (1 or 2 or 3 or 4) ||
        !string.Equals(manifest.Command, command, StringComparison.OrdinalIgnoreCase) ||
        manifest.Cases == null || manifest.Cases.Length > MaxCases || entries.Count != manifest.Cases.Length + 1)
      throw new InvalidDataException("Неизвестный формат APKTT или команда не соответствует имени архива.");

    var seen = new HashSet<Guid>();
    return manifest.Cases.Select(item =>
    {
      if (item == null || item.Id == Guid.Empty || !seen.Add(item.Id) || string.IsNullOrWhiteSpace(item.Name) ||
          !entries.TryGetValue(SourceEntry(item.Id), out var source))
        throw new InvalidDataException("В APKTT есть неполный или повторяющийся сценарий.");
      ValidateExpectation(item.Expected, item.ExpectedErrorLine);
      return new TranslationTestCase(item.Id, item.Name, ReadEntry(source), item.Expected, item.ExpectedRmPairs, item.ExpectedSi, item.ExpectedErrorLine, item.ExpectedPi, item.ExpectedBp);
    }).ToArray();
  }

  public static void Save(string root, string command, IReadOnlyList<TranslationTestCase> cases)
  {
    string path = PackagePath(root, command);
    if (cases.Count > MaxCases || cases.Any(c => c.Id == Guid.Empty || string.IsNullOrWhiteSpace(c.Name)) ||
        cases.Select(c => c.Id).Distinct().Count() != cases.Count)
      throw new InvalidDataException("Недопустимое количество сценариев или повтор идентификаторов.");

    foreach (var item in cases) ValidateExpectation(item.Expected, item.ExpectedErrorLine);
    int version = cases.Any(item => item.ExpectedBp != null) ? 4
      : cases.Any(item => item.ExpectedPi != null) ? 3
      : cases.Any(item => item.ExpectedSi != null || item.ExpectedErrorLine != null) ? 2 : 1;
    string manifest = JsonSerializer.Serialize(new Manifest(Kind, version, command,
      cases.Select(item => new CaseManifest(item.Id, item.Name, item.Expected, item.ExpectedRmPairs, item.ExpectedSi, item.ExpectedErrorLine, item.ExpectedPi, item.ExpectedBp)).ToArray()), JsonOptions);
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
      bool isSi = item.ExpectedSi != null || string.Equals(command, "СИ", StringComparison.OrdinalIgnoreCase);
      bool isPi = item.ExpectedPi != null || string.Equals(command, "ПИ", StringComparison.OrdinalIgnoreCase);
      bool isBp = item.ExpectedBp != null || string.Equals(command, "БП", StringComparison.OrdinalIgnoreCase);
      TranslationBpSnapshot[]? bp = isBp ? [] : null;
      TranslationPiSnapshot[]? pi = isPi ? [] : null;
      TranslationRmPair[]? rmPairs = isRm ? [] : null;
      TranslationSiSnapshot[]? si = isSi ? [] : null;
      var analyzer = isPi ? CommandTranslationManager.CreatePiRegressionAnalyzer() : isSi ? CommandTranslationManager.CreateSiRegressionAnalyzer() : isRm || isBp ? CommandTranslationManager.CreateRmRegressionAnalyzer() : new CommandTranslationManager();
      var diagnostics = analyzer.AnalyzeSourceCore(item.Source, !isRm && !isSi && !isPi && !isBp ? null : models =>
      {
        if (isRm) rmPairs = models.OfType<Model.RmCommandModel>().SelectMany(model => model.Pairs)
          .Select(pair => new TranslationRmPair(pair.OkPoint, pair.AskInput, pair.Synonym, pair.PartNumber)).ToArray();
        if (isSi) si = models.OfType<Model.SiCommandModel>().Select(CaptureSi).ToArray();
        if (isBp) bp = CaptureBp(models);
        if (isPi) pi = models.OfType<Model.PiCommandModel>().Select(model =>
          new TranslationPiSnapshot(model.VoltageType.ToString(), model.Voltage, model.Time, CaptureKeys(model.AlgorithmKey),
            model.VoltageOptions?.Primary, model.VoltageOptions == null ? null :
              string.Join(";", model.VoltageOptions.Alternatives.Select(value => value.ToString("R", CultureInfo.InvariantCulture))),
            CaptureScheme(model.Scheme), model.SiCommand == null ? null : CaptureSi(model.SiCommand))).ToArray();
      }, token, includeGeneratedModels: isBp);
      if (item.Expected == null && item.ExpectedRmPairs == null && item.ExpectedSi == null && item.ExpectedErrorLine == null && item.ExpectedPi == null && item.ExpectedBp == null)
        return new(item, TranslationTestStatus.NoExpectation, diagnostics, RmPairs: rmPairs, Si: si, Pi: pi, Bp: bp);

      bool diagnosticsMatch = item.Expected == null || Sort(item.Expected).SequenceEqual(Sort(ToExpected(diagnostics)));
      bool rmMatches = item.ExpectedRmPairs == null || item.ExpectedRmPairs.SequenceEqual(rmPairs!);
      return new(item, diagnosticsMatch && rmMatches && (item.ExpectedErrorLine == null || diagnostics.Any(d => !d.IsWarning && d.LineNumber == item.ExpectedErrorLine)) && (item.ExpectedSi == null || item.ExpectedSi.SequenceEqual(si!)) && (item.ExpectedPi == null || item.ExpectedPi.SequenceEqual(pi!)) && (item.ExpectedBp == null || item.ExpectedBp.SequenceEqual(bp!)) ? TranslationTestStatus.Passed : TranslationTestStatus.Mismatch, diagnostics, RmPairs: rmPairs, Si: si, Pi: pi, Bp: bp);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      return new(item, TranslationTestStatus.Error, [], ex.Message);
    }
  }

  private static TranslationBpSnapshot[] CaptureBp(IReadOnlyList<Ask.Core.Shared.DTO.Executor.BaseCommandModel> models)
  {
    // The automatic ВШ can be a real target too, despite having no source line.
    var labels = new Dictionary<string, (Ask.Core.Shared.DTO.Executor.BaseCommandModel Model, int Index)>(StringComparer.Ordinal);
    for (int i = 0; i < models.Count; i++)
      if (models[i] is not UnknownCommandModel)
        labels.TryAdd(models[i].CommandNumber, (models[i], i));

    var snapshots = new List<TranslationBpSnapshot>();
    for (int i = 0; i < models.Count; i++)
    {
      if (models[i] is not Model.BpCommandModel jump) continue;
      if (jump.Errors.Count != 0 || !labels.TryGetValue(jump.TargetLabel, out var target))
      {
        snapshots.Add(new(jump.CommandNumber, jump.TargetLabel, null, null, null));
        continue;
      }

      bool generated = target.Model is Model.VshCommandModel &&
        target.Model.Warnings.Any(warning => warning.CodeString == nameof(WarningCode.Gen_VshCommandAddedAutomatically));
      snapshots.Add(new(jump.CommandNumber, jump.TargetLabel, generated ? null : target.Model.StartLineNumber,
        target.Model.Mnemonic, target.Index < i ? "Backward" : "Forward", generated));
    }
    return snapshots.ToArray();
  }

  private static TranslationSiSnapshot CaptureSi(Model.SiCommandModel model) =>
    new(model.Voltage, model.Resistance, model.Time, CaptureKeys(model.AlgorithmKey), CaptureScheme(model.Scheme));

  private static string CaptureKeys(IEnumerable<string> keys) => string.Join(",", keys.Order(StringComparer.Ordinal));

  private static string? CaptureScheme(SchemeModel? scheme) => scheme == null ? null :
    string.Join(" | ", scheme.GroupModels.Select(group => string.Join(" # ", group.ChainModels.Select(chain =>
      string.Join(",", chain.PointModels.Select(point => point.Mnemonic))))));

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

  private static void ValidateExpectation(TranslationExpectedDiagnostic[]? expected, int? expectedErrorLine)
  {
    if (expectedErrorLine is <= 0 || expected?.Any(item => item == null || item.LineNumber < 1) == true)
      throw new InvalidDataException("У диагностики эталона должен быть номер строки от 1.");
  }

  private static IOrderedEnumerable<TranslationExpectedDiagnostic> Sort(IEnumerable<TranslationExpectedDiagnostic> diagnostics) =>
    diagnostics.OrderBy(item => item.LineNumber).ThenBy(item => item.Code, StringComparer.Ordinal).ThenBy(item => item.IsWarning);

  private sealed record Manifest(string Kind, int Version, string Command, CaseManifest[] Cases);
  private sealed record CaseManifest(Guid Id, string Name, TranslationExpectedDiagnostic[]? Expected, TranslationRmPair[]? ExpectedRmPairs, TranslationSiSnapshot[]? ExpectedSi, int? ExpectedErrorLine, TranslationPiSnapshot[]? ExpectedPi, TranslationBpSnapshot[]? ExpectedBp);
}
