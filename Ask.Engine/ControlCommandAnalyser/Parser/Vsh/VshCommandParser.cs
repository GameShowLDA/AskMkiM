using System.Text.RegularExpressions;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Services.Translator;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using static Ask.LogLib.LoggerUtility;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Vsh
{
  /// <summary>
  /// Парсер команды ВШ (описание структуры шин).
  /// <para>
  /// Выполняет:
  /// <list type="bullet">
  /// <item><description>удаление комментариев из исходных строк;</description></item>
  /// <item><description>проверку на пустое тело команды;</description></item>
  /// <item><description>разбор структуры шин через <c>BusStructureParser</c>;</description></item>
  /// <item><description>нормализацию списка исходных строк модели.</description></item>
  /// </list>
  /// </para>
  /// </summary>
  public class VshCommandParser : ICommandParser
  {
    internal BusInventory? Inventory { get; init; }

    /// <summary>
    /// Проверяет, может ли парсер обработать команду
    /// с указанной мнемоникой.
    /// </summary>
    /// <param name="mnemonic">Идентификатор мнемоники команды.</param>
    /// <returns>
    /// true — если мнемоника соответствует команде ВШ;  
    /// false — если команда не поддерживается данным парсером.
    /// </returns>
    public bool CanParse(MnemonicIdentifier mnemonic)
    => mnemonic.Mnemonic.MatchesEnum(OrganizationalComands.VSH);

    /// <summary>
    /// Выполняет разбор команды ВШ и формирует модель.
    /// <para>
    /// Алгоритм:
    /// <list type="number">
    /// <item><description>Создаёт модель команды.</description></item>
    /// <item><description>Удаляет комментарии из строк.</description></item>
    /// <item><description>Проверяет наличие тела команды.</description></item>
    /// <item><description>Парсит структуру шин.</description></item>
    /// <item><description>Удаляет пустые строки из SourceLines.</description></item>
    /// </list>
    /// </para>
    /// </summary>
    /// <param name="commandNumber">Номер команды.</param>
    /// <param name="mnemonic">Мнемоника команды.</param>
    /// <param name="numberLine">Номер строки начала команды.</param>
    /// <param name="lines">Исходные строки команды.</param>
    /// <returns>
    /// Заполненная модель <see cref="VshCommandModel"/> с результатами разбора и возможными ошибками.
    /// </returns>
    public BaseCommandModel Parse(string commandNumber, string mnemonic, int numberLine, List<string> lines) =>
      Parse(commandNumber, mnemonic, numberLine, lines, null);

    internal BaseCommandModel Parse(string commandNumber, string mnemonic, int numberLine, List<string> lines,
      IReadOnlyList<string>? realAddresses)
    {
      var model = new VshCommandModel
      {
        CommandNumber = commandNumber,
        SourceLines = lines == null
                            ? new List<string>()
                            : new List<string>(lines),
        StartLineNumber = numberLine,
        BusStructure = [],
      };

      List<string> processedLines = CommentsParser.ParseComments(lines, model);

      var body = string.Join(Environment.NewLine, processedLines);
      body = Regex.Replace(body, @"\A\s*" + Regex.Escape(commandNumber) + @"\s+" +
        Regex.Escape(mnemonic) + @"(?=\z|[\s*])", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

      if (string.IsNullOrWhiteSpace(body))
      {
        LogWarning($"Пустое тело команды: {commandNumber} {mnemonic} (строка {numberLine})");
        model.Errors.Add(VshErrors.NoneVshBusStructure(numberLine, $"{commandNumber} {mnemonic}"));
      }
      else
      {
        BusStructureParser.ParseVshCommand(body, model, Inventory, realAddresses);
      }

      model.SourceLines = model.SourceLines
        .Where(l => !string.IsNullOrWhiteSpace(l))
        .ToList();

      return model;
    }
  }
}
