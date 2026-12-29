using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.Interfaces.ParserInterfaces;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

/// <summary>Контракт единиц времени в полном трансляторе ПК (#1255).</summary>
public sealed class CommandTimeUnitsTests
{
  private static string Program(string command) =>
    $"10 ОК TEST\n30 РМ Х1/1-2=1.1.1-2\n50 {command} *Х1/1,Х1/2*\n90 КЦ";

  [Theory]
  [InlineData("1000мс", 1d)]
  [InlineData("1001мс", 1.001d)]
  [InlineData("1500ms", 1.5d)]
  [InlineData("1500мc", 1.5d)]
  [InlineData("1,5с", 1.5d)]
  [InlineData("1.5 С", 1.5d)]
  [InlineData("100000мс", 100d)]
  [InlineData("100с", 100d)]
  public void SiNormalizesSecondsAndKeepsSource(string time, double seconds)
  {
    var analyzer = CommandTranslationManager.CreateSiRegressionAnalyzer();
    var result = analyzer.BuildTranslation(Program($"СИ R>20МОм, 100В, {time}"));
    var model = Assert.Single(result.Models.OfType<SiCommandModel>());
    Assert.Empty(model.Errors);
    Assert.Equal(seconds, model.Time);
    Assert.Equal(time, model.TimeSource);
    Assert.Contains($"Время ожидания НОРМЫ: {seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}с", result.FormattedText);
  }

  [Theory]
  [InlineData("999мс")]
  [InlineData("500мс")]
  [InlineData("0,5с")]
  [InlineData("100001мс")]
  [InlineData("101с")]
  public void SiRejectsInvalidRange(string time)
  {
    var result = CommandTranslationManager.CreateSiRegressionAnalyzer().BuildTranslation(Program($"СИ R>20МОм, 100В, {time}"));
    var model = Assert.Single(result.Models.OfType<SiCommandModel>());
    Assert.Contains(model.Errors, e => e.SourceFragment == time && e.Description.Contains("1") && e.Description.Contains("100"));
  }

  [Theory]
  [InlineData("1000мс", "1500ms", 1d, 1.5d)]
  [InlineData("1001мс", "1,001с", 1.001d, 1.001d)]
  [InlineData("1,5с", "600000мс", 1.5d, 600d)]
  [InlineData("100000мс", "1с", 100d, 1d)]
  public void PiBothStagesHaveIndependentSecondsAndRoundTrip(string siTime, string piTime, double siSeconds, double piSeconds)
  {
    var analyzer = CommandTranslationManager.CreatePiRegressionAnalyzer();
    string source = Program($"ПИ R>20МОм, 100В, {siTime}, С 438В(372В), {piTime}, Г");
    var result = analyzer.BuildTranslation(source);
    var model = Assert.Single(result.Models.OfType<PiCommandModel>());
    Assert.Empty(model.Errors);
    Assert.Equal(siSeconds, model.SiCommand.Time); Assert.Equal(piSeconds, model.Time);
    Assert.Equal(siTime, model.SiCommand.TimeSource); Assert.Equal(piTime, model.TimeSource);
    Assert.Contains("С", model.SiCommand.AlgorithmKey); Assert.Contains("Г", model.AlgorithmKey);
    Assert.NotNull(model.VoltageOptions);
    Assert.Contains($"Время выполнения: {siSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}с", result.FormattedText);
    Assert.Contains($"Время выполнения: {piSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}с", result.FormattedText);
    var formatted = analyzer.BuildFormattedSourceText(source);
    var roundtrip = Assert.Single(analyzer.BuildTranslation(formatted).Models.OfType<PiCommandModel>());
    Assert.Empty(roundtrip.Errors);
    Assert.Equal(siSeconds, roundtrip.SiCommand.Time); Assert.Equal(piSeconds, roundtrip.Time);
    Assert.Equal(siTime, roundtrip.SiCommand.TimeSource); Assert.Equal(piTime, roundtrip.TimeSource);
    Assert.Equal(model.SiCommand.Voltage, roundtrip.SiCommand.Voltage);
    Assert.Equal(model.SiCommand.Resistance, roundtrip.SiCommand.Resistance);
    Assert.Equal(model.SiCommand.AlgorithmKey, roundtrip.SiCommand.AlgorithmKey);
    Assert.Equal(model.AlgorithmKey, roundtrip.AlgorithmKey);
    Assert.Equal(model.VoltageSource, roundtrip.VoltageSource);
  }

  [Theory]
  [InlineData("999мс", "1с", true)]
  [InlineData("100001мс", "1с", true)]
  [InlineData("1с", "999мс", false)]
  [InlineData("1с", "600001мс", false)]
  public void PiRejectsInvalidRangeOnEachStage(string siTime, string piTime, bool inner)
  {
    var result = CommandTranslationManager.CreatePiRegressionAnalyzer().BuildTranslation(
      Program($"ПИ R>20МОм, 100В, {siTime} 438В, {piTime}"));
    var model = Assert.Single(result.Models.OfType<PiCommandModel>());
    Assert.Contains(model.Errors, e => e.SourceFragment == (inner ? siTime : piTime)
      && e.Description.Contains(inner ? "100" : "600"));
  }

