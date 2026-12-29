using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.ControlCommandAnalyser.Validation;

/// <summary>Разрешает явные шины по снимку ВШ, не меняя состав и порядок групп.</summary>
internal static class ExplicitBusPointsValidator
{
  /// <summary>Для команд с явными шинами требуется реальный снимок даже автоматически добавленной ВШ.</summary>
  internal static bool HasExplicitBusOperands(IEnumerable<BaseCommandModel> models) =>
    models.Any(model => model switch
    {
      PtCommandModel pt => pt.BusPointsDictionary.Count > 0,
      OtCommandModel ot => ot.BusPointsDictionary.Count > 0,
      CkCommandModel ck => !string.IsNullOrEmpty(ck.PointsSourse),
      ViCommandModel vi => vi.PositiveBus.HasValue,
      _ => false,
    });

  /// <summary>Не публикует логические адреса как физические, если критическая ошибка РМ/ВШ остановила разрешение.</summary>
  internal static void DiscardUnresolvedPoints(IReadOnlyList<BaseCommandModel> models)
  {
    var invalid = models.FirstOrDefault(model => model is RmCommandModel or VshCommandModel &&
      model.Errors.Any(CriticalTranslationErrorClassifier.IsCriticalStructural));
    if (invalid is null)
      return;

    foreach (var model in models)
    {
      var points = model switch
      {
        PtCommandModel pt => pt.BusPointsDictionary,
        OtCommandModel ot => ot.BusPointsDictionary,
        _ => null,
      };
      if (points is null || points.Count == 0)
        continue;
      points.Clear();
      model.Errors.Add(GeneralErrors.BusPointConfiguration(
        $"Не удалось разрешить физические адреса шин: команда {invalid.CommandNumber} {invalid.Mnemonic} содержит критическую ошибку.",
        model.PointsSourse, model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
    }
  }

  /// <summary>Проверяет и разрешает адреса после формирования явной или автоматической ВШ.</summary>
  internal static void Resolve(IReadOnlyList<BaseCommandModel> models)
  {
    VshCommandModel? vsh = null;
    bool hasInventory = models.OfType<VshCommandModel>().Any(v => v.HasModuleInventory);
    RmCommandModel? rm = null;
    var groups = new Dictionary<(int Chassis, int Number), Dictionary<SwitchingBusNew, VshModuleAssignment>>();
    var legacy = new Dictionary<string, string>();
    foreach (var model in models)
    {
      if (model is RmCommandModel rmModel)
      {
        rm = rmModel;
        legacy = rm.Pairs.Where(p => !string.IsNullOrEmpty(p.LegacyAskInput) && p.LegacyAskInput != p.AskInput)
          .GroupBy(p => p.AskInput).ToDictionary(g => g.Key, g => g.First().LegacyAskInput!);
      }
      if (model is VshCommandModel vshModel)
      {
        vsh = vshModel;
        groups = BuildGroups(vsh);
      }
      // Профили старых изолированных автотестов без инвентаря сохраняют
      // собственный проверочный ReferenceBus. В рабочем снимке пустой список
      // означает отсутствие модулей, а не разрешение любой шины.
      if (vsh is null)
      {
        if (hasInventory && HasExplicitBusOperands([model]))
          model.Errors.Add(GeneralErrors.BusPointConfiguration(
            "Явная адресация шин требует предшествующей команды ВШ.", model.PointsSourse, model.StartLineNumber,
            $"{model.CommandNumber} {model.Mnemonic}"));
        if (hasInventory && model is PtCommandModel beforePt)
          beforePt.BusPointsDictionary.Clear();
        else if (hasInventory && model is OtCommandModel beforeOt)
          beforeOt.BusPointsDictionary.Clear();
        continue;
      }
      if (!vsh.HasModuleInventory || rm is null)
        continue;

      if (model is PtCommandModel pt)
        pt.BusPointsDictionary = ResolvePoints(pt, pt.BusPointsDictionary, groups, legacy, vsh);
      else if (model is OtCommandModel ot)
        ot.BusPointsDictionary = ResolvePoints(ot, ot.BusPointsDictionary, groups, legacy, vsh);
      else if (model is CkCommandModel ck && !string.IsNullOrEmpty(ck.PointsSourse))
        ValidateResetBuses(ck, vsh);
      else if (model is ViCommandModel vi)
        ValidateSupplyBuses(vi, vsh);
    }
  }

  /// <summary>Индексирует уже назначенные группы по физическому адресу ведущего модуля.</summary>
  private static Dictionary<(int Chassis, int Number), Dictionary<SwitchingBusNew, VshModuleAssignment>> BuildGroups(VshCommandModel vsh)
  {
    var result = new Dictionary<(int, int), Dictionary<SwitchingBusNew, VshModuleAssignment>>();
    foreach (var (structure, stands) in vsh.BusStructure)
    {
      int size = (int)VshBusAssignment.MaximumPair(structure);
      foreach (int? stand in stands)
      {
        if (stand is null)
          continue;

        var assignments = vsh.ModuleAssignments.Where(m => m.Stand == stand)
          .OrderBy(m => m.Number).ThenBy(m => m.Chassis);
        foreach (var group in assignments.Chunk(size))
        {
          var leader = group[0];
          if (leader.Pair == SwitchingBusNew.AB1)
            result.TryAdd((leader.Chassis, leader.Number), group.ToDictionary(m => m.Pair));
        }
      }
    }
    return result;
  }

  /// <summary>Сопоставляет каждую логическую точку РМ с физической точкой на выбранной шине.</summary>
  private static Dictionary<SwitchingBus, List<PointModel>> ResolvePoints(
    BaseCommandModel model,
    Dictionary<SwitchingBus, List<PointModel>> logicalPoints,
    Dictionary<(int Chassis, int Number), Dictionary<SwitchingBusNew, VshModuleAssignment>> groups,
    Dictionary<string, string> legacy, VshCommandModel vsh)
  {
    var result = new Dictionary<SwitchingBus, List<PointModel>>();
    foreach (var (bus, points) in logicalPoints)
    {
      foreach (var point in points)
      {
        string address = point.ToString();
        if (!groups.TryGetValue((point.DeviceNumber, point.ModuleNumber), out var group) ||
            !TryPair(bus, out var pair) || !group.TryGetValue(pair, out var target))
        {
          AddPointError(model, point, $"Шина {bus} недоступна в группе ВШ для точки {point.Mnemonic} (РМ: {address}).");
          continue;
        }

        if (vsh.ModuleIssues.Any(issue => issue.Module == target) ||
            point.PointNumber <= 0 || point.PointNumber > target.PointCount)
        {
          AddPointError(model, point, $"Точка {point.Mnemonic} (РМ: {address}) недоступна на шине {bus}: " +
            $"модуль {target.Chassis}.{target.Number}, точка {point.PointNumber}, доступно точек {target.PointCount}.");
          continue;
        }

        if (!result.TryGetValue(bus, out var list))
          result[bus] = list = [];
        list.Add(new PointModel
        {
          Mnemonic = point.Mnemonic,
          DeviceNumber = target.Chassis,
          ModuleNumber = target.Number,
          PointNumber = point.PointNumber,
          PointType = point.PointType,
          RmAddress = address,
          LegacyRmAddress = legacy.GetValueOrDefault(address),
        });
      }
    }
    // Некорректная команда не должна содержать частичный план коммутации.
    return model.Errors.Count == 0 ? result : [];
  }

  /// <summary>Обозначение отдельной шины переводится в номер назначенной пары.</summary>
  private static bool TryPair(SwitchingBus bus, out SwitchingBusNew pair)
  {
    foreach (var candidate in Enum.GetValues<SwitchingBusNew>())
    {
      if (BusConverter.TrySplitAbBus(candidate, out var a, out var b) && (bus == a || bus == b))
      {
        pair = candidate;
        return true;
      }
    }
    pair = default;
    return false;
  }

  /// <summary>Проверяет явно указанные шины СК; сброс без списка сохраняет прежнее поведение.</summary>
  private static void ValidateResetBuses(CkCommandModel model, VshCommandModel vsh)
  {
    foreach (var bus in model.BusList.Distinct())
    {
      if (!TryPair(bus, out var pair) || !vsh.ModuleAssignments.Any(m => m.Pair == pair))
        model.Errors.Add(GeneralErrors.BusPointConfiguration(
          $"Шина {bus} недоступна в структуре ВШ.", bus.ToString(), model.StartLineNumber,
          $"{model.CommandNumber} {model.Mnemonic}"));
    }
  }

  /// <summary>Проверяет наличие пары ВИ в активном плане ВШ для шасси источника.</summary>
  private static void ValidateSupplyBuses(ViCommandModel model, VshCommandModel vsh)
  {
    if (model.Errors.Count > 0 || model.PositiveBus is not { } bus ||
        !TryPair(bus, out var pair) || model.PowerSupplyChassisNumber is not { } chassis)
      return;
    var stands = vsh.ChassisStands.TryGetValue(chassis, out var configuredStands)
      ? configuredStands : new HashSet<int> { chassis };
    if (!vsh.ModuleAssignments.Any(m => stands.Contains(m.Stand) && m.Pair == pair))
      model.Errors.Add(ViErrors.InvalidBus(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}",
        $"Пара шин A{(int)pair}/B{(int)pair} недоступна в активной структуре ВШ для шасси {chassis}.", model.BusPairSource));
  }

  /// <summary>Добавляет диагностику с логическим именем и контекстом машинного адреса.</summary>
  private static void AddPointError(BaseCommandModel model, PointModel point, string message) =>
    model.Errors.Add(GeneralErrors.BusPointConfiguration(message, point.Mnemonic,
      model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}"));
}
