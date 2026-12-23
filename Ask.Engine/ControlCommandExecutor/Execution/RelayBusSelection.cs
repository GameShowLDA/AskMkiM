using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.ControlCommandExecutor.Execution;

/// <summary>
/// Выбранная командой ВШ структура на время одной программы контроля.
/// Возможности модуля не заменяют выбранную структуру.
/// </summary>
internal sealed class RelayBusSelection
{
  private Dictionary<(int Stand, int Chassis, int Number), SwitchingBusNew>? selectedByModule;

  /// <summary>Признак успешно заданной структуры ВШ.</summary>
  internal bool IsSelected => selectedByModule is not null;

  /// <summary>Сбрасывает только программное состояние между запусками ПК.</summary>
  internal void Clear() => selectedByModule = null;

  /// <summary>
  /// Проверяет весь план до первой коммутации и сохраняет его только после успеха.
  /// </summary>
  internal async Task ApplyAsync(VshCommandModel command, IEnumerable<IRelaySwitchModule> modules,
    IUserInteractionService console, IReadOnlyList<RelaySwitchModuleDto>? configuration = null)
  {
    var next = new Dictionary<int, SwitchingBusNew>();
    foreach (var (structure, stands) in command.BusStructure)
    {
      var maxPair = VshBusAssignment.MaximumPair(structure);
      foreach (int? stand in stands)
      {
        if (stand is not int number || !next.TryAdd(number, maxPair))
          throw new InvalidOperationException("ВШ: номер системы отсутствует или дублируется.");
      }
    }

    if (next.Count == 0)
      throw new InvalidOperationException("ВШ: не задана структура ни одной системы.");

    // Назначение зависит от всех модулей стойки из конфигурации, а не только
    // от модулей, используемых текущей программой контроля.
    var runtime = modules.DistinctBy(Key).ToArray();
    var inventory = configuration ?? runtime.Select(module => new RelaySwitchModuleDto
      { Number = module.Number, NumberChassis = module.NumberChassis,
        NumberRack = Stand(module), BusType = module.BusType }).ToArray();
    var starts = VshBusAssignment.WorkplaceStarts(inventory,
      runtime.Select(module => (module.NumberChassis, module.Number)));
    // РМ уже определила реальный набор задействованных модулей. Не допускаем
    // расхождения границы с результатом трансляции перед первой коммутацией.
    if (command.WorkplaceStarts is not null &&
      next.Keys.Any(stand => command.WorkplaceStarts.GetValueOrDefault(stand) != starts.GetValueOrDefault(stand)))
      throw new InvalidOperationException("ВШ: начало рабочего места изменилось после трансляции.");

    var assignments = new Dictionary<(int Stand, int Chassis, int Number), SwitchingBusNew>();
    foreach (var (stand, maximum) in next)
      foreach (var (dto, pair) in VshBusAssignment.ForStand(inventory, stand, maximum, starts))
      {
        ValidateCapability(dto.BusType, pair, maximum, $"{stand}.{dto.Number}", command);
        if (!assignments.TryAdd(Key(dto), pair))
          throw new InvalidOperationException($"ВШ: дублируется модуль {stand}.{dto.Number}.");
      }

    var plan = runtime.Select(module =>
    {
      var included = assignments.TryGetValue(Key(module), out var pair);
      if (next.TryGetValue(Stand(module), out var maximum))
      {
        if (!included)
          throw new InvalidOperationException($"ВШ: конфигурация модуля {Label(module)} изменилась после инициализации.");
        ValidateCapability(module.BusType, pair, maximum, Label(module), command);
      }
      return (Module: module, Included: included,
        Lines: included ? Lines(pair) : Array.Empty<SwitchingBus>());
    }).ToArray();

    var snapshots = plan.Where(p => p.Included || (selectedByModule?.ContainsKey(Key(p.Module)) ?? false))
      .Select(p => (p.Module, p.Lines, Current: Connected(p.Module))).ToArray();
    // Изменение структуры при подключённых точках не должно неявно менять цепь.
    foreach (var item in snapshots)
      if (!item.Current.SelectMany(Expand).ToHashSet().SetEquals(item.Lines) && HasConnectedPoints(item.Module))
        throw new InvalidOperationException($"ВШ: у модуля {Label(item.Module)} подключены точки. Сначала сбросьте точки.");

    var token = console.GetCancellationToken();
    selectedByModule = null;
    foreach (var item in snapshots)
      foreach (var bus in item.Current.Where(b => !Expand(b).All(item.Lines.Contains)))
      {
        token.ThrowIfCancellationRequested();
        if (!await item.Module.BusManager.DisconnectBusAsync(bus, console))
          throw new InvalidOperationException($"ВШ: не удалось отключить шину {bus} модуля {Label(item.Module)}.");
      }

    foreach (var item in snapshots)
      await EnsureLinesAsync(item.Module, item.Lines, console);

    selectedByModule = assignments;
  }

