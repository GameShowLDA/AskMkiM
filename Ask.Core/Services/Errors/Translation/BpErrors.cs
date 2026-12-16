using Ask.Core.Services.Errors.Models;

namespace Ask.Core.Services.Errors.Translation
{
  public static class BpErrors
  {
    public static ErrorItem InvalidLabel(string label, int lineNumber, string command) => new()
    {
      SourceLineNumber = lineNumber,
      Command = command,
      Code = ErrorCode.Bp_InvalidTargetLabel,
      Description = "В команде БП укажите одну метку перехода (номер команды).",
      SourceFragment = label
    };

    public static ErrorItem MultipleTargetLabels(string labels, int lineNumber, string command) => new()
    {
      SourceLineNumber = lineNumber,
      Command = command,
      Code = ErrorCode.Bp_MultipleTargetLabels,
      Description = "В команде БП можно указать только одну метку команды.",
      SourceFragment = labels
    };

    public static ErrorItem SelfReference(string label, int lineNumber, string command) => new()
    {
      SourceLineNumber = lineNumber,
      Command = command,
      Code = ErrorCode.Bp_SelfReferenceJump,
      Description = "Команда БП не может ссылаться сама на себя.",
      SourceFragment = label
    };

    public static ErrorItem LabelNotFound(string label, int lineNumber, string command) => new()
    {
      SourceLineNumber = lineNumber,
      Command = command,
      Code = ErrorCode.Bp_TargetLabelNotFound,
      Description = $"Метка перехода '{label}' не найдена среди команд.",
      SourceFragment = label
    };
  }
}
