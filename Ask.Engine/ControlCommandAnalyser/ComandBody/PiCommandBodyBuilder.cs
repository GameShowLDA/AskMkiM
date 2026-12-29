using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text;

namespace Ask.Engine.ControlCommandAnalyser.ComandBody
{
  public class PiCommandBodyBuilder : ICommandBody
  {
    public bool CanCreate(BaseCommandModel model) => model is PiCommandModel;

    /// <summary>Формирует две стадии ПИ, сохраняя исходные параметры времени и границу между СИ и ПИ.</summary>
    public StringBuilder Create(BaseCommandModel model, StringBuilder newSourseLines)
    {
      if (model is not PiCommandModel pi)
        return newSourseLines;

      // SetSourseLines добавляет ключи ПИ перед телом; они должны находиться во второй стадии.
      newSourseLines.Clear();
      newSourseLines.Append($"{pi.CommandNumber} {pi.Mnemonic}  ");
      if (pi.SiCommand is { } si)
      {
        var siBody = new SiCommandBodyBuilder().Create(si, new StringBuilder()).ToString().TrimEnd(' ', ',');
        newSourseLines.Append(siBody);
        if (si.AlgorithmKey.Count > 0)
          newSourseLines.Append(", ").AppendJoin(", ", si.AlgorithmKey);
        newSourseLines.Append(' ');
      }

      if (pi.VoltageType == VoltageEnum.Type.DCW)
        newSourseLines.Append('+');
      if (!string.IsNullOrEmpty(pi.VoltageSource))
        newSourseLines.Append(pi.VoltageSource);
      if (!string.IsNullOrEmpty(pi.TimeSource))
        newSourseLines.Append(", ").Append(pi.TimeSource);
      if (pi.AlgorithmKey.Count > 0)
        newSourseLines.Append(", ").AppendJoin(", ", pi.AlgorithmKey);
      return newSourseLines;
    }
  }
}
