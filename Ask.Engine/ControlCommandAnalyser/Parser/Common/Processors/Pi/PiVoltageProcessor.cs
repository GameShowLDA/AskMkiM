using Ask.Core.Shared.DTO.Devices.Breakdown;
using Ask.Core.Services.Errors.Translation;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.ParserContext;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using System.Globalization;
using System.Text.RegularExpressions;
using static Ask.LogLib.LoggerUtility;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Processors.Pi
{
  /// <summary>
  /// Процессор параметра напряжения для команды ПИ.
  /// Извлекает значение напряжения, определяет тип (ACW/DCW)
  /// и выполняет проверку диапазона относительно установки пробоя.
  /// </summary>
  internal class PiVoltageProcessor(VoltageRange? acw = null, VoltageRange? dcw = null) : IParameterProcessor<PiCommandModel>
  {
    /// <summary>
    /// Выполняет разбор напряжения и обновляет модель команды.
    /// </summary>
    /// <param name="model">Модель команды.</param>
    /// <param name="remainder">Оставшаяся часть строки команды.</param>
    /// <param name="ctx">Контекст парсинга параметров.</param>
    /// <returns>Строка без обработанного параметра напряжения.</returns>
    public string Process(PiCommandModel model, string remainder, ParameterContext ctx)
    {
      int pointsStart = remainder.IndexOf('*');
      string parameters = pointsStart < 0 ? remainder : remainder[..pointsStart];
      if (parameters.Contains('(') || parameters.Contains(')'))
        return ProcessVoltageOptions(model, parameters, pointsStart < 0 ? string.Empty : remainder[pointsStart..], ctx);

      var (voltage, unit, rest) =
          CommonParameterParser.VoltageParser.ParseVoltage(remainder);

      if (string.IsNullOrWhiteSpace(voltage))
      {
        model.Errors.Add(SiErrors.EmptyVoltage(ctx.LineNumber, $"{ctx.CommandNumber} {ctx.Mnemonic}"));
        return rest;
      }

      var value = CommonParameterParser.ParseToDouble(voltage);
      model.Voltage = value;

      bool isDcw = rest.Contains('+');
      if (isDcw)
      {
        model.VoltageType = VoltageEnum.Type.DCW;
        rest = rest.Replace("+", string.Empty);
      }
      else
      {
        model.VoltageType = VoltageEnum.Type.ACW;
      }

      model.VoltageSource = voltage;

      if (model.VoltageSource != null)
      {
        model.Voltage = CommonParameterParser.ParseToDouble(model.VoltageSource);
        model.VoltageSource = MeasurementSourceValueFormatter.FormatCompact(model.Voltage.Value, unit);
        var range = SelectRange(model.VoltageType == VoltageEnum.Type.DCW, ctx);
        var maxVoltage = range.MaxVoltage;
        var minVoltage = range.MinVoltage;
        var voltageType = string.Empty;

        voltageType = model.VoltageType == VoltageEnum.Type.DCW ? "постоянного" : "переменного";
        var voltageValue = UnitsConvertor.TryConvertBack(model.Voltage.Value, unit);

        if (value > maxVoltage)
        {
          var maxValue = UnitsConvertor.TryConvertBack(maxVoltage, "В");
          LogError($"В команде ПИ указано напряжение, превышающее максимально допустимое напряжение пробойной установки.");
          var description = $"В команде {model.CommandNumber} {model.Mnemonic} указано напряжение ({voltageValue.Item1} {voltageValue.Item2}), " +
            $"превышающий максимально допустимое напряжение пробойной установки ({maxValue.Item1} {maxValue.Item2}  " +
            $"для {voltageType} тока).";
          model.Errors.Add(GeneralErrors.VoltageConflict(ctx.LineNumber, $"{model.CommandNumber} {model.Mnemonic}", description));
        }
        else if (value < minVoltage)
        {
          var minValue = UnitsConvertor.TryConvertBack(minVoltage, "В");
          LogError($"В команде ПИ указано напряжение, меньше минимально допустимого напряжения пробойной установки.");
          var description = $"В команде {model.CommandNumber} {model.Mnemonic} указано напряжение ({voltageValue.Item1} {voltageValue.Item2}), " +
            $" меньше минимально допустимого напряжения пробойной установки ({minValue.Item1} {minValue.Item2}" +
            $" для {voltageType} тока).";
          model.Errors.Add(GeneralErrors.VoltageConflict(ctx.LineNumber, $"{model.CommandNumber} {model.Mnemonic}", description));
        }
        else if (!range.IsAllowed(value))
        {
          model.Errors.Add(GeneralErrors.VoltageConflict(ctx.LineNumber, $"{model.CommandNumber} {model.Mnemonic}",
            $"Напряжение {value} В не соответствует шагу {range.Step} В и отсутствует в списке исключений."));
        }
      }
      else
      {
        model.Voltage = model.Voltage.Value;
        model.VoltageSource = MeasurementSourceValueFormatter.FormatCompact(model.Voltage.Value, unit);
      }
      return rest;
    }

    private const string OptionVoltage = @"\d+(?:[.,]\d+)?\s*[мк]?В";
    private static readonly Regex OptionsPattern = new(
      $@"(?<![^\s,])(?<dc>\+)?(?<primary>{OptionVoltage})\s*\(\s*(?<alternate>{OptionVoltage})(?:\s*,\s*(?<alternate>{OptionVoltage}))*\s*\)(?=$|[\s,])",
      RegexOptions.IgnoreCase);

    private string ProcessVoltageOptions(PiCommandModel model, string parameters, string points, ParameterContext ctx)
    {
      string command = $"{ctx.CommandNumber} {ctx.Mnemonic}";
      var match = OptionsPattern.Match(parameters);
      if (!match.Success)
      {
        model.Errors.Add(GeneralErrors.VoltageConflict(ctx.LineNumber, command,
          "Неверная запись вариантов напряжения ПИ. Укажите альтернативные напряжения в скобках через запятую."));
        return parameters + points;
      }

      if (!TryReadVoltage(match.Groups["primary"].Value, out double primaryVoltage))
        return InvalidVoltage(match.Groups["primary"].Value);

      var alternatives = new List<(double Voltage, string Source)>();
      foreach (Capture alternative in match.Groups["alternate"].Captures)
      {
        if (!TryReadVoltage(alternative.Value, out double voltage))
          return InvalidVoltage(alternative.Value);
        alternatives.Add((voltage, alternative.Value));
      }

      bool dc = match.Groups["dc"].Success;
      model.VoltageType = dc ? VoltageEnum.Type.DCW : VoltageEnum.Type.ACW;
      var range = SelectRange(dc, ctx);

      Validate(primaryVoltage, match.Groups["primary"].Value);
      foreach (var alternative in alternatives)
        Validate(alternative.Voltage, alternative.Source);

      model.VoltageOptions = new PiVoltageOptions(primaryVoltage,
        alternatives.Select(option => option.Voltage).ToList().AsReadOnly());
      // Until an operator chooses a value, the existing execution precheck must reject this command.
      model.Voltage = null;
      var main = MeasurementSourceValueFormatter.FormatCompact(primaryVoltage, "В");
      var list = string.Join(", ", alternatives.Select(option =>
        MeasurementSourceValueFormatter.FormatCompact(option.Voltage, "В")));
      model.VoltageSource = $"{main}({list})";

      var rest = parameters[(match.Index + match.Length)..].TrimStart();
      if (rest.StartsWith(','))
        rest = rest[1..];
      return (parameters[..match.Index] + rest + points).Trim();

      string InvalidVoltage(string source)
      {
        var error = GeneralErrors.VoltageConflict(ctx.LineNumber, command, $"Некорректное напряжение ПИ: {source}.");
        error.SourceFragment = source;
        model.Errors.Add(error);
        return parameters + points;
      }

      void Validate(double voltage, string source)
      {
        if (range.IsAllowed(voltage))
          return;

        var error = GeneralErrors.VoltageConflict(ctx.LineNumber, command,
          $"Вариант напряжения ПИ {source} недоступен для установки: диапазон {range.MinVoltage}–{range.MaxVoltage} В, шаг {range.Step} В.");
        error.SourceFragment = source;
        model.Errors.Add(error);
      }
    }

    private VoltageRange SelectRange(bool directCurrent, ParameterContext ctx) => directCurrent
      ? dcw ?? ctx.Breakdown!.DcwManger.VoltageRange
      : acw ?? ctx.Breakdown!.AcwManger.VoltageRange;

    private static bool TryReadVoltage(string source, out double voltage)
    {
      var value = CommonParameterParser.VoltageParser.ParseVoltage(source).Value;
      return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out voltage)
        && double.IsFinite(voltage);
    }
  }
}
