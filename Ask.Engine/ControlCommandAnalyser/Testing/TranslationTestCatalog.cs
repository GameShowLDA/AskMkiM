using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using System.Globalization;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Testing;

public sealed record TranslationExpectedDiagnostic(string? Code, int LineNumber, bool IsWarning);
public sealed record TranslationRmPair(string OkPoint, string AskInput, string? Synonym = null, int? PartNumber = null);
public sealed record TranslationSiSnapshot(double? Voltage, double? Resistance, double? Time, string Keys, string? Scheme);
public sealed record TranslationPiSnapshot(string Mode, double? Voltage, double? Time, string Keys,
  double? Primary, string? Alternatives, string? Scheme, TranslationSiSnapshot? Insulation);
public sealed record TranslationJumpSnapshot(string Command, string Operand, int? TargetLine, string? TargetMnemonic, string? Direction, bool GeneratedTarget = false);
public sealed record TranslationUpSnapshot(TranslationJumpSnapshot Jump, TranslationJumpSnapshot? ExecutionTarget);
public sealed record TranslationTextField(int CommandIndex, string Field, string? Value);
public sealed record TranslationTestCase(Guid Id, string Name, string Source,
  TranslationExpectedDiagnostic[]? Expected = null, TranslationRmPair[]? ExpectedRmPairs = null, TranslationSiSnapshot[]? ExpectedSi = null, int? ExpectedErrorLine = null, TranslationPiSnapshot[]? ExpectedPi = null, TranslationJumpSnapshot[]? ExpectedBp = null, TranslationUpSnapshot[]? ExpectedUp = null,
  TranslationTextField[]? ExpectedText = null, string? ExpectationReason = null, string? VshProfile = null);
