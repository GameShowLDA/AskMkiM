using Ask.Core.Services.Errors.Translation;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.DataBase.Provider.Context;
using Microsoft.EntityFrameworkCore;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.RmTranslation.Translation;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr
{
  /// <summary>
  /// Снимок конфигурации для трансляции, без создания runtime-устройств.
  /// </summary>
  internal sealed record BusInventory(int[] Chassis, int[] Racks, IReadOnlyList<RelaySwitchModuleDto>? Modules = null)
  {
    /// <summary>Считывает текущую конфигурацию из БД без изменения записей.</summary>
    internal static BusInventory ReadFromConfiguration()
    {
      using var context = new AppDbContext();
      return Read(context);
    }

    /// <summary>Формирует снимок из указанного контекста, в том числе из изолированной тестовой БД.</summary>
    internal static BusInventory Read(AppDbContext context) => new(
      context.ChassisManagers.AsNoTracking().Select(c => c.Number).ToArray(),
      context.Rack.AsNoTracking().Select(r => r.Number).ToArray(),
      context.RelaySwitchModules.AsNoTracking().ToArray());
  }

  /// <summary>
  /// Вспомогательный парсер структуры шин (Ш) для команды ВШ.
  /// Извлекает из строки указания шин и формирует структуру
  /// <see cref="VshCommandModel.BusStructure"/> с учётом конфигурации стойки и шасси.
  /// </summary>
  internal class BusStructureParser
  {
    /// <summary>
    /// Разбирает строку команды ВШ и заполняет структуру шин модели.
    /// </summary>
    /// <param name="input">Исходная строка команды.</param>
    /// <param name="model">Модель команды ВШ.</param>
    /// <param name="inventory">Фиксированный профиль теста или null для штатной конфигурации.</param>
    /// <returns>Обновлённая модель с заполненной структурой шин.</returns>
    /// <remarks>
    /// Поддерживает указание конкретного номера (например, 4Ш:2)
    /// или применение ко всем доступным стойкам/шасси.
    /// </remarks>
    /// <remarks>Без номера используются первое шасси и настроенные стойки.
    /// Явный номер допустим, если он есть среди шасси или стоек.</remarks>
    public static VshCommandModel ParseVshCommand(string input, VshCommandModel model, BusInventory? inventory = null,
      IReadOnlyList<string>? realAddresses = null)
    {
      model.BusStructure = [];
      model.ModuleAssignments.Clear();
      model.ModuleIssues.Clear();
      model.WorkplaceStarts = null;
      const string supported = "2Ш, 4Ш, 6Ш, 8Ш";
      VshCommandModel Invalid(string fragment, string? description = null)
      {
        var error = VshErrors.InvalidVshBusStructure(
          model.StartLineNumber, model.Mnemonic, supported, fragment);
        if (description != null)
          error.Description = description;

        model.Errors.Add(error);
        return model;
      }

      const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
      var combined = Regex.Match(input, @"\bКШ\b", options);
      if (combined.Success)
        return Invalid(combined.Value);

      var tokenRegex = new Regex(
        @"\G(?<bus>[2468])Ш(?:[ \t]*:[ \t]*(?<stand>[0-9]+))?(?=\z|[\s*,])", options);
      var separatorRegex = new Regex(@"\G[\s*,]+");
      var operands = new List<(BusStructureEnum.Type Type, int? Stand, string Text)>();
      // Исторический ключ Д принимается только перед операндами и не меняет модель.
      var legacyKey = Regex.Match(input, @"\A\s*Д(?=\z|[\s*])\s*", options);
      int offset = legacyKey.Success ? legacyKey.Length : input.Length - input.TrimStart().Length;
      bool hasOpeningSeparator = offset < input.Length && input[offset] == '*';
      if (hasOpeningSeparator)
        offset += separatorRegex.Match(input, offset).Length;

      while (offset < input.Length)
      {
        var token = tokenRegex.Match(input, offset);
        if (!token.Success)
          return Invalid(input[offset..].Trim());

        int? stand = null;
        var number = token.Groups["stand"];
        if (number.Success)
        {
          if (!int.TryParse(number.ValueSpan, System.Globalization.NumberStyles.None,
              System.Globalization.CultureInfo.InvariantCulture, out int parsed))
            return Invalid(token.Value);
          stand = parsed;
        }

        var type = token.Groups["bus"].ValueSpan[0] switch
        {
          '2' => BusStructureEnum.Type.Bus2,
          '4' => BusStructureEnum.Type.Bus4,
          '6' => BusStructureEnum.Type.Bus6,
          _ => BusStructureEnum.Type.Bus8,
        };
        operands.Add((type, stand, token.Value));
        offset += token.Length;
        var separator = separatorRegex.Match(input, offset);
        offset += separator.Length;
        if (offset == input.Length && separator.Value.Contains(','))
          return Invalid(",");
      }

      if (operands.Count == 0)
        return Invalid(input.Trim());

      if (hasOpeningSeparator && !input.TrimEnd().EndsWith('*'))
        return Invalid(operands[^1].Text, "В команде ВШ не хватает закрывающей звёздочки (*).");

      inventory ??= BusInventory.ReadFromConfiguration();
      model.HasModuleInventory = inventory.Modules is not null;
      model.ChassisStands = (inventory.Modules ?? []).GroupBy(m => m.NumberChassis)
        .ToDictionary(g => g.Key, g => g.Select(VshBusAssignment.Stand).ToHashSet());
      HashSet<(int Chassis, int Number)>? referencedModules = null;
      if (realAddresses is not null)
      {
        var points = PointModel.ConvertToPointModels(realAddresses.ToList());
        referencedModules = points.Select(p => (p.DeviceNumber, p.ModuleNumber)).ToHashSet();
        model.WorkplaceStarts = VshBusAssignment.WorkplaceStarts(inventory.Modules ?? [], referencedModules);
      }
      var legacyMapper = new RelaySwitchModuleLegacyAddressMapper((inventory.Modules ?? [])
        .Select(m => new LegacyRelaySwitchModuleInfo(m.Number, m.PointCount, m.NumberChassis)));
      // Формат без номера адресует основное шасси и настроенные стойки.
      var defaults = inventory.Chassis.Take(1).Concat(inventory.Racks).Distinct().ToArray();
      var explicitStands = inventory.Chassis.Concat(inventory.Racks).ToHashSet();
      var assignedStands = new HashSet<int>();
      foreach (var (type, stand, source) in operands)
      {
        if (stand is null)
        {
          foreach (int number in defaults)
            AssignStand(type, number, source);
        }
        else if (explicitStands.Contains(stand.Value))
        {
          AssignStand(type, stand.Value, source);
        }
        else
        {
          model.BusStructure.TryAdd(type, []);
          model.Errors.Add(VshErrors.InvalidRackNumber(model.StartLineNumber, model.Mnemonic, stand.Value, source));
        }
      }

      void AssignStand(BusStructureEnum.Type type, int number, string source)
      {
        if (!assignedStands.Add(number))
        {
          var error = VshErrors.DuplicateStand(model.StartLineNumber, model.Mnemonic, number);
          error.SourceFragment = source;
          model.Errors.Add(error);
          return;
        }

        ValidateModuleBusPairs(type, number, source);
        if (!model.BusStructure.TryGetValue(type, out var stands))
          model.BusStructure[type] = stands = [];

        stands.Add(number);
      }

      void ValidateModuleBusPairs(BusStructureEnum.Type type, int standNumber, string source)
      {
        var maximum = VshBusAssignment.MaximumPair(type);
        var assignments = VshBusAssignment.ForStand(inventory.Modules ?? [], standNumber, maximum, model.WorkplaceStarts);
        // Сначала сохраняем границы групп по полной конфигурации. Затем исключаем
        // группы без ссылок РМ: их наличие не влияет на результат и диагностику.
        if (referencedModules is not null)
          assignments = assignments.Chunk((int)maximum)
            .Where(group => group.Any(entry => referencedModules.Contains((entry.Module.NumberChassis, entry.Module.Number))))
            .SelectMany(group => group);

        foreach (var (module, pair) in assignments)
        {
          var assignment = new VshModuleAssignment(standNumber, module.NumberChassis, module.Number, pair,
            legacyMapper.DescribeLegacyModuleAddress(module.NumberChassis, module.Number), module.PointCount);
          model.ModuleAssignments.Add(assignment);
          if (SupportedBusPairsExtensions.ThroughBus(module.BusType).Supports(pair))
            continue;

          string address = $"{standNumber}.{module.Number}";
          var error = VshErrors.UnsupportedModuleBusPairs(model.StartLineNumber,
            model.Mnemonic, $"{(int)maximum * 2}Ш", address, $"А{(int)pair}/В{(int)pair}", source);
          model.Errors.Add(error);
          model.AddModuleIssue(assignment, error, $"Не поддерживает пару А{(int)pair}В{(int)pair}.");
        }
      }
      return model;
    }
  }
}
