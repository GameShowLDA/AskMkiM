using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Formatter.Base;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandAnalyser.Formatter
{
  internal class PtCommandFormatter : CommandFormatter<PtCommandModel>
  {
    protected override IEnumerable<string> Format(PtCommandModel pt)
    {
      foreach (var line in FormatCommandStart(pt))
      {
        yield return line;
      }

      bool isPause = IsDelayWithoutPoints(pt, pt.BusPointsDictionary.Count);
      yield return TimeFormatter.FormatTime(pt, isPause ? "Время паузы" : "Время подключения точек");

      foreach (var line in FormatBusPointGroups(pt, pt.BusPointsDictionary, "\tТочки, подключаемые к шине", isPause))
      {
        yield return line;
      }

      foreach (var line in FormatComments(pt))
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
