using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Chains;
using Ask.Engine.ControlCommandAnalyser.Model.Interface;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using System.Text.RegularExpressions;
using static Ask.LogLib.LoggerUtility;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers
{
  /// <summary>
  /// Менеджер разбора схем, шин и точек команд.
  /// Выполняет извлечение блока точек и формирует соответствующие модели.
  /// </summary>
  public static class SchemeManager
  {
    /// <summary>
    /// Извлекает и парсит схему из строки команды.
    /// </summary>
    public static SchemeModel GetScheme(BaseCommandModel model, RmCommandModel rmCommandModel, int numberLine, ref string remainder)
    {
      string bodyNoWs = Regex.Replace(remainder ?? string.Empty, @"\s+", "");
      string parseBody = ExtractDeletionList(bodyNoWs, out var deletionExpr, out var fullPointsSource);
      string keyS = AlgorithmKey.С.ToString();
      model.PointsExpressionBeforeKeyS = model.AlgorithmKey.Contains(keyS)
        || (model is PiCommandModel pi && pi.SiCommand?.AlgorithmKey.Contains(keyS) == true)
        ? string.Empty
        : null;

      var scheme = new SchemeModel(new List<GroupModel>());
      if (model is PiCommandModel == false && model is PrCommandModel == false && model is SiCommandModel == false)
      {
        if (!TryExtractPointsBlock(parseBody, out var firstStar, out var lastStar))
        {
          HandleNoPointsBlock(model, numberLine);
          return null;
        }

        scheme = ParseScheme(model, parseBody, rmCommandModel, firstStar, lastStar, numberLine);
      }
      if (model is PiCommandModel piCommandModel)
      {
        piCommandModel = HandlePiCommandModel(parseBody, piCommandModel, numberLine, ref scheme, rmCommandModel);
        scheme = piCommandModel.Scheme;
      }
      if (model is SiCommandModel siCommandModel)
      {
        scheme = HandlePrCommandModel(parseBody, siCommandModel, siCommandModel.Scheme, numberLine, ref scheme, rmCommandModel);
      }
      if (model is PrCommandModel prCommandModel)
      {
        scheme = HandlePrCommandModel(parseBody, prCommandModel, prCommandModel.Scheme, numberLine, ref scheme, rmCommandModel);
      }

      scheme = ApplyDeletionList(model, scheme, rmCommandModel, numberLine, deletionExpr);
      ApplyAlgorithmWarnings(model, scheme);
      if (!string.IsNullOrEmpty(fullPointsSource))
        model.PointsSourse = fullPointsSource;

      remainder = ClearLineFromPoints(remainder);

      return scheme;
    }

    /// <summary>
    /// Обрабатывает схему для команды PI с учётом ключей алгоритма.
    /// </summary>
    private static PiCommandModel HandlePiCommandModel(string bodyNoWs, PiCommandModel piCommandModel, int numberLine, ref SchemeModel? scheme, RmCommandModel rmCommandModel)
    {
      if (TryExtractPointsBlock(bodyNoWs, out var firstStar, out var lastStar))
      {
        scheme = ParseScheme(piCommandModel, bodyNoWs, rmCommandModel, firstStar, lastStar, numberLine);
        piCommandModel.Scheme = scheme;
        piCommandModel = HandleKeysSP(numberLine, piCommandModel);
      }
      else if (piCommandModel.SiCommand.AlgorithmKey.Contains(AlgorithmKey.П.ToString())
        || piCommandModel.AlgorithmKey.Contains(AlgorithmKey.П.ToString()))
      {
        piCommandModel.Scheme = HandleKeyP(piCommandModel, piCommandModel.Scheme, numberLine, piCommandModel.SiCommand);
      }
      else if (piCommandModel.SiCommand.AlgorithmKey.Contains(AlgorithmKey.С.ToString())
        || piCommandModel.AlgorithmKey.Contains(AlgorithmKey.С.ToString()))
      {
        piCommandModel.Scheme = HandleKeyS(piCommandModel.Scheme, piCommandModel.SiCommand);
      }
      else
      {
        HandleNoPointsBlock(piCommandModel, numberLine);
      }
      return piCommandModel;
    }

    /// <summary>
    /// Обрабатывает схему для команд PR и SI.
    /// </summary>
    private static SchemeModel HandlePrCommandModel(string bodyNoWs, BaseCommandModel model, SchemeModel modelScheme, int numberLine, ref SchemeModel? scheme, RmCommandModel rmCommandModel)
    {
      if (TryExtractPointsBlock(bodyNoWs, out var firstStar, out var lastStar))
      {
        scheme = ParseScheme(model, bodyNoWs, rmCommandModel, firstStar, lastStar, numberLine);
        modelScheme = scheme;
        modelScheme = HandleKeysSP(numberLine,model, modelScheme);
      }
      else if (model.AlgorithmKey.Contains(AlgorithmKey.П.ToString()))
      {
        modelScheme = HandleKeyP(model, modelScheme, numberLine);
      }
      else if (model.AlgorithmKey.Contains(AlgorithmKey.С.ToString()))
      {
        modelScheme = HandleKeyS(modelScheme);
      }
      else
      {
        HandleNoPointsBlock(model, numberLine);
      }
      return modelScheme;
    }

    /// <summary>
    /// Применяет ключи алгоритма П или С для PI.
    /// </summary>
    private static PiCommandModel HandleKeysSP(int numberLine, PiCommandModel piCommandModel)
    {
      if (piCommandModel.SiCommand.AlgorithmKey.Contains(AlgorithmKey.П.ToString())
                  || piCommandModel.AlgorithmKey.Contains(AlgorithmKey.П.ToString()))
      {
        piCommandModel.Scheme = HandleKeyP(piCommandModel, piCommandModel.Scheme, numberLine, piCommandModel.SiCommand);
      }
      else if (piCommandModel.SiCommand.AlgorithmKey.Contains(AlgorithmKey.С.ToString())
        || piCommandModel.AlgorithmKey.Contains(AlgorithmKey.С.ToString()))
      {
        piCommandModel.Scheme = HandleKeyS(piCommandModel.Scheme, piCommandModel.SiCommand);
      }

      return piCommandModel;
    }

    /// <summary>
    /// Применяет ключи алгоритма П или С для базовой команды.
    /// </summary>
    private static SchemeModel HandleKeysSP(int numberLine, BaseCommandModel model, SchemeModel scheme)
    {
      if (model.AlgorithmKey.Contains(AlgorithmKey.П.ToString()))
      {
        scheme = HandleKeyP(model, scheme, numberLine);
      }
      else if (model.AlgorithmKey.Contains(AlgorithmKey.С.ToString()))
      {
        scheme = HandleKeyS(scheme);
      }

      return scheme;
    }

    /// <summary>
    /// Обрабатывает ключ алгоритма С.
    /// </summary>
    private static SchemeModel HandleKeyS(SchemeModel scheme, SiCommandModel siCommand = null)
    {
      scheme = CommandsModel.CheckKeyS(scheme);
      if (siCommand != null)
      {
        siCommand.Scheme = scheme;
      }
      return scheme;
    }

    /// <summary>
    /// Обрабатывает ключ алгоритма П.
    /// </summary>
    private static SchemeModel HandleKeyP(BaseCommandModel model, SchemeModel scheme, int numberLine, SiCommandModel siCommand = null)
    {
      var newScheme = new SchemeModel(new List<GroupModel>());
      if (siCommand != null)
      {
        newScheme = CommandsModel.CheckKeyP(model, scheme, siCommand);
      }
      else
      {
        newScheme = CommandsModel.CheckKeyP(model, scheme);
      }
      if (newScheme != null)
      {
        scheme = newScheme;
        if (siCommand != null)
        {
          siCommand.Scheme = scheme;
        }
      }
      else
      {
        model.Errors.Add(PiErrors.PreviousCommandHasNoPoints(numberLine, $"{model.CommandNumber} {model.Mnemonic}"));
      }

      return scheme;
    }

    /// <summary>
    /// Возвращает список шин из блока точек.
    /// </summary>
    public static List<SwitchingBus> GetBusList(CkCommandModel model, RmCommandModel rmCommandModel, int numberLine, ref string remainder)
    {
      string bodyNoWs = Regex.Replace(remainder ?? string.Empty, @"\s+", "");

      if (!TryExtractPointsBlock(bodyNoWs, out var firstStar, out var lastStar))
      {
        return HandleNoBusBlock(model, numberLine);
      }
      model.BusList = ParseBusList(model, bodyNoWs, rmCommandModel, firstStar, lastStar);

      remainder = ClearLineFromPoints(remainder);

      return model.BusList;
    }

    /// <summary>
    /// Формирует словарь шин и соответствующих точек.
    /// </summary>
    public static Dictionary<SwitchingBus, List<PointModel>> GetBusPointsDictionary(BaseCommandModel model, RmCommandModel rmCommandModel, int numberLine,
      string commandNumber, string mnemonic, ref string remainder,
        Func<int, int, SwitchingBusNew?>? referenceBus = null)
    {
      string bodyNoWs = Regex.Replace(remainder ?? string.Empty, @"\s+", "");

      if (!TryExtractPointsBlock(bodyNoWs, out var firstStar, out var lastStar))
      {
        if (model is OtCommandModel == false)
        {
          HandleNoPointsBlock(model, numberLine);
        }
        return new();
      }

      var pointsBlob = bodyNoWs.Substring(firstStar, lastStar - firstStar + 1);
      model.PointsSourse = pointsBlob;

      LogDebug($"Парсинг точек из общего блока: '{pointsBlob}'");

      var (busDictionary, pointErrors) =
          PointParser.ParseBusPoints(pointsBlob, rmCommandModel, numberLine, $"{commandNumber} {mnemonic}", referenceBus,
            deferBusValidation: referenceBus is null, model: model);

      CheckPointsErrors(model, numberLine, pointErrors);

      remainder = ClearLineFromPoints(remainder);

      return busDictionary ?? new();
    }

    /// <summary>
    /// Пытается найти границы блока точек '*...*'.
    /// </summary>
    private static bool TryExtractPointsBlock(string body, out int firstStar, out int lastStar)
    {
      firstStar = body.IndexOf('*');
      lastStar = body.LastIndexOf('*');

      return firstStar >= 0 && lastStar > firstStar;
    }

    /// <summary>
    /// Отделяет список исключения "~(...)*" от основного ССИРТ.
    /// </summary>
    private static string ExtractDeletionList(string body, out string deletionExpr, out string fullPointsSource)
    {
      deletionExpr = null;
      fullPointsSource = null;

      if (!TryExtractPointsBlock(body, out var firstStar, out var lastStar))
        return body;

      fullPointsSource = body.Substring(firstStar, lastStar - firstStar + 1);

      if (!TryFindDeletionList(body, firstStar, lastStar, out int deletionStart, out int deletionEnd))
        return body;

      deletionExpr = body.Substring(deletionStart + 2, deletionEnd - deletionStart - 2);

      return body.Remove(deletionStart, lastStar - deletionStart + 1);
    }

    private static bool TryFindDeletionList(
      string body, int firstStar, int lastStar, out int start, out int end)
    {
      start = body.IndexOf("~(", firstStar, StringComparison.Ordinal);
      end = -1;
      if (start < 0 || start > lastStar)
        return false;

      end = body.IndexOf(')', start + 2);
      return end >= 0 && end <= lastStar;
    }

    /// <summary>
    /// Обрабатывает ситуацию отсутствия блока точек.
    /// </summary>
    private static void HandleNoPointsBlock(BaseCommandModel model, int numberLine)
    {
      LogWarning($"Во всём теле команды не найден блок точек '*...*' (строка {numberLine}): {model.CommandNumber} {model.Mnemonic}");

      model.Errors.Add(GeneralErrors.NoPointsBody(numberLine, $"{model.CommandNumber} {model.Mnemonic}"));
    }

    /// <summary>
    /// Возвращает список шин по умолчанию при отсутствии блока.
    /// </summary>
    private static List<SwitchingBus> HandleNoBusBlock(CkCommandModel model, int numberLine)
    {
      LogWarning($"Во всём теле команды не найден блок точек '*...*' (строка {numberLine}): {model.CommandNumber} {model.Mnemonic}");

      return Enum.GetValues<SwitchingBus>().Where(x => !x.ToString().StartsWith("AB")).ToList();
    }

    /// <summary>
    /// Парсит схему точек из блока.
    /// </summary>
    private static SchemeModel? ParseScheme(BaseCommandModel model, string body, RmCommandModel rmCommandModel,
      int firstStar, int lastStar, int numberLine)
    {
      var pointsBlob = body.Substring(firstStar, lastStar - firstStar + 1);
      model.PointsSourse = pointsBlob;

      LogDebug($"Парсинг точек из общего блока: '{pointsBlob}'");

      var resolvedPoints = ResolveReferences(pointsBlob, model, CommandsModel.CommandModels, model.Errors);
      if (resolvedPoints == null)
        return null;

      var (scheme, pointErrors) = PointParser.ParsePoints(resolvedPoints, model, rmCommandModel);

      CheckPointsErrors(model, numberLine, pointErrors);

      if (scheme == null || scheme.IsEmpty())
      {
        HandleEmptyScheme(model, numberLine);
        return null;
      }

      LogInformation(
          $"Схема распознана: цепей={scheme.GroupModels?.Count ?? 0}, частей={scheme.CountParts()}, точек={scheme.CountPoints()}");

      // Capture the parsed groups before key C mutates the scheme in place.
      if (model.PointsExpressionBeforeKeyS != null)
        model.PointsExpressionBeforeKeyS = TryBuildPointsExpression(scheme, out var expression)
          ? expression
          : pointsBlob;

      return scheme;
    }

    private static readonly Regex RefRegex = new(@"\^\d+");

    private static string? ResolveReferences(
      string expression,
      BaseCommandModel current,
      List<BaseCommandModel> allCommands,
      List<ErrorItem> errors)
    {
      int errorsBefore = errors.Count;
      // Substitute matches in the original expression only: ^4 must not modify ^40,
      // and expanded schemes must not be scanned as if they were part of the source.
      string resolved = RefRegex.Replace(expression, match =>
      {
        if (!int.TryParse(match.Value.AsSpan(1), out int refNumber))
        {
          AddRefError(errors, $"Некорректный номер команды в ссылке {match.Value}.", match.Value);
          return match.Value;
        }

        var referenced = FindReferencedCommand(refNumber, current, allCommands, errors, match.Value);
        if (referenced == null || !ValidateReferencedCommand(referenced, errors, match.Value))
          return match.Value;

        if (referenced.PointsExpressionBeforeKeyS is { } pointsBeforeKeyS)
          return pointsBeforeKeyS;

        return TryBuildPointsExpression((referenced as IHasScheme)?.Scheme, out var resolvedExpression)
          ? resolvedExpression
          : referenced.PointsSourse;
      });

      return errors.Count == errorsBefore ? resolved : null;
    }

    private static bool TryBuildPointsExpression(
      SchemeModel? scheme,
      out string expression)
    {
      expression = string.Empty;
      if (scheme == null || scheme.IsEmpty())
      {
        return false;
      }

      var groups = new List<string>();
      foreach (var group in scheme.GroupModels)
      {
        var chains = new List<string>();
        foreach (var chain in group.ChainModels)
        {
          if (chain.PointModels.Any(point => string.IsNullOrWhiteSpace(point.Mnemonic)))
            return false;

          chains.Add(string.Join(",", chain.PointModels.Select(point => point.Mnemonic)));
        }

        if (chains.Count == 0)
          continue;

        var groupExpression = string.Join("#", chains);
        if (!string.IsNullOrWhiteSpace(group.ChainName))
          groupExpression = $"{group.ChainName}={groupExpression}";
        groups.Add(groupExpression);
      }

      if (groups.Count == 0)
        return false;

      expression = $"*{string.Join("*", groups)}*";
      return true;
    }

    private static BaseCommandModel FindReferencedCommand(
    int number,
    BaseCommandModel current,
    List<BaseCommandModel> allCommands,
    List<ErrorItem> errors,
    string sourceReference)
    {
      var cmd = allCommands
          .Where(c => int.TryParse(c.CommandNumber, out var commandNumber)
            && commandNumber == number)
          .OrderBy(c => c.StartLineNumber)
          .LastOrDefault(c => c.StartLineNumber < current.StartLineNumber);

      if (cmd == null)
      {
        errors.Add(new ErrorItem
        {
          Description = $"Команда с меткой {number} не найдена или находится ниже текущей.",
          Code = ErrorCode.Gen_InvalidReference,
          SourceFragment = sourceReference
        });
        return null;
      }

      return cmd;
    }

    private static bool ValidateReferencedCommand(
    BaseCommandModel cmd,
    List<ErrorItem> errors,
    string sourceReference)
    {
      var pointsSource = cmd.PointsSourse ?? string.Empty;

      // 1. ССИРТ должен быть
      if (cmd.PointsExpressionBeforeKeyS is { Length: 0 }
        || (string.IsNullOrWhiteSpace(pointsSource)
          && !TryBuildPointsExpression((cmd as IHasScheme)?.Scheme, out _)))
      {
        AddRefError(
          errors, $"Команда {cmd.CommandNumber} не содержит ССИРТ.", sourceReference);
        return false;
      }

      // 2. Запрещена вложенная ссылка
      if (pointsSource.Contains("^"))
      {
        AddRefError(errors,
            $"Команда {cmd.CommandNumber} содержит ссылку на ССИРТ (цепочка ссылок запрещена).",
            sourceReference);
        return false;
      }

      // 3. Запрещён '~'
      if (pointsSource.StartsWith("~", StringComparison.Ordinal)
        || (TryExtractPointsBlock(pointsSource, out int firstStar, out int lastStar)
          && TryFindDeletionList(pointsSource, firstStar, lastStar, out _, out _)))
      {
        AddRefError(errors,
            $"Команда {cmd.CommandNumber} содержит исключения (~), нельзя использовать в ссылке.",
            sourceReference);
        return false;
      }

      // 4. Проверка успешного разбора
      if (cmd.Errors.Count>0) // или аналогичное поле
      {
        AddRefError(errors,
            $"Команда {cmd.CommandNumber} содержит ошибки и не может использоваться как ссылка.",
            sourceReference);
        return false;
      }

      return true;
    }

    private static void AddRefError(
      List<ErrorItem> errors, string message, string sourceReference)
    {
      errors.Add(new ErrorItem
      {
        Description = message,
        Code = ErrorCode.Gen_InvalidReference,
        SourceFragment = sourceReference
      });
    }

    private static SchemeModel ApplyDeletionList(BaseCommandModel model, SchemeModel scheme, RmCommandModel rmCommandModel, int numberLine, string deletionExpr)
    {
      if (scheme == null || string.IsNullOrWhiteSpace(deletionExpr))
        return scheme;

      var (deletionPoints, deletionErrors) = PointParser.ParseDeletionPoints(deletionExpr, model, rmCommandModel);
      CheckPointsErrors(model, numberLine, deletionErrors);

      if (deletionErrors.Count > 0 || deletionPoints.Count == 0)
        return scheme;

      var deletionAddresses = deletionPoints
        .Select(point => point.ToString())
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

      var filteredGroups = scheme.GroupModels
        .Where(group => !GroupContainsAnyPoint(group, deletionAddresses))
        .ToList();

      return new SchemeModel(filteredGroups);
    }

    private static bool GroupContainsAnyPoint(GroupModel group, HashSet<string> deletionAddresses)
    {
      if (group?.ChainModels == null)
        return false;

      foreach (var chain in group.ChainModels)
      {
        if (chain?.PointModels == null)
          continue;

        foreach (var point in chain.PointModels)
        {
          if (point != null && deletionAddresses.Contains(point.ToString()))
            return true;
        }
      }

      return false;
    }

    /// <summary>
    /// Для ПР отключает проверку разобщения, если после всех преобразований осталось меньше двух разобщенных цепей.
    /// </summary>
    private static void ApplyAlgorithmWarnings(BaseCommandModel model, SchemeModel scheme)
    {
      if (scheme?.GroupModels == null || scheme.GroupModels.Count == 0)
        return;

      if (model.Mnemonic != EnumExtensions.GetCommandDisplayInfo(MeasurementTypeCommand.PR).DisplayName)
        return;

      int disconnectedCount = 0;
      foreach (var group in scheme.GroupModels)
      {
        if (scheme.GetPointsDisconnected(group) != null)
          disconnectedCount++;
      }

      if (disconnectedCount < 2 &&
          disconnectedCount != 0 &&
          !model.AlgorithmKey.Contains(AlgorithmKey.ЗР.ToString()))
      {
        model.AlgorithmKey.Add(AlgorithmKey.ЗР.ToString());
        model.Warnings.Add(GeneralWarnings.KeyZR(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
      }
    }

    /// <summary>
    /// Парсит список шин из блока.
    /// </summary>
    private static List<SwitchingBus> ParseBusList(CkCommandModel model, string body, RmCommandModel rmCommandModel, int firstStar, int lastStar)
    {
      var busBlob = body.Substring(firstStar, lastStar - firstStar + 1);

      LogDebug($"Парсинг шин из общего блока: '{busBlob}'");

      model.PointsSourse = busBlob;
      var busList = new List<SwitchingBus>();
      foreach (string token in busBlob.Trim('*').Split(','))
      {
        if (PointParser.TryParseExplicitBus(token, out var bus))
          busList.Add(bus);
        else
          model.Errors.Add(GeneralErrors.BusPointConfiguration($"Неизвестная шина: {token}", token,
            model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
      }
      return busList;
    }

    /// <summary>
    /// Обрабатывает ситуацию пустой схемы.
    /// </summary>
    private static void HandleEmptyScheme(BaseCommandModel model, int numberLine)
    {
      LogWarning(
          $"Не найдено ни одной точки (строка {numberLine}): {model.CommandNumber} {model.Mnemonic}");

      model.Errors.Add(
          GeneralErrors.EmptyPointsBody(numberLine, $"{model.CommandNumber} {model.Mnemonic}"));
    }

    /// <summary>
    /// Добавляет ошибки, возникшие при разборе точек.
    /// </summary>
    private static void CheckPointsErrors(BaseCommandModel model, int numberLine, List<ErrorItem> pointErrors)
    {
      if (pointErrors?.Count > 0)
      {
        foreach (var error in pointErrors)
        {
          error.SourceLineNumber = numberLine;
          error.Command = $"{model.CommandNumber} {model.Mnemonic}";
          model.Errors.Add(error);
          LogError(
             $"При парсинге точек команды {model.CommandNumber} {model.Mnemonic} произошла ошибка: {error.Description} (строка {error.SourceLineNumber}).");
        }
      }
    }

    /// <summary>
    /// Удаляет блок точек из строки команды.
    /// </summary>
    private static string ClearLineFromPoints(string remainder)
    {
      int idxStarInFirstLine = remainder.IndexOf('*');
      int idxStarInSecondLine = remainder.LastIndexOf('*');
      if (idxStarInFirstLine >= 0 && idxStarInSecondLine > idxStarInFirstLine)
      {
        remainder =
            remainder[..idxStarInFirstLine].Trim()
            + remainder[(idxStarInSecondLine + 1)..].Trim();
      }
      else
      {
        remainder = remainder.Trim();
      }

      return remainder;
    }
  }
}
