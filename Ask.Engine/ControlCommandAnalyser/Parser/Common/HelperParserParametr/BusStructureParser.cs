using Ask.Core.Services.Errors.Translation;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr
{
  internal sealed record BusInventory(int[] Chassis, int[] Racks);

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
    public static VshCommandModel ParseVshCommand(string input, VshCommandModel model, BusInventory? inventory = null)
    {
      model.BusStructure = [];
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

      inventory ??= new(
        ChassisManagers.GetAllAsync().GetAwaiter().GetResult().Select(c => c.Number).ToArray(),
        Racks.GetAllAsync().GetAwaiter().GetResult().Select(r => r.Number).ToArray());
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

        if (!model.BusStructure.TryGetValue(type, out var stands))
          model.BusStructure[type] = stands = [];

        stands.Add(number);
      }
      return model;
    }
  }
}
