using Ask.Engine.ControlCommandAnalyser.Formatter.Base;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandAnalyser.Formatter
{
  public sealed class BpCommandFormatter : CommandFormatter<BpCommandModel>
  {
    protected override IEnumerable<string> Format(BpCommandModel command)
    {
      yield return $"{command.CommandNumber} {command.Mnemonic} {command.TargetLabel}".TrimEnd();
      foreach (var line in FormatComments(command))
        yield return line;
    }
  }
}