public enum TranslationTestStatus { Passed, Mismatch, NoExpectation, Error }
public sealed record TranslationTestResult(TranslationTestCase TestCase, TranslationTestStatus Status,
  IReadOnlyList<SourceDiagnostic> Diagnostics, string? Error = null, IReadOnlyList<TranslationRmPair>? RmPairs = null, IReadOnlyList<TranslationSiSnapshot>? Si = null, IReadOnlyList<TranslationPiSnapshot>? Pi = null, IReadOnlyList<TranslationJumpSnapshot>? Bp = null, IReadOnlyList<TranslationUpSnapshot>? Up = null,
  IReadOnlyList<TranslationTextField>? TextFields = null);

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
    if (manifest == null || manifest.Kind != Kind || manifest.Version is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17) ||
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
      VshAutotestProfiles.Validate(command, item.VshProfile);
      return new TranslationTestCase(item.Id, item.Name, ReadEntry(source), item.Expected, item.ExpectedRmPairs, item.ExpectedSi, item.ExpectedErrorLine, item.ExpectedPi, item.ExpectedBp, item.ExpectedUp, item.ExpectedText, item.ExpectationReason, item.VshProfile);
    }).ToArray();
  }

  public static void Save(string root, string command, IReadOnlyList<TranslationTestCase> cases)
  {
    string path = PackagePath(root, command);
    if (cases.Count > MaxCases || cases.Any(c => c.Id == Guid.Empty || string.IsNullOrWhiteSpace(c.Name)) ||
        cases.Select(c => c.Id).Distinct().Count() != cases.Count)
      throw new InvalidDataException("Недопустимое количество сценариев или повтор идентификаторов.");

    foreach (var item in cases)
    {
      ValidateExpectation(item.Expected, item.ExpectedErrorLine);
      VshAutotestProfiles.Validate(command, item.VshProfile);
    }
    int version = cases.Any(item => item.VshProfile != null) ? 17
      : (command.Equals("ПЭ", StringComparison.OrdinalIgnoreCase) || command.Equals("ЭТ", StringComparison.OrdinalIgnoreCase))
      && cases.Any(item => item.ExpectedText != null) ? 16
      : (command.Equals("ОТ", StringComparison.OrdinalIgnoreCase) || command.Equals("ПТ", StringComparison.OrdinalIgnoreCase))
      && cases.Any(item => item.ExpectedText != null) ? 15
      : (command.Equals("ОС", StringComparison.OrdinalIgnoreCase) || command.Equals("СК", StringComparison.OrdinalIgnoreCase))
      && cases.Any(item => item.ExpectedText != null) ? 14
      : command.Equals("НЭ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 13
      : command.Equals("КЦ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 12
      : (command.Equals("КС", StringComparison.OrdinalIgnoreCase) || command.Equals("ПР", StringComparison.OrdinalIgnoreCase))
      && cases.Any(item => item.ExpectedText != null) ? 11
      : command.Equals("ИЕ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 10
      : command.Equals("ВИ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 9
      : command.Equals("ВШ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 8
      : command.Equals("ЦУ", StringComparison.OrdinalIgnoreCase) && cases.Any(item => item.ExpectedText != null) ? 7
      : cases.Any(item => item.ExpectedText != null || item.ExpectationReason != null) ? 6
      : cases.Any(item => item.ExpectedUp != null) ? 5
      : cases.Any(item => item.ExpectedBp != null) ? 4
      : cases.Any(item => item.ExpectedPi != null) ? 3
      : cases.Any(item => item.ExpectedSi != null || item.ExpectedErrorLine != null) ? 2 : 1;
    string manifest = JsonSerializer.Serialize(new Manifest(Kind, version, command,
      cases.Select(item => new CaseManifest(item.Id, item.Name, item.Expected, item.ExpectedRmPairs, item.ExpectedSi, item.ExpectedErrorLine, item.ExpectedPi, item.ExpectedBp, item.ExpectedUp, item.ExpectedText, item.ExpectationReason, item.VshProfile)).ToArray()), JsonOptions);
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
      bool isUp = item.ExpectedUp != null || string.Equals(command, "УП", StringComparison.OrdinalIgnoreCase);
      bool isOk = string.Equals(command, "ОК", StringComparison.OrdinalIgnoreCase);
      bool isSp = string.Equals(command, "СП", StringComparison.OrdinalIgnoreCase);
      bool isCu = string.Equals(command, "ЦУ", StringComparison.OrdinalIgnoreCase);
      bool isVsh = string.Equals(command, "ВШ", StringComparison.OrdinalIgnoreCase);
      VshAutotestProfiles.Validate(command, item.VshProfile);
      var vshProfile = item.VshProfile is null ? null : VshAutotestProfiles.Get(item.VshProfile);
      bool isVi = string.Equals(command, "ВИ", StringComparison.OrdinalIgnoreCase);
      bool isIe = string.Equals(command, "ИЕ", StringComparison.OrdinalIgnoreCase);
      bool isKs = string.Equals(command, "КС", StringComparison.OrdinalIgnoreCase);
      bool isPr = string.Equals(command, "ПР", StringComparison.OrdinalIgnoreCase);
      bool isKsc = string.Equals(command, "КЦ", StringComparison.OrdinalIgnoreCase);
      bool isNe = string.Equals(command, "НЭ", StringComparison.OrdinalIgnoreCase);
      bool isOc = string.Equals(command, "ОС", StringComparison.OrdinalIgnoreCase);
      bool isCk = string.Equals(command, "СК", StringComparison.OrdinalIgnoreCase);
      bool isOt = string.Equals(command, "ОТ", StringComparison.OrdinalIgnoreCase);
      bool isPt = string.Equals(command, "ПТ", StringComparison.OrdinalIgnoreCase);
      bool isPe = string.Equals(command, "ПЭ", StringComparison.OrdinalIgnoreCase);
      bool isEht = string.Equals(command, "ЭТ", StringComparison.OrdinalIgnoreCase);
      bool captureText = isPe || isEht || isOt || isPt || isOc || isCk || isNe || isKsc || isOk || isSp || isCu || isVsh || isVi || isIe || isKs || isPr;
      if (item.ExpectedText != null && !captureText)
        throw new InvalidDataException("Для сравнения текстовых полей укажите команду ОК, СП, ЦУ, ВШ, ВИ, ИЕ, КС, ПР, КЦ, НЭ, ОС, СК, ОТ, ПТ, ПЭ или ЭТ.");
      TranslationTextField[]? textFields = captureText ? [] : null;
      TranslationUpSnapshot[]? up = isUp ? [] : null;
      TranslationJumpSnapshot[]? bp = isBp ? [] : null;
      TranslationPiSnapshot[]? pi = isPi ? [] : null;
      TranslationRmPair[]? rmPairs = isRm ? [] : null;
      TranslationSiSnapshot[]? si = isSi ? [] : null;
      var convertedPe = new HashSet<Model.Pr.PrCommandModel>(ReferenceEqualityComparer.Instance);
      var analyzer = vshProfile is not null ? CommandTranslationManager.CreateVshRegressionAnalyzer(vshProfile.Inventory, vshProfile.Legacy) : isKs || isPr || isPe || isEht ? CommandTranslationManager.CreateResistanceRegressionAnalyzer(isPe ? model => convertedPe.Add(model) : null) : isIe ? CommandTranslationManager.CreateIeRegressionAnalyzer() : isVi ? CommandTranslationManager.CreateViRegressionAnalyzer() : isOt || isPt ? CommandTranslationManager.CreateBusPointsRegressionAnalyzer() : isVsh || isKsc || isNe || isOc || isCk ? CommandTranslationManager.CreateVshRegressionAnalyzer() : isPi ? CommandTranslationManager.CreatePiRegressionAnalyzer() : isSi ? CommandTranslationManager.CreateSiRegressionAnalyzer() : isRm || isBp || isUp || captureText ? CommandTranslationManager.CreateRmRegressionAnalyzer() : new CommandTranslationManager();
      var diagnostics = analyzer.AnalyzeSourceCore(item.Source, !isRm && !isSi && !isPi && !isBp && !isUp && !captureText ? null : models =>
      {
        if (isRm) rmPairs = models.OfType<Model.RmCommandModel>().SelectMany(model => model.Pairs)
          .Select(pair => new TranslationRmPair(pair.OkPoint, pair.AskInput, pair.Synonym, pair.PartNumber)).ToArray();
        if (isSi) si = models.OfType<Model.SiCommandModel>().Select(CaptureSi).ToArray();
        if (isBp) bp = CaptureBp(models);
        if (isUp) up = CaptureUp(models);
        if (isOt || isPt) textFields = CaptureBusPoints(models, isPt, capturePhysicalAddresses: vshProfile is not null).ToArray();
        if (isOc || isCk) textFields = CaptureReset(models, isCk).ToArray();
        if (isNe) textFields = CaptureNe(models).ToArray();
        if (isKsc) textFields = CaptureKsc(models).ToArray();
        if (isOk) textFields = models.OfType<Model.OkCommandModel>().SelectMany(CaptureOk).ToArray();
        if (isSp) textFields = models.OfType<Model.CpCommandModel>().SelectMany(CaptureSp).ToArray();
        if (isPe)
        {
          var peModels = models.OfType<Model.Pr.PrCommandModel>().Where(convertedPe.Contains).ToArray();
          textFields = CaptureResistance(peModels, false, showMnemonic: true).ToArray();
        }
        if (isEht) textFields = CaptureEht(models).ToArray();
        if (isKs || isPr) textFields = CaptureResistance(models, isKs).ToArray();
        if (isIe) textFields = CaptureIe(models).ToArray();
        if (isVi) textFields = CaptureVi(models).ToArray();
        if (isVsh) textFields = CaptureVsh(models, vshProfile?.Legacy).ToArray();
        if (isCu) textFields = CaptureCu(models).ToArray();
        if (isPi) pi = models.OfType<Model.PiCommandModel>().Select(model =>
          new TranslationPiSnapshot(model.VoltageType.ToString(), model.Voltage, model.Time, CaptureKeys(model.AlgorithmKey),
            model.VoltageOptions?.Primary, model.VoltageOptions == null ? null :
              string.Join(";", model.VoltageOptions.Alternatives.Select(value => value.ToString("R", CultureInfo.InvariantCulture))),
            CaptureScheme(model.Scheme), model.SiCommand == null ? null : CaptureSi(model.SiCommand))).ToArray();
      }, token, includeGeneratedModels: isBp || isUp || isCu || isVsh, resolveGeneratedEquipment: vshProfile is not null);
      if (item.Expected == null && item.ExpectedRmPairs == null && item.ExpectedSi == null && item.ExpectedErrorLine == null && item.ExpectedPi == null && item.ExpectedBp == null && item.ExpectedUp == null && item.ExpectedText == null)
        return new(item, TranslationTestStatus.NoExpectation, diagnostics, RmPairs: rmPairs, Si: si, Pi: pi, Bp: bp, Up: up, TextFields: textFields);

      bool diagnosticsMatch = item.Expected == null || Sort(item.Expected).SequenceEqual(Sort(ToExpected(diagnostics)));
      bool rmMatches = item.ExpectedRmPairs == null || item.ExpectedRmPairs.SequenceEqual(rmPairs!);
      return new(item, diagnosticsMatch && rmMatches && (item.ExpectedErrorLine == null || diagnostics.Any(d => !d.IsWarning && d.LineNumber == item.ExpectedErrorLine)) && (item.ExpectedSi == null || item.ExpectedSi.SequenceEqual(si!)) && (item.ExpectedPi == null || item.ExpectedPi.SequenceEqual(pi!)) && (item.ExpectedBp == null || item.ExpectedBp.SequenceEqual(bp!)) && (item.ExpectedUp == null || item.ExpectedUp.SequenceEqual(up!)) && (item.ExpectedText == null || item.ExpectedText.SequenceEqual(textFields!)) ? TranslationTestStatus.Passed : TranslationTestStatus.Mismatch, diagnostics, RmPairs: rmPairs, Si: si, Pi: pi, Bp: bp, Up: up, TextFields: textFields);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      return new(item, TranslationTestStatus.Error, [], ex.Message);
    }
  }

  private static IEnumerable<TranslationTextField> CaptureKsc(IReadOnlyList<BaseCommandModel> models)
  {
    int index = 0;
    for (int position = 0; position < models.Count; position++)
    {
      if (models[position] is not Model.KscCommandModel end) continue;
      index++;
      var start = end.OkCommandModel;
      yield return new(index, "Метка", end.CommandNumber);
      yield return new(index, "Строка КЦ", end.StartLineNumber.ToString(CultureInfo.InvariantCulture));
      yield return new(index, "Последняя команда", position == models.Count - 1 ? "Да" : "Нет");
      yield return new(index, "Метка ОК", start?.CommandNumber);
      yield return new(index, "Строка ОК", start?.StartLineNumber.ToString(CultureInfo.InvariantCulture));
      yield return new(index, "Обозначение ОК", start?.ObjectCode);
    }
  }

  private static IEnumerable<TranslationTextField> CaptureOk(Model.OkCommandModel model, int index)
  {
    int i = index + 1;
    yield return new(i, "Метка", model.CommandNumber);
    yield return new(i, "Обозначение", model.ObjectCode);
    yield return new(i, "Наименование", string.IsNullOrEmpty(model.ObjectName) ? null : model.ObjectName);
    if (model.TestProgramTableDesignation != null) yield return new(i, "ОПК", model.TestProgramTableDesignation);
    if (model.LastMeasurment != null) yield return new(i, "Изменение ОПК", model.LastMeasurment);
    if (model.ContolSystemType != null) yield return new(i, "ИК", model.ContolSystemType);
    if (model.OrderNumber != null) yield return new(i, "Заказ", model.OrderNumber);
    if (model.DepartmentNumber != null) yield return new(i, "Цех", model.DepartmentNumber);
    for (int j = 0; j < (model.LastNotificationNumber?.Count ?? 0); j++)
    {
      var document = model.LastNotificationNumber![j];
      yield return new(i, $"КД {j + 1}", document?.Item1);
      if (document?.Item2 != null) yield return new(i, $"Извещение КД {j + 1}", document.Item2);
    }
    for (int j = 0; j < (model.Comments?.Count ?? 0); j++)
      yield return new(i, $"Примечание {j + 1}", model.Comments![j]);
  }

  private static IEnumerable<TranslationTextField> CaptureSp(Model.CpCommandModel model, int index)
  {
    int i = index + 1;
    yield return new(i, "Метка", model.CommandNumber);
    int row = 0;
    for (int j = 0; j < model.SourceLines.Count; j++)
    {
      string text = j == 0
        ? Regex.Replace(model.SourceLines[j], @"^\s*\d+\s+СП(?=\s|$)\s*", "", RegexOptions.IgnoreCase)
        : model.SourceLines[j];
      if (!string.IsNullOrWhiteSpace(text)) yield return new(i, $"Строка схемы {++row}", text.TrimEnd());
    }
  }

  private static IEnumerable<TranslationTextField> CaptureEht(IReadOnlyList<BaseCommandModel> models)
  {
    static string Number(double value) => value.ToString("G15", CultureInfo.InvariantCulture);
    int index = 0;
    foreach (var model in models.OfType<Model.EhtCommandModel>())
    {
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Ключи", CaptureKeys(model.AlgorithmKey));
      if (model.LowerLimitResistance is double low) yield return new(index, "Нижняя граница, Ом", Number(low));
      if (model.HigherLimitResistance is double high) yield return new(index, "Верхняя граница, Ом", Number(high));
      if (model.CabelResistance is double cable) yield return new(index, "Кабель, Ом", Number(cable));
      if (model.Amperage is double amps) yield return new(index, "Ток, А", Number(amps));
      if (model.Time is double time)
      {
        string source = model.TimeSource ?? string.Empty;
        bool milliseconds = source.EndsWith("мс", StringComparison.OrdinalIgnoreCase)
          || source.EndsWith("мc", StringComparison.OrdinalIgnoreCase) || source.EndsWith("ms", StringComparison.OrdinalIgnoreCase);
        yield return new(index, milliseconds ? "Выдержка, мс" : "Выдержка, с", Number(time));
      }
      if (model.Scheme != null) yield return new(index, "Схема", CaptureScheme(model.Scheme));
    }
  }

  private static IEnumerable<TranslationTextField> CaptureResistance(IReadOnlyList<BaseCommandModel> models, bool isKs, bool showMnemonic = false)
  {
    static string Number(double value) => value.ToString("G15", CultureInfo.InvariantCulture);

    int index = 0;
    foreach (var model in models)
    {
      if (isKs ? model is not Model.Ks.KsCommandModel : model is not Model.Pr.PrCommandModel) continue;
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Ключи", CaptureKeys(model.AlgorithmKey));
      if (showMnemonic) yield return new(index, "Мнемоника модели", model.Mnemonic);
      if (model is Model.Ks.KsCommandModel ks)
      {
        if (ks.LowerLimitResistance is double lower)
        {
          yield return new(index, "Нижняя граница, Ом", Number(lower));
          yield return new(index, "Верхняя граница, Ом", ks.HigherLimitResistance is double upper ? Number(upper) : "∞");
        }
        if (ks.Scheme != null) yield return new(index, "Схема", CaptureScheme(ks.Scheme));
      }
      else if (model is Model.Pr.PrCommandModel pr)
      {
        if (pr.NominalResistanceOhms is double nominal) yield return new(index, "Номинал, Ом", Number(nominal));
        if (pr.ConnectedLowerLimitResistance is double low) yield return new(index, "Сообщение от, Ом", Number(low));
        if (pr.ConnectedHigherLimitResistance is double high) yield return new(index, "Сообщение до, Ом", Number(high));
        if (pr.DisconnectedLowerLimitResistance is double open)
        {
          yield return new(index, "Разобщение от, Ом", Number(open));
          yield return new(index, "Разобщение до, Ом", pr.DisconnectedHigherLimitResistance is double limit ? Number(limit) : "∞");
        }
        if (pr.Time is double time)
        {
          // TimeProcessor keeps the magnitude and the source unit separately.
          bool milliseconds = pr.TimeSource?.EndsWith("мс", StringComparison.OrdinalIgnoreCase) == true
            || pr.TimeSource?.EndsWith("мc", StringComparison.OrdinalIgnoreCase) == true
            || pr.TimeSource?.EndsWith("ms", StringComparison.OrdinalIgnoreCase) == true;
          yield return new(index, "Выдержка, с", Number(milliseconds ? time / 1000 : time));
        }
        if (pr.Amperage is double current) yield return new(index, "Ток, А", Number(current));
        if (pr.Scheme != null) yield return new(index, "Схема", CaptureScheme(pr.Scheme));
      }
    }
  }

  private static IEnumerable<TranslationTextField> CaptureBusPoints(IReadOnlyList<BaseCommandModel> models, bool connect,
    bool capturePhysicalAddresses)
  {
    int index = 0;
    foreach (var model in models)
    {
      if (connect ? model is not Model.PtCommandModel : model is not Model.OtCommandModel) continue;
      var timer = (Ask.Core.Shared.Interfaces.ParserInterfaces.IHasTime)model;
      var buses = model is Model.PtCommandModel pt ? pt.BusPointsDictionary : ((Model.OtCommandModel)model).BusPointsDictionary;
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Ключи", CaptureKeys(model.AlgorithmKey));
      if (timer.Time is double time)
      {
        var source = timer.TimeSource ?? string.Empty;
        bool milliseconds = source.EndsWith("ms", StringComparison.OrdinalIgnoreCase)
          || source.EndsWith("мс", StringComparison.OrdinalIgnoreCase) || source.EndsWith("мc", StringComparison.OrdinalIgnoreCase);
        yield return new(index, !connect && milliseconds ? "Выдержка, мс" : "Выдержка, с",
          time.ToString("G15", CultureInfo.InvariantCulture));
      }
      foreach (var (bus, points) in buses)
      {
        yield return new(index, $"Шина {bus}", string.Join(",", points.Select(point => point.Mnemonic)));
        if (capturePhysicalAddresses)
          yield return new(index, $"Шина {bus}: машинные адреса", string.Join(",", points.Select(point => point.ToString())));
      }
    }
  }

  private static IEnumerable<TranslationTextField> CaptureReset(IReadOnlyList<BaseCommandModel> models, bool commutator)
  {
    int index = 0;
    foreach (var model in models)
    {
      if (commutator ? model is not Model.CkCommandModel : model is not Model.OcCommandModel) continue;
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Строка", model.StartLineNumber.ToString(CultureInfo.InvariantCulture));
      if (model is Model.CkCommandModel ck)
      {
        yield return new(index, "Ключи", CaptureKeys(ck.AlgorithmKey));
        yield return new(index, "Шины", string.Join(",", ck.BusList));
      }
    }
  }

  private static IEnumerable<TranslationTextField> CaptureNe(IReadOnlyList<BaseCommandModel> models)
  {
    int index = 0;
    foreach (var model in models.OfType<Model.NeCommandModel>())
    {
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Ключи", CaptureKeys(model.AlgorithmKey));
      if (model.LowerLimitVoltage is double low)
        yield return new(index, "Нижняя граница, В", low.ToString("G15", CultureInfo.InvariantCulture));
      if (model.HigherLimitVoltage is double high)
        yield return new(index, "Верхняя граница, В", high.ToString("G15", CultureInfo.InvariantCulture));
      if (model.Voltage is double voltage)
        yield return new(index, "Рабочее напряжение, В", voltage.ToString("G15", CultureInfo.InvariantCulture));
      if (model.Amperage is double current)
        yield return new(index, "Ток, А", current.ToString("G15", CultureInfo.InvariantCulture));
      if (model.Scheme == null) continue;
      yield return new(index, "Схема", CaptureScheme(model.Scheme));

      // Unsigned chains have no entry. Match by chain identity, not by position.
      var signs = new Dictionary<ChainModel, string>(ReferenceEqualityComparer.Instance);
      foreach (var (chain, direction) in model.ElementEnablingType)
        signs[chain] = direction switch
        {
          ElementEnabling.Type.Direct => "+",
          ElementEnabling.Type.Reverse => "-",
          _ => direction.ToString()
        };
      int number = 0;
      foreach (var chain in model.Scheme.GroupModels.SelectMany(group => group.ChainModels))
        yield return new(index, $"Знак цепи {++number}", signs.GetValueOrDefault(chain, "Нет"));
    }
  }

  private static IEnumerable<TranslationTextField> CaptureIe(IReadOnlyList<BaseCommandModel> models)
  {
    int index = 0;
    foreach (var model in models.OfType<Model.Ie.IeCommandModel>())
    {
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Ключи", CaptureKeys(model.AlgorithmKey));
      if (model.CapacityUnit != null) yield return new(index, "Единица", model.CapacityUnit);
      if (model.LowerLimitCapacity is double lower)
        yield return new(index, "Нижняя граница (< C)", lower.ToString("R", CultureInfo.InvariantCulture));
      if (model.HigherLimitCapacity is double upper)
        yield return new(index, "Верхняя граница (C <)", upper.ToString("R", CultureInfo.InvariantCulture));
      if (model.Scheme != null) yield return new(index, "Схема", CaptureScheme(model.Scheme));
    }
  }

  private static IEnumerable<TranslationTextField> CaptureVi(IReadOnlyList<BaseCommandModel> models)
  {
    int index = 0;
    foreach (var model in models.OfType<Model.ViCommandModel>())
    {
      index++;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Операция", model.Operation switch
      {
        Model.ViOperation.DisconnectAndRelease => "Освободить",
        Model.ViOperation.ConfigureWithoutBuses => "Настроить",
        Model.ViOperation.ConfigureAndConnect => "Подключить",
        _ => "Не определена"
      });
      yield return new(index, "Ключ Б", model.AlgorithmKey.Contains("Б") ? "Да" : "Нет");
      if (model.PowerSupplyNumber is int pint) yield return new(index, "ПИНТ", pint.ToString(CultureInfo.InvariantCulture));
      if (model.PowerSupplyChassisNumber is int chassis) yield return new(index, "Шасси", chassis.ToString(CultureInfo.InvariantCulture));
      if (model.PowerSupplyDeviceNumber is int device) yield return new(index, "Устройство", device.ToString(CultureInfo.InvariantCulture));
      if (model.Voltage is decimal voltage) yield return new(index, "Напряжение, В", voltage.ToString("G29", CultureInfo.InvariantCulture));
      if (model.Current is decimal current) yield return new(index, "Ток, А", current.ToString("G29", CultureInfo.InvariantCulture));
      if (model.PositiveBus is { } positive) yield return new(index, "Шина +", positive.ToString());
      if (model.NegativeBus is { } negative) yield return new(index, "Шина −", negative.ToString());
    }
  }

  private static IEnumerable<TranslationTextField> CaptureVsh(IReadOnlyList<BaseCommandModel> models, bool? legacy)
  {
    int index = 0;
    foreach (var model in models.OfType<Model.VshCommandModel>())
    {
      index++;
      bool generated = model.Warnings.Any(w => w.CodeString == nameof(WarningCode.Gen_VshCommandAddedAutomatically));
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Источник", generated ? "Автоматически" : "Программа");
      foreach (var (bus, stands) in model.BusStructure.OrderBy(pair => pair.Key))
      {
        var label = bus.ToString().Replace("BusCombined", "К").Replace("Bus", "") + "Ш";
        yield return new(index, label, generated && stands.Count == 0
          ? "Без разрешения оборудования" : string.Join(", ", stands.OrderBy(value => value)));
      }
      // Новые сценарии сравнивают именно видимый вывод, сохраняя старые эталоны.
      if (legacy is bool useLegacy)
      {
        int line = 0;
        foreach (string text in Formatter.VshCommandFormatter.FormatRackAssignments(model, useLegacy))
          yield return new(index, $"Вывод ВШ {++line}", text.Trim());
      }
    }
  }

  private static IEnumerable<TranslationTextField> CaptureCu(IReadOnlyList<BaseCommandModel> models)
  {
    int index = 0;
    for (int position = 0; position < models.Count; position++)
    {
      if (models[position] is not Model.CuCommandModel model) continue;
      index++;
      // The executor chooses the dialog from CuType and the negative branch
      // from the next command. Snapshot the branch without executing it.
      bool question = model.CuType == Model.CuCommandType.Question || model.MessageText.TrimEnd().EndsWith('?');
      var jump = question && position + 1 < models.Count ? models[position + 1] as Model.UpCommandModel : null;
      yield return new(index, "Метка", model.CommandNumber);
      yield return new(index, "Тип", !question ? "Сообщение" : jump == null ? "Вопрос" : "Вопрос с УП");
      yield return new(index, "Документирование (Д)", model.IsDocument ? "Да" : "Нет");
      if (jump != null)
        yield return new(index, "Метка перехода при «Нет»", jump.TargetLabel);
      string[] lines = model.MessageText.ReplaceLineEndings("\n").Split('\n');
      for (int line = 0; line < lines.Length; line++)
        yield return new(index, $"Строка сообщения {line + 1}", lines[line]);
    }
  }

  private static TranslationJumpSnapshot[] CaptureBp(IReadOnlyList<BaseCommandModel> models)
  {
    // The automatic ВШ can be a real target too, despite having no source line.
    var labels = new Dictionary<string, (BaseCommandModel Model, int Index)>(StringComparer.Ordinal);
    for (int i = 0; i < models.Count; i++)
      if (models[i] is not UnknownCommandModel)
        if (models[i].CommandNumber is { Length: > 0 } number)
        labels.TryAdd(number, (models[i], i));

    var snapshots = new List<TranslationJumpSnapshot>();
    for (int i = 0; i < models.Count; i++)
    {
      if (models[i] is not Model.BpCommandModel jump) continue;
      if (jump.Errors.Count != 0 || !labels.TryGetValue(jump.TargetLabel, out var target))
      {
        snapshots.Add(new(jump.CommandNumber, jump.TargetLabel, null, null, null));
        continue;
      }

      snapshots.Add(CaptureJump(jump, jump.TargetLabel, i, target.Model, target.Index));
    }
    return snapshots.ToArray();
  }

  private static TranslationUpSnapshot[] CaptureUp(IReadOnlyList<BaseCommandModel> models)
  {
    var commands = new CommandCollection(models.ToList());
    var labels = new Dictionary<string, (BaseCommandModel Model, int Index)>(StringComparer.Ordinal);
    for (int i = 0; i < models.Count; i++)
      if (models[i].CommandNumber is { Length: > 0 } number)
        labels.TryAdd(number, (models[i], i));

    var snapshots = new List<TranslationUpSnapshot>();
    for (int i = 0; i < models.Count; i++)
    {
      if (models[i] is not Model.UpCommandModel jump) continue;
      string operand = jump.TargetLabel ?? string.Empty;
      if (jump.Errors.Count != 0 || !labels.TryGetValue(operand, out var target))
      {
        snapshots.Add(new(new(jump.CommandNumber, operand, null, null, null), null));
        continue;
      }

      // Resolve the possible destination with the same number lookup as the executor.
      // Do not execute the conditional branch or touch global execution state.
      var executionTarget = int.TryParse(operand, out int numeric) ? commands.FindByNumber(numeric) : null;
      snapshots.Add(new(CaptureJump(jump, operand, i, target.Model, target.Index),
        executionTarget == null ? null : CaptureJump(jump, operand, i, executionTarget, commands.IndexOf(executionTarget))));
    }
    return snapshots.ToArray();
  }

  private static TranslationJumpSnapshot CaptureJump(BaseCommandModel jump, string operand, int index,
    BaseCommandModel target, int targetIndex)
  {
    bool generated = target is Model.VshCommandModel &&
      target.Warnings.Any(warning => warning.CodeString == nameof(WarningCode.Gen_VshCommandAddedAutomatically));
    string direction = targetIndex == index ? "Self" : targetIndex < index ? "Backward" : "Forward";
    return new(jump.CommandNumber, operand, generated ? null : target.StartLineNumber, target.Mnemonic, direction, generated);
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
  private sealed record CaseManifest(Guid Id, string Name, TranslationExpectedDiagnostic[]? Expected, TranslationRmPair[]? ExpectedRmPairs, TranslationSiSnapshot[]? ExpectedSi, int? ExpectedErrorLine, TranslationPiSnapshot[]? ExpectedPi, TranslationJumpSnapshot[]? ExpectedBp, TranslationUpSnapshot[]? ExpectedUp,
    TranslationTextField[]? ExpectedText, string? ExpectationReason, string? VshProfile);
}
