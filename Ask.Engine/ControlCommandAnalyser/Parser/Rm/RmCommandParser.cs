using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Config.Base;
using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Services.Translator;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.RmTranslation.Diagnostics;
using Ask.Engine.ControlCommandAnalyser.RmTranslation.Translation;
using System.Text;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Rm
{
  public class RmCommandParser : ICommandParser
  {
    private readonly Func<IReadOnlyCollection<LegacyRelaySwitchModuleInfo>> relaySwitchModuleInfoProvider;
    private readonly bool? legacyOverride;

    public RmCommandParser()
      : this(LoadRelaySwitchModuleInfoFromDatabase)
    {
    }

    public RmCommandParser(Func<IReadOnlyCollection<LegacyRelaySwitchModuleInfo>> relaySwitchModuleInfoProvider)
      : this(relaySwitchModuleInfoProvider, null)
    {
    }

    /// <summary>Позволяет автотестам выбрать режим адресации без изменения пользовательской конфигурации.</summary>
    internal RmCommandParser(Func<IReadOnlyCollection<LegacyRelaySwitchModuleInfo>> relaySwitchModuleInfoProvider, bool? legacyOverride)
    {
      this.relaySwitchModuleInfoProvider = relaySwitchModuleInfoProvider ?? throw new ArgumentNullException(nameof(relaySwitchModuleInfoProvider));
      this.legacyOverride = legacyOverride;
    }

    public bool CanParse(MnemonicIdentifier mnemonic)
    => mnemonic.Mnemonic.MatchesEnum(OrganizationalComands.RM);

    public BaseCommandModel Parse(string commandNumber, string mnemonic, int numberLine, List<string> lines)
    {
      lines ??= new List<string>();
      var model = new RmCommandModel
      {
        CommandNumber = commandNumber,
        SourceLines = lines == null
                            ? new List<string>()
                            : new List<string>(lines),
        StartLineNumber = numberLine,
      };

      var bodyBuilder = new StringBuilder();
      var bodyLines = new List<BodyLine>();
      var sourceColumns = new Dictionary<int, List<int>>();
      var processedLines = CommentsParser.ParseComments(lines, model, sourceColumns);

      // CommentsParser retains the input row indices in lines, even when its
      // compact result drops a blank or comment-only row.
      for (int i = 0; i < lines.Count; i++)
      {
        var source = lines[i];
        int column = source.Length - source.TrimStart().Length;
        var line = source.Trim();
        if (i == 0)
        {
          var match = Regex.Match(
            line,
            @"^\s*\d+\s+[\p{L}_]{2,}(?=\s|$)\s*(.*)$",
            RegexOptions.IgnoreCase);
          if (match.Success)
          {
            column += match.Groups[1].Index;
            line = match.Groups[1].Value.TrimEnd();
          }
        }

        if (line.Length == 0)
          continue;

        bodyLines.Add(new BodyLine(bodyBuilder.Length, line.Length, i, column));
        bodyBuilder.Append(line).Append('\n');
      }

      lines.Clear();
      lines.AddRange(processedLines);

      var body = bodyBuilder.ToString();
      model.PointsSourse = body.Trim();
      var pairs = ParseParts(body, model, bodyLines, sourceColumns);
      model.Pairs = pairs;

      foreach (var pair in pairs)
        AddPair(model, pair);

      return model;
    }

    private readonly record struct BodyLine(int Start, int Length, int Index, int Column);
    private static readonly IComparer<BodyLine> BodyLineStartComparer =
      Comparer<BodyLine>.Create((left, right) => left.Start.CompareTo(right.Start));

    private List<RmPairModel> ParseParts(string body, RmCommandModel model,
      List<BodyLine> bodyLines, Dictionary<int, List<int>> sourceColumns)
    {
      var result = new List<RmPairModel>();
      var hasPartSeparators = body.Contains('*');
      var sourceParts = hasPartSeparators
        ? body.Split('*')
        : new[] { body };
      ControlAddressTranslationEngine? translationEngine = null;

      int nextPartOffset = 0;
      foreach (var sourcePart in sourceParts)
      {
        int partOffset = nextPartOffset + sourcePart.Length - sourcePart.TrimStart().Length;
        nextPartOffset += sourcePart.Length + 1; // include the separator
        var partText = sourcePart.Trim();
        if (partText.Length == 0)
          continue;

        var part = CreatePart(partText, hasPartSeparators, model, out int partBodyOffset);
        translationEngine ??= new ControlAddressTranslationEngine(CreateTranslationOptions());
        var translation = translationEngine.Translate(part.SourceText);
        foreach (var diagnostic in translation.Diagnostics)
          AddDiagnostic(model, diagnostic, part.SourceText,
            partOffset + partBodyOffset, bodyLines, sourceColumns);

        foreach (var duplicate in translation.Entries
          .GroupBy(entry => entry.MachineAddress)
          .Where(group => group.Count() > 1))
        {
          model.ReportedDuplicateDestinationPoints.Add(duplicate.Key.ToString());
        }

        var pairs = translation.Entries
          .Select(entry =>
          {
            var (line, selection, fragment) = LocateSource(model, entry.SourceMachineSpan, part.SourceText,
              partOffset + partBodyOffset, bodyLines, sourceColumns);
            return new RmPairModel
            {
              OkPoint = entry.ObjectAddress.Value,
              Synonym = entry.Synonym?.Value,
              AskInput = entry.MachineAddress.ToString(),
              LegacyAskInput = entry.SourceMachineAddress.ToString(),
              SourceLineNumber = line,
              SourceSelection = selection,
              SourceFragment = fragment
            };
          })
          .ToList();
        foreach (var pair in pairs)
        {
          pair.PartNumber = part.PartNumber;
          part.Pairs.Add(pair);
          result.Add(pair);
        }

        if (part.Pairs.Count > 0 || part.PartNumber.HasValue)
          model.Parts.Add(part);
      }

      if (result.Count == 0 && model.Errors.Count == 0)
      {
        model.Errors.Add(RmErrors.EmptyCommandBody(
          model.StartLineNumber,
          $"{model.CommandNumber} {model.Mnemonic}"));
      }

      return result;
    }

    private RmTranslationOptions CreateTranslationOptions()
    {
      var modules = relaySwitchModuleInfoProvider().ToArray();

      bool legacy = legacyOverride ?? ExecutionConfig.GetIsLegacyCompatibilityModeEnabled();
      if (legacy && !CommandsModel.IsAnalysisScope)
        InitializeCompatibilityPointsMap(modules);

      if (modules.Length == 0)
        return RmTranslationOptions.Default;

      ILegacyAddressMapper addressMapper = legacy
        ? new RelaySwitchModuleLegacyAddressMapper(modules)
        : new RelaySwitchModuleAddressValidator(modules);

      return new RmTranslationOptions(SynonymBindingMode.ObjectThenSynonym, addressMapper);
    }

    /// <summary>
    /// Заполняет таблицу соответствия реальных и устаревших адресов точек.
    /// </summary>
    /// <param name="modules">Параметры модулей коммутации.</param>
    private static void InitializeCompatibilityPointsMap(
      IReadOnlyCollection<LegacyRelaySwitchModuleInfo> modules)
    {
      var compatibilityPointsMap = new Dictionary<PointModel, PointModel>();
      var legacyModuleNumber = 1;
      var legacyPointNumber = 1;

      foreach (var module in modules.OrderBy(module => module.Number))
      {
        for (var realPointNumber = 1; realPointNumber <= module.PointCount; realPointNumber++)
        {
          var realPoint = new PointModel
          {
            DeviceNumber = module.NumberChassis,
            ModuleNumber = module.Number,
            PointNumber = realPointNumber
          };
          var legacyPoint = new PointModel
          {
            DeviceNumber = module.NumberChassis,
            ModuleNumber = legacyModuleNumber,
            PointNumber = legacyPointNumber
          };

          compatibilityPointsMap[realPoint] = legacyPoint;

          legacyPointNumber++;
          if (legacyPointNumber > 100)
          {
            legacyPointNumber = 1;
            legacyModuleNumber++;
          }
        }
      }

      LegacyCompatibilityMapper.SetCompatibilityPointsMap(compatibilityPointsMap);
    }

    private static IReadOnlyCollection<LegacyRelaySwitchModuleInfo> LoadRelaySwitchModuleInfoFromDatabase()
    {
      return Ask.DataBase.Engine.Static.Devices.RelaySwitchModules
        .GetAllAsync()
        .GetAwaiter()
        .GetResult()
        .Select(module => new LegacyRelaySwitchModuleInfo(module.Number, module.PointCount, module.NumberChassis))
        .ToArray();
    }

    private static RmPartModel CreatePart(string partText, bool requirePartNumber, RmCommandModel model,
      out int partBodyOffset)
    {
      var part = new RmPartModel();
      partBodyOffset = 0;
      var match = Regex.Match(partText, @"^\s*[Чч]\s*=\s*(?<number>\d+)\b\s*(?<tail>.*)$", RegexOptions.Singleline);

      if (match.Success)
      {
        part.PartNumber = int.Parse(match.Groups["number"].Value);
        var tail = match.Groups["tail"];
        partBodyOffset = tail.Index + tail.Length - tail.Value.TrimStart().Length;
        part.SourceText = tail.Value.Trim();
      }
      else
      {
        part.SourceText = partText;
        if (requirePartNumber)
        {
          model.Errors.Add(RmErrors.CannotParseExpression(
            $"Ожидался номер части Ч=...: {partText}",
            model.StartLineNumber,
            $"{model.CommandNumber} {model.Mnemonic}"));
        }
      }

      return part;
    }

    private static void AddPair(RmCommandModel model, RmPairModel pair)
    {
      if (PointModel.ParsePointString(pair.AskInput) == null)
      {
        model.Errors.Add(RmErrors.CannotParseExpression(
          pair.AskInput,
          model.StartLineNumber,
          $"{model.CommandNumber} {model.Mnemonic}"));
        return;
      }

      if (ContainsPointKey(model, pair.OkPoint))
      {
        return;
      }
      else
      {
        model.PointsMap[pair.OkPoint] = pair.AskInput;
      }

      if (!string.IsNullOrWhiteSpace(pair.Synonym))
      {
        if (ContainsPointKey(model, pair.Synonym))
        {
          return;
        }
        else
        {
          model.SynonymMap[pair.Synonym] = pair.AskInput;
        }
      }
    }

    private static bool ContainsPointKey(RmCommandModel model, string pointKey)
    {
      var normalizedKey = RmCommandModel.NormalizePointKey(pointKey);
      return model.PointsMap.Keys
        .Concat(model.SynonymMap.Keys)
        .Any(key => string.Equals(RmCommandModel.NormalizePointKey(key), normalizedKey, StringComparison.OrdinalIgnoreCase));
    }

    private static void AddDiagnostic(
      RmCommandModel model,
      RmDiagnostic diagnostic,
      string sourceText,
      int bodyOffset,
      List<BodyLine> bodyLines,
      Dictionary<int, List<int>> sourceColumns)
    {
      if (diagnostic.Severity != DiagnosticSeverity.Error)
        return;

      var (lineNumber, selection, sourceFragment) = LocateSource(model, diagnostic.Span, sourceText,
        bodyOffset, bodyLines, sourceColumns);

      var error = RmErrors.TranslationDiagnostic(
        diagnostic.Message,
        sourceFragment,
        lineNumber,
        $"{model.CommandNumber} {model.Mnemonic}");
      error.SourceSelection = selection;
      model.Errors.Add(error);
    }

    /// <summary>Сопоставляет диапазон выражения с исходной строкой РМ.</summary>
    private static (int Line, IssueSelectionHint? Selection, string? Fragment) LocateSource(
      RmCommandModel model, TextSpan span, string sourceText, int bodyOffset,
      List<BodyLine> bodyLines, Dictionary<int, List<int>> sourceColumns)
    {
      string? sourceFragment = span.Length > 0
        && span.Start >= 0
        && span.End <= sourceText.Length
          ? sourceText[span.Start..span.End]
          : null;

      int lineNumber = model.StartLineNumber;
      IssueSelectionHint? selection = null;
      if (sourceFragment != null)
      {
        int start = bodyOffset + span.Start;
        int rowIndex = bodyLines.BinarySearch(
          new BodyLine(start, 0, 0, 0), BodyLineStartComparer);
        if (rowIndex < 0) rowIndex = ~rowIndex - 1;
        if (rowIndex >= 0)
        {
          var row = bodyLines[rowIndex];
          int offset = start - row.Start;
          int length = Math.Min(span.Length, row.Length - offset);
          if (length > 0)
          {
            lineNumber += row.Index;
            int column = row.Column + offset;
            if (sourceColumns.TryGetValue(row.Index, out var columns))
            {
              length = columns[column + length - 1] - columns[column] + 1;
              column = columns[column];
            }
            selection = new IssueSelectionHint(column, length);
          }
        }
      }

      return (lineNumber, selection, sourceFragment);
    }

  }
}
