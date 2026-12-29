using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Chains;
using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser
{
  public class PointParser
  {
    /// <summary>
    /// Разбор блока точек '*...*' в SchemeModel.
    /// Правила:
    /// - Одна '*' внутри блока разделяет ЦЕПИ.
    /// - '#': части внутри одной цепи.
    /// - ',': перечисление токенов (точка или диапазон).
    /// - Диапазоны: 87-90, 1.2.7-10, 1.2.7-1.2.10, Х51/51-60.
    /// - Спец-кейс: токен, заканчивающийся '-' и следующий сегмент после '*' — конец диапазона
    ///   (пример 'Х51/51-*60') > каждая раскрытая точка = отдельная цепь.
    /// - Для КС: одиночная точка (один исходный токен БЕЗ '-') в части запрещена.
    /// </summary>
    public static (SchemeModel?, List<ErrorItem>) ParsePoints(string expr, BaseCommandModel model, RmCommandModel rmCommandModel)
    {
      var errors = new List<ErrorItem>();
      string sourceExpression = expr;
      if (!HasPointsMap(rmCommandModel))
      {
        errors.Add(GeneralErrors.MissingPointsMap(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
        return (null, errors);
      }

      var chainModels = new List<GroupModel>();
      if (expr.Contains(",*"))
      {
        errors.Add(GeneralErrors.CommaStarError(model.StartLineNumber, model.Mnemonic));
        return (null, errors);
      }

      expr = NormalizeExpression(expr);
      if (string.IsNullOrEmpty(expr))
      {
        errors.Add(GeneralErrors.EmptyPointsBody(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
        return (null, errors);
      }

      var chainSegments = SplitChainSegments(expr);

      for (int i = 0; i < chainSegments.Count; i++)
      {
        var seg = chainSegments[i];
        if (string.IsNullOrWhiteSpace(seg))
          continue;

        if (TryHandleCrossSegmentRange(seg, model, chainSegments, ref i,
            rmCommandModel, chainModels, errors))
          continue;

        var groups = ParseChainParts(seg, model, rmCommandModel, errors);
        chainModels.AddRange(groups);
      }

      CommandPostAnalyzer.CollapseUnknownPointErrors(errors, sourceExpression);
      return (new SchemeModel(chainModels), errors);
    }

    /// <summary>
    /// Разбор списка исключения ССИРТ из конструкции ~(...) в точки АСК.
    /// </summary>
    public static (List<PointModel> Points, List<ErrorItem> Errors) ParseDeletionPoints(string expr, BaseCommandModel model, RmCommandModel rmCommandModel)
    {
      var errors = new List<ErrorItem>();
      var points = new List<PointModel>();
      string sourceExpression = expr;

      if (!HasPointsMap(rmCommandModel))
      {
        errors.Add(GeneralErrors.MissingPointsMap(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
        return (points, errors);
      }

      expr = Regex.Replace(expr ?? string.Empty, @"\s+", "");
      if (string.IsNullOrEmpty(expr))
      {
        errors.Add(GeneralErrors.EmptyPointsBody(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
        return (points, errors);
      }

      var expanded = ExpandDeletionTokens(expr, errors);
      if (errors.Count > 0)
        return (points, errors);

      var (pointErrors, pointModels) = CommandPostAnalyzer.GetPointsModel(expanded, model, rmCommandModel);
      errors.AddRange(pointErrors);

      if (pointModels != null)
        points.AddRange(pointModels);

      CommandPostAnalyzer.CollapseUnknownPointErrors(errors, sourceExpression);
      return (points, errors);
    }

    /// <summary>
    /// Удаляет пробелы и внешние '*'.
    /// </summary>
    private static string NormalizeExpression(string expr)
    {
      expr = Regex.Replace(expr ?? string.Empty, @"\s+", "");
      return expr.Trim('*');
    }

    /// <summary>
    /// Проверяет наличие карты точек.
    /// </summary>
    private static bool HasPointsMap(RmCommandModel model) => model?.PointsMap != null && model.PointsMap.Count > 0;

    /// <summary>
    /// Делит выражение на сегменты цепей с учётом "-*".
    /// </summary>
    private static List<string> SplitChainSegments(string expr)
    {
      const string placeholder = "__RANGE_STAR__";

      expr = expr.Replace("-*", placeholder);

      var segs = expr
          .Split('*', StringSplitOptions.RemoveEmptyEntries)
          .Select(s => s.Replace(placeholder, "-*"))
          .ToList();

      return segs;
    }

    /// <summary>
    /// Обрабатывает диапазон, который продолжается в следующем сегменте.
    /// </summary>
    private static bool TryHandleCrossSegmentRange(string segment, BaseCommandModel model, List<string> allSegments, ref int index, RmCommandModel rm, List<GroupModel> chainModels, List<ErrorItem> errors)
    {
      var parts = SplitParts(segment);
      if (parts.Count != 1)
        return false;

      var tokens = SplitTokens(parts[0]);
      if (tokens.Count != 1 || !tokens[0].EndsWith("-") || index + 1 >= allSegments.Count)
        return false;

      var next = CleanToken(allSegments[index + 1]);
      if (next.Contains('#') || next.Contains(','))
        return false;

      var expanded = ExpandRangeToken(tokens[0] + next, errors, model);
      if (expanded.Count == 0)
        return false;

      foreach (var t in expanded)
      {
        var (error, models) = CreateSinglePointGroup(t, model, rm);
        if (error.Count > 0)
        {
          errors.AddRange(error);
        }
        else
        {
          chainModels.Add(models);
        }
      }

      index++;
      return true;
    }

    /// <summary>
    /// Разбирает сегмент цепи на группы.
    /// '#' разделяет ChainModel внутри одной GroupModel.
    /// </summary>
    private static List<GroupModel> ParseChainParts(
        string segment,
        BaseCommandModel model,
        RmCommandModel rm,
        List<ErrorItem> errors)
    {
      var result = new List<GroupModel>();
      var chainName = ExtractChainName(ref segment);

      var parts = SplitParts(segment);

      var group = new GroupModel();

      foreach (var part in parts)
      {
        ProcessPartWithCrossRanges(
            part,
            model,
            rm,
            group,
            result,
            errors);
      }

      if (group.ChainModels.Count > 0)
      {
        result.Insert(0, group);
      }

      ApplyChainName(result, chainName);
      AssignPointTypes(result, rm);

      return result;
    }

    private static string? ExtractChainName(ref string segment)
    {
      var equalsIndex = segment.IndexOf('=');
      if (equalsIndex < 0)
        return null;

      var chainName = CleanToken(segment.Substring(0, equalsIndex));
      segment = segment.Substring(equalsIndex + 1);

      return string.IsNullOrEmpty(chainName) ? null : chainName;
    }

    private static void ApplyChainName(List<GroupModel> groups, string? chainName)
    {
      if (string.IsNullOrWhiteSpace(chainName))
        return;

      foreach (var group in groups)
        group.ChainName = chainName;
    }

    private static void ProcessPartWithCrossRanges(string part, BaseCommandModel model, RmCommandModel rm, GroupModel group, List<GroupModel> result, List<ErrorItem> errors)
    {
      var rawTokens = SplitTokens(part);

      var currentChain = new List<string>();

      foreach (var tok in rawTokens)
      {
        if (tok.Contains("-*"))
        {
          var expanded = ExpandRangeToken(tok, errors, model);

          if (expanded.Count == 0)
            continue;

          if (rawTokens.Count == 1)
          {
            foreach (var point in expanded)
            {
              var (pointErrors, pointGroup) = CreateSinglePointGroup(point, model, rm);
              if (pointErrors.Count > 0)
                errors.AddRange(pointErrors);
              else
                result.Add(pointGroup);
            }

            continue;
          }

          currentChain.Add(expanded.First());
          ValidateSinglePoint(model, currentChain, part, errors);

          var (firstErrors, firstChain) =
              CreateChain(currentChain, model, rm);

          if (firstErrors.Count > 0)
          {
            errors.AddRange(firstErrors);
          }
          else
          {
            group.ChainModels.Add(firstChain);
          }

          for (int i = 1; i < expanded.Count - 1; i++)
          {
            var (midErrors, midGroup) =
                CreateSinglePointGroup(expanded[i], model, rm);

            if (midErrors.Count > 0)
            {
              errors.AddRange(midErrors);
            }
            else
            {
              result.Add(midGroup);
            }
          }

          currentChain = new List<string> { expanded.Last() };
        }
        else if (tok.Contains("-"))
        {
          var expanded = ExpandRangeToken(tok, errors, model);

          if (expanded.Count > 0)
            currentChain.AddRange(expanded);
        }
        else
        {
          currentChain.Add(tok);
        }
      }

      if (currentChain.Count > 0)
      {
        ValidateSinglePoint(model, currentChain, part, errors);

        var (chainErrors, chain) =
            CreateChain(currentChain, model, rm);

        if (chainErrors.Count > 0)
        {
          errors.AddRange(chainErrors);
        }
        else
        {
          group.ChainModels.Add(chain);
        }
      }
    }

    private static List<string> SplitParts(string seg) =>
      seg.Split('#', StringSplitOptions.RemoveEmptyEntries)
         .Select(CleanToken)
         .Where(x => !string.IsNullOrEmpty(x))
         .ToList();

    private static List<string> SplitTokens(string part) =>
      Regex.Replace(part, @"([^,#\[\]]+/)\[([^\[\]]+)\]", match =>
        string.Join(",", match.Groups[2].Value.Split(',').Select(contact => match.Groups[1].Value + contact)))
          .Split(',', StringSplitOptions.RemoveEmptyEntries)
          .Select(CleanToken)
          .Where(x => !string.IsNullOrEmpty(x))
          .ToList();

    /// <summary>
    /// Создаёт цепь из токенов.
    /// </summary>
    private static (List<ErrorItem>, ChainModel) CreateChain(List<string> tokens, BaseCommandModel model, RmCommandModel rm)
    {
      var (errors, pts) = CommandPostAnalyzer.GetPointsModel(tokens, model, rm);
      if (errors.Count > 0)
      {
        return (errors, null);
      }
      else
      {
        return (errors, new ChainModel(pts?.ToList() ?? new List<PointModel>()));
      }
    }

    /// <summary>
    /// Создаёт группу из одной точки.
    /// </summary>
    private static (List<ErrorItem>, GroupModel) CreateSinglePointGroup(string token, BaseCommandModel model, RmCommandModel rm)
    {
      var (errors, pts) = CommandPostAnalyzer.GetPointsModel(new List<string> { token }, model, rm);
      if (errors.Count > 0)
      {
        return (errors, null);
      }
      else
      {
        return (errors, new GroupModel(new List<ChainModel>
        {
          new ChainModel(pts?.ToList() ?? new List<PointModel>())
        }));
      }
    }

    /// <summary>
    /// Расставляет типы соединений и мнемоники.
    /// </summary>
    private static void AssignPointTypes(List<GroupModel> groups, RmCommandModel rm)
    {
      foreach (var group in groups)
      {
        for (int ci = 0; ci < group.ChainModels.Count; ci++)
        {
          var chain = group.ChainModels[ci];

          for (int pi = 0; pi < chain.PointModels.Count; pi++)
          {
            chain.PointModels[pi].PointType =
              pi == 0 && ci == 0 ? PointType.Star :
              pi == 0 ? PointType.Hash :
              PointType.Comma;

            if (rm.TryGetKeyByValue(chain.PointModels[pi].ToString(), out var key))
              chain.PointModels[pi].Mnemonic = key;
          }
        }
      }
    }

    /// <summary>
    /// Проверяет запрет одиночной точки для команды КС.
    /// </summary>
    private static void ValidateSinglePoint(BaseCommandModel model, List<string> expanded, string rawPart, List<ErrorItem> errors)
    {
      bool isSingle = !rawPart.Contains('-') && expanded.Count == 1;

      if (model.Mnemonic.Equals("КС", StringComparison.OrdinalIgnoreCase) && isSingle)
      {
        errors.Add(new ErrorItem
        {
          Description = $"Нельзя указывать одиночную точку ({expanded[0]}).",
          Code = ErrorCode.Gen_InvalidOnePointUse,
          SourceFragment = rawPart
        });
      }
    }

    /// <summary>
    /// Раскрывает токены части цепи:
    /// - обычные диапазоны > connected
    /// - диапазоны с "-*" > disconnected (отдельные группы)
    /// </summary>
    private static (List<string> Connected, List<string> Disconnected) ExpandTokens(string part, List<ErrorItem> errors, BaseCommandModel model)
    {
      var connected = new List<string>();
      var disconnected = new List<string>();

      var rawTokens = part.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                          .Select(CleanToken)
                          .Where(t => !string.IsNullOrEmpty(t))
                          .ToList();

      foreach (var tok in rawTokens)
      {
        if (tok.Contains("-*"))
        {
          //ValidateExpandedRangeNotation(tok, errors);

          //if (errors.Count == 0)
          //{
          //  //disconnected.AddRange(ExpandRangeToken(tok, errors, model));
          //  var expanded = ExpandRangeToken(tok, errors, model);

          //  if (expanded.Count > 0)
          //  {
          //    // Все кроме последней — отдельные группы
          //    disconnected.AddRange(expanded);

          //    // Последняя продолжает текущую цепь
          //    connected.Add(expanded.Last());
          //  }
          //}
          disconnected.AddRange(ExpandRangeToken(tok, errors, model));
        }
        else if (tok.Contains('-'))
        {
          connected.AddRange(ExpandRangeToken(tok, errors, model));
        }
        else
        {
          connected.Add(tok);
        }
      }

      return (connected, disconnected);
    }

    private static List<string> ExpandDeletionTokens(string expr, List<ErrorItem> errors)
    {
      var result = new List<string>();

      var rawTokens = expr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                          .Select(CleanToken)
                          .Where(t => !string.IsNullOrEmpty(t))
                          .ToList();

      foreach (var tok in rawTokens)
      {
        if (tok.Contains("-*"))
        {
          AddRangeError(
            errors,
            $"В списке исключения ССИРТ недопустим разделитель разобщения: {tok}.",
            tok);
        }
        else if (tok.Contains('-'))
        {
          result.AddRange(ExpandRangeToken(tok, errors));
        }
        else
        {
          result.Add(tok);
        }
      }

      return result;
    }

    /// <summary>
    /// Раскрывает диапазон точек в список значений.
    /// </summary>
    private static List<string> ExpandRangeToken(string token, List<ErrorItem> errors, BaseCommandModel model = null)
    {
      var result = new List<string>();

      var sourceToken = token;
      token = NormalizeRangeToken(token);
      // Шаг разрешён для ССИРТ и списков точек шинных команд, но не для исключений.
      if (model != null && (token.Contains('(') || token.Contains(')')))
        return ExpandSteppedRange(token, sourceToken, errors, model);

      if (TryExpandCompactSuffixRange(token, out var compactExpanded))
      {
        return compactExpanded;
      }

      if (TryExtractContactSuffix(token, out var rangePart, out var suffix))
      {
        var baseRange = ExpandRangeToken(rangePart, errors, model);

        return baseRange
            .Select(x => x + suffix)
            .ToList();
      }

      if (!TrySplitRange(token, out var left, out var right))
        return result;

      if (!TryParseRangeBounds(token, left, right, errors,
          out string prefix, out int start, out int end, out bool wasCompleted))
        return result;

      if (wasCompleted && model != null)
        AddCompletedRangeWarning(model, token);

      if (!ValidateRangeBounds(token, start, end, errors))
        return result;

      return GenerateRangeValues(prefix, start, end);
    }

    private const int MaxSteppedRangePoints = 100_000;
    private static readonly Regex StepPattern = new(@"^([^()]+)\(([+-]?[0-9]+(?:\.[0-9]+)?)\)$");
    private static readonly Regex DecimalPointPattern = new(@"^(.*?)([0-9]+)\.([0-9]+)$");

    private static List<string> ExpandSteppedRange(
      string token, string sourceToken, List<ErrorItem> errors, BaseCommandModel model)
    {
      var match = StepPattern.Match(token);
      if (!match.Success || !TrySplitRange(match.Groups[1].Value, out var left, out var right))
        return Invalid("Неверная запись шага диапазона");

      var stepText = match.Groups[2].Value;
      int precision = stepText.Contains('.') ? stepText.Length - stepText.IndexOf('.') - 1 : 0;
      if (precision > 18 ||
          !long.TryParse(stepText.Replace(".", ""), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long step) ||
          step == 0 || step == long.MinValue)
        return Invalid("Недопустимый шаг диапазона");

      string prefix;
      long start, end;
      bool completed = false;
      if (precision == 0)
      {
        if (!TryParseRangeBounds(sourceToken, left, right, errors, out prefix, out int first, out int last, out completed))
          return new List<string>();
        start = first;
        end = last;
      }
      else
      {
        // Work in fixed-point units so formatting keeps the exact precision of the addresses.
        if (!TryParseDecimalPoint(left, precision, out prefix, out start) ||
            !TryParseDecimalPoint(right, precision, out string rightPrefix, out end) ||
            !AreRangePrefixesCompatible(prefix, rightPrefix))
          return Invalid("Границы дробного диапазона должны иметь совместимые префиксы и ту же точность, что и шаг");
      }

      long distance = end - start;
      if (distance != 0 && Math.Sign(distance) != Math.Sign(step))
        return Invalid("Знак шага не соответствует направлению диапазона");
      if (distance % step != 0)
        return Invalid("Шаг не приводит к конечной точке диапазона");

      long intervals = distance / step;
      if (intervals >= MaxSteppedRangePoints)
        return Invalid("Слишком много точек в диапазоне");

      if (completed)
        AddCompletedRangeWarning(model, sourceToken);

      var values = new List<string>((int)intervals + 1);
      string format = $"D{precision + 1}";
      for (long i = 0; i <= intervals; i++)
      {
        var number = (start + i * step).ToString(format, CultureInfo.InvariantCulture);
        if (precision != 0)
          number = number.Insert(number.Length - precision, ".");
        values.Add(prefix + number);
      }

      return values;

      List<string> Invalid(string message)
      {
        AddRangeError(errors, $"{message}: {sourceToken}.", sourceToken);
        return new List<string>();
      }
    }

    private static bool TryParseDecimalPoint(string token, int precision, out string prefix, out long number)
    {
      var match = DecimalPointPattern.Match(token);
      prefix = match.Groups[1].Value;
      number = 0;
      return match.Success && match.Groups[3].Length == precision &&
        long.TryParse(match.Groups[2].Value + match.Groups[3].Value,
          NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>
    /// Раскрывает сокращённые диапазоны вида:
    /// x1/1-2 => x1/1,x1/2
    /// x3.4-6 => x3.4,x3.5,x3.6
    /// </summary>
    private static bool TryExpandCompactSuffixRange(string token, out List<string> result)
    {
      result = new List<string>();

      var match = Regex.Match(token, @"^(.*[/\.])(\d+)-(\d+)$");
      if (!match.Success)
        return false;

      var prefix = match.Groups[1].Value;
      var start = int.Parse(match.Groups[2].Value);
      var end = int.Parse(match.Groups[3].Value);

      int step = start <= end ? 1 : -1;

      for (int i = start; step > 0 ? i <= end : i >= end; i += step)
      {
        result.Add($"{prefix}{i}");
      }

      return true;
    }

    /// <summary>
    /// Удаляет служебные символы и нормализует диапазон.
    /// </summary>
    private static string NormalizeRangeToken(string token)
    {
      token = CleanToken(token);
      return Regex.Replace(token, @"-\*", "-");
    }

    /// <summary>
    /// Делит диапазон на левую и правую части.
    /// </summary>
    private static bool TrySplitRange(string token, out string left, out string right)
    {
      left = right = string.Empty;

      int dashIndex = token.IndexOf('-');
      if (dashIndex < 0)
        return false;

      left = CleanToken(token.Substring(0, dashIndex));
      right = CleanToken(token.Substring(dashIndex + 1));

      return true;
    }

    /// <summary>
    /// Парсит начало и конец диапазона.
    /// </summary>
    private static bool TryParseRangeBounds(string token, string left, string right, List<ErrorItem> errors, out string prefix, out int start, out int end, out bool wasCompleted)
    {
      prefix = "";
      start = end = 0;
      wasCompleted = false;

      if (!TrySplitPrefixAndNumber(left, out prefix, out start))
      {
        AddRangeError(errors, $"Неверное начало диапазона: {left} (в {token}).", token);
        return false;
      }

      if (TrySplitPrefixAndNumber(right, out string rightPrefix, out int rightNum))
      {
        if (!AreRangePrefixesCompatible(prefix, rightPrefix))
        {
          AddRangeError(errors,
            $"Несовместимые префиксы в диапазоне: {token} (\"{prefix}\" vs \"{rightPrefix}\").",
            token);
          return false;
        }
        wasCompleted = IsRangeCompletion(left, right, prefix, rightPrefix);
        end = rightNum;
      }
      else if (!int.TryParse(right, out end))
      {
        AddRangeError(errors, $"Неверный конец диапазона: {right} (в {token}).", token);
        return false;
      }

      return true;
    }

    private static bool IsRangeCompletion(string left, string right, string leftPrefix, string rightPrefix)
    {
      if (!string.IsNullOrEmpty(rightPrefix))
        return false;

      if (!Regex.IsMatch(right, @"^\d+$"))
        return false;

      var leftTailPrefix = GetTailPrefix(leftPrefix);
      return !string.IsNullOrEmpty(leftTailPrefix)
          && Regex.IsMatch(left, @"[/\.][^/\.\d]+\d+$");
    }

    private static void AddCompletedRangeWarning(BaseCommandModel model, string token)
    {
      model.Warnings.Add(new WarningItem
      {
        SourceLineNumber = model.StartLineNumber,
        Command = $"{model.CommandNumber} {model.Mnemonic}",
        Description = $"Запись диапазона ({token}) была дополнена. Убедитесь в правильности записи.",
        Code = WarningCode.Unknown
      });
    }
    private static bool AreRangePrefixesCompatible(string leftPrefix, string rightPrefix)
    {
      if (string.IsNullOrEmpty(rightPrefix))
        return true;

      if (string.Equals(leftPrefix, rightPrefix, StringComparison.OrdinalIgnoreCase))
        return true;

      var leftTailPrefix = GetTailPrefix(leftPrefix);
      return !string.IsNullOrEmpty(leftTailPrefix)
          && string.Equals(leftTailPrefix, rightPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetTailPrefix(string prefix)
    {
      int dot = prefix.LastIndexOf('.');
      int slash = prefix.LastIndexOf('/');
      int sep = Math.Max(dot, slash);

      return sep >= 0 && sep + 1 < prefix.Length
          ? prefix.Substring(sep + 1)
          : string.Empty;
    }

    private static bool TryExtractContactSuffix(string token, out string rangePart, out string suffix)
    {
      rangePart = token;
      suffix = "";

      int slashIndex = token.LastIndexOf('/');

      if (slashIndex < 0)
        return false;

      var afterSlash = token.Substring(slashIndex + 1);

      if (string.IsNullOrWhiteSpace(afterSlash))
        return false;

      var leftPart = token.Substring(0, slashIndex);

      if (!leftPart.Contains('-'))
        return false;

      rangePart = leftPart;
      suffix = token.Substring(slashIndex); // включая "/"

      return true;
    }

    /// <summary>
    /// Проверяет корректность диапазона.
    /// </summary>
    private static bool ValidateRangeBounds(string token, int start, int end, List<ErrorItem> errors)
    {
      //if (end < start)
      //{
      //  AddRangeError(errors,
      //    $"Неверный диапазон точек (конец меньше начала): {token}.");
      //  return false;
      //}

      return true;
    }

    /// <summary>
    /// Генерирует список значений диапазона.
    /// </summary>
    private static List<string> GenerateRangeValues(string prefix, int start, int end)
    {
      var result = new List<string>();

      int step = start <= end ? 1 : -1;

      for (int n = start; step > 0 ? n <= end : n >= end; n += step)
        result.Add($"{prefix}{n}");

      return result;
    }

    private static void AddRangeError(
      List<ErrorItem> errors, string message, string? sourceFragment = null)
    {
      errors.Add(new ErrorItem
      {
        Description = message,
        Code = ErrorCode.Gen_InvalidRange,
        SourceFragment = sourceFragment
      });
    }

    /// <summary>
    /// "префикс" + число. Префикс = всё до последнего '.' или '/' включительно.
    /// </summary>
    private static bool TrySplitPrefixAndNumber(string token, out string prefix, out int number)
    {
      prefix = "";
      number = 0;

      int dot = token.LastIndexOf('.');
      int slash = token.LastIndexOf('/');

      int sep = Math.Max(dot, slash);

      if (sep >= 0)
      {
        var basePrefix = token.Substring(0, sep + 1);
        var tail = token.Substring(sep + 1);

        if (int.TryParse(tail, out number))
        {
          prefix = basePrefix;
          return true;
        }

        var tailMatch = Regex.Match(tail, @"^(.*?)(\d+)$");
        if (tailMatch.Success && int.TryParse(tailMatch.Groups[2].Value, out number))
        {
          prefix = basePrefix + tailMatch.Groups[1].Value;
          return true;
        }

        return false;
      }

      var match = Regex.Match(token, @"^(.*?)(\d+)$");
      if (match.Success && int.TryParse(match.Groups[2].Value, out number))
      {
        prefix = match.Groups[1].Value;
        return true;
      }

      return int.TryParse(token, out number);
    }

    private static string CleanToken(string t)
    {
      if (t.Contains("-*"))
      {
        return t;
      }
      else
      {
        return string.IsNullOrEmpty(t) ? string.Empty : t.Replace("*", "").Trim();
      }
    }

    /// <summary>
    /// Парсит описание шин вида "*A:1,2,3*B:4-6".
    /// Возвращает точки, сгруппированные по шинам.
    /// </summary>
    public static (Dictionary<SwitchingBus, List<PointModel>>, List<ErrorItem>)
    ParseBusPoints(string expr, RmCommandModel rmCommandModel,
                   int lineNumber, string command, Func<int, int, SwitchingBusNew?>? referenceBus = null,
                   bool deferBusValidation = false, BaseCommandModel model = null)
    {
      if (!HasPointsMap(rmCommandModel))
        return (null, null);

      var errors = new List<ErrorItem>();
      var buses = new Dictionary<SwitchingBus, List<PointModel>>();
      string sourceExpression = expr;

      expr = NormalizeExpression(expr);
      if (string.IsNullOrEmpty(expr))
      {
        AddBusError(errors, "Список точек шинной команды пуст.", sourceExpression);
        return (buses, errors);
      }

      var segments = SplitBusSegments(expr);

      foreach (var seg in segments)
      {
        if (!TryParseBusSegment(seg, out var bus, out var pointsPart, errors))
          continue;

        var tokens = ExpandBusTokens(pointsPart, errors, model);
        ProcessBusTokens(tokens, bus, rmCommandModel, buses, errors, lineNumber, command, referenceBus, deferBusValidation);
      }

      CommandPostAnalyzer.CollapseUnknownPointErrors(errors, sourceExpression);
      CommandPostAnalyzer.CollapseBusPointErrors(errors, sourceExpression);
      return (buses, errors);
    }

    /// <summary>
    /// Делит строку на сегменты вида "A:1,2".
    /// </summary>
    private static List<string> SplitBusSegments(string expr) =>
      expr.Split('*', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>
    /// Парсит сегмент "ШИНА:ТОЧКИ".
    /// </summary>
    private static bool TryParseBusSegment(string segment, out SwitchingBus bus, out string pointsPart, List<ErrorItem> errors)
    {
      bus = default;
      pointsPart = null;

      int separator = segment.IndexOf(':');
      if (separator <= 0 || separator == segment.Length - 1)
      {
        AddBusError(errors, $"Неверный формат описания шины: {segment}", segment);
        return false;
      }

      string busToken = segment[..separator];
      if (!TryParseExplicitBus(busToken, out bus))
      {
        AddBusError(errors, $"Неизвестная шина: {busToken}", busToken);
        return false;
      }

      pointsPart = segment[(separator + 1)..];
      return true;
    }

    /// <summary>Распознаёт только отдельные измерительные шины А1–А4 и В1–В4.</summary>
    internal static bool TryParseExplicitBus(string token, out SwitchingBus bus)
    {
      bus = default;
      return Regex.IsMatch(token, @"\A[АAаaВBвb][1-4]\z")
        && BusConverter.TryParseSwitchingBus(token.ToUpperInvariant(), out bus);
    }

    /// <summary>
    /// Разбивает точки и раскрывает диапазоны.
    /// </summary>
    private static List<string> ExpandBusTokens(string pointsPart, List<ErrorItem> errors, BaseCommandModel model)
    {
      var rawTokens = pointsPart.Split(',').Select(CleanToken).ToList();
      if (rawTokens.Any(string.IsNullOrEmpty))
      {
        AddBusError(errors, "Пропущен адрес точки в списке шинной команды.", pointsPart);
        return [];
      }

      var expanded = new List<string>();

      foreach (var tok in rawTokens)
      {
        if (tok.Contains('-'))
          expanded.AddRange(ExpandRangeToken(tok, errors, model));
        else
          expanded.Add(tok);
      }

      return expanded;
    }

    /// <summary>
    /// Создаёт PointModel и выполняет бизнес-валидацию.
    /// </summary>
    private static void ProcessBusTokens(List<string> tokens, SwitchingBus bus, RmCommandModel rm, Dictionary<SwitchingBus, List<PointModel>> buses,
      List<ErrorItem> errors, int lineNumber, string command, Func<int, int, SwitchingBusNew?>? referenceBus,
      bool deferBusValidation)
    {
      foreach (var token in tokens)
      {
        if (!rm.TryGetAddressByKey(token, out var address))
        {
          errors.Add(GeneralErrors.UnknownPoint(token, lineNumber, command));
          continue;
        }

        var point = PointModel.ParsePointString(address);
        if (point is null)
        {
          errors.Add(GeneralErrors.BusPointConfiguration(
            $"Некорректный машинный адрес {address} для шины {bus}.", token, lineNumber, command));
          continue;
        }
        point.Mnemonic = token;

        if (!deferBusValidation && !TryValidateBusSupport(
          point, bus, token, errors, lineNumber, command, referenceBus))
          continue;

        if (!buses.TryGetValue(bus, out var list))
        {
          list = new List<PointModel>();
          buses[bus] = list;
        }

        list.Add(point);
      }
    }

    /// <summary>
    /// Проверяет, поддерживает ли модуль указанную шину.
    /// </summary>
    private static bool TryValidateBusSupport(
      PointModel point,
      SwitchingBus bus,
      string sourceToken,
      List<ErrorItem> errors,
      int lineNumber,
      string command,
      Func<int, int, SwitchingBusNew?>? referenceBus)
    {
      var busType = referenceBus != null ? referenceBus(point.DeviceNumber, point.ModuleNumber) : RelaySwitchModules
          .GetDevicesByNumberChassisAsync(point.DeviceNumber)
          .GetAwaiter()
          .GetResult()
          .FirstOrDefault(x => x.Number == point.ModuleNumber)?.BusType;

      if (!busType.HasValue)
      {
        errors.Add(GeneralErrors.BusPointConfiguration(
          $"Модуль {point.DeviceNumber}.{point.ModuleNumber} не найден в конфигурации.",
          sourceToken,
          lineNumber,
          command));
        return false;
      }

      var supportedPairs = SupportedBusPairsExtensions.ThroughBus(busType.Value);
      bool supported = Enum.GetValues<SwitchingBusNew>().Any(pair =>
        supportedPairs.Supports(pair) &&
        BusConverter.TrySplitAbBus(pair, out var busA, out var busB) &&
        (bus == busA || bus == busB));

      if (!supported)
      {
        errors.Add(GeneralErrors.BusPointConfiguration(
          $"Модуль {point.DeviceNumber}.{point.ModuleNumber} не поддерживает шину {bus}.",
          sourceToken,
          lineNumber,
          command));
        return false;
      }

      return true;
    }

    private static void AddBusError(
      List<ErrorItem> errors, string message, string? sourceFragment = null)
    {
      errors.Add(new ErrorItem
      {
        Description = message,
        Code = ErrorCode.Gen_InvalidRange,
        SourceFragment = sourceFragment
      });
    }

    public static List<SwitchingBus> ParseBusList(string expr)
    {
      var errors = new List<ErrorItem>();
      var buses = new List<SwitchingBus>();

      expr = Regex.Replace(expr ?? string.Empty, @"\s+", "");
      if (string.IsNullOrEmpty(expr))
        return null;

      var busSegments = expr.Split(new[] { '*' }, StringSplitOptions.RemoveEmptyEntries);

      foreach (var busSeg in busSegments)
      {
        var parts = busSeg.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var item in parts)
        {
          if (BusConverter.TryParseSwitchingBus(item, out SwitchingBus bus))
          {
            buses.Add(bus);
          }
        }
      }
      return buses;
    }

    public static List<ParsedExprPart> ExtractSigns(string expr)
    {
      var result = new List<ParsedExprPart>();

      if (string.IsNullOrWhiteSpace(expr))
        return result;

      expr = Regex.Replace(expr, @"\s+", "");
      var segments = expr.Split('*', StringSplitOptions.RemoveEmptyEntries);

      foreach (var seg in segments)
      {
        if (string.IsNullOrWhiteSpace(seg))
          continue;

        char? sign = null;
        string body = seg;

        if (seg[0] == '+' || seg[0] == '-')
        {
          sign = seg[0];
          body = seg.Substring(1);
        }

        if (string.IsNullOrWhiteSpace(body))
          continue;

        result.Add(new ParsedExprPart(
            CleanExpr: $"*{body}*",
            Sign: sign
        ));
      }

      return result;
    }

  }
}
