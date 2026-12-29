using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser;
using Ask.Engine.ControlCommandAnalyser.Validation;

namespace Ask.Engine.ControlCommandAnalyser;

public partial class CommandTranslationManager
{
  /// <summary>
  /// Checks an editor snapshot using the translation rules, without publishing
  /// progress, formatting the source or replacing the current translation models.
  /// Equipment configuration is read by the regular parsers; no commands are executed.
  /// </summary>
  public IReadOnlyList<SourceDiagnostic> AnalyzeSource(string text, CancellationToken cancellationToken = default) =>
    AnalyzeSourceCore(text, null, cancellationToken);

  internal static CommandTranslationManager CreateRmRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not Parser.Rm.RmCommandParser)
      .Append(new Parser.Rm.RmCommandParser(() => [])));

  internal static CommandTranslationManager CreateVshRegressionAnalyzer(
    Parser.Common.HelperParserParametr.BusInventory? inventory = null, bool? legacy = null,
    Parser.Vi.ViPowerSupplyLimits[]? supplies = null)
  {
    var parsers = GetAllParsers().Where(parser => parser is not (Parser.Rm.RmCommandParser or Parser.Vsh.VshCommandParser)
      && (supplies is null || parser is not Parser.Vi.ViCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => legacy is null ? [] : (inventory?.Modules ?? [])
        .Select(module => new RmTranslation.Translation.LegacyRelaySwitchModuleInfo(module.Number, module.PointCount, module.NumberChassis)).ToArray(), legacy))
      .Append(new Parser.Vsh.VshCommandParser { Inventory = inventory ?? new([1, 2], [2, 3]) });
    if (supplies is not null)
      parsers = parsers.Append(new Parser.Vi.ViCommandParser(() => supplies));
    return new(parsers);
  }

  internal static CommandTranslationManager CreateViRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not
        (Parser.Rm.RmCommandParser or Parser.Vsh.VshCommandParser or Parser.Vi.ViCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Vsh.VshCommandParser { Inventory = new([1, 2], [2, 3]) })
      .Append(new Parser.Vi.ViCommandParser(() =>
      [
        // §3.3.2 limits, a second profile with offset steps, and an ambiguous PINT.
        new(4, 17, 1, 0.1m, 300m, 0.1m, 0.001m, 4.99m, 0.001m),
        new(7, 21, 2, 0.15m, 12.15m, 0.2m, 0.003m, 1.003m, 0.005m, SupportedBusPairs.AB3),
        new(8, 22, 1, 0.1m, 30m, 0.1m, 0.001m, 1m, 0.001m),
        new(8, 23, 2, 0.1m, 30m, 0.1m, 0.001m, 1m, 0.001m)
      ])));

  internal static CommandTranslationManager CreateIeRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not
        (Parser.Rm.RmCommandParser or Parser.Vsh.VshCommandParser or Parser.Ie.IeCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Vsh.VshCommandParser { Inventory = new([1, 2], [2, 3]) })
      .Append(new Parser.Ie.IeCommandParser(referenceMeter: true)));

  internal static CommandTranslationManager CreateResistanceRegressionAnalyzer(Action<PrCommandModel>? onPeConverted = null) =>
    new(GetAllParsers().Where(parser => parser is not
        (Parser.Rm.RmCommandParser or Parser.Vsh.VshCommandParser or Parser.Kc.KcCommandParser or Parser.Pr.PrCommandParser or Parser.Pe.PeCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Vsh.VshCommandParser { Inventory = new([1, 2], [2, 3]) })
      .Append(new Parser.Kc.KcCommandParser { ReferenceMeter = true })
      .Append(new Parser.Pr.PrCommandParser { ReferenceMeter = true })
      .Append(new Parser.Pe.PeCommandParser { ReferenceMeter = true, OnConverted = onPeConverted }));

  internal static CommandTranslationManager CreateBusPointsRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not
        (Parser.Rm.RmCommandParser or Parser.Vsh.VshCommandParser or Parser.Ot.OtCommandParser or Parser.Pt.PtCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Vsh.VshCommandParser { Inventory = new([1, 2], [2, 3]) })
      .Append(new Parser.Ot.OtCommandParser { ReferenceBus = ReferenceModuleBus })
      .Append(new Parser.Pt.PtCommandParser { ReferenceBus = ReferenceModuleBus }));

  private static SwitchingBusNew? ReferenceModuleBus(int chassis, int module) => (chassis, module) switch
  {
    (1, 1) => SwitchingBusNew.AB1,
    (1, 2) => SwitchingBusNew.AB2,
    (1, 3) => SwitchingBusNew.AB3,
    (2, 4) => SwitchingBusNew.AB4,
    _ => null
  };

  internal static CommandTranslationManager CreateSiRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not (Parser.Rm.RmCommandParser or Parser.Si.SiCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Si.SiCommandParser(CreateReferenceIrRange())));

  internal static CommandTranslationManager CreatePiRegressionAnalyzer() =>
    new(GetAllParsers().Where(parser => parser is not
        (Parser.Rm.RmCommandParser or Parser.Si.SiCommandParser or Parser.Pi.PiCommandParser))
      .Append(new Parser.Rm.RmCommandParser(() => []))
      .Append(new Parser.Si.SiCommandParser(CreateReferenceIrRange()))
      .Append(new Parser.Pi.PiCommandParser(CreateReferenceIrRange(),
        new() { MinVoltage = 50, MaxVoltage = 700, Step = 2 },
        new() { MinVoltage = 50, MaxVoltage = 1000, Step = 2 })));

  private static Ask.Core.Shared.DTO.Devices.Breakdown.VoltageRange CreateReferenceIrRange() =>
    new() { MinVoltage = 50, MaxVoltage = 1000, Step = 50, Exceptions = [125] };

  internal IReadOnlyList<SourceDiagnostic> AnalyzeSourceCore(
    string text, Action<IReadOnlyList<BaseCommandModel>>? captureModels, CancellationToken cancellationToken,
    bool includeGeneratedModels = false, bool resolveGeneratedEquipment = false)
  {
    cancellationToken.ThrowIfCancellationRequested();
    if (string.IsNullOrWhiteSpace(text)) return Array.Empty<SourceDiagnostic>();

    using var scope = CommandsModel.BeginAnalysisScope();
    var models = ParseAll(text, emitMessages: false, cancellationToken);
    var sourceModels = models.ToArray();
    cancellationToken.ThrowIfCancellationRequested();

    if (!HasCriticalStructuralErrors(models))
    {
      // Keep the default 2Ш diagnostic in the editor without resolving generated equipment.
      var unresolvedGeneratedVsh = CheckVshModel(models,
        resolveEquipment: resolveGeneratedEquipment || ExplicitBusPointsValidator.HasExplicitBusOperands(models));
      ExplicitBusPointsValidator.Resolve(models);
      CkCommandValidator.ValidateVshCompatibility(models, unresolvedGeneratedVsh);
    }
    else
      ExplicitBusPointsValidator.DiscardUnresolvedPoints(models);
    CommandPostAnalyzer.Analyze(models);
    cancellationToken.ThrowIfCancellationRequested();

    VshCommandModel? generatedVsh = null;
    RmCommandModel? vshInsertionRm = null;

    // An automatically inserted VSH has no source span. Attach its warning to RM.
    foreach (var generated in models.Except(sourceModels))
    {
      var rm = sourceModels.OfType<RmCommandModel>().LastOrDefault();
      if (rm == null) continue;
      foreach (var warning in generated.Warnings)
      {
        warning.SourceLineNumber = rm.StartLineNumber;
        rm.Warnings.Add(warning);
      }

      if (generated is VshCommandModel vsh)
      {
        generatedVsh = vsh;
        vshInsertionRm = rm;
      }
    }

    captureModels?.Invoke(includeGeneratedModels ? models : sourceModels);
    var diagnostics = MapDiagnostics(text, sourceModels, cancellationToken);
    diagnostics = AttachWarningSourceSuggestions(text, sourceModels, diagnostics);
    if (generatedVsh == null || vshInsertionRm == null)
    {
      return diagnostics;
    }

    var suggestion = CreateVshSourceSuggestion(text, sourceModels, vshInsertionRm, generatedVsh);
    var warningCode = WarningCode.Gen_VshCommandAddedAutomatically.ToString();
    return diagnostics
      .Select(diagnostic => diagnostic.Code == warningCode
        ? diagnostic with { Suggestion = suggestion }
        : diagnostic)
      .ToArray();
  }

  private static IReadOnlyList<SourceDiagnostic> AttachWarningSourceSuggestions(
    string text,
    IReadOnlyList<BaseCommandModel> sourceModels,
    IReadOnlyList<SourceDiagnostic> diagnostics)
  {
    var lines = GetSourceLines(text);
    var suggestions = sourceModels
      .Select((model, index) => new
      {
        Model = model,
        EndLineNumber = index + 1 < sourceModels.Count
          ? sourceModels[index + 1].StartLineNumber - 1
          : lines.Count,
      })
      .SelectMany(item => item.Model.Warnings.Select(warning =>
        new
        {
          Key = (warning.SourceLineNumber, warning.CodeString, warning.Description),
          Suggestion = WarningSourceSuggestionFactory.Create(
            lines,
            item.Model,
            warning,
            item.EndLineNumber),
        }))
      .Where(item => item.Suggestion != null)
      .GroupBy(item => item.Key)
      .ToDictionary(group => group.Key, group => group.First().Suggestion!);

    if (suggestions.Count == 0)
    {
      return diagnostics;
    }

    return diagnostics
      .Select(diagnostic => suggestions.TryGetValue(
          (diagnostic.LineNumber, diagnostic.Code, diagnostic.Description),
          out var suggestion)
          ? diagnostic with { Suggestion = suggestion }
          : diagnostic)
      .ToArray();
  }

  internal static SourceTextSuggestion? CreatePrAlgorithmKeySuggestion(
    IReadOnlyList<(int Offset, string Text)> lines,
    PrCommandModel model,
    string key)
  {
    int lineIndex = model.StartLineNumber - 1;
    if (lineIndex < 0 || lineIndex >= lines.Count)
    {
      return null;
    }

    var line = lines[lineIndex];
    var match = System.Text.RegularExpressions.Regex.Match(
      line.Text,
      @"^\s*\d+\s+(?<mnemonic>[\p{L}_]+)(?=\s|$)");
    if (!match.Success
      || !string.Equals(match.Groups["mnemonic"].Value, model.Mnemonic, StringComparison.OrdinalIgnoreCase))
    {
      return null;
    }

    int offset = line.Offset + match.Groups["mnemonic"].Index + match.Groups["mnemonic"].Length;
    string insertion = $" {key}";
    return new SourceTextSuggestion(offset, insertion, insertion);
  }

  internal static SourceTextSuggestion CreateVshSourceSuggestion(
    string text,
    IReadOnlyList<BaseCommandModel> sourceModels,
    RmCommandModel rm,
    VshCommandModel vsh)
  {
    var lines = GetSourceLines(text);
    int rmIndex = -1;
    for (int index = 0; index < sourceModels.Count; index++)
    {
      if (!ReferenceEquals(sourceModels[index], rm)) continue;
      rmIndex = index;
      break;
    }
    int nextLineIndex = rmIndex >= 0 && rmIndex + 1 < sourceModels.Count
      ? Math.Clamp(sourceModels[rmIndex + 1].StartLineNumber - 1, 0, lines.Count)
      : lines.Count;
    int insertionLineIndex = nextLineIndex;

    while (insertionLineIndex > rm.StartLineNumber
      && string.IsNullOrWhiteSpace(lines[insertionLineIndex - 1].Text))
    {
      insertionLineIndex--;
    }

    string command = vsh.SourceLines.FirstOrDefault()
      ?? $"{vsh.CommandNumber} {vsh.Mnemonic} 2Ш";
    string newLine = DetectNewLine(text);

    if (insertionLineIndex < lines.Count)
    {
      int offset = lines[insertionLineIndex].Offset;
      return new SourceTextSuggestion(offset, command + newLine, command);
    }

    bool startsOnNextLine = text.Length > 0 && text[^1] is not ('\r' or '\n');
    string insertedText = startsOnNextLine ? newLine + command : command;
    return new SourceTextSuggestion(text.Length, insertedText, command, startsOnNextLine);
  }

  private static List<(int Offset, string Text)> GetSourceLines(string text)
  {
    var lines = new List<(int Offset, string Text)>();
    for (int start = 0, i = 0; i <= text.Length; i++)
    {
      if (i < text.Length && text[i] is not ('\r' or '\n')) continue;
      lines.Add((start, text[start..i]));
      if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
      start = i + 1;
    }

    return lines;
  }

  private static string DetectNewLine(string text)
  {
    int lineFeed = text.IndexOf('\n');
    if (lineFeed >= 0)
    {
      return lineFeed > 0 && text[lineFeed - 1] == '\r' ? "\r\n" : "\n";
    }

    return text.Contains('\r') ? "\r" : Environment.NewLine;
  }

  internal static IReadOnlyList<SourceDiagnostic> MapDiagnostics(
    string text, IReadOnlyList<BaseCommandModel> models, CancellationToken cancellationToken)
  {
    var lines = new List<(int Offset, string Code)>();
    for (int start = 0, i = 0; i <= text.Length; i++)
    {
      if (i < text.Length && text[i] is not ('\r' or '\n')) continue;
      lines.Add((start, text[start..i]));
      if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
      start = i + 1;
    }

    // Mask the exact comment fragments extracted by the same preprocessor used by
    // translation, retaining columns for inline comments and multi-line blocks.
    var diagnostics = new List<SourceDiagnostic>();
    var (_, comments) = PreprocessText.PreprocessTextAndExtractComments(text, (lineIndex, column) =>
    {
      var line = lines[lineIndex];
      diagnostics.Add(new SourceDiagnostic(line.Offset + column, line.Code[column] == '/' ? 2 : 1,
        lineIndex + 1, true, "Комментарий не закрыт. Оставшийся текст будет считаться комментарием.", null));
    });
    foreach (var (lineIndex, comment) in comments)
    {
      if (lineIndex < 0 || lineIndex >= lines.Count || comment.Length == 0) continue;
      var line = lines[lineIndex];
      int index = line.Code.IndexOf(comment, StringComparison.Ordinal);
      if (index >= 0)
      {
        lines[lineIndex] = (line.Offset, line.Code[..index] + new string(' ', comment.Length) + line.Code[(index + comment.Length)..]);
      }
    }

    for (int modelIndex = 0; modelIndex < models.Count; modelIndex++)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var model = models[modelIndex];
      int first = Math.Clamp(model.StartLineNumber - 1, 0, lines.Count - 1);
      int end = modelIndex + 1 < models.Count ? models[modelIndex + 1].StartLineNumber - 1 : lines.Count;
      end = Math.Clamp(end, first + 1, lines.Count);

      var mappedIssues = new List<(IDisplayIssue Issue, int Target, IssueSelectionHint Hint, bool Found)>();
      foreach (var issue in model.Errors.Cast<IDisplayIssue>().Concat(model.Warnings))
      {
        int target = issue.SourceLineNumber - 1;
        if (target < first || target >= end) target = first;
        if (model is RmCommandModel && issue.IsWarning
          && issue.CodeString == nameof(WarningCode.Gen_VshCommandAddedAutomatically)
          && TryResolveCommandHeader(lines[first].Code, out var mnemonic))
        {
          int start = lines[first].Code.Length - lines[first].Code.TrimStart().Length;
          mappedIssues.Add((issue, first,
            new IssueSelectionHint(start, mnemonic.StartIndex + mnemonic.Length - start), true));
          continue;
        }
        if (target == issue.SourceLineNumber - 1 &&
            IssueSelectionHintResolver.TryResolveSourceSelection(issue, lines[target].Code.Length, out var exact))
        {
          mappedIssues.Add((issue, target, exact, true));
          continue;
        }
        bool found = IssueSelectionHintResolver.TryResolve(issue, lines[target].Code, out var hint);
        // Some parsers attach body errors to the command header. Search its body,
        // never another command or a comment containing the same parameter.
        if (!found)
        {
          for (int lineIndex = first; lineIndex < end; lineIndex++)
          {
            if (!IssueSelectionHintResolver.TryResolve(issue, lines[lineIndex].Code, out hint)) continue;
            target = lineIndex;
            found = true;
            break;
          }
        }
        mappedIssues.Add((issue, target, hint, found));
      }

      var resolvedError = mappedIssues.FirstOrDefault(item => !item.Issue.IsWarning && item.Found);
      foreach (var mapping in mappedIssues)
      {
        var issue = mapping.Issue;
        int target = mapping.Target;
        IssueSelectionHint hint = mapping.Hint;
        bool found = mapping.Found;

        // A parser can report a specific token error and a secondary generic
        // "cannot parse" error for the same command. Keep both messages, but
        // attach the generic one to the already resolved syntax span instead
        // of expanding the underline to the whole command.
        if (!found && !issue.IsWarning && resolvedError.Issue != null)
        {
          target = resolvedError.Target;
          hint = resolvedError.Hint;
          found = true;
        }

        if (!found)
        {
          // A malformed command header has no regular mnemonic span. Prefer
          // its invalid first token so the diagnostic remains on the actual
          // syntax error.
          if (!issue.IsWarning && TryResolveMalformedCommandHeader(lines[target].Code, out hint))
          {
            found = true;
          }
        }

        if (!found)
        {
          // Missing-value and structural syntax errors do not always have a
          // source token. Underline the command mnemonic as the smallest
          // stable source span available instead of the complete command.
          if (!issue.IsWarning && TryResolveCommandHeader(lines[target].Code, out hint))
          {
            found = true;
          }
        }

        if (!found && !issue.IsWarning && TryResolveLastSourceToken(lines[target].Code, out hint))
        {
          found = true;
        }

        if (!found)
        {
          // Style diagnostics and legacy diagnostics without a source token
          // retain the command range so their existing behavior is preserved.
          int last = end - 1;
          while (last > first && string.IsNullOrWhiteSpace(lines[last].Code)) last--;
          var firstCode = lines[first].Code;
          int firstColumn = firstCode.Length - firstCode.TrimStart().Length;
          int lastColumn = lines[last].Code.TrimEnd().Length;
          int spanOffset = lines[first].Offset + firstColumn;
          int spanEnd = lines[last].Offset + lastColumn;
          if (spanEnd > spanOffset)
          {
            diagnostics.Add(new SourceDiagnostic(spanOffset, spanEnd - spanOffset,
              first + 1, issue.IsWarning, issue.Description, issue.CodeString));
          }
          continue;
        }
        if (hint.Length > 0)
          diagnostics.Add(new SourceDiagnostic(lines[target].Offset + hint.StartIndex, hint.Length,
            target + 1, issue.IsWarning, issue.Description, issue.CodeString));
      }

      // When a malformed command header is found, the parser cannot select a
      // command-specific parser and therefore reports only the malformed first
      // token. Keep that diagnostic on the header, but also mark every remaining
      // non-separator fragment in the same command so one bad header does not
      // hide the other syntax errors from the editor.
      if (model is UnknownCommandModel && model.Errors.Count > 0)
      {
        AddUnknownCommandFragmentDiagnostics(
          lines,
          first,
          end,
          $"{model.CommandNumber} {model.Mnemonic}".Trim(),
          diagnostics);
      }
    }
    return diagnostics.Distinct().OrderBy(d => d.Offset).ThenBy(d => d.IsWarning).ToArray();
  }

  private static void AddUnknownCommandFragmentDiagnostics(
    IReadOnlyList<(int Offset, string Code)> lines,
    int first,
    int end,
    string command,
    ICollection<SourceDiagnostic> diagnostics)
  {
    for (int lineIndex = first; lineIndex < end; lineIndex++)
    {
      var line = lines[lineIndex];
      int bodyStart = lineIndex == first ? FindUnknownCommandBodyStart(line.Code) : 0;
      if (bodyStart >= line.Code.Length) continue;

      foreach (System.Text.RegularExpressions.Match match in
        System.Text.RegularExpressions.Regex.Matches(line.Code[bodyStart..], @"[^,\s*]+"))
      {
        int offset = line.Offset + bodyStart + match.Index;
        int length = match.Length;
        if (diagnostics.Any(d => d.Offset <= offset && d.Offset + d.Length >= offset + length))
          continue;

        string fragment = match.Value;
        var issue = GeneralErrors.CannotParseFragment(
          fragment,
          lineIndex + 1,
          command);
        diagnostics.Add(new SourceDiagnostic(
          offset,
          length,
          lineIndex + 1,
          false,
          issue.Description,
          issue.CodeString));
      }
    }
  }

  private static int FindUnknownCommandBodyStart(string line)
  {
    var regularHeader = System.Text.RegularExpressions.Regex.Match(
      line,
      @"^\s*\d+\s+[\p{L}_]+(?=\s|$)");
    if (regularHeader.Success)
      return regularHeader.Length;

    var malformedHeader = System.Text.RegularExpressions.Regex.Match(
      line,
      @"^\s*\d+[\p{L}_][^\s]*");
    return malformedHeader.Success ? malformedHeader.Length : 0;
  }

  private static bool TryResolveCommandHeader(string line, out IssueSelectionHint hint)
  {
    var match = System.Text.RegularExpressions.Regex.Match(
      line,
      @"^\s*\d+\s+(?<mnemonic>[\p{L}_]+)(?=\s|$)");
    if (match.Success)
    {
      var mnemonic = match.Groups["mnemonic"];
      hint = new IssueSelectionHint(mnemonic.Index, mnemonic.Length);
      return true;
    }

    hint = default;
    return false;
  }

  private static bool TryResolveMalformedCommandHeader(string line, out IssueSelectionHint hint)
  {
    var match = System.Text.RegularExpressions.Regex.Match(
      line,
      @"^\s*(?<token>\d+[\p{L}_][^\s]*)");
    if (match.Success)
    {
      var token = match.Groups["token"];
      hint = new IssueSelectionHint(token.Index, token.Length);
      return true;
    }

    hint = default;
    return false;
  }

  private static bool TryResolveLastSourceToken(string line, out IssueSelectionHint hint)
  {
    int end = line.TrimEnd().Length;
    int start = end;
    while (start > 0 && !char.IsWhiteSpace(line[start - 1])) start--;

    if (start < end)
    {
      hint = new IssueSelectionHint(start, end - start);
      return true;
    }

    hint = default;
    return false;
  }
}
