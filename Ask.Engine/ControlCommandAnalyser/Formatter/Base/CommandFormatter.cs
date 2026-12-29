using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Chains;
using Ask.Engine.ControlCommandAnalyser.Model.Interface;

namespace Ask.Engine.ControlCommandAnalyser.Formatter.Base
{
  public abstract class CommandFormatter<TCommandModel> : ICommandFormatter
    where TCommandModel : BaseCommandModel
  {
    public bool CanFormat(BaseCommandModel model) => model is TCommandModel;

    public IEnumerable<string> Format(BaseCommandModel model)
    {
      return model is TCommandModel commandModel
        ? Format(commandModel)
        : Enumerable.Empty<string>();
    }

    protected abstract IEnumerable<string> Format(TCommandModel model);

    protected static IEnumerable<string> FormatCommandStart(
      BaseCommandModel model,
      string? header = null,
      bool includeKey = true)
    {
      yield return header ?? FormatMnemonic(model);

      if (model is IHasUnparsedParameters unparsedModel
        && !string.IsNullOrWhiteSpace(unparsedModel.UnparsedParameters))
      {
        yield return $"\t{unparsedModel.UnparsedParameters}";
      }

      if (includeKey && model.AlgorithmKey.Count > 0)
      {
        yield return FormatKeys(model);
      }
    }

    protected static string FormatKeys(BaseCommandModel model)
    {
      return model.AlgorithmKey.Count > 0
        ? $"\tКлючи команды: {string.Join(", ", model.AlgorithmKey)}"
        : string.Empty;
    }

    protected static IEnumerable<string> FormatComments(BaseCommandModel model)
    {
      if (model.Comment.Count == 0)
      {
        yield break;
      }

      yield return "\tКомментарии:";

      for (int i = 0; i < model.Comment.Count; i++)
      {
        var line = model.Comment[i];
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        if (TryGetMultilineCommentBlock(model.Comment, i, out var blockLines, out var lastLineIndex))
        {
          foreach (var blockLine in FormatMultilineCommentBlock(blockLines))
          {
            yield return $"\t\t{blockLine}";
          }

          i = lastLineIndex;
          continue;
        }

        yield return $"\t\t{line.Trim()}";
      }
    }

    protected static IEnumerable<string> FormatEnd()
    {
      yield return string.Empty;
    }

    protected static IEnumerable<string> FormatSchemeWithRmCheckDisconnectedPoints(
      IHasScheme model,
      string title,
      string rmNotSetMessage = "\t\tМодель РМ не задана!")
    {
      yield return title;

      if (!HasRmModel())
      {
        yield return rmNotSetMessage;
        yield break;
      }

      if (model.Scheme == null || model.Scheme.IsEmpty())
      {
        yield return "\t\tТочки не заданы!";
        yield break;
      }

      if (model.Scheme != null)
      {
        foreach (var line in SchemeFormatter.FormatDisconnectedPoints(model.Scheme))
        {
          yield return line;
        }
      }
    }

    protected static IEnumerable<string> FormatSchemeWithRmCheckConnectedPoints(
      IHasScheme model,
      string title,
      string rmNotSetMessage = "\t\tМодель РМ не задана!")
    {
      yield return title;

      if (!HasRmModel())
      {
        yield return rmNotSetMessage;
        yield break;
      }

      if (model.Scheme == null || model.Scheme.IsEmpty())
      {
        yield return "\t\tТочки не заданы!";
        yield break;
      }

      foreach (var line in SchemeFormatter.FormatSchemeConnectedPoints(model))
      {
        yield return line;
      }
    }

    protected static bool HasRmModel()
    {
      return CommandsModel.GetRMModel() != null;
    }

    /// <summary>Форматирует реальные ошибки команды единообразно, без ложного плана.</summary>
    protected static IEnumerable<string> FormatErrors(BaseCommandModel model) =>
      model.Errors.DistinctBy(error => (error.Code, error.Description))
        .Select(error => $"\t! {error.Code?.GetTag() ?? "Ошибка"}: {error.Description}");

    /// <summary>Распознаёт паузу без блока точек, отличая её от явно заданного пустого блока.</summary>
    protected static bool IsDelayWithoutPoints(BaseCommandModel model, int pointGroupCount) =>
      pointGroupCount == 0 && model is IHasTime time && !string.IsNullOrWhiteSpace(time.TimeSource) &&
      string.IsNullOrWhiteSpace(model.PointsSourse);

    /// <summary>Отображает диагностику заданных точек вместо неполного или отсутствующего физического плана.</summary>
    protected static IEnumerable<string> FormatBusPointGroups(
      BaseCommandModel model,
      Dictionary<SwitchingBus, List<PointModel>> busPoints,
      string title,
      bool isPause = false)
    {
      bool explicitEmptyBlock = !string.IsNullOrWhiteSpace(model.PointsSourse) &&
        string.IsNullOrWhiteSpace(model.PointsSourse.Trim('*'));
      if (!explicitEmptyBlock && model.Errors.Count > 0)
      {
        foreach (var line in FormatErrors(model))
          yield return line;
        yield break;
      }

      if (busPoints.Count == 0)
      {
        if (!isPause)
          yield return $"{title} не заданы!";
        yield break;
      }

      int index = 1;
      foreach (var bus in busPoints)
      {
        yield return $"{title}: {bus.Key}";
        yield return SchemeFormatter.FormatChain(bus.Value, index++);
      }
    }

    private static bool TryGetMultilineCommentBlock(
      IReadOnlyList<string> comments,
      int startIndex,
      out List<string> blockLines,
      out int lastLineIndex)
    {
      blockLines = new List<string>();
      lastLineIndex = startIndex;

      var firstLine = comments[startIndex];
      if (!TryGetBlockDescriptor(firstLine, out var descriptor))
      {
        return false;
      }

      blockLines.Add(firstLine);

      if (ContainsClosingToken(firstLine, descriptor, skipOpeningToken: true))
      {
        return false;
      }

      for (int i = startIndex + 1; i < comments.Count; i++)
      {
        blockLines.Add(comments[i]);
        lastLineIndex = i;

        if (ContainsClosingToken(comments[i], descriptor, skipOpeningToken: false))
        {
          return true;
        }
      }

      return blockLines.Count > 1;
    }

    private static IEnumerable<string> FormatMultilineCommentBlock(IReadOnlyList<string> blockLines)
    {
      if (blockLines.Count == 0)
      {
        yield break;
      }

      var firstLine = blockLines[0].TrimStart().TrimEnd();
      yield return firstLine;

      if (!TryGetBlockDescriptor(blockLines[0], out var descriptor))
      {
        for (int i = 1; i < blockLines.Count; i++)
        {
          if (!string.IsNullOrWhiteSpace(blockLines[i]))
          {
            yield return blockLines[i].Trim();
          }
        }

        yield break;
      }

      var continuationIndent = GetContinuationIndent(firstLine, descriptor);
      var commonIndent = GetCommonIndent(blockLines, descriptor);

      for (int i = 1; i < blockLines.Count; i++)
      {
        var line = blockLines[i];
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        var trimmedStart = line.TrimStart().TrimEnd();
        var leadingIndent = GetLeadingWhitespaceCount(line);
        var extraIndent = Math.Max(0, leadingIndent - commonIndent);

        yield return new string(' ', continuationIndent + extraIndent) + trimmedStart;
      }
    }

    private static bool TryGetBlockDescriptor(string line, out (string Open, string Close) descriptor)
    {
      var trimmedStart = line.TrimStart();

      if (trimmedStart.StartsWith('{'))
      {
        descriptor = ("{", "}");
        return true;
      }

      if (trimmedStart.StartsWith("/*"))
      {
        descriptor = ("/*", "*/");
        return true;
      }

      descriptor = default;
      return false;
    }

    private static bool ContainsClosingToken(string line, (string Open, string Close) descriptor, bool skipOpeningToken)
    {
      var trimmedStart = line.TrimStart();
      var searchStart = skipOpeningToken && trimmedStart.StartsWith(descriptor.Open)
        ? descriptor.Open.Length
        : 0;

      return trimmedStart.IndexOf(descriptor.Close, searchStart, StringComparison.Ordinal) >= 0;
    }

    private static int GetContinuationIndent(string firstLine, (string Open, string Close) descriptor)
    {
      var openIndex = firstLine.IndexOf(descriptor.Open, StringComparison.Ordinal);
      if (openIndex < 0)
      {
        return 0;
      }

      for (int i = openIndex + descriptor.Open.Length; i < firstLine.Length; i++)
      {
        if (!char.IsWhiteSpace(firstLine[i]))
        {
          return i;
        }
      }

      return 0;
    }

    private static int GetCommonIndent(IReadOnlyList<string> blockLines, (string Open, string Close) descriptor)
    {
      int? commonIndent = null;

      for (int i = 1; i < blockLines.Count; i++)
      {
        var line = blockLines[i];
        if (string.IsNullOrWhiteSpace(line))
        {
          continue;
        }

        var trimmed = line.Trim();
        if (trimmed == descriptor.Close)
        {
          continue;
        }

        var leadingIndent = GetLeadingWhitespaceCount(line);
        commonIndent = commonIndent.HasValue
          ? Math.Min(commonIndent.Value, leadingIndent)
          : leadingIndent;
      }

      return commonIndent ?? 0;
    }

    private static int GetLeadingWhitespaceCount(string line)
    {
      int count = 0;
      while (count < line.Length && char.IsWhiteSpace(line[count]))
      {
        count++;
      }

      return count;
    }

    private static string FormatMnemonic(BaseCommandModel model)
    {
      return $"{model.CommandNumber} {model.Mnemonic}";
    }
  }
}
