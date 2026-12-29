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
  private IReadOnlyDictionary<int, HashSet<int>> chassisStands = new Dictionary<int, HashSet<int>>();
  private Dictionary<(int Stand, int Chassis, int Number), int>? selectedPointCounts;

  /// <summary>Признак успешно заданной структуры ВШ.</summary>
  internal bool IsSelected => selectedByModule is not null;

  /// <summary>Сбрасывает только программное состояние между запусками ПК.</summary>
  internal void Clear()
  {
    selectedByModule = null;
    selectedPointCounts = null;
    chassisStands = new Dictionary<int, HashSet<int>>();
  }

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
        NumberRack = Stand(module), BusType = module.BusType, PointCount = module.PointCount }).ToArray();
    var starts = VshBusAssignment.WorkplaceStarts(inventory,
      runtime.Select(module => (module.NumberChassis, module.Number)));
    // РМ уже определила реальный набор задействованных модулей. Не допускаем
    // расхождения границы с результатом трансляции перед первой коммутацией.
    if (command.WorkplaceStarts is not null &&
      next.Keys.Any(stand => command.WorkplaceStarts.GetValueOrDefault(stand) != starts.GetValueOrDefault(stand)))
      throw new InvalidOperationException("ВШ: начало рабочего места изменилось после трансляции.");

    var assignments = command.HasModuleInventory
      ? ValidateTranslatedPlan(command, inventory)
      : new Dictionary<(int Stand, int Chassis, int Number), SwitchingBusNew>();
    if (!command.HasModuleInventory)
      foreach (var (stand, maximum) in next)
        foreach (var (dto, pair) in VshBusAssignment.ForStand(inventory, stand, maximum, starts))
        {
          ValidateCapability(dto.BusType, pair, maximum, $"{stand}.{dto.Number}", command);
          if (!assignments.TryAdd(Key(dto), pair))
            throw new InvalidOperationException($"ВШ: дублируется модуль {stand}.{dto.Number}.");
        }
    else
    {
      ValidateRuntimeModules(command.ModuleAssignments, runtime);
    }

    var plan = runtime.Select(module =>
    {
      var included = assignments.TryGetValue(Key(module), out var pair);
      if (next.TryGetValue(Stand(module), out var maximum))
      {
        if (!included && !command.HasModuleInventory)
          throw new InvalidOperationException($"ВШ: конфигурация модуля {Label(module)} изменилась после инициализации.");
        if (included)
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
    selectedPointCounts = null;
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
    selectedPointCounts = command.HasModuleInventory
      ? command.ModuleAssignments.ToDictionary(module => (module.Stand, module.Chassis, module.Number), module => module.PointCount)
      : null;
    chassisStands = inventory.GroupBy(module => module.NumberChassis)
      .ToDictionary(group => group.Key, group => group.Select(VshBusAssignment.Stand).ToHashSet());
  }

  /// <summary>Сверяет конфигурацию с точным снимком использованных групп транслятора до любых операций.</summary>
  internal static Dictionary<(int Stand, int Chassis, int Number), SwitchingBusNew> ValidateTranslatedPlan(
    VshCommandModel command, IReadOnlyList<RelaySwitchModuleDto> inventory)
  {
    var expected = command.ModuleAssignments.ToDictionary(
      module => (module.Stand, module.Chassis, module.Number));
    var leaders = command.ModuleAssignments.Where(module => module.Pair == SwitchingBusNew.AB1)
      .Select(module => (module.Stand, module.Chassis, module.Number)).ToHashSet();
    var starts = VshBusAssignment.WorkplaceStarts(inventory, leaders.Select(key => (key.Chassis, key.Number)));
    var selectedStands = command.BusStructure.Values.SelectMany(stands => stands).OfType<int>().ToHashSet();
    if (command.WorkplaceStarts is not null &&
        selectedStands.Any(stand => command.WorkplaceStarts.GetValueOrDefault(stand) != starts.GetValueOrDefault(stand)))
      throw new InvalidOperationException("ВШ: начало рабочего места изменилось после трансляции.");

    var actual = new Dictionary<(int Stand, int Chassis, int Number), SwitchingBusNew>();
    foreach (var (structure, stands) in command.BusStructure)
    {
      var maximum = VshBusAssignment.MaximumPair(structure);
      foreach (int? stand in stands)
      {
        if (stand is null)
          throw new InvalidOperationException("ВШ: не задан номер системы.");
        var groups = VshBusAssignment.ForStand(inventory, stand.Value, maximum, starts)
          .Chunk((int)maximum)
          .Where(group => group.Any(entry => leaders.Contains(Key(entry.Module))));
        foreach (var group in groups)
        {
          if (group.Length != (int)maximum)
            throw new InvalidOperationException($"ВШ: неполная группа в стойке {stand} после трансляции.");
          foreach (var (dto, pair) in group)
          {
            var key = Key(dto);
            if (!expected.TryGetValue(key, out var translated) || translated.Pair != pair ||
                translated.PointCount != dto.PointCount || !actual.TryAdd(key, pair))
              throw new InvalidOperationException($"ВШ: конфигурация модуля {dto.NumberChassis}.{dto.Number} изменилась после трансляции.");
            ValidateCapability(dto.BusType, pair, maximum, $"{stand}.{dto.Number}", command);
          }
        }
      }
    }
    if (actual.Count != expected.Count)
      throw new InvalidOperationException("ВШ: состав использованных групп изменился после трансляции.");
    return actual;
  }

  /// <summary>Сверяет все физические модули плана до инициализации или установки ВШ.</summary>
  internal static void ValidateRuntimeModules(IEnumerable<VshModuleAssignment> assignments, IEnumerable<IRelaySwitchModule> modules)
  {
    var actual = modules.ToDictionary(Key);
    foreach (var expected in assignments)
    {
      if (!actual.TryGetValue((expected.Stand, expected.Chassis, expected.Number), out var module))
        throw new InvalidOperationException($"ВШ: модуль {expected.Chassis}.{expected.Number} отсутствует в текущем оборудовании.");
      if (module.PointCount != expected.PointCount)
        throw new InvalidOperationException($"ВШ: количество точек модуля {expected.Chassis}.{expected.Number} изменилось после трансляции.");
      ValidateCapability(module.BusType, expected.Pair, expected.Pair, Label(module), null);
    }
  }

  /// <summary>
  /// Проверяет, что команда использует выбранную структуру, и восстанавливает её
  /// только после подтверждённого сброса состояния. При обычном ходе повторных
  /// команд коммутации нет.
  /// </summary>
  internal async Task EnsureAsync(IEnumerable<IRelaySwitchModule> modules, IUserInteractionService console)
  {
    var plan = ValidateCurrentStructure(modules);
    foreach (var item in plan)
      await EnsureLinesAsync(item.Module, item.Lines, console);
  }

  /// <summary>Проверяет текущее состояние всех задействованных модулей без коммутации.</summary>
  internal (IRelaySwitchModule Module, SwitchingBus[] Lines)[] ValidateCurrentStructure(IEnumerable<IRelaySwitchModule> modules)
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
    return plan;
  }

  /// <summary>Проверяет наличие запрошенной пары в активной стойке источника, не меняя ВШ.</summary>
  internal void ValidateSupplyPair(int chassis, SwitchingBusNew pair, IEnumerable<IRelaySwitchModule> runtime)
  {
    if (!IsSelected)
      throw new InvalidOperationException("Структура шин не задана: необходимо выполнить ВШ.");
    var stands = chassisStands.TryGetValue(chassis, out var assignedStands)
      ? assignedStands : new HashSet<int> { chassis };
    var targets = runtime.Where(module => stands.Contains(Stand(module)) &&
      selectedByModule!.TryGetValue(Key(module), out var selected) && selected == pair).ToArray();
    if (targets.Length == 0 ||
        (selectedPointCounts is not null && selectedByModule!.Any(entry => stands.Contains(entry.Key.Stand) &&
          entry.Value == pair && !targets.Any(module => Key(module) == entry.Key))))
      throw new InvalidOperationException($"Пара шин {pair} не входит в полную активную структуру ВШ шасси {chassis}.");
    var plan = ValidateCurrentStructure(targets);
    foreach (var item in plan)
      if (!Connected(item.Module).SelectMany(Expand).ToHashSet().SetEquals(item.Lines))
        throw new InvalidOperationException($"ВИ: структура шин модуля {Label(item.Module)} не восстановлена после сброса.");
  }

  /// <summary>Запрещает команде выбирать шину вне структуры ВШ.</summary>
  internal void ValidatePointBus(IRelaySwitchModule module, SwitchingBus bus)
  {
    if (IsSelected && !Expand(bus).All(RequiredLines(module).Contains))
      throw new InvalidOperationException($"Модуль {Label(module)}: шина {bus} не входит в структуру ВШ.");
  }

  /// <summary>Проверяет, что для СК доступны все модули запрошенных шин, а не только один из них.</summary>
  internal void ValidateResetTargets(IEnumerable<SwitchingBus> buses, IEnumerable<IRelaySwitchModule> runtime)
  {
    if (selectedPointCounts is null)
      return;
    var requested = buses.ToHashSet();
    var keys = runtime.Select(Key).ToHashSet();
    foreach (var (key, pair) in selectedByModule!)
      if (Lines(pair).Any(requested.Contains) && !keys.Contains(key))
        throw new InvalidOperationException($"СК: отсутствует модуль {key.Chassis}.{key.Number} выбранной структуры ВШ.");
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
    if (selectedPointCounts is not null && selectedPointCounts.TryGetValue(Key(module), out int expected) &&
        module.PointCount != expected)
      throw new InvalidOperationException($"ВШ: количество точек модуля {Label(module)} изменилось после трансляции.");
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