  [Fact]
  public void DefaultsSurvivePiSourceRoundTrip()
  {
    var analyzer = CommandTranslationManager.CreatePiRegressionAnalyzer();
    string source = Program("ПИ R>20МОм, 100В 438В");
    var model = Assert.Single(analyzer.BuildTranslation(source).Models.OfType<PiCommandModel>());
    Assert.Empty(model.Errors);
    Assert.Equal(5d, model.SiCommand.Time); Assert.Equal(1d, model.Time);
    string formatted = analyzer.BuildFormattedSourceText(source);
    var roundtrip = Assert.Single(analyzer.BuildTranslation(formatted).Models.OfType<PiCommandModel>());
    Assert.Empty(roundtrip.Errors);
    Assert.Equal(5d, roundtrip.SiCommand.Time); Assert.Equal(1d, roundtrip.Time);
  }

  [Theory]
  [InlineData("СИ R>20МОм, 100В, 1с, 2с")]
  [InlineData("СИ R>20МОм, 100В, 5с, 200мс")]
  [InlineData("ПИ R>20МОм, 100В, 1с, 2с 438В, 1с")]
  [InlineData("ПИ R>20МОм, 100В, 1с 438В, 1с, 2с")]
  [InlineData("ПИ R>20МОм, 100В, 1с 438В(372В 1с)")]
  public void RepeatedOrMisplacedTimeIsNotSilentlyRemoved(string command)
  {
    var result = CommandTranslationManager.CreatePiRegressionAnalyzer().BuildTranslation(Program(command));
    Assert.NotEmpty(Assert.Single(result.Models, m => m is SiCommandModel or PiCommandModel).Errors);
  }

  [Theory]
  [InlineData("СИ R>20МОм, 100В, 1с, 2с", "2с", false)]
  [InlineData("ПИ R>20МОм, 100В, 1с, 2с 438В, 1с", "2с", false)]
  [InlineData("ПР Ом<20, 100мс", "100мс", true)]
  [InlineData("КС Ом<20, 5 С", "5 С", true)]
  [InlineData("ЭТ 0.15Ом, 1<Ом<2, 50мА, 100мс", "100мс", true)]
  [InlineData("ПЭ 100мс", "100мс", true)]
  public void SourceFormattingMustNotRemoveAnInvalidTime(string command, string time, bool resistance)
  {
    var analyzer = resistance ? CommandTranslationManager.CreateResistanceRegressionAnalyzer()
      : CommandTranslationManager.CreatePiRegressionAnalyzer();
    string source = Program(command);
    var model = Assert.Single(analyzer.BuildTranslation(source).Models, m => m.CommandNumber == "50");
    Assert.Contains(model.Errors, e => e.Code == ErrorCode.Gen_UnrecognizedParameters && e.SourceFragment?.Contains(time) == true);
    string formatted = analyzer.BuildFormattedSourceText(source);
    Assert.Contains(time, formatted);
    var reparsed = Assert.Single(analyzer.BuildTranslation(formatted).Models, m => m.CommandNumber == "50");
    Assert.Contains(reparsed.Errors, e => e.Code == ErrorCode.Gen_UnrecognizedParameters && e.SourceFragment?.Contains(time) == true);
  }

  public static IEnumerable<object[]> MalformedDurations()
  {
    foreach (string command in new[] { "ПТ", "ОТ", "СИ", "ПИ-СИ", "ПИ", "ПР", "КС", "ЭТ", "ПЭ" })
      foreach (string time in new[] { "-5с", "1..5с", "+5с", "1,,5с", "1000ч", "1", "мс", "с" })
        yield return new object[] { command, time };
  }

  [Theory]
  [MemberData(nameof(MalformedDurations))]
  public void MalformedTimeCannotBecomeValidByFormatting(string command, string time)
  {
    var analyzer = command switch
    {
      "ПТ" or "ОТ" => CommandTranslationManager.CreateBusPointsRegressionAnalyzer(),
      "СИ" or "ПИ-СИ" or "ПИ" => CommandTranslationManager.CreatePiRegressionAnalyzer(),
      _ => CommandTranslationManager.CreateResistanceRegressionAnalyzer()
    };
    string source = command switch
    {
      "ПТ" or "ОТ" => $"10 ОК TEST\n30 РМ 1-2=1.1.1-2\n50 {command} {time}\n90 КЦ",
      "СИ" => Program($"СИ R>20МОм,100В,{time}"),
      "ПИ-СИ" => Program($"ПИ R>20МОм,100В,{time} 438В,1с"),
      "ПИ" => Program($"ПИ R>20МОм,100В,5с 438В,{time}"),
      "ПР" => Program($"ПР Ом<20, {time}"),
      "КС" => Program($"КС Ом<20, {time}"),
      "ЭТ" => Program($"ЭТ 0.15Ом,1<Ом<2,50мА,{time}"),
      _ => Program($"ПЭ {time}")
    };
    var first = Assert.Single(analyzer.BuildTranslation(source).Models, model => model.CommandNumber == "50");
    Assert.NotEmpty(first.Errors);
    var originalLine = source.Split('\n').Single(line => line.StartsWith("50 "));
    string formatted = analyzer.BuildFormattedSourceText(source);
    Assert.Contains(originalLine, formatted);
    Assert.NotEmpty(Assert.Single(analyzer.BuildTranslation(formatted).Models, model => model.CommandNumber == "50").Errors);
  }

