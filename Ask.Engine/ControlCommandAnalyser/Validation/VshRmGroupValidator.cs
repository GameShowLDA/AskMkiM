using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.ControlCommandAnalyser.Validation;

/// <summary>Проверяет адреса РМ по рассчитанным группам модулей ВШ.</summary>
internal static class VshRmGroupValidator
{
  internal static void Validate(VshCommandModel vsh, RmCommandModel rm)
  {
    var references = rm.Pairs
      .Where(pair => rm.PointsMap.TryGetValue(pair.OkPoint, out var value) && value == pair.AskInput)
      .Select(pair => (Pair: pair, Point: PointModel.ParsePointString(pair.AskInput)))
      .Where(entry => entry.Point is not null)
      .ToLookup(entry => (entry.Point!.DeviceNumber, entry.Point.ModuleNumber));

    var reported = new HashSet<(int Line, IssueSelectionHint? Selection, int Chassis, int Number)>();
    foreach (var (structure, stands) in vsh.BusStructure)
    {
      int size = (int)VshBusAssignment.MaximumPair(structure);
      foreach (int? stand in stands)
      {
        if (stand is null) continue;

        // Порядок уже рассчитан по реальной конфигурации, начиная с рабочего места.
        var groups = vsh.ModuleAssignments.Where(module => module.Stand == stand)
          .OrderBy(module => module.Number).ThenBy(module => module.Chassis).Chunk(size);
        foreach (var group in groups)
        {
          var leader = group[0];
          string leaderAddress = $"{leader.Chassis}.{leader.Number}";
          bool isUsed = group.Any(module => references.Contains((module.Chassis, module.Number)));
          if (isUsed && group.Length < size)
          {
            var error = VshErrors.IncompleteModuleGroup(vsh.StartLineNumber,
              $"{vsh.CommandNumber} {vsh.Mnemonic}", stand.Value, leaderAddress, size, group.Length, $"{size * 2}Ш");
            vsh.Errors.Add(error);
            vsh.AddModuleIssue(leader, error, $"Неполная группа: {group.Length} из {size} модулей.");
          }

          foreach (var module in group.Where(module => module.Pair != SwitchingBusNew.AB1))
          {
            foreach (var reference in references[(module.Chassis, module.Number)])
            {
              var pair = reference.Pair;
              int line = pair.SourceLineNumber > 0 ? pair.SourceLineNumber : rm.StartLineNumber;
              if (!reported.Add((line, pair.SourceSelection, module.Chassis, module.Number))) continue;
              string address = string.IsNullOrEmpty(pair.LegacyAskInput) || pair.LegacyAskInput == pair.AskInput
                ? pair.AskInput : $"{pair.LegacyAskInput} ({pair.AskInput})";
              var error = VshErrors.AuxiliaryModuleInRm(line, $"{rm.CommandNumber} {rm.Mnemonic}", address,
                $"{module.Chassis}.{module.Number}", leaderAddress, (int)module.Pair,
                pair.SourceFragment ?? pair.LegacyAskInput ?? pair.AskInput);
              error.SourceSelection = pair.SourceSelection;
              rm.Errors.Add(error);
              vsh.AddModuleIssue(module, error, $"Указан в РМ; разрешён только модуль {leaderAddress}.");
            }
          }
        }
      }
    }
  }
}