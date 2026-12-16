using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Services.Translator;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Bp
{
  public sealed class BpCommandParser : ICommandParser
  {
    public bool CanParse(MnemonicIdentifier mnemonic)
      => mnemonic.Mnemonic.MatchesEnum(OrganizationalComands.BP);

    public BaseCommandModel Parse(string commandNumber, string mnemonic, int numberLine, List<string> lines)
    {
      var model = new BpCommandModel
      {
        CommandNumber = commandNumber,
        StartLineNumber = numberLine,
        SourceLines = new List<string>(lines),
        TargetLabel = ReadTargetLabel(lines)
      };

      var command = $"{commandNumber} {mnemonic}";
      var label = model.TargetLabel;
      if (Regex.IsMatch(label, @"^\d+(?:(?:\s*,\s*|\s+)\d+)+$"))
        model.Errors.Add(BpErrors.MultipleTargetLabels(label, numberLine, command));
      else if (label.Length == 0 || !label.All(char.IsDigit))
        model.Errors.Add(BpErrors.InvalidLabel(label, numberLine, command));
      else if (label == commandNumber)
        model.Errors.Add(BpErrors.SelfReference(label, numberLine, command));

      return model;
    }

    private static string ReadTargetLabel(List<string> lines)
    {
      // The translation manager strips comments before calling the parser.
      // Collect the full parameter field so extra tokens cannot be silently ignored.
      var body = string.Join(" ", lines);
      var fields = body.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
      return fields.Length == 3 ? fields[2].Trim() : string.Empty;
    }
  }
}