  [Theory]
  [InlineData("ПТ", "-5с")]
  [InlineData("ОТ", "1..5с")]
  [InlineData("ПТ", "+5с")]
  [InlineData("ОТ", "1,,5с")]
  public void MalformedTimeWithValidPointBlockCannotBecomeUntimedOperation(string command, string time)
  {
    var analyzer = CommandTranslationManager.CreateBusPointsRegressionAnalyzer();
    string line = $"50 {command} {time} *A1:1*";
    string source = $"10 ОК TEST\n30 РМ 1-2=1.1.1-2\n{line}\n90 КЦ";
    var first = Assert.Single(analyzer.BuildTranslation(source).Models, model => model.CommandNumber == "50");
    Assert.NotEmpty(first.Errors);
    string formatted = analyzer.BuildFormattedSourceText(source);
    Assert.Contains(line, formatted);
    Assert.NotEmpty(Assert.Single(analyzer.BuildTranslation(formatted).Models, model => model.CommandNumber == "50").Errors);
  }

  [Theory]
  [InlineData("Ом<20", ErrorCode.Gen_UnrecognizedParameters, null)]
  [InlineData("10<Ом<20", ErrorCode.Gen_UnrecognizedParameters, null)]
  [InlineData("40мА", null, WarningCode.Gen_IgnoreAmperage)]
  [InlineData("5В", null, WarningCode.Gen_IgnoreVoltage)]
  [InlineData("Т", null, null)]
  public void PeRetainsExistingNonTimeConversionDiagnostics(string parameters, ErrorCode? error, WarningCode? warning)
  {
    var source = $"10 ОК TEST\n30 РМ Х1/1-4=1.1.1-4\n210 ПЭ {parameters} *Х1/1,Х1/2*Х1/3,Х1/4*\n900 КЦ";
    var model = Assert.Single(CommandTranslationManager.CreateResistanceRegressionAnalyzer().BuildTranslation(source).Models, m => m.CommandNumber == "210");
    if (error.HasValue)
    {
      Assert.Equal(error.Value, Assert.Single(model.Errors).Code);
      Assert.Equal("Ом<80", Assert.Single(model.Errors).SourceFragment);
    }
    else Assert.Empty(model.Errors);
    Assert.Contains(model.Warnings, w => w.Code == WarningCode.Gen_PeToPrCommandAddedAutomatically);
    if (warning.HasValue) Assert.Contains(model.Warnings, w => w.Code == warning);
    Assert.Equal(warning.HasValue ? 2 : 1, model.Warnings.Count);
  }

  [Theory]
  [InlineData("ИЕ 18<мкФ<22,1с", "1с", true)]
  [InlineData("НЭ 0.5<В<0.7,1000мс", "1000мс", false)]
  public void UnrelatedCommandsKeepPreexistingFormatting(string command, string time, bool capacity)
  {
    var analyzer = capacity ? CommandTranslationManager.CreateIeRegressionAnalyzer()
      : CommandTranslationManager.CreateVshRegressionAnalyzer();
    var source = $"10 ОК TEST\n30 РМ Х1/1-2=1.2.1-2\n40 ВШ *2Ш:1*\n50 {command} *Х1/1,Х1/2*\n90 КЦ";
    var initial = Assert.Single(analyzer.BuildTranslation(source).Models, model => model.CommandNumber == "50");
    Assert.Contains(initial.Errors, error => error.Code == ErrorCode.Gen_UnrecognizedParameters);
    Assert.DoesNotContain(time, analyzer.BuildFormattedSourceText(source));
  }

  [Theory]
  [InlineData("ПР Ом<20, 100мс")]
  [InlineData("КС Ом<20, 1с")]
  [InlineData("ЭТ 0.15Ом, 1<Ом<2, 50мА, 100мс")]
  [InlineData("ПЭ 100мс")]
  public void UnsupportedNumericTimeRemainsDiagnostic(string command)
  {
    var result = CommandTranslationManager.CreateResistanceRegressionAnalyzer().BuildTranslation(Program(command));
    var model = Assert.Single(result.Models, m => m.CommandNumber == "50");
    Assert.Contains(model.Errors, e => e.Code == ErrorCode.Gen_UnrecognizedParameters
      && e.SourceFragment != null && (e.SourceFragment.Contains("100мс") || e.SourceFragment.Contains("1с")));
    if (model is IHasTime timed)
    {
      Assert.Null(timed.Time);
      Assert.True(string.IsNullOrWhiteSpace(timed.TimeSource));
    }
  }
}
