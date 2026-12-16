using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  public sealed class BpCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is BpCommandModel;

    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
      => model is BpCommandModel command
        ? newSourseLines.Append(command.TargetLabel)
        : newSourseLines;
  }
}
