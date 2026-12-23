using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandAnalyser.Formatter.Base;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandAnalyser.Formatter
{
  public class VshCommandFormatter : CommandFormatter<VshCommandModel>
  {
    /// <summary>Отображает назначенную пару для каждого модуля выбранной стойки.</summary>
    internal static IEnumerable<string> FormatRackAssignments(VshCommandModel vsh, bool legacy)
    {
      if (vsh.BusStructure.Count == 0)
      {
        yield return "\tСтруктура стойки коммутации не указана!";
        yield break;
      }

      yield return "\tСтруктура стойки коммутации:";
      foreach (var (mode, stands) in vsh.BusStructure)
        foreach (int? stand in stands.OrderBy(n => n))
        {
          if (!stand.HasValue || (vsh.WorkplaceStarts is not null && !vsh.WorkplaceStarts.ContainsKey(stand.Value))) continue;
          int count = (int)VshBusAssignment.MaximumPair(mode) * 2;
          yield return $"\t\tСтойка {stand} ({count}Ш):";
          var assignments = vsh.ModuleAssignments.Where(m => m.Stand == stand)
            .OrderBy(m => m.Number).ThenBy(m => m.Chassis).ToArray();
          if (assignments.Length == 0)
            yield return "\t\t\tМодули не найдены в конфигурации.";
          foreach (var module in assignments)
          {
            string address = $"{module.Chassis}.{module.Number}";
            if (legacy && !string.IsNullOrEmpty(module.LegacyAddress))
              address = $"{module.LegacyAddress} ({address})";
            var errors = vsh.ModuleIssues.Where(issue => issue.Module == module)
              .Select(issue => FormatError(issue.Error, issue.Message));
            yield return $"\t\t\tМодуль {address}: А{(int)module.Pair}В{(int)module.Pair}" + string.Concat(errors);
          }
        }
    }

    private static string FormatError(ErrorItem error, string message) =>
      $" ! {error.Code?.GetTag() ?? "Ошибка"}: {message}";

    protected override IEnumerable<string> Format(VshCommandModel vsh)
    {
      foreach (var line in FormatCommandStart(vsh))
      {
        yield return line;
      }

      foreach (var line in FormatRackAssignments(vsh, ExecutionConfig.GetIsLegacyCompatibilityModeEnabled()))
      {
        yield return line;
      }

      // Общие ошибки ВШ, не связанные с конкретным модулем, также видны справа.
      foreach (var error in vsh.Errors.Where(error => !vsh.ModuleIssues.Any(issue => ReferenceEquals(issue.Error, error))))
        yield return "\t" + FormatError(error, error.Description).TrimStart();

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
