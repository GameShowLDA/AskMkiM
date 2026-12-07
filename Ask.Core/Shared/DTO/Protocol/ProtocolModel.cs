using Ask.Core.Shared.Metadata.Enums.ExecutionEnums;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Ask.Core.Shared.DTO.Protocol
{
  public class ProtocolModel
  {
    public enum ProtocolMessageKind
    {
      Error,
      Information
    }

    /// <summary>
    /// Дата протокола.
    /// </summary>
    public DateTime Date { get; set; }

    /// <summary>
    /// Обозначение сборочной единицы.
    /// </summary>
    public string Designation { get; set; }

    /// <summary>
    /// Наименование объекта контроля.
    /// </summary>
    public string ControlObjectName { get; set; }

    /// <summary>
    /// Номер сборочной единицы.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Исполнитель.
    /// </summary>
    public string Executor { get; set; }

    /// <summary>
    /// Путь к программе контроля.
    /// </summary>
    public string ProgramPath { get; set; }

    /// <summary>
    /// Название программы контроля.
    /// </summary>
    public string ProgramName { get; set; }

    /// <summary>Название архива, содержащего программу контроля.</summary>
    public string? SourceArchiveName { get; set; }

    private static string GetProgramDescription(ProtocolModel model)
    {
      var source = !string.IsNullOrWhiteSpace(model.SourceArchiveName)
        ? model.SourceArchiveName
        : string.IsNullOrWhiteSpace(model.ProgramPath) ? null : Path.GetFullPath(model.ProgramPath);
      return string.IsNullOrWhiteSpace(source) ? model.ProgramName : $"{model.ProgramName} ({source})";
    }

    /// <summary>
    /// Представитель ОК.
    /// </summary>
    public string Agent { get; set; }

    /// <summary>
    /// Представитель заказчика(ВП).
    /// </summary>
    public string Customer { get; set; }

    /// <summary>
    /// Режим выполнения.
    /// </summary>
    public string Mode { get; set; }

    /// <summary>
    /// Список ошибок программы контроля.
    /// </summary>
    public Dictionary<string, List<ShowMessageModel>> Errors { get; set; } = new();

    /// <summary>
    /// Список информации программы контроля.
    /// </summary>
    public Dictionary<string, List<ShowMessageModel>> Info { get; set; } = new();

    /// <summary>
    /// Единый список сообщений программы контроля по командам.
    /// </summary>
    public Dictionary<string, List<(ShowMessageModel Message, ProtocolMessageKind Kind)>> Messages
    {
      get
      {
        var messages = new Dictionary<string, List<(ShowMessageModel Message, ProtocolMessageKind Kind)>>(StringComparer.Ordinal);

        AppendMessages(messages, Errors, ProtocolMessageKind.Error);
        AppendMessages(messages, Info, ProtocolMessageKind.Information);

        return messages;
      }
    }

    /// <summary>
    /// Время начала выполнения.
    /// </summary>
    public DateTime StartTime { get; set; }

    /// <summary>
    /// Время конца исполнения.
    /// </summary>
    public DateTime EndTime
    {
      get;
      set;
    }

    /// <summary>
    /// Общее время выполнения.
    /// </summary>
    public TimeSpan ExecutionTime
    {
      get
      {
        return EndTime - StartTime;
      }
    }

    /// <summary>
    /// Статус завершения программы контроля.
    /// </summary>
    public ExecutionCompletionStatus CompletionStatus { get; set; } =
        ExecutionCompletionStatus.Success;

    private static string Template { get; set; } = string.Empty;
    private static string ErrorsTemplate { get; set; } = string.Empty;

    public int ErrorCount => Errors.Values.Sum(list => list.Count);

    public int InformationCount => Info.Values.Sum(list => list.Count);

    public int TotalMessageCount => ErrorCount + InformationCount;

    public bool HasErrors => ErrorCount > 0;

    public ProtocolModel()
    {
      StartTime = DateTime.Now;
    }

    static public void SetTemplate(string templatePath)
    {
      Template = templatePath;
    }

    static public void SetErrorsTemplate(string templatePath)
    {
      ErrorsTemplate = templatePath;
    }

    static public string GetProtocolText(ProtocolModel protocolModel)
    {
      string timeText = protocolModel.ExecutionTime.ToString(@"hh\:mm\:ss\:ff");
      string messagesText = BuildMessagesBlock(protocolModel);
      var conclusionText = GetConclusionText(protocolModel);

      string formattedText = Template
          .Replace("$ДАТА", protocolModel.Date.ToString("dd.MM.yyyy"))
          .Replace("$ОБОЗНАЧЕНИЕ", protocolModel.Designation)
          .Replace("$РЕЖИМ", protocolModel.Mode)
          .Replace("$НОМЕР", protocolModel.Number.ToString())
          .Replace("$ПРОГРАММА", GetProgramDescription(protocolModel))
          .Replace("$НАЧАЛО", protocolModel.StartTime.ToString("HH:mm:ss:ff"))
          .Replace("$КОНЕЦ", protocolModel.EndTime.ToString("HH:mm:ss:ff"))
          .Replace("$ВРЕМЯ", timeText + messagesText)
          .Replace("$ИСПОЛНИТЕЛЬ", protocolModel.Executor)
          .Replace("$ПРЕДСТАВИТЕЛЬ", protocolModel.Agent)
          .Replace("$ЗАКАЗЧИК", protocolModel.Customer)
          .Replace("$ЗАКЛЮЧЕНИЕ", conclusionText); 
      return formattedText;
    }

    private static string GetConclusionText(ProtocolModel protocolModel)
    {
      var result = protocolModel.HasErrors ? $"Изделие {protocolModel.Designation} Зав.N {protocolModel.Number}\r\n" 
        + "            не соответствует требованиям КД" 
        : $"Изделие {protocolModel.Designation} Зав.N {protocolModel.Number}\r\n" +
            "            соответствует требованиям КД"; 
      return protocolModel.CompletionStatus == ExecutionCompletionStatus.Interrupted
          ? "Выполнение протокола прервано"
          : result;
    }

    public static string GetProtocolWithErrorsText(ProtocolModel protocolModel)
    {
      string messagesText = BuildMessagesBlock(protocolModel);

      const string marker = "$ПРОГРАММА";
      int markerIndex = ErrorsTemplate.IndexOf(marker);
      if (markerIndex == -1)
        throw new InvalidOperationException("В шаблоне не найден маркер $ПРОГРАММА.");

      string before = ErrorsTemplate.Substring(0, markerIndex + marker.Length);
      string after = ErrorsTemplate.Substring(markerIndex + marker.Length);
      string timeText = protocolModel.ExecutionTime.ToString(@"hh\:mm\:ss\:ff");

      var conclusionText = GetConclusionText(protocolModel);

      before = before
          .Replace("$ДАТА", protocolModel.Date.ToString("dd.MM.yyyy"))
          .Replace("$ОБОЗНАЧЕНИЕ", protocolModel.Designation)
          .Replace("$РЕЖИМ", protocolModel.Mode)
          .Replace("$НОМЕР", protocolModel.Number.ToString())
          .Replace("$ПРОГРАММА", GetProgramDescription(protocolModel));

      after = after
          .Replace("$ОБОЗНАЧЕНИЕ", protocolModel.Designation)
          .Replace("$НАИМЕНОВАНИЕ", protocolModel.ControlObjectName)
          .Replace("$НОМЕР", protocolModel.Number.ToString())
          .Replace("$БРАК(не )", "не ")
          .Replace("$ИСПОЛНИТЕЛЬ", protocolModel.Executor)
          .Replace("$ПРЕДСТАВИТЕЛЬ", protocolModel.Agent)
          .Replace("$ЗАКАЗЧИК", protocolModel.Customer)
          .Replace("$НАЧАЛО", protocolModel.StartTime.ToString("HH:mm:ss:ff"))
          .Replace("$КОНЕЦ", protocolModel.EndTime.ToString("HH:mm:ss:ff"))
          .Replace("$ВРЕМЯ", timeText)
          .Replace("$ЗАКЛЮЧЕНИЕ", conclusionText);
      
      if (string.IsNullOrEmpty(messagesText))
      {
        return before + "\r\n" + after;
      }

      return before + messagesText + "\r\n" + after;
    }

    private static string BuildMessagesBlock(ProtocolModel protocolModel)
    {
      if (protocolModel.TotalMessageCount == 0)
        return string.Empty;

      var sb = new StringBuilder();

      sb.AppendLine().AppendLine().AppendLine();

      int sequenceIndex = 1;
      ProtocolMessageKind? previousKind = null;

      foreach (var (command, entries) in protocolModel.Messages)
      {
        var errorSignatures = entries
          .Where(item => item.Kind == ProtocolMessageKind.Error)
          .Select(item => BuildMessageSignature(item.Message))
          .ToHashSet(StringComparer.Ordinal);

        foreach (var (message, kind) in entries)
        {
          if (kind == ProtocolMessageKind.Information &&
              errorSignatures.Contains(BuildMessageSignature(message)))
          {
            continue;
          }
          if (previousKind.HasValue && previousKind.Value != kind)
          {
            sb.AppendLine();
          }
          var messageText = BuildProtocolMessage(message);

          var prefix = kind == ProtocolMessageKind.Error
            ? $"ERR{sequenceIndex++}"
            : $"DOC";

          sb.AppendLine($"{prefix} {command}: {messageText}");
          previousKind = kind;
        }
      }

      return sb.ToString();
    }

    private static string BuildProtocolMessage(ShowMessageModel message)
    {
      var text = message.ToString() ?? string.Empty;

      text = text
          .Replace("[БРАК]", string.Empty, StringComparison.Ordinal)
          .Replace("[НОРМА]", string.Empty, StringComparison.Ordinal)
          .Replace("[ERR]", string.Empty, StringComparison.Ordinal)
          .Replace("[ОК]", string.Empty, StringComparison.Ordinal)
          .Trim();

      var qualityPrefix = message.GetQualityPrefix();

      if (string.IsNullOrEmpty(qualityPrefix))
      {
        return text;
      }

      return string.IsNullOrEmpty(text)
          ? qualityPrefix
          : $"{text} {qualityPrefix}";
    }

    private static string BuildMessageSignature(ShowMessageModel message)
    {
      return $"{NormalizeProtocolText(message?.Header)}|{NormalizeProtocolText(message?.Message)}";
    }

    private static string NormalizeProtocolText(string? value)
    {
      if (string.IsNullOrWhiteSpace(value))
      {
        return string.Empty;
      }

      var normalized = value.Trim();
      normalized = normalized.Replace("[БРАК]", string.Empty, StringComparison.Ordinal);
      normalized = normalized.Replace("[НОРМА]", string.Empty, StringComparison.Ordinal);
      normalized = normalized.Replace("[ERR]", string.Empty, StringComparison.Ordinal);
      normalized = normalized.Replace("[ОК]", string.Empty, StringComparison.Ordinal);
      normalized = Regex.Replace(normalized, @"\s+\(", "(");
      normalized = Regex.Replace(normalized, @"\s+", " ");
      return normalized.Trim();
    }

    private static void AppendMessages(
      Dictionary<string, List<(ShowMessageModel Message, ProtocolMessageKind Kind)>> target,
      Dictionary<string, List<ShowMessageModel>> source,
      ProtocolMessageKind kind)
    {
      foreach (var (command, items) in source)
      {
        if (!target.TryGetValue(command, out var commandMessages))
        {
          commandMessages = new List<(ShowMessageModel Message, ProtocolMessageKind Kind)>();
          target[command] = commandMessages;
        }

        commandMessages.AddRange(items.Select(item => (item, kind)));
      }
    }
  }
}
