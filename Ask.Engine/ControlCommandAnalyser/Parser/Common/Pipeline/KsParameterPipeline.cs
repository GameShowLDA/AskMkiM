using Ask.Core.Shared.Interfaces.DeviceInterfaces.Multimeter;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Core.Shared.ParserContext;
using Ask.Engine.ControlCommandAnalyser.Model.Ie;
using Ask.Engine.ControlCommandAnalyser.Model.Ks;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Processors.Ks;
using static Ask.Engine.ControlCommandAnalyser.Parser.Common.Processors.ProcessorFactory;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.Pipeline
{
  /// <summary>
  /// Конвейер обработки параметров для команды КС.
  /// Определяет последовательность процессоров параметров и учитывает быстрый измеритель.
  /// </summary>
  internal class KsParameterPipeline
  {
    /// <summary>
    /// Внутренний конвейер процессоров параметров.
    /// </summary>
    private static readonly ParameterPipeline<KsCommandModel> _pipeline = Create(false);
    private static readonly ParameterPipeline<KsCommandModel> ReferencePipeline = Create(true);

    private static ParameterPipeline<KsCommandModel> Create(bool referenceMeter) =>
        new(new IParameterProcessor<KsCommandModel>[]
        {
            Keys<KsCommandModel>(),
            new KsResistanceProcessor(referenceMeter),
        });

    /// <summary>
    /// Выполняет обработку параметров команды КС.
    /// </summary>
    /// <param name="model">Модель команды.</param>
    /// <param name="remainder">Оставшаяся часть строки команды.</param>
    /// <param name="ctx">Контекст парсинга параметров.</param>
    /// <param name="meter">Экземпляр быстрого измерителя.</param>
    /// <param name="referenceMeter">Профиль проверки без обращения к измерителю.</param>
    /// <returns>Остаток строки после выполнения конвейера.</returns>
    public static string Execute(
        KsCommandModel model,
        string remainder,
        ParameterContext ctx,
        IMultimeter? meter, bool referenceMeter = false)
        => (referenceMeter ? ReferencePipeline : _pipeline).Execute(model, remainder, ctx with { Fastmeter = meter });
  }
}
