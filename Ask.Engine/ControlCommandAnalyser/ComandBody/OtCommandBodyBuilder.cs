using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  public class OtCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is OtCommandModel;

    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
    {
      if (model is not OtCommandModel ot)
      {
        return newSourseLines;
      }
      var commandBody = new StringBuilder();
      if (ot != null)
      {
        if (!string.IsNullOrEmpty(ot.TimeSource))
        {
          commandBody.Append($"{ot.TimeSource}  ");
        }
        if (ot.Errors.Count > 0 && !string.IsNullOrWhiteSpace(ot.PointsSourse))
        {
          commandBody.Append(ot.PointsSourse);
        }
        else if (ot.BusPointsDictionary != null && ot.BusPointsDictionary.Count > 0)
        {
          foreach (var busPoint in ot.BusPointsDictionary)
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
