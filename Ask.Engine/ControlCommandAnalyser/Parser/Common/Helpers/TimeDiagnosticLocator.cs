using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Ks;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandAnalyser.Parser.Pi;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;

/// <summary>
/// Привязывает существующие ошибки времени к операндам в исходных строках до общего
/// remap координат. Не распознаёт значения времени и не создаёт новых ошибок.
/// </summary>
internal static class TimeDiagnosticLocator
{
  // Для диагностики охватываем также ошибочные знаки, десятичные разделители и одиночные единицы.
  private static readonly Regex OperandPattern = new(
    @"(?<![^\s,;()])(?:(?:[+-]+\s*)?\d+(?:[.,]+\d+)*(?:\s*(?<unit>\p{L}+))?|[+-]+|(?<unit>м[сc]|ms|с|c))(?=$|[\s,;()])",
    RegexOptions.IgnoreCase);

  private static readonly Regex TimeUnitPattern = new(@"^(?:м[сc]|ms|с|c)$", RegexOptions.IgnoreCase);
  // Лишние единицы времени тоже могут быть причиной ошибки; посторонние электрические
  // параметры оставляем обычному resolver, а не пытаемся угадать их назначение.
  private static readonly Regex TimeLikeUnitPattern = new(
    @"^(?:м[сc]|ms|с|c|сек(?:унд[аы]?)?|мин(?:ут[аы]?)?|ч(?:ас(?:а|ов)?)?|s|sec|min|h|hr)$", RegexOptions.IgnoreCase);

  /// <summary>Заполняет SourceSelection для ошибок в заголовке команды, не затрагивая ССИРТ.</summary>
  internal static void Attach(BaseCommandModel model, IReadOnlyList<string> lines, int startLine)
  {
    if (model is not (SiCommandModel or PiCommandModel or PtCommandModel or OtCommandModel or
      PrCommandModel or KsCommandModel or EhtCommandModel or PeCommandModel) || model.Errors.Count == 0)
      return;

    string flat = string.Concat(lines).Replace('\t', ' ');
    var header = Regex.Match(flat, @"^\s*\d+\s+[\p{L}_]+(?=\s|$)");
    if (!header.Success)
      return;

    int start = header.Length;
    int end = flat.IndexOf('*');
    if (end < 0) end = flat.Length;
    if (start >= end)
      return;

    int outerStart = start;
    if (model is PiCommandModel)
    {
      // Splitter нормализует похожие символы без изменения длины и возвращает границу исходной строки.
      flat = PiSiSplitter.PreNormalize(flat);
      PiSiSplitter.SplitSiFromPiStrict(flat, out outerStart);
      if (outerStart < start || outerStart > end)
        return;
    }

    if (model is PiCommandModel pi && pi.SiCommand is { } si)
    {
      LocateStage(si, flat[start..outerStart], start, lines, startLine,
        si.Errors);
      LocateStage(pi, flat[outerStart..end], outerStart, lines, startLine,
        pi.Errors.Where(error => !si.Errors.Contains(error)));
    }
    else
    {
      LocateStage(model, flat[start..end], start, lines, startLine, model.Errors);
    }
  }

