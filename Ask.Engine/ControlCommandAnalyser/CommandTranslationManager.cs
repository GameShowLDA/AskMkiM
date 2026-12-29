using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.EventCore.Adapters;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.View.EditorHost.TextEditor;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using Ask.Engine.ControlCommandAnalyser.Parser.Vsh;
using Ask.Engine.ControlCommandAnalyser.ComandBody;
using Ask.Engine.ControlCommandAnalyser.Formatter.Base;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Model.Ks;
using Ask.Engine.ControlCommandAnalyser.Parser;
using Ask.Engine.ControlCommandAnalyser.Validation;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser
{
  public partial class CommandTranslationManager
  {
    private static readonly Regex CommandHeaderRegex = new(@"^\s*(\d+)\s+([\p{L}_]+)(?=\s|$)", RegexOptions.Compiled);
    private static readonly Regex MalformedCommandHeaderRegex = new(@"^\s*(?<token>\d+[\p{L}_][^\s]*)", RegexOptions.Compiled);
    private static readonly Regex EmbeddedCommandNumberRegex = new(
      @"(?<![\p{L}\p{N}_])(?<number>\d+)\s+",
      RegexOptions.Compiled);
    private static readonly Regex NonWhitespaceTokenRegex = new(@"\S+", RegexOptions.Compiled);
    private readonly List<ICommandParser> _parsers;
    private readonly List<ICommandFormatter> _formatters;
    private readonly List<ICommandBody> _commandBodyBuilders;

    public CommandTranslationManager() : this(GetAllParsers()) { }

    internal CommandTranslationManager(IEnumerable<ICommandParser> parsers)
    {
      _parsers = parsers.ToList();
      _formatters = GetAllFormatters();
      _commandBodyBuilders = GetAllCommandBuilders();
    }

    private static List<ICommandParser> GetAllParsers()
    {
      var iface = typeof(ICommandParser);

      return Assembly.GetExecutingAssembly()
        .GetTypes()
        .Where(t => !t.IsAbstract && iface.IsAssignableFrom(t))
        .Select(t => Activator.CreateInstance(t))
        .OfType<ICommandParser>()
        .ToList();
    }

    private static List<ICommandFormatter> GetAllFormatters()
    {
      var iface = typeof(ICommandFormatter);
      return Assembly.GetExecutingAssembly()
        .GetTypes()
        .Where(t => !t.IsAbstract && iface.IsAssignableFrom(t))
        .Select(t => Activator.CreateInstance(t))
        .OfType<ICommandFormatter>()
        .ToList();
    }

    private static List<ICommandBody> GetAllCommandBuilders()
    {
      var iface = typeof(ICommandBody);
      return Assembly.GetExecutingAssembly()
        .GetTypes()
        .Where(t => !t.IsAbstract && iface.IsAssignableFrom(t))
        .Select(t => Activator.CreateInstance(t))
        .OfType<ICommandBody>()
        .ToList();
    }

    /// <summary>
    /// Парсит, форматирует, выводит в адаптер. Возвращает модели команд.
    /// </summary>
    public List<BaseCommandModel> ParseAllAndDisplay(string text, ITextEditorView adapter)
    {
      var result = BuildTranslation(text);
      adapter.Text = result.FormattedText;
      return result.Models;
    }

    /// <summary>
    /// Формирует каноничное представление исходного текста программы контроля
    /// без изменения логики команд. В отличие от трансляции, не добавляет
    /// автоматически недостающие команды и не разворачивает текст в OPKW-вид.
    /// </summary>
    /// <param name="text">Исходный текст программы.</param>
    /// <returns>Отформатированный исходный текст.</returns>
    public string BuildFormattedSourceText(string text)
    {
      if (string.IsNullOrWhiteSpace(text))
      {
        return string.Empty;
      }

      var models = ParseAll(text, emitMessages: false);
      var originalSourceLines = models.ToDictionary(
        model => model,
        model => model.SourceLines?.ToList() ?? new List<string>());

      SetSourseLines(models);

      var formattedLines = new List<string>();

      foreach (var model in models)
      {
        var lines = model switch
        {
          UnknownCommandModel => NormalizeUnknownSourceLines(originalSourceLines[model]),
          _ when PreserveInvalidTimeCommandSource(model) => NormalizeUnknownSourceLines(originalSourceLines[model]),
          CpCommandModel or CuCommandModel => NormalizeVerbatimBodySourceLines(
            originalSourceLines[model],
            model.CommandNumber,
            model.Mnemonic),
          _ => NormalizeGeneratedSourceLines(model.SourceLines),
        };

        formattedLines.AddRange(lines);
      }

      return string.Join(Environment.NewLine, formattedLines);
    }

    /// <summary>Сохраняет ошибочный параметр команды времени, чтобы форматирование не делало её допустимой.</summary>
    private static bool PreserveInvalidTimeCommandSource(BaseCommandModel model)
    {
      if (model is not (SiCommandModel or PiCommandModel or PtCommandModel or OtCommandModel or
        PrCommandModel or KsCommandModel or EhtCommandModel or PeCommandModel))
        return false;

      // Для преобразованной ПЭ не изменяем прежнее форматирование иных параметров ПР.
      if (model.Warnings.Any(warning => warning.Code == WarningCode.Gen_PeToPrCommandAddedAutomatically))
        return model.Errors.Any(error => error.Code == ErrorCode.Gen_UnrecognizedParameters &&
          TimeParser.IsPotentialTimeOperand(error.SourceFragment));

      static bool InvalidParameter(ErrorItem error) => error.Code is ErrorCode.Gen_UnrecognizedParameters
        or ErrorCode.Pt_TimeOutOfRange or ErrorCode.Ot_TimeOutOfRange;
      return model.Errors.Any(InvalidParameter) ||
        model is PiCommandModel { SiCommand: { } si } && si.Errors.Any(InvalidParameter);
    }

    /// <summary>
    /// Строит результат трансляции без прямой записи в UI-редактор.
    /// Это позволяет безопасно выполнять тяжёлую часть трансляции в фоновом потоке.
    /// </summary>
    /// <param name="text">Исходный текст программы контроля.</param>
    /// <param name="progress">Необязательный канал для передачи этапов трансляции в UI.</param>
    /// <returns>Скомпилированные модели и итоговый текст трансляции.</returns>
    public TranslationBuildResult BuildTranslation(string text, IProgress<string>? progress = null)
    {
      ReportProgress(progress, "Начало трансляции");
      var models = ParseAll(text);

      if (HasCriticalStructuralErrors(models))
      {
        ExplicitBusPointsValidator.DiscardUnresolvedPoints(models);
        return CompleteCriticalTranslation(models, progress);
      }

      CheckVshModel(models);
      ExplicitBusPointsValidator.Resolve(models);
      CkCommandValidator.ValidateVshCompatibility(models);

      if (HasCriticalStructuralErrors(models))
        return CompleteCriticalTranslation(models, progress);

      ReportProgress(progress, "Формирование данных");
      _ = BuildFormattedText(models);

      ReportProgress(progress, "Проверка взаимосвязей");
      Analyze(models);

      if (HasCriticalStructuralErrors(models))
        return CompleteCriticalTranslation(models, progress);

      ReportProgress(progress, "Формирование данных");
      string formattedText = BuildFormattedText(models);

      ReportProgress(progress, "Готово");
      return new TranslationBuildResult(models, formattedText);
    }

    private VshCommandModel? CheckVshModel(List<BaseCommandModel> models, bool resolveEquipment = true)
    {
      if (models.FirstOrDefault(model => (model is VshCommandModel) == true) == null)
      {
        var rmIndex = models.FindLastIndex(model => model is RmCommandModel);
        if (rmIndex >= 0)
        {
          var commandNumber = System.Numerics.BigInteger.Parse(models[rmIndex].CommandNumber) + 1;
          while (models.Contains(models.FirstOrDefault(m => m.CommandNumber == commandNumber.ToString())))
          {
            commandNumber++;
          }
          var mnemonic = EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.VSH).DisplayName;
          var vshModel = new VshCommandModel
          {
            CommandNumber = commandNumber.ToString(),
            Mnemonic = mnemonic,
            SourceLines = new List<string> { $"{commandNumber} {mnemonic} 2Ш" },
            StartLineNumber = models[rmIndex].StartLineNumber + 1,
            BusStructure = new Dictionary<BusStructureEnum.Type, List<int?>>
            {
              { BusStructureEnum.Type.Bus2, new List<int?> () },
            }
          };
          if (resolveEquipment)
          {
            // Автоматически добавленная ВШ получает тот же снимок назначений,
            // что и явно написанная команда, без обращения к устройствам.
            var inventory = _parsers.OfType<VshCommandParser>().FirstOrDefault()?.Inventory
              ?? BusInventory.ReadFromConfiguration();
            BusStructureParser.ParseVshCommand("2Ш", vshModel, inventory,
              ((RmCommandModel)models[rmIndex]).GetAllDestinationPoints());
            vshModel.BusStructure.TryAdd(BusStructureEnum.Type.Bus2, []);
          }
          vshModel.Warnings.Add(GeneralWarnings.VshCommandAddedAutomatically(vshModel.StartLineNumber, $"{vshModel.CommandNumber} {vshModel.Mnemonic}"));
          models.Insert(rmIndex + 1, vshModel);
          return vshModel;
        }
      }
      return null;
    }

    private TranslationBuildResult CompleteCriticalTranslation(List<BaseCommandModel> models, IProgress<string>? progress)
    {
      ReportProgress(progress, "Трансляция остановлена: критическая ошибка структуры");
      MessageEventAdapter.RaiseInfoMessage("Ошибка трансляции");

      return new TranslationBuildResult(models, BuildFormattedText(models));
    }

    /// <summary>
    /// Форматирует модели команд и выводит их через адаптер.
    /// </summary>
    private void FormatAndDisplay(List<BaseCommandModel> models, ITextEditorView adapter)
    {
      adapter.Text = BuildFormattedText(models);
    }

    /// <summary>
    /// Формирует итоговый текст трансляции и синхронизирует mapping строк.
    /// </summary>
    private string BuildFormattedText(List<BaseCommandModel> models)
    {
      var formattedLines = new List<string>();

      var lineMapping = BuildFormattedTextAndMapping(models, formattedLines);
      AssignFormattedLineNumbers(models, lineMapping);

      return string.Join("\n", formattedLines);
    }

    /// <summary>
    /// Формирует форматированный текст и строит mapping строк исходник → трансляция.
    /// </summary>
    private List<(int SourceLineNumber, int FormattedLineNumber)> BuildFormattedTextAndMapping(List<BaseCommandModel> models, List<string> formattedLines)
    {
      var lineMapping = new List<(int SourceLineNumber, int FormattedLineNumber)>();
      int formattedLineNumber = 0;

      foreach (var model in models)
      {
        var formatter = _formatters.FirstOrDefault(f => f.CanFormat(model));
        IEnumerable<string> lines;

        model.FormattedStartLineNumber = formattedLineNumber;

        // Получаем исходные строки для текущей команды
        List<string> sourceLines = GetSourceLines(model, out int startSourceLineNumber);

        lines = formatter != null ? formatter.Format(model) : sourceLines;

        int countSourceLines = sourceLines.Count;
        int localSourceLineIdx = 0;
        foreach (var line in lines)
        {
          var splitStr = line.Split("\n");

          foreach (var item in splitStr)
          {
            if (!string.IsNullOrEmpty(item))
            {
              formattedLines.Add(item);
              formattedLineNumber++;
            }
          }

          int sourceLineNumber = (localSourceLineIdx < countSourceLines)
              ? startSourceLineNumber + localSourceLineIdx
              : startSourceLineNumber;

          lineMapping.Add((sourceLineNumber, formattedLineNumber));
          localSourceLineIdx++;
        }
      }
      return lineMapping;
    }

    /// <summary>
    /// Возвращает строки исходника и номер первой строки.
    /// </summary>
    public List<string> GetSourceLines(BaseCommandModel model, out int startSourceLineNumber)
    {
      var sourceLines = new List<string>();
      startSourceLineNumber = 1;

      var sourceLinesProp = model.GetType().GetProperty("SourceLines");
      if (sourceLinesProp != null)
      {
        var srcLines = sourceLinesProp.GetValue(model) as IEnumerable<string>;
        if (srcLines != null)
          sourceLines = srcLines.ToList();
      }
      var startLineProp = model.GetType().GetProperty("StartLineNumber");
      if (startLineProp != null)
      {
        var start = startLineProp.GetValue(model);
        if (start is int i && i > 0)
          startSourceLineNumber = i;
      }
      return sourceLines;
    }

    /// <summary>
    /// Проставляет FormattedLineNumber для всех ошибок.
    /// </summary>
    private void AssignFormattedLineNumbers(List<BaseCommandModel> models, List<(int SourceLineNumber, int FormattedLineNumber)> lineMapping)
    {
      foreach (var model in models)
      {
        if (model.Errors == null) continue;
        foreach (var error in model.Errors)
        {
          var match = lineMapping.FirstOrDefault(m => m.SourceLineNumber == error.SourceLineNumber);
          if (match != default)
            error.FormattedLineNumber = match.FormattedLineNumber;
          else
            error.FormattedLineNumber = -1;
        }
        foreach (var warning in model.Warnings)
        {
          var match = lineMapping.FirstOrDefault(m => m.SourceLineNumber == warning.SourceLineNumber);
          if (match != default)
            warning.FormattedLineNumber = match.FormattedLineNumber;
          else
            warning.FormattedLineNumber = -1;
        }
      }
    }

    /// <summary>
    /// Анализирует собранные модели команд.
    /// </summary>
    private void Analyze(List<BaseCommandModel> models)
    {
      CommandPostAnalyzer.Analyze(models);

      var totalErrorCount = models.Sum(m => m?.Errors?.Count() ?? 0);
      if (totalErrorCount > 0)
      {
        MessageEventAdapter.RaiseInfoMessage("Ошибка трансляции");
      }
      else
      {
        MessageEventAdapter.RaiseInfoMessage("Готово");
      }
    }

    private static bool HasCriticalStructuralErrors(IEnumerable<BaseCommandModel> models)
    {
      return models.Any(HasCriticalStructuralErrors);
    }

    private static bool HasCriticalStructuralErrors(BaseCommandModel model)
    {
      return model.Errors?.Any(CriticalTranslationErrorClassifier.IsCriticalStructural) == true;
    }

    private static void ReportProgress(IProgress<string>? progress, string message)
    {
      MessageEventAdapter.RaiseInfoMessage(message);
      progress?.Report(message);
    }

    /// <summary>
    /// Преобразует текст в список моделей команд.
    /// </summary>
    public List<BaseCommandModel> ParseAll(string text, bool emitMessages = true,
      CancellationToken cancellationToken = default)
    {
      if (emitMessages)
      {
        MessageEventAdapter.RaiseInfoMessage("Сбор данных...");
      }

      text = NormalizeCommandMnemonics(text);
      var sourceColumns = new Dictionary<int, List<int>>();
      var (lines, comments) = PreprocessText.PreprocessTextAndExtractComments(text, sourceColumns: sourceColumns);
      var commands = new List<BaseCommandModel>();

      if (CommandsModel.CommandModels.Count > 0)
        CommandsModel.CommandModels.Clear();

      string commandNumber = null;
      string mnemonic = null;
      var commandLines = new List<string>();
      var sourceLineNumbers = new List<int>();
      int currentStartLine = -1;
      int lastCommandLine = -1;

      foreach (var kvp in lines.OrderBy(x => x.Key))
      {
        cancellationToken.ThrowIfCancellationRequested();
        int lineNumber = kvp.Key;
        string line = kvp.Value;

        var match = CommandHeaderRegex.Match(line);
        var malformedHeaderMatch = !match.Success ? MalformedCommandHeaderRegex.Match(line) : Match.Empty;
        if (match.Success || malformedHeaderMatch.Success)
        {
          // --- закрываем предыдущую команду ---
          if (commandLines.Count > 0 && commandNumber != null && mnemonic != null)
          {
            var model = ParseSourceCommand(commandNumber, mnemonic, currentStartLine + 1, commandLines, sourceLineNumbers, sourceColumns);
            model.StartLineNumber = currentStartLine + 1;

            // Комментарии между предыдущей и текущей командой
            var toAssign = comments
              .Where(c => c.LineIndex >= lastCommandLine && c.LineIndex < lineNumber)
              .ToList();

            foreach (var c in toAssign)
            {
              model.Comment.Add(c.Text);
              comments.Remove(c); // удаляем из общего списка
            }

            if (commands.Any(c => c.CommandNumber == commandNumber))
              model.Errors.Add(GeneralErrors.CommandAlreadyExists(commandNumber, currentStartLine + 1, $"{commandNumber} {mnemonic}"));

            commands.Add(model);
            CommandsModel.CommandModels.Add(model);

            if (HasCriticalStructuralErrors(model) && !CommandsModel.IsAnalysisScope)
              return commands;
          }

          if (match.Success)
          {
            // --- начинаем новую команду ---
            commandNumber = match.Groups[1].Value;
            mnemonic = NormalizeCommandMnemonic(match.Groups[2].Value);
            commandLines = new List<string> { NormalizeCommandLineMnemonic(line, match) };
            sourceLineNumbers = new List<int> { lineNumber + 1 };
            currentStartLine = lineNumber;
            lastCommandLine = lineNumber;
          }
          else
          {
            // Токен, начинающийся с цифр и продолжающийся буквами (например,
            // "1sfv90"), не может быть продолжением предыдущей команды.
            // Сохраняем его отдельной моделью, чтобы ошибка привязалась к этому
            // токену, а не к заголовку предыдущей команды.
            var malformedToken = malformedHeaderMatch.Groups["token"].Value;
            if (CommandsModel.IsAnalysisScope &&
                TryFindRecoverableEmbeddedHeader(
                  line,
                  malformedHeaderMatch.Index + malformedHeaderMatch.Length,
                  out var recovery))
            {
              var recoveredLines = new List<string> { BuildRecoveredSourceLine(line, recovery) };
              var recovered = ParseSourceCommand(
                recovery.CommandNumber,
                recovery.Mnemonic,
                lineNumber + 1,
                recoveredLines,
                new List<int> { lineNumber + 1 });
              recovered.StartLineNumber = lineNumber + 1;
              AddRecoveryErrors(
                recovered,
                GeneralErrors.InvalidCommandHeader(malformedToken, lineNumber + 1, malformedToken),
                recovery,
                lineNumber + 1);
              commands.Add(recovered);
              CommandsModel.CommandModels.Add(recovered);
            }
            else
            {
              var invalid = new UnknownCommandModel
              {
                Mnemonic = malformedToken,
                StartLineNumber = lineNumber + 1,
                SourceLines = new List<string> { line },
              };
              invalid.Errors.Add(GeneralErrors.InvalidCommandHeader(malformedToken, lineNumber + 1, malformedToken));
              commands.Add(invalid);
              CommandsModel.CommandModels.Add(invalid);
            }

            commandNumber = null;
            mnemonic = null;
            commandLines = new List<string>();
            sourceLineNumbers = new List<int>();
            currentStartLine = -1;
            lastCommandLine = lineNumber;
          }
        }
        else if (commandLines.Count > 0)
        {
          commandLines.Add(line);
          sourceLineNumbers.Add(lineNumber + 1);
        }
        else
        {
          // Previously discarded silently, including a completely malformed document.
          var invalid = new UnknownCommandModel
          {
            StartLineNumber = lineNumber + 1,
            SourceLines = new List<string> { line },
          };
          invalid.Errors.Add(new ErrorItem
          {
            SourceLineNumber = lineNumber + 1,
            Description = "Ожидается номер команды и мнемоника, например: 10 ОК Объект.",
          });
          commands.Add(invalid);
          CommandsModel.CommandModels.Add(invalid);
        }
      }

      // --- закрываем последнюю команду ---
      if (commandLines.Count > 0 && commandNumber != null && mnemonic != null)
      {
        cancellationToken.ThrowIfCancellationRequested();
        var model = ParseSourceCommand(commandNumber, mnemonic, currentStartLine + 1, commandLines, sourceLineNumbers, sourceColumns);
        model.StartLineNumber = currentStartLine + 1;

        if (commands.Any(c => c.CommandNumber == commandNumber))
          model.Errors.Add(GeneralErrors.CommandAlreadyExists(commandNumber, currentStartLine + 1, $"{commandNumber} {mnemonic}"));

        // Все оставшиеся комментарии → последней команде
        foreach (var c in comments.ToList())
        {
          model.Comment.Add(c.Text);
          comments.Remove(c);
        }

        commands.Add(model);
        CommandsModel.CommandModels.Add(model);
      }

      return commands;
    }

    private BaseCommandModel ParseSourceCommand(string number, string mnemonic, int startLine,
      List<string> lines, List<int> sourceLineNumbers,
      Dictionary<int, List<int>>? sourceColumns = null)
    {
      BaseCommandModel model;
      try
      {
        model = ParseSingle(number, mnemonic, startLine, lines);
      }
      catch (Exception ex) when (CommandsModel.IsAnalysisScope && ex is not OperationCanceledException)
      {
        Ask.LogLib.LoggerUtility.LogWarning($"Не удалось проверить команду {number} {mnemonic}: {ex.Message}");
        model = new UnknownCommandModel
        {
          CommandNumber = number, Mnemonic = mnemonic, StartLineNumber = startLine,
          SourceLines = new List<string>(lines),
        };
        model.Warnings.Add(new WarningItem
        {
          SourceLineNumber = startLine, Command = $"{number} {mnemonic}",
          Description = "Не удалось завершить проверку команды. Запустите трансляцию для подробной диагностики.",
        });
      }

      if (model is RmCommandModel rm)
      {
        foreach (var pair in rm.Pairs)
        {
          int index = pair.SourceLineNumber - startLine;
          if (index < 0 || index >= sourceLineNumbers.Count) continue;
          pair.SourceLineNumber = sourceLineNumbers[index];
          if (pair.SourceSelection is { } span &&
            sourceColumns?.TryGetValue(pair.SourceLineNumber - 1, out var columns) == true)
          {
            int lastColumn = span.StartIndex + span.Length - 1;
            pair.SourceSelection = lastColumn < columns.Count
              ? new IssueSelectionHint(columns[span.StartIndex], columns[lastColumn] - columns[span.StartIndex] + 1)
              : null;
          }
        }
      }

      TimeDiagnosticLocator.Attach(model, lines, startLine);

      // Parsers number their compacted input consecutively. Restore physical lines
      // after blank lines/comments have been removed by the preprocessor.
      foreach (var issue in model.Errors.Cast<IDisplayIssue>().Concat(model.Warnings))
      {
        if (issue is ErrorItem { Code: ErrorCode.Gen_InvalidReference, SourceFragment.Length: > 0 } referenceError)
        {
          // Resolve against the command's comment-free lines, not its flattened points expression.
          // The selection in the editor still uses the original spelling (for example, "^ 40").
          var referencePattern = string.Join(@"\s*", referenceError.SourceFragment.Select(ch => Regex.Escape(ch.ToString())))
            + @"(?!\s*\d)";
          int referenceLine = lines.FindIndex(line => Regex.IsMatch(line, referencePattern));
          referenceError.SourceLineNumber = referenceLine >= 0 && referenceLine < sourceLineNumbers.Count
            ? sourceLineNumbers[referenceLine]
            : startLine;
          referenceError.Command = $"{number} {mnemonic}";
          continue;
        }

        int index = issue.SourceLineNumber - startLine;
        if (index >= 0 && index < sourceLineNumbers.Count)
        {
          if (issue is ErrorItem error)
          {
            error.SourceLineNumber = sourceLineNumbers[index];
            if (error.SourceSelection is { } span &&
                sourceColumns?.TryGetValue(error.SourceLineNumber - 1, out var columns) == true)
            {
              int lastColumn = span.StartIndex + span.Length - 1;
              error.SourceSelection = lastColumn < columns.Count
                ? new IssueSelectionHint(columns[span.StartIndex], columns[lastColumn] - columns[span.StartIndex] + 1)
                : null;
            }
          }
          if (issue is WarningItem warning) warning.SourceLineNumber = sourceLineNumbers[index];
        }
      }
      return model;
    }

    private static readonly Lazy<List<ICommandParser>> HeaderParsers = new(GetAllParsers);

    internal static bool IsSupportedMnemonic(string mnemonic) =>
      HeaderParsers.Value.Any(parser => parser.CanParse(NormalizeCommandMnemonic(mnemonic)));

    /// <summary>Returns one-based physical lines starting recognized control-program commands.</summary>
    public static IEnumerable<int> FindCommandHeaderLines(string text)
    {
      var (lines, _) = PreprocessText.PreprocessTextAndExtractComments(text);
      foreach (var (lineIndex, line) in lines.OrderBy(pair => pair.Key))
      {
        var header = CommandHeaderRegex.Match(line);
        if (header.Success)
        {
          var mnemonic = NormalizeCommandMnemonic(header.Groups[2].Value);
          if (HeaderParsers.Value.Any(parser => parser.CanParse(mnemonic)))
            yield return lineIndex + 1;
        }
      }
    }

    public static string NormalizeCommandMnemonics(string text)
    {
      if (string.IsNullOrEmpty(text))
      {
        return text;
      }

      var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
      var changed = false;

      for (var i = 0; i < lines.Length; i++)
      {
        var match = CommandHeaderRegex.Match(lines[i]);
        if (!match.Success)
        {
          continue;
        }

        var normalizedLine = NormalizeCommandLineMnemonic(lines[i], match);
        if (!string.Equals(lines[i], normalizedLine, StringComparison.Ordinal))
        {
          lines[i] = normalizedLine;
          changed = true;
        }
      }

      return changed ? string.Join("\n", lines) : text;
    }

    private BaseCommandModel ParseSingle(string commandNumber, string mnemonic, int lineNumber, List<string> lines)
    {
      mnemonic = NormalizeCommandMnemonic(mnemonic);

      foreach (var parser in _parsers)
        if (parser.CanParse(mnemonic))
        {
          if (parser is VshCommandParser vshParser)
          {
            var rm = CommandsModel.CommandModels.OfType<RmCommandModel>().LastOrDefault();
            var vsh = (VshCommandModel)vshParser.Parse(commandNumber, mnemonic, lineNumber, lines,
              rm?.GetAllDestinationPoints());
            if (rm is not null)
              VshRmGroupValidator.Validate(vsh, rm);
            return vsh;
          }
          return parser.Parse(commandNumber, mnemonic, lineNumber, lines);
        }

      // Live diagnostics may recover a known command that starts later in the
      // same physical line. This lets its regular parser report precise body
      // errors even when an earlier unknown header would otherwise hide them.
      // Normal translation remains strict and never enters this recovery path.
      if (CommandsModel.IsAnalysisScope && lines.Count > 0)
      {
        var sourceHeader = CommandHeaderRegex.Match(lines[0]);
        int searchStart = sourceHeader.Success ? sourceHeader.Index + sourceHeader.Length : 0;
        if (TryFindRecoverableEmbeddedHeader(lines[0], searchStart, out var recovery))
        {
          var recoveredLines = new List<string>(lines)
          {
            [0] = BuildRecoveredSourceLine(lines[0], recovery)
          };
          var recovered = ParseSingle(
            recovery.CommandNumber,
            recovery.Mnemonic,
            lineNumber,
            recoveredLines);
          AddRecoveryErrors(
            recovered,
            GeneralErrors.UnknownCommand(mnemonic, lineNumber, $"{commandNumber} {mnemonic}"),
            recovery,
            lineNumber);
          return recovered;
        }
      }

      var unknownCommandModel = new UnknownCommandModel
      {
        CommandNumber = commandNumber,
        Mnemonic = mnemonic,
        SourceLines = new List<string>(lines),
        Errors = new List<ErrorItem>
        {
          GeneralErrors.UnknownCommand(mnemonic, lineNumber, $"{commandNumber} {mnemonic}")
        }
      };
      unknownCommandModel.SourceLines[0] = unknownCommandModel.SourceLines[0] + " (Неизвестная команда!)";
      for (int i = 1; i < unknownCommandModel.SourceLines.Count; i++)
      {
        if (!string.IsNullOrEmpty(unknownCommandModel.SourceLines[i]) && !string.IsNullOrWhiteSpace(unknownCommandModel.SourceLines[i]))
        {
          unknownCommandModel.SourceLines[i] += " !";
        }
      }

      return unknownCommandModel;
    }

    private bool TryFindRecoverableEmbeddedHeader(
      string line,
      int searchStart,
      out RecoveredCommandHeader recovery)
    {
      recovery = default;
      if (string.IsNullOrWhiteSpace(line) || searchStart >= line.Length)
        return false;

      for (var numberMatch = EmbeddedCommandNumberRegex.Match(line, Math.Max(0, searchStart));
           numberMatch.Success;
           numberMatch = numberMatch.NextMatch())
      {
        int mnemonicStart = numberMatch.Index + numberMatch.Length;
        var mnemonic = new StringBuilder();
        int tokenCount = 0;

        for (var tokenMatch = NonWhitespaceTokenRegex.Match(line, mnemonicStart);
             tokenMatch.Success && tokenCount < 4;
             tokenMatch = tokenMatch.NextMatch())
        {
          tokenCount++;
          if (tokenMatch.Value.Any(character => !char.IsLetter(character) && character != '_'))
            break;

          foreach (char character in tokenMatch.Value)
          {
            if (IsCyrillicLetter(character) || character == '_')
              mnemonic.Append(char.ToUpperInvariant(character));
          }

          string candidate = mnemonic.ToString();
          if (candidate.Length > 0 && _parsers.Any(parser => parser.CanParse(candidate)))
          {
            int mnemonicEnd = tokenMatch.Index + tokenMatch.Length;
            recovery = new RecoveredCommandHeader(
              numberMatch.Groups["number"].Value,
              candidate,
              line[mnemonicStart..mnemonicEnd].Trim(),
              mnemonicEnd);
            return true;
          }

          // Production mnemonics are short. Once four Cyrillic characters have
          // accumulated without a parser match, continuing into the command body
          // would make recovery increasingly ambiguous.
          if (mnemonic.Length >= 4)
            break;
        }
      }

      return false;
    }

    private static string BuildRecoveredSourceLine(string line, RecoveredCommandHeader recovery)
    {
      return $"{recovery.CommandNumber} {recovery.Mnemonic}{line[recovery.SourceMnemonicEnd..]}";
    }

    private static void AddRecoveryErrors(
      BaseCommandModel model,
      ErrorItem leadingError,
      RecoveredCommandHeader recovery,
      int lineNumber)
    {
      // The recovered command header was synthesized, so its columns do not
      // necessarily coincide with the characters of the original header.
      foreach (var error in model.Errors.Where(error => error.SourceLineNumber == lineNumber))
        error.SourceSelection = null;
      model.Errors.Insert(0, leadingError);
      if (string.Equals(recovery.SourceMnemonic, recovery.Mnemonic, StringComparison.OrdinalIgnoreCase))
        return;

      model.Errors.Insert(1, GeneralErrors.InvalidCommandMnemonic(
        recovery.SourceMnemonic,
        recovery.Mnemonic,
        lineNumber,
        $"{recovery.CommandNumber} {recovery.Mnemonic}"));
    }

    private static bool IsCyrillicLetter(char character)
    {
      return char.IsLetter(character) && character is >= '\u0400' and <= '\u052F';
    }

    private readonly record struct RecoveredCommandHeader(
      string CommandNumber,
      string Mnemonic,
      string SourceMnemonic,
      int SourceMnemonicEnd);

    private static string NormalizeCommandMnemonic(string mnemonic)
    {
      return (mnemonic ?? string.Empty).ToUpperInvariant();
    }

    private static string NormalizeCommandLineMnemonic(string line, Match match)
    {
      var mnemonicGroup = match.Groups[2];
      var normalizedMnemonic = NormalizeCommandMnemonic(mnemonicGroup.Value);
      if (string.Equals(mnemonicGroup.Value, normalizedMnemonic, StringComparison.Ordinal))
      {
        return line;
      }

      return line[..mnemonicGroup.Index]
        + normalizedMnemonic
        + line[(mnemonicGroup.Index + mnemonicGroup.Length)..];
    }

    public void SetSourseLines(List<BaseCommandModel> models)
    {
      foreach (var model in models)
      {
        var newSourseLines = new StringBuilder();
        var commandNumberProp = model.GetType().GetProperty("CommandNumber");
        if (commandNumberProp != null)
        {
          var commandNumber = commandNumberProp.GetValue(model) as string;
          if (commandNumber != null && !string.IsNullOrEmpty(commandNumber))
          {
            newSourseLines.Append($"{commandNumber} ");
          }
        }
        var mnemonicProp = model.GetType().GetProperty("Mnemonic");
        if (mnemonicProp != null)
        {
          var mnemonic = mnemonicProp.GetValue(model) as string;
          if (mnemonic != null && !string.IsNullOrEmpty(mnemonic))
          {
            newSourseLines.Append($"{mnemonic}  ");
          }
        }
        var algorithmKeyProp = model.GetType().GetProperty("AlgorithmKey");
        if (algorithmKeyProp != null)
        {
          var algorithmKey = algorithmKeyProp.GetValue(model) as IEnumerable<string>;
          if (algorithmKey != null)
          {
            var algorithmKeysList = algorithmKey.ToList();
            foreach (var key in algorithmKeysList)
            {
              if (!string.IsNullOrEmpty(key) && !string.IsNullOrWhiteSpace(key))
              {
                newSourseLines.Append($"{key}, ");
              }
            }
            //for (int i = 0; i < algorithmKeysList.Count; i++)
            //{
            //  if (!string.IsNullOrEmpty(algorithmKeysList[i]) && !string.IsNullOrWhiteSpace(algorithmKeysList[i]) && i < algorithmKeysList.Count - 1)
            //  {
            //    newSourseLines.Append($"{algorithmKeysList[i]}, ");
            //  }
            //  else
            //  {
            //    newSourseLines.Append($"{algorithmKeysList[i]} ");
            //  }
            //}
          }
        }
        var pointsLine = new StringBuilder();
        var pointsLineProp = model.GetType().GetProperty("PointsSourse");
        if (pointsLineProp != null)
        {
          var points = pointsLineProp.GetValue(model) as string;
          if (points == null || string.IsNullOrEmpty(points))
          {
            points = string.Empty;
          }
          pointsLine.Append(FormatPointsSourceForDisplay(points));
        }

        var commentsLine = new StringBuilder();
        var commentsLineProp = model.GetType().GetProperty("Comment");
        if (commentsLineProp != null)
        {
          var comments = commentsLineProp.GetValue(model) as IEnumerable<string>;
          if (comments != null && comments.Count() > 0)
          {
            var commentsList = comments.ToList();
            for (int i = 0; i < commentsList.Count; i++)
            {
              if (!string.IsNullOrEmpty(commentsList[i]) && !string.IsNullOrWhiteSpace(commentsList[i]) && i < commentsList.Count - 1)
              {
                commentsLine.Append($"{commentsList[i]}\n");
              }
              else
              {
                commentsLine.Append($"\t{commentsList[i]}\n");
              }
            }
          }
        }

        var bodyCreator = _commandBodyBuilders.FirstOrDefault(f => f.CanCreate(model));
        if (bodyCreator != null)
        {
          newSourseLines = bodyCreator.Create(model, newSourseLines);
        }
        else
        {
          foreach (var line in model.SourceLines)
          {
            newSourseLines.AppendLine(line);
          }
        }

        model.SourceLines = new List<string> { newSourseLines.ToString() };
        // Шинные команды уже записывают свой блок в специализированном body builder.
        // Повторная запись того же списка создаёт дубли точек или некорректный СК.
        if (model is not (PtCommandModel or OtCommandModel or CkCommandModel) &&
            !string.IsNullOrEmpty(pointsLine.ToString()) && !string.IsNullOrWhiteSpace(pointsLine.ToString()))
        {
          model.SourceLines.Add($"{pointsLine.ToString()}");
        }
        if (!string.IsNullOrEmpty(commentsLine.ToString()) && !string.IsNullOrWhiteSpace(commentsLine.ToString()))
        {
          model.SourceLines.Add($"{commentsLine.ToString()}");
        }
      }
    }

    private static IEnumerable<string> NormalizeGeneratedSourceLines(IEnumerable<string>? sourceLines)
    {
      if (sourceLines == null)
      {
        yield break;
      }

      bool isFirstLine = true;
      foreach (var raw in ExpandMultilineEntries(sourceLines))
      {
        var line = raw.TrimEnd();
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        if (isFirstLine)
        {
          yield return line.TrimStart();
          isFirstLine = false;
          continue;
        }

        yield return $"\t{line.TrimStart()}";
      }
    }

    private static string FormatPointsSourceForDisplay(string points)
    {
      if (string.IsNullOrWhiteSpace(points))
      {
        return string.Empty;
      }

      var formatted = Regex.Replace(
        points.Trim(),
        @"(?<!^)\*",
        Environment.NewLine + "*");

      return "\t" + formatted.Replace(Environment.NewLine, Environment.NewLine + "\t");
    }

    private static IEnumerable<string> NormalizeUnknownSourceLines(IEnumerable<string>? sourceLines)
    {
      if (sourceLines == null)
      {
        yield break;
      }

      bool isFirstLine = true;
      foreach (var raw in ExpandMultilineEntries(sourceLines))
      {
        var line = raw.TrimEnd();
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        if (isFirstLine)
        {
          yield return line.TrimStart();
          isFirstLine = false;
          continue;
        }

        yield return $"\t{line.TrimStart()}";
      }
    }

    private static IEnumerable<string> NormalizeVerbatimBodySourceLines(
      IEnumerable<string>? sourceLines,
      string? commandNumber,
      string? mnemonic)
    {
      if (sourceLines == null)
      {
        yield break;
      }

      bool isFirstLine = true;
      foreach (var raw in ExpandMultilineEntries(sourceLines))
      {
        var line = raw.TrimEnd();
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        if (isFirstLine)
        {
          yield return NormalizePreservedHeaderLine(line, commandNumber, mnemonic);
          isFirstLine = false;
          continue;
        }

        yield return line;
      }
    }

    private static string NormalizePreservedHeaderLine(string line, string? commandNumber, string? mnemonic)
    {
      var trimmedLine = line.TrimStart();
      if (string.IsNullOrEmpty(commandNumber) || string.IsNullOrEmpty(mnemonic))
      {
        return trimmedLine;
      }

      var match = CommandHeaderRegex.Match(trimmedLine);
      if (!match.Success)
      {
        return trimmedLine;
      }

      var headerSuffix = trimmedLine[(match.Index + match.Length)..];
      return $"{commandNumber} {mnemonic}{headerSuffix}";
    }

    private static IEnumerable<string> ExpandMultilineEntries(IEnumerable<string> sourceLines)
    {
      foreach (var entry in sourceLines)
      {
        if (string.IsNullOrEmpty(entry))
        {
          continue;
        }

        foreach (var line in entry.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
          yield return line;
        }
      }
    }
  }

  public sealed class TranslationBuildResult
  {
    public TranslationBuildResult(List<BaseCommandModel> models, string formattedText)
    {
      Models = models;
      FormattedText = formattedText;
    }

    public List<BaseCommandModel> Models { get; }

    public string FormattedText { get; }
  }

  public class UnknownCommandModel : BaseCommandModel { }
}
