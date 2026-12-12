using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.ChassisManager;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Engine.ControlCommandAnalyser.Model;
using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr
{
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
    /// <returns>Обновлённая модель с заполненной структурой шин.</returns>
    /// <remarks>
    /// Поддерживает указание конкретного номера (например, 4Ш:2)
    /// или применение ко всем доступным стойкам/шасси.
    /// </remarks>
    public static VshCommandModel ParseVshCommand(string input, VshCommandModel model)
    {
      var regex = new Regex(
          @"(?<![\p{L}\d])(?<prefix>[2468К])Ш(?:\s*:\s*(?<value>\d+))?",
          RegexOptions.IgnoreCase
      );

      var matches = regex.Matches(input);
      var busDictionary = new Dictionary<BusStructureEnum.Type, List<int?>>();

      foreach (Match match in matches)
      {
        var prefix = match.Groups["prefix"].Value;

        int? value = match.Groups["value"].Success
            ? int.Parse(match.Groups["value"].Value)
            : null;
        var managerShassi = ChassisManagers.GetAllAsync().GetAwaiter().GetResult().FirstOrDefault();
        if (value == null)
        {
          if (managerShassi != null)
          {
            busDictionary = ManageBusStructure(model, prefix, managerShassi.Number, busDictionary);
          }
          var managerRack = Racks.GetAllAsync().GetAwaiter().GetResult();
          if (managerRack != null && managerRack.Count > 0)
          {
            foreach (var rack in managerRack)
            {
              busDictionary = ManageBusStructure(model, prefix, rack.Number, busDictionary);
            }
          }
          continue;
        }

        busDictionary = ManageBusStructure(model, prefix, value, busDictionary);
      }
      model.BusStructure = busDictionary;
      ParseBlockConnections(input, model);

      return model;
    }

    private static void ParseBlockConnections(string input, VshCommandModel model)
    {
      model.RackBlockConnections = new Dictionary<int, List<int>>();
      model.BlockConnectionSchemes = new List<List<int>>();

      int openingParenthesis = input.IndexOf('(');
      int closingParenthesis = input.LastIndexOf(')');
      if (openingParenthesis < 0 || closingParenthesis <= openingParenthesis)
      {
        return;
      }

      string connectionBody = input.Substring(
        openingParenthesis + 1,
        closingParenthesis - openingParenthesis - 1);

      int schemeStart = connectionBody.IndexOf('*');
      string rackConnections = schemeStart >= 0
        ? connectionBody[..schemeStart]
        : connectionBody;

      var rackRegex = new Regex(
        @"[АA]\s*(?<rack>\d+)\s*,\s*[ВB]\s*\k<rack>\s*:\s*(?<blocks>.*?)(?=(?:[АA]\s*\d+\s*,\s*[ВB]\s*\d+\s*:)|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);

      foreach (Match match in rackRegex.Matches(rackConnections))
      {
        int rackNumber = int.Parse(match.Groups["rack"].Value);
        List<int> blocks = ParseBlockNumbers(match.Groups["blocks"].Value);

        if (!model.RackBlockConnections.TryGetValue(rackNumber, out var rackBlocks))
        {
          rackBlocks = new List<int>();
          model.RackBlockConnections[rackNumber] = rackBlocks;
        }

        foreach (int block in blocks)
        {
          if (!rackBlocks.Contains(block))
          {
            rackBlocks.Add(block);
          }
        }
      }

      if (schemeStart < 0)
      {
        return;
      }

      string schemeText = connectionBody[schemeStart..];
      foreach (string schemePart in schemeText.Split('*', StringSplitOptions.RemoveEmptyEntries))
      {
        List<int> blocks = ParseBlockNumbers(schemePart);
        if (blocks.Count == 0)
        {
          continue;
        }

        model.BlockConnectionSchemes.Add(blocks);
        ValidateSchemeRacks(model, blocks, schemePart.Trim());
      }
    }

    private static List<int> ParseBlockNumbers(string source)
    {
      var blocks = new List<int>();
      foreach (Match match in Regex.Matches(source, @"(?<!\d)(?<start>\d+)(?:\s*-\s*(?<end>\d+))?(?!\d)"))
      {
        int start = int.Parse(match.Groups["start"].Value);
        int end = match.Groups["end"].Success
          ? int.Parse(match.Groups["end"].Value)
          : start;

        if (end < start)
        {
          continue;
        }

        for (int block = start; block <= end; block++)
        {
          if (!blocks.Contains(block))
          {
            blocks.Add(block);
          }
        }
      }

      return blocks;
    }

    private static void ValidateSchemeRacks(
      VshCommandModel model,
      IReadOnlyCollection<int> schemeBlocks,
      string sourceFragment)
    {
      foreach (var rack in model.RackBlockConnections)
      {
        List<int> blocksFromRack = schemeBlocks
          .Where(rack.Value.Contains)
          .Distinct()
          .ToList();

        if (blocksFromRack.Count < 2)
        {
          continue;
        }

        model.Errors.Add(VshErrors.BlocksFromSameRack(
          model.StartLineNumber,
          model.Mnemonic,
          rack.Key,
          blocksFromRack,
          sourceFragment));
      }
    }

    /// <summary>
    /// Обрабатывает найденный префикс шины и добавляет номер стойки
    /// в словарь структуры шин с учётом ограничений конфигурации.
    /// </summary>
    private static Dictionary<BusStructureEnum.Type, List<int?>> ManageBusStructure(
      VshCommandModel model,
      string prefix,
      int? standNumber,
      Dictionary<BusStructureEnum.Type, List<int?>> busDictionary)
    {
      if (string.IsNullOrWhiteSpace(prefix))
        return busDictionary;

      var prefixMap = new Dictionary<string, BusStructureEnum.Type>
      {
        ["2"] = BusStructureEnum.Type.Bus2,
        ["4"] = BusStructureEnum.Type.Bus4,
        ["6"] = BusStructureEnum.Type.Bus6,
        ["8"] = BusStructureEnum.Type.Bus8,
        ["К"] = BusStructureEnum.Type.BusCombined
      };

      if (!prefixMap.TryGetValue(prefix, out var busType))
      {
        model.Errors.Add(
            VshErrors.InvalidVshBusStructure(
              model.StartLineNumber, model.Mnemonic, "2Ш, 4Ш, 6Ш, 8Ш, КШ", $"{prefix}Ш"));
        return busDictionary;
      }

      if (!busDictionary.TryGetValue(busType, out var standList))
      {
        standList = [];
        busDictionary[busType] = standList;
      }

      if (standNumber.HasValue)
      {
        var chassisManager = ChassisManagers.GetAllAsync().GetAwaiter().GetResult();

        bool rackExists = chassisManager.Any(c => c.Number == standNumber.Value);

        if (!rackExists)
        {
          model.Errors.Add(
              VshErrors.InvalidRackNumber(
                  model.StartLineNumber,
                  model.Mnemonic,
                  standNumber.Value,
                  $"{prefix}Ш:{standNumber.Value}"));

          return busDictionary;
        }

        standList.Add(standNumber.Value);
      }

      return busDictionary;
    }
  }
}
