using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  public class PtCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is PtCommandModel;

    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
    {
      if (model is not PtCommandModel pt)
      {
        return newSourseLines;
      }
      var commandBody = new StringBuilder();
      if (pt != null)
      {
        if (!string.IsNullOrEmpty(pt.TimeSource))
        {
          commandBody.Append($"{pt.TimeSource}  ");
        }
        if (pt.Errors.Count > 0 && !string.IsNullOrWhiteSpace(pt.PointsSourse))
        {
          commandBody.Append(pt.PointsSourse);
        }
        else if (pt.BusPointsDictionary != null && pt.BusPointsDictionary.Count > 0)
        {
          foreach (var busPoint in pt.BusPointsDictionary)
          {
            commandBody.Append($"*");
            commandBody.Append($"{busPoint.Key}:");
            commandBody.Append(string.Join(",", busPoint.Value.Select(point => point.Mnemonic)));
          }
          commandBody.Append($"*");
        }
      }

      return newSourseLines.Append(commandBody.ToString());
    }
  }
}
