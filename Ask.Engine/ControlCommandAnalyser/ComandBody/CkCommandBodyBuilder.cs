using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  internal class CkCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is CkCommandModel;

    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
    {
      if (model is not CkCommandModel ck)
      {
        return newSourseLines;
      }
      var commandBody = new StringBuilder();
      if (ck != null)
      {
        if (!string.IsNullOrWhiteSpace(ck.PointsSourse))
        {
          if (ck.Errors.Count > 0)
            commandBody.Append(ck.PointsSourse);
          else
            commandBody.Append($"*{string.Join(",", ck.BusList)}*");
        }
      }

      return newSourseLines.Append(commandBody.ToString());
    }
  }
}
