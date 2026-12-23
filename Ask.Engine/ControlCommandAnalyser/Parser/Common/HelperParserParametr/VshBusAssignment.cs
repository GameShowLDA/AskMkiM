using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

/// <summary>Единое правило распределения пар шин для транслятора и исполнителя ВШ.</summary>
internal static class VshBusAssignment
{
  internal static SwitchingBusNew MaximumPair(BusStructureEnum.Type structure) => structure switch
  {
    BusStructureEnum.Type.Bus2 => SwitchingBusNew.AB1,
    BusStructureEnum.Type.Bus4 => SwitchingBusNew.AB2,
    BusStructureEnum.Type.Bus6 => SwitchingBusNew.AB3,
    BusStructureEnum.Type.Bus8 => SwitchingBusNew.AB4,
    _ => throw new ArgumentOutOfRangeException(nameof(structure))
  };

  /// <summary>Номер стойки; для самостоятельного шасси — его номер.</summary>
  internal static int Stand(RelaySwitchModuleDto module) =>
    module.NumberRack > 0 ? module.NumberRack : module.NumberChassis;

  /// <summary>Находит минимальный реальный номер МКР из РМ отдельно в каждой стойке.</summary>
  internal static Dictionary<int, int> WorkplaceStarts(IEnumerable<RelaySwitchModuleDto> configuration,
    IEnumerable<(int Chassis, int Number)> referencedModules)
  {
    var references = referencedModules.ToHashSet();
    return configuration
      .Where(module => references.Contains((module.NumberChassis, module.Number)))
      .GroupBy(Stand)
      .ToDictionary(group => group.Key, group => group.Min(module => module.Number));
  }

  /// <summary>Назначает одну пару каждому модулю, начиная с границы рабочего места.</summary>
  internal static IEnumerable<(RelaySwitchModuleDto Module, SwitchingBusNew Pair)> ForStand(
    IEnumerable<RelaySwitchModuleDto> modules, int stand, SwitchingBusNew maximum,
    IReadOnlyDictionary<int, int>? starts = null)
  {
    if (starts is not null && !starts.ContainsKey(stand))
      return [];
    int minimum = starts is null ? int.MinValue : starts[stand];
    return modules.Where(module => Stand(module) == stand && module.Number >= minimum)
      .OrderBy(module => module.Number).ThenBy(module => module.NumberChassis)
      .Select((module, index) => (module, (SwitchingBusNew)(index % (int)maximum + 1)));
  }
}
