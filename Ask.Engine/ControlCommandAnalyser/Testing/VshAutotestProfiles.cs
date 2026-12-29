using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.ControlCommandAnalyser.Testing;

/// <summary>Версионированные синтетические конфигурации для автотестов трансляции ВШ.</summary>
internal static class VshAutotestProfiles
{
  internal sealed record Profile(BusInventory Inventory, bool Legacy = false);

  internal static void Validate(string? command, string? profile)
  {
    if (profile is null) return;
    if (!new[] { "ВШ", "ПТ", "ОТ" }.Contains(command, StringComparer.OrdinalIgnoreCase))
      throw new InvalidDataException("Тестовый профиль ВШ допускается для ВШ, ПТ и ОТ.");
    _ = Get(profile);
  }

  internal static Profile Get(string profile) => profile switch
  {
    "explicit-points-v1" => new(new([1], [], [Module(1, 1, 1), Module(1, 2, 2)])),
    "groups-10-v1" => new(new([1], [], Enumerable.Range(5, 10).Reverse()
      .Select(number => Module(1, number, 4)).Append(Module(1, 4, 1)).ToArray())),
    "groups-4-v1" => new(new([1], [], [Module(1, 8, 4), Module(1, 6, 4), Module(1, 5, 4), Module(1, 7, 4)])),
    "groups-3-v1" => new(new([1], [], [Module(1, 7, 4), Module(1, 5, 4), Module(1, 6, 4)])),
    "limited-v1" => new(new([1], [], [Module(1, 5, 1), Module(1, 6, 1),
      Module(1, 7, 2), Module(1, 8, 3), Module(1, 9, 1), Module(1, 10, 2)])),
    "racks-v1" => new(new([1, 2], [3, 4], [Module(1, 4, 1), Module(1, 6, 4),
      Module(1, 9, 4), Module(1, 12, 4), Module(1, 15, 4),
      Module(2, 2, 1, 3), Module(2, 5, 4, 3), Module(2, 8, 4, 3), Module(2, 11, 4, 3), Module(2, 14, 4, 3),
      Module(3, 7, 1, 4)])),
    "legacy-v1" => new(new([1], [], [Module(1, 6, 4), Module(1, 9, 4), Module(1, 12, 4), Module(1, 15, 4)]), true),
    _ => throw new InvalidDataException($"Неизвестный тестовый профиль ВШ: {profile}.")
  };

  private static RelaySwitchModuleDto Module(int chassis, int number, int pairs, int rack = 0) =>
    new() { NumberChassis = chassis, Number = number, NumberRack = rack, PointCount = 100,
      BusType = (SwitchingBusNew)pairs, Name = "Тестовый МКР" };
}