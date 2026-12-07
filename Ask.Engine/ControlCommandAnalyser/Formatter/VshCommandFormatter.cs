using Ask.Engine.ControlCommandAnalyser.Formatter.Base;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandAnalyser.Formatter
{
  public class VshCommandFormatter : CommandFormatter<VshCommandModel>
  {
    protected override IEnumerable<string> Format(VshCommandModel vsh)
    {
      foreach (var line in FormatCommandStart(vsh))
      {
        yield return line;
      }

      foreach (var line in SchemeFormatter.FormatCommutationRackStructure(vsh))
      {
        yield return line;
      }

      if (vsh.RackBlockConnections.Count > 0)
      {
        yield return "\tПодключение блоков к стойкам коммутации:";
        foreach (var rack in vsh.RackBlockConnections.OrderBy(item => item.Key))
        {
          yield return $"\t\tА{rack.Key},В{rack.Key}: {string.Join(", ", rack.Value)}";
        }
      }

      if (vsh.BlockConnectionSchemes.Count > 0)
      {
        yield return "\tСхема подключения блоков:";
        for (int i = 0; i < vsh.BlockConnectionSchemes.Count; i++)
        {
          yield return $"\t\t{i + 1}. {string.Join(", ", vsh.BlockConnectionSchemes[i])}";
        }
      }

      foreach (var line in FormatComments(vsh))
      {
        yield return line;
      }

      foreach (var line in FormatEnd())
      {
        yield return line;
      }
    }
  }
}
