using Ask.Core.Services.Errors.Translation;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers
{
  /// <summary>
  /// Менеджер обработки параметра времени.
  /// Выполняет разбор значения времени и при необходимости
  /// подставляет значение по умолчанию.
  /// </summary>
  public static class TimeManager
  {
    /// <summary>Проверяет, задано ли время в миллисекундах.</summary>
    internal static bool IsMilliseconds(string? source) =>
      source?.EndsWith("мс", StringComparison.OrdinalIgnoreCase) == true ||
      source?.EndsWith("мc", StringComparison.OrdinalIgnoreCase) == true ||
      source?.EndsWith("ms", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Проверяет допустимый диапазон выдержки ПТ/ОТ в секундах.</summary>
    internal static bool IsValidPointCommandTime(double seconds) => seconds is >= 0.005 and <= 99.99;

    /// <summary>Возвращает секунды для измерительных команд, исходную запись для остальных.</summary>
    internal static string? DisplayTime(IHasTime model) => (model is SiCommandModel or PiCommandModel) && model.Time is double seconds
      ? MeasurementSourceValueFormatter.FormatCompact(seconds, "с")
      : model.TimeSource;

    /// <summary>
    /// Возвращает числовое значение времени в секундах для команды.
    /// </summary>
    /// <param name="model">Модель команды.</param>
    /// <param name="time">Строковое значение времени.</param>
    /// <param name="unitTime">Единица измерения времени.</param>
    /// <returns>
    /// Значение времени, либо значение по умолчанию,
    /// если указана только единица измерения.
    /// </returns>
    public static double? GetTime(BaseCommandModel model, string? time, string? unitTime)
    {
      double? timeValue = -1;
      if (!string.IsNullOrEmpty(time))
      {
        timeValue = CommonParameterParser.ParseToDouble(time);
      }
      else if (!string.IsNullOrEmpty(unitTime))
      {
        timeValue = 1;
        model.Warnings.Add(GeneralWarnings.DefaultTime(model.StartLineNumber, $"{model.CommandNumber} {model.Mnemonic}", $"{timeValue}{unitTime}"));
      }
      return timeValue >= 0 && IsMilliseconds(unitTime) ? timeValue / 1000 : timeValue;
    }
  }
}