  /// <summary>Выбирает ошибочный операнд внутри одной стадии ПИ или другой команды.</summary>
  private static void LocateStage(BaseCommandModel model, string stage, int offset,
    IReadOnlyList<string> lines, int startLine, IEnumerable<ErrorItem> errors)
  {
    Match? consumed = model is IHasTime { TimeSource.Length: > 0 } && model is not (PrCommandModel or EhtCommandModel)
      ? TimeParser.FindTimeToken(stage)
      : null;
    var candidates = OperandPattern.Matches(stage).Cast<Match>().ToArray();
    var used = new HashSet<int>();
    foreach (var error in errors)
    {
      if (error.SourceSelection.HasValue || string.IsNullOrWhiteSpace(error.SourceFragment))
        continue;
      // СИ/ПИ исторически используют GEN009 и текст ошибки диапазона вместо отдельного кода.
      bool range = error.Code is ErrorCode.Pt_TimeOutOfRange or ErrorCode.Ot_TimeOutOfRange ||
        error.Code == ErrorCode.Gen_UnrecognizedParameters && error.Description.StartsWith("Время ", StringComparison.Ordinal);
      if (!range && error.Code != ErrorCode.Gen_UnrecognizedParameters)
        continue;

      string fragment = Compact(error.SourceFragment);
      Match? selected = null;
      if (range && consumed != null)
      {
        // При ошибке диапазона сама разобранная запись неверна; не выделяем её дубль в другой стадии.
        selected = candidates.FirstOrDefault(candidate => Contains(candidate, consumed)) ?? consumed;
      }
      else
      {
        var best = candidates
          .Where(candidate => !used.Contains(candidate.Index) &&
            (candidate.Groups["unit"].Length == 0 || TimeLikeUnitPattern.IsMatch(candidate.Groups["unit"].Value)) &&
            (consumed == null || candidate.Index != consumed.Index || candidate.Length != consumed.Length))
          .Select(candidate => (Candidate: candidate, Score: Score(candidate, consumed, fragment,
            model is PiCommandModel && IsInsideOptions(stage, candidate))))
          .Where(item => item.Score > 0)
          .OrderByDescending(item => item.Score)
          .ThenByDescending(item => item.Candidate.Length)
          .FirstOrDefault();
        selected = best.Candidate;
      }

      if (selected != null && SetSelection(error, offset + selected.Index, selected.Length, lines, startLine) && !range)
        used.Add(selected.Index);
    }
  }

  private static bool Contains(Match outer, Match inner) =>
    outer.Index <= inner.Index && outer.Index + outer.Length >= inner.Index + inner.Length;

  private static string Compact(string text) =>
    string.Concat(text.Where(ch => !char.IsWhiteSpace(ch))).Trim(',', ';');

  private static bool IsInsideOptions(string stage, Match candidate)
  {
    var prefix = stage[..candidate.Index];
    return prefix.Count(ch => ch == '(') > prefix.Count(ch => ch == ')');
  }

  /// <summary>Сопоставляет остаток парсера с целым исходным операндом, в том числе частично разобранным.</summary>
  private static int Score(Match candidate, Match? consumed, string fragment, bool insideOptions)
  {
    string token = Compact(candidate.Value);
    if (fragment.Length == 0) return 0;
    if (token == fragment) return 100;
    if (token.Equals(fragment, StringComparison.OrdinalIgnoreCase)) return 98;

    // Плюс может быть удалён процессором напряжения ПИ; исходное выделение должно включать его.
    if (token.TrimStart('+', '-').Equals(fragment, StringComparison.OrdinalIgnoreCase)) return 90;

    // Например, из ошибочного «1,,5с» парсер уже извлёк «5с», но ошибка относится ко всему операнду.
    if (consumed != null && Contains(candidate, consumed) &&
        Compact(candidate.Value.Remove(consumed.Index - candidate.Index, consumed.Length)).Equals(fragment, StringComparison.OrdinalIgnoreCase))
      return 95;

    // Только время внутри ошибочной записи вариантов напряжения; смешанный остаток других
    // параметров не сужаем до одного токена — его обработает существующий resolver.
    if (insideOptions && fragment.Contains('(') && TimeUnitPattern.IsMatch(candidate.Groups["unit"].Value) &&
        fragment.Contains(token, StringComparison.OrdinalIgnoreCase))
      return 50;
    return 0;
  }

  /// <summary>Указывает строку и диапазон в compacted source; ParseSourceCommand восстановит физические координаты.</summary>
  private static bool SetSelection(ErrorItem error, int offset, int length, IReadOnlyList<string> lines, int startLine)
  {
    int lineStart = 0;
    for (int index = 0; index < lines.Count; index++)
    {
      int lineEnd = lineStart + lines[index].Length;
      if (offset >= lineStart && offset + length <= lineEnd)
      {
        error.SourceLineNumber = startLine + index;
        error.SourceSelection = new IssueSelectionHint(offset - lineStart, length);
        return true;
      }
      lineStart = lineEnd;
    }
    return false;
  }
}
