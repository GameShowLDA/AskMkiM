using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  public class VshCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is VshCommandModel;

    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
    {
      if (model is not VshCommandModel vsh)
      {
        return newSourseLines;
      }

      var commandBody = new StringBuilder();
      var structureTokens = vsh.BusStructure
        .SelectMany(item => item.Value.Select(number => $"{item.Key.GetDescription()}Ш:{number}"))
        .ToList();

      if (structureTokens.Count == 0)
      {
        return newSourseLines;
      }

      commandBody.Append('*');
      commandBody.Append(string.Join("*", structureTokens));

      bool hasConnectionDetails = vsh.RackBlockConnections.Count > 0
        || vsh.BlockConnectionSchemes.Count > 0;
      if (!hasConnectionDetails)
      {
        commandBody.Append('*');
        return newSourseLines.Append(commandBody.ToString());
      }

      commandBody.Append('(');
      commandBody.Append(string.Join(
        " ",
        vsh.RackBlockConnections
          .OrderBy(item => item.Key)
          .Select(item => $"А{item.Key},В{item.Key}:{string.Join(",", item.Value)}")));

      if (vsh.BlockConnectionSchemes.Count > 0)
      {
        commandBody.Append(" *");
        commandBody.Append(string.Join(
          "*",
          vsh.BlockConnectionSchemes.Select(scheme => string.Join(",", scheme))));
        commandBody.Append('*');
      }

      commandBody.Append(")*");
      return newSourseLines.Append(commandBody.ToString());
    }
  }
}