  /// <summary>
  /// Проверяет, что команда использует выбранную структуру, и восстанавливает её
  /// только после подтверждённого сброса состояния. При обычном ходе повторных
  /// команд коммутации нет.
  /// </summary>
  internal async Task EnsureAsync(IEnumerable<IRelaySwitchModule> modules, IUserInteractionService console)
  {
    var plan = modules.DistinctBy(Key)
      .Select(m => (Module: m, Lines: RequiredLines(m))).ToArray();
    foreach (var item in plan)
    {
      var current = Connected(item.Module);
      if (current.SelectMany(Expand).Any(bus => !item.Lines.Contains(bus)))
        throw new InvalidOperationException($"ВШ: у модуля {Label(item.Module)} подключена шина вне выбранной структуры.");
      if (item.Lines.Any(bus => !current.SelectMany(Expand).Contains(bus)) && HasConnectedPoints(item.Module))
        throw new InvalidOperationException($"ВШ: структура шин модуля {Label(item.Module)} нарушена при подключённых точках.");
    }
    foreach (var item in plan)
      await EnsureLinesAsync(item.Module, item.Lines, console);
  }

  /// <summary>Запрещает команде выбирать шину вне структуры ВШ.</summary>
  internal void ValidatePointBus(IRelaySwitchModule module, SwitchingBus bus)
  {
    if (IsSelected && !Expand(bus).All(RequiredLines(module).Contains))
      throw new InvalidOperationException($"Модуль {Label(module)}: шина {bus} не входит в структуру ВШ.");
  }

  /// <summary>Возвращает линии выбранной структуры для модуля, если он задействован.</summary>
  internal IReadOnlyList<SwitchingBus> SelectedLines(IRelaySwitchModule module)
    => selectedByModule is not null && selectedByModule.TryGetValue(Key(module), out var selected)
      ? Lines(selected) : [];

  private SwitchingBus[] RequiredLines(IRelaySwitchModule module)
  {
    if (selectedByModule is null || !selectedByModule.TryGetValue(Key(module), out var required))
      throw new InvalidOperationException($"Модуль {Label(module)} не включён в структуру ВШ.");
    ValidateCapability(module.BusType, required, required, Label(module), null);
    return Lines(required);
  }

  private static async Task EnsureLinesAsync(IRelaySwitchModule module, SwitchingBus[] lines,
    IUserInteractionService console)
  {
    var connected = Connected(module).SelectMany(Expand).ToHashSet();
    foreach (var bus in lines.Where(bus => !connected.Contains(bus)))
    {
      console.GetCancellationToken().ThrowIfCancellationRequested();
      if (!await module.BusManager.ConnectBusAsync(bus, console))
        throw new InvalidOperationException($"ВШ: не удалось подключить шину {bus} модуля {Label(module)}.");
    }
  }

  private static HashSet<SwitchingBus> Connected(IRelaySwitchModule module) =>
    (module.BusManager.GetConnectedBuses() ?? []).Where(info => info.IsConnected).Select(info => info.Bus).ToHashSet();

  private static bool HasConnectedPoints(IRelaySwitchModule module) =>
    (module.PointManager?.GetConnectedPoints()?.Count ?? 0) > 0;

  private static SwitchingBus[] Lines(SwitchingBusNew pair)
  {
    BusConverter.TrySplitAbBus(pair, out var a, out var b);
    return [a, b];
  }
  private static IEnumerable<SwitchingBus> Expand(SwitchingBus bus) => bus switch
  {
    SwitchingBus.AB1 => [SwitchingBus.A1, SwitchingBus.B1],
    SwitchingBus.AB2 => [SwitchingBus.A2, SwitchingBus.B2],
    SwitchingBus.AB3 => [SwitchingBus.A3, SwitchingBus.B3],
    SwitchingBus.AB4 => [SwitchingBus.A4, SwitchingBus.B4],
    _ => [bus]
  };

  private static (int Stand, int Chassis, int Number) Key(RelaySwitchModuleDto dto) => (VshBusAssignment.Stand(dto), dto.NumberChassis, dto.Number);
  private static (int Stand, int Chassis, int Number) Key(IRelaySwitchModule module) => (Stand(module), module.NumberChassis, module.Number);
  private static int Stand(IRelaySwitchModule module) => module.Convert()?.NumberRack is int rack && rack > 0
    ? rack : module.NumberChassis;
  private static string Label(IRelaySwitchModule module) => $"{Stand(module)}.{module.Number}";

  private static void ValidateCapability(SwitchingBusNew supported, SwitchingBusNew pair,
    SwitchingBusNew maximum, string label, VshCommandModel? command)
  {
    if (SupportedBusPairsExtensions.ThroughBus(supported).Supports(pair)) return;
    throw new InputValidationException(VshErrors.UnsupportedModuleBusPairs(
      command?.StartLineNumber ?? 0, "ВШ", $"{(int)maximum * 2}Ш", label, $"А{(int)pair}/В{(int)pair}", ""));
  }
}
