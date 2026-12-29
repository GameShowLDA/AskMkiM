using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Core.Shared.ParserContext;
using Ask.Core.Services.Errors.Translation;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Processors
{
  /// <summary>
  /// Процессор параметра времени.
  /// Извлекает значение времени из строки и записывает его в модель команды.
  /// </summary>
  /// <typeparam name="TModel">Тип модели команды с поддержкой времени.</typeparam>
  internal class TimeProcessor<TModel> : IParameterProcessor<TModel>
      where TModel : BaseCommandModel, IHasTime
  {
    /// <summary>
    /// Выполняет разбор параметра времени и обновляет модель команды.
    /// </summary>
    /// <param name="model">Модель команды.</param>
    /// <param name="remainder">Оставшаяся часть строки команды.</param>
    /// <param name="ctx">Контекст парсинга параметров.</param>
    /// <returns>Строка без обработанного параметра времени.</returns>
    public string Process(TModel model, string remainder, ParameterContext ctx)
    {
      int starIndex = remainder.IndexOf('*');

      string header = starIndex >= 0 ? remainder.Substring(0, starIndex) : remainder;
      string tail = starIndex >= 0 ? remainder.Substring(starIndex) : "";

      var (timeRaw, unitRaw, rest) =
          CommonParameterParser.TimeParser.ParseTime(header, out var source);

      double? timeValue = TimeManager.GetTime(model, timeRaw, unitRaw);

      model.TimeSource = source;
      if (timeValue.HasValue && timeValue >= 0)
      {
        model.Time = timeValue.Value;
        int? upperLimit = model is SiCommandModel ? 100 : model is PiCommandModel ? 600 : null;
        if (upperLimit is int max && !(timeValue.Value >= 1 && timeValue.Value <= max))
        {
          var error = GeneralErrors.UnrecognizedParameters(source!, ctx.LineNumber, $"{ctx.CommandNumber} {ctx.Mnemonic}");
          error.Description = $"Время {source} для {model.Mnemonic} вне допустимого диапазона 1–{max} с.";
          model.Errors.Add(error);
        }
      }
      else if (model is PiCommandModel or SiCommandModel)
      {
        model.Time = model is SiCommandModel ? 5 : 1;
        model.TimeSource = TimeManager.DisplayTime(model);
      }

      return rest.Length > 0 && tail.Length > 0 ? $"{rest} {tail}" : $"{rest}{tail}";
    }
  }
}
