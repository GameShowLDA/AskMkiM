using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.ControlCommandExecutor.Execution;

/// <summary>
/// Выбранная командой ВШ структура на время одной программы контроля.
/// Возможности модуля не заменяют выбранную структуру.
/// </summary>
internal sealed class RelayBusSelection
{
  private Dictionary<int, SwitchingBusNew>? selectedByStand;

  /// <summary>Признак успешно заданной структуры ВШ.</summary>
  internal bool IsSelected => selectedByStand is not null;

  /// <summary>Сбрасывает только программное состояние между запусками ПК.</summary>
  internal void Clear() => selectedByStand = null;

  /// <summary>
  /// Проверяет весь план до первой коммутации и сохраняет его только после успеха.
  /// </summary>
  internal async Task ApplyAsync(VshCommandModel command, IEnumerable<IRelaySwitchModule> modules,
    IUserInteractionService console, IReadOnlyList<RelaySwitchModuleDto>? configuration = null)
  {
    var next = new Dictionary<int, SwitchingBusNew>();
    foreach (var (structure, stands) in command.BusStructure)
    {
      var maxPair = structure switch
      {
        BusStructureEnum.Type.Bus2 => SwitchingBusNew.AB1,
        BusStructureEnum.Type.Bus4 => SwitchingBusNew.AB2,
        BusStructureEnum.Type.Bus6 => SwitchingBusNew.AB3,
        BusStructureEnum.Type.Bus8 => SwitchingBusNew.AB4,
        _ => throw new InvalidOperationException("ВШ: недопустимая структура шин.")
      };
      foreach (int? stand in stands)
      {
        if (stand is not int number || !next.TryAdd(number, maxPair))
          throw new InvalidOperationException("ВШ: номер системы отсутствует или дублируется.");
      }
    }

    if (next.Count == 0)
      throw new InvalidOperationException("ВШ: не задана структура ни одной системы.");

    // Проверяем свежие данные БД и фактически используемые runtime-объекты.
    foreach (var dto in configuration ?? [])
      if (next.TryGetValue(Stand(dto), out var required))
        ValidateCapability(dto.BusType, required, $"{Stand(dto)}.{dto.Number}", command);

    var runtime = modules.DistinctBy(m => (m.NumberChassis, m.Number)).ToArray();
    var plan = runtime.Select(module =>
    {
      var stand = Stand(module);
      var included = next.TryGetValue(stand, out var required);
      if (included)
      {
        if (configuration is not null && !configuration.Any(dto =>
          dto.NumberChassis == module.NumberChassis && dto.Number == module.Number && Stand(dto) == stand))
          throw new InvalidOperationException($"ВШ: конфигурация модуля {Label(module)} изменилась после инициализации.");
        ValidateCapability(module.BusType, required, Label(module), command);
      }
      return (Module: module, Included: included,
        Lines: included ? Lines(required) : Array.Empty<SwitchingBus>());
    }).ToArray();

    var snapshots = plan.Where(p => p.Included || (selectedByStand?.ContainsKey(Stand(p.Module)) ?? false))
      .Select(p => (p.Module, p.Lines, Current: Connected(p.Module))).ToArray();

    // Изменение структуры при подключённых точках не должно неявно менять цепь.
    foreach (var item in snapshots)
      if (!item.Current.SelectMany(Expand).ToHashSet().SetEquals(item.Lines) && HasConnectedPoints(item.Module))
        throw new InvalidOperationException($"ВШ: у модуля {Label(item.Module)} подключены точки. Сначала сбросьте точки.");

    var token = console.GetCancellationToken();
    selectedByStand = null;
    foreach (var item in snapshots)
      foreach (var bus in item.Current.Where(b => !Expand(b).All(item.Lines.Contains)))
      {
        token.ThrowIfCancellationRequested();
        if (!await item.Module.BusManager.DisconnectBusAsync(bus, console))
          throw new InvalidOperationException($"ВШ: не удалось отключить шину {bus} модуля {Label(item.Module)}.");
      }

    foreach (var item in snapshots)
      await EnsureLinesAsync(item.Module, item.Lines, console);

    selectedByStand = next;
  }

  /// <summary>
  /// Проверяет, что команда использует выбранную структуру, и восстанавливает её
  /// только после подтверждённого сброса состояния. При обычном ходе повторных
  /// команд коммутации нет.
  /// </summary>
  internal async Task EnsureAsync(IEnumerable<IRelaySwitchModule> modules, IUserInteractionService console)
  {
    var plan = modules.DistinctBy(m => (m.NumberChassis, m.Number))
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
    => selectedByStand is not null && selectedByStand.TryGetValue(Stand(module), out var selected)
      ? Lines(selected) : [];

  private SwitchingBus[] RequiredLines(IRelaySwitchModule module)
  {
    if (selectedByStand is null || !selectedByStand.TryGetValue(Stand(module), out var required))
      throw new InvalidOperationException($"Модуль {Label(module)} не включён в структуру ВШ.");
    ValidateCapability(module.BusType, required, Label(module), null);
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

  private static SwitchingBus[] Lines(SwitchingBusNew maxPair) =>
    Enum.GetValues<SwitchingBusNew>().Where(b => (int)b <= (int)maxPair)
      .SelectMany(b => { BusConverter.TrySplitAbBus(b, out var a, out var c); return new[] { a, c }; }).ToArray();

  private static IEnumerable<SwitchingBus> Expand(SwitchingBus bus) => bus switch
  {
    SwitchingBus.AB1 => [SwitchingBus.A1, SwitchingBus.B1],
    SwitchingBus.AB2 => [SwitchingBus.A2, SwitchingBus.B2],
    SwitchingBus.AB3 => [SwitchingBus.A3, SwitchingBus.B3],
    SwitchingBus.AB4 => [SwitchingBus.A4, SwitchingBus.B4],
    _ => [bus]
  };

  private static int Stand(RelaySwitchModuleDto dto) => dto.NumberRack > 0 ? dto.NumberRack : dto.NumberChassis;
  private static int Stand(IRelaySwitchModule module) => module.Convert()?.NumberRack is int rack && rack > 0
    ? rack : module.NumberChassis;
  private static string Label(IRelaySwitchModule module) => $"{Stand(module)}.{module.Number}";

  private static void ValidateCapability(SwitchingBusNew supported, SwitchingBusNew required,
    string label, VshCommandModel? command)
  {
    var missing = SupportedBusPairsExtensions.ThroughBus(required) &
      ~SupportedBusPairsExtensions.ThroughBus(supported);
    if (missing == SupportedBusPairs.None) return;
    var description = string.Join(", ", Enum.GetValues<SwitchingBusNew>()
      .Where(b => missing.Supports(b)).Select(b => $"А{(int)b}/В{(int)b}"));
    throw new InputValidationException(VshErrors.UnsupportedModuleBusPairs(
      command?.StartLineNumber ?? 0, "ВШ", $"{(int)required * 2}Ш", label, description, ""));
  }
}
