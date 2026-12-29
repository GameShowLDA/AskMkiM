using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

/// <summary>Точные позиции диагностик времени в исходном ПК (#1255).</summary>
public sealed class CommandTimeDiagnosticSpanTests
{
  public static IEnumerable<object[]> InvalidTimes()
  {
    foreach (string command in new[] { "ПТ", "ОТ", "СИ", "ПИ-СИ", "ПИ", "ПР", "КС", "ЭТ", "ПЭ" })
      foreach (string time in new[] { "-5с", "+5с", "1..5с", "1,,5с", "1000ч", "1", "мс", "с" })
        yield return new object[] { command, time };
  }

  [Theory]
  [MemberData(nameof(InvalidTimes))]
  public void InvalidOperandIsUnderlinedExactlyBeforeAndAfterFormatting(string command, string time)
  {
    var (analyzer, prefix, suffix) = Command(command);
    string line = prefix + time + suffix;
    string source = Program(line);
    AssertSpan(analyzer, source, prefix, time);
    AssertSpan(analyzer, analyzer.BuildFormattedSourceText(source), prefix, time);
  }

  [Theory]
  [InlineData("СИ", "999мс")]
  [InlineData("СИ", "999 мс")]
  [InlineData("СИ", "999  мc")]
  [InlineData("ПИ", "999  ms")]
  [InlineData("СИ", "101с")]
  [InlineData("ПИ-СИ", "101с")]
  [InlineData("ПИ", "601с")]
  [InlineData("ПТ", "4мс")]
  [InlineData("ОТ", "100с")]
  public void RangeErrorIncludesTheOriginalUnitAndSpacing(string command, string time)
  {
    var (analyzer, prefix, suffix) = Command(command);
    var code = command switch
    {
      "ПТ" => ErrorCode.Pt_TimeOutOfRange,
      "ОТ" => ErrorCode.Ot_TimeOutOfRange,
      _ => ErrorCode.Gen_UnrecognizedParameters
    };
    string source = Program(prefix + time + suffix);
    AssertSpan(analyzer, source, prefix, time, code);
    AssertSpan(analyzer, analyzer.BuildFormattedSourceText(source), prefix, time, code);
  }

  [Theory]
  [InlineData("50 СИ R>20МОм,100В,1с, ", "1с", " *Х1/1,Х1/2*")]
  [InlineData("50 ПИ R>20МОм,100В,1с, ", "1с", " 438В,1с *Х1/1,Х1/2*")]
  [InlineData("50 ПИ R>20МОм,100В,1с 438В,1с, ", "1с", " *Х1/1,Х1/2*")]
  public void RepeatedTimeSelectsTheUnconsumedOccurrence(string prefix, string time, string suffix)
  {
    var analyzer = CommandTranslationManager.CreatePiRegressionAnalyzer();
    string source = Program(prefix + time + suffix);
    AssertSpan(analyzer, source, prefix, time);
    AssertSpan(analyzer, analyzer.BuildFormattedSourceText(source), prefix, time);
  }

  [Fact]
  public void EqualInvalidTimesInBothPiStagesKeepBothSpans()
  {
    var analyzer = CommandTranslationManager.CreatePiRegressionAnalyzer();
    const string time = "999мс";
    string source = Program($"50 ПИ R>20МОм,100В,{time} 438В,{time} *Х1/1,Х1/2*");
    foreach (string text in new[] { source, analyzer.BuildFormattedSourceText(source) })
    {
      var errors = analyzer.AnalyzeSource(text).Where(d => !d.IsWarning && d.Code == ErrorCode.Gen_UnrecognizedParameters.ToString()).ToArray();
      Assert.Equal(new[] { text.IndexOf(time, StringComparison.Ordinal), text.LastIndexOf(time, StringComparison.Ordinal) },
        errors.Select(d => d.Offset));
      Assert.All(errors, d => Assert.Equal(time, text.Substring(d.Offset, d.Length)));
    }
  }

  [Theory]
  [InlineData("\n")]
  [InlineData("\r\n")]
  public void ContinuationAndCommentPreservePhysicalCoordinates(string newline)
  {
    const string prefix = "  , /* 999мс */ ";
    const string time = "999мс";
    var analyzer = CommandTranslationManager.CreateSiRegressionAnalyzer();
    string source = string.Join(newline, "10 ОК TEST", "30 РМ Х1/1-2=1.1.1-2",
      "50 СИ R>20МОм,100В", "{ 999мс }", "", prefix + time + " *Х1/1,Х1/2*", "90 КЦ");
    var errors = analyzer.AnalyzeSource(source).Where(d => !d.IsWarning && d.Code == ErrorCode.Gen_UnrecognizedParameters.ToString()).ToArray();
    var error = Assert.Single(errors);
    Assert.Equal(6, error.LineNumber);
    Assert.Equal(source.LastIndexOf(time, StringComparison.Ordinal), error.Offset);
    Assert.Equal(time.Length, error.Length);
  }

  [Fact]
  public void TimeInVoltageOptionsIsSelectedInsteadOfTheCorrectInnerTime()
  {
    const string prefix = "50 ПИ R>20МОм,100В,1с 438В(372В ";
    const string time = "1с";
    var analyzer = CommandTranslationManager.CreatePiRegressionAnalyzer();
    string source = Program(prefix + time + ") *Х1/1,Х1/2*");
    AssertSpan(analyzer, source, prefix, time);
    AssertSpan(analyzer, analyzer.BuildFormattedSourceText(source), prefix, time);
  }

  [Theory]
  [InlineData("Ом<20", 1)]
  [InlineData("10<Ом<20", 1)]
  [InlineData("40мА", 0)]
  [InlineData("5В", 0)]
  [InlineData("Т", 0)]
  public void NonTimePeConversionRetainsExistingDiagnostics(string operand, int errorCount)
  {
    var analyzer = CommandTranslationManager.CreateResistanceRegressionAnalyzer();
    string source = $"10 ОК TEST\n30 РМ Х1/1-4=1.1.1-4\n50 ПЭ {operand} *Х1/1,Х1/2*Х1/3,Х1/4*\n90 КЦ";
    var model = Assert.Single(analyzer.BuildTranslation(source).Models, m => m.CommandNumber == "50");
    var errors = model.Errors.Where(error => error.Code == ErrorCode.Gen_UnrecognizedParameters).ToArray();
    Assert.Equal(errorCount, errors.Length);
    Assert.All(errors, error => Assert.Null(error.SourceSelection));
  }

  [Fact]
  public void InvalidPartialTimeAndRangeErrorsBothSelectTheCompleteOperand()
  {
    var analyzer = CommandTranslationManager.CreateBusPointsRegressionAnalyzer();
    const string prefix = "50 ПТ ";
    const string time = "1,,4мс";
    string source = Program(prefix + time + " *A1:Х1/1*");
    AssertSpan(analyzer, source, prefix, time);
    AssertSpan(analyzer, source, prefix, time, ErrorCode.Pt_TimeOutOfRange);
  }

  [Theory]
  [InlineData("50 СИ R>20МОм,100В,1с *Х1/1,Х1/2*")]
  [InlineData("50 ПИ R>20МОм,100В,1с 438В,1с *Х1/1,Х1/2*")]
  [InlineData("50 ПТ 5мс *A1:Х1/1*")]
  [InlineData("50 ОТ 5мс *A1:Х1/1*")]
  public void ValidTimeDoesNotCreateAnErrorUnderline(string line)
  {
    var analyzer = line.StartsWith("50 ПТ") || line.StartsWith("50 ОТ")
      ? CommandTranslationManager.CreateBusPointsRegressionAnalyzer()
      : CommandTranslationManager.CreatePiRegressionAnalyzer();
    Assert.DoesNotContain(analyzer.AnalyzeSource(Program(line)), diagnostic => !diagnostic.IsWarning &&
      (diagnostic.Code == ErrorCode.Gen_UnrecognizedParameters.ToString()
      || diagnostic.Code == ErrorCode.Pt_TimeOutOfRange.ToString()
      || diagnostic.Code == ErrorCode.Ot_TimeOutOfRange.ToString()));
  }

  [Theory]
  [InlineData("50 ПТ 999В *A1:Х1/1*", true)]
  [InlineData("50 ПТ 999foo *A1:Х1/1*", true)]
  [InlineData("50 СИ R>20МОм,100В,1с,bad,1000мс,garbage *Х1/1,Х1/2*", false)]
  public void NonTimeAndMixedResidualKeepExistingResolver(string line, bool bus)
  {
    var analyzer = bus ? CommandTranslationManager.CreateBusPointsRegressionAnalyzer()
      : CommandTranslationManager.CreateSiRegressionAnalyzer();
    string source = Program(line);
    var model = Assert.Single(analyzer.BuildTranslation(source).Models, m => m.CommandNumber == "50");
    var error = Assert.Single(model.Errors, error => error.Code == ErrorCode.Gen_UnrecognizedParameters);
    Assert.Null(error.SourceSelection);
    Assert.True(IssueSelectionHintResolver.TryResolve(error, line, out var oldHint));
    var diagnostic = Assert.Single(analyzer.AnalyzeSource(source), d =>
      !d.IsWarning && d.Code == ErrorCode.Gen_UnrecognizedParameters.ToString());
    Assert.Equal(source.IndexOf(line, StringComparison.Ordinal) + oldHint.StartIndex, diagnostic.Offset);
    Assert.Equal(oldHint.Length, diagnostic.Length);
  }

  private static void AssertSpan(CommandTranslationManager analyzer, string source, string prefix, string operand,
    ErrorCode code = ErrorCode.Gen_UnrecognizedParameters)
  {
    int start = source.IndexOf(prefix, StringComparison.Ordinal);
    Assert.True(start >= 0, "Missing original command prefix: " + prefix);
    int expected = start + prefix.Length;
    var errors = analyzer.AnalyzeSource(source).Where(d => !d.IsWarning && d.Code == code.ToString()).ToArray();
    Assert.True(errors.Length == 1 && errors[0].Offset == expected && errors[0].Length == operand.Length,
      $"expected [{expected}, {operand.Length}] '{operand}', got " +
      string.Join(" | ", errors.Select(d => $"[{d.Offset}, {d.Length}] '{source.Substring(d.Offset, d.Length)}' {d.Description}")));
  }

  private static string Program(string line) => $"10 ОК TEST\n30 РМ Х1/1-2=1.1.1-2\n{line}\n90 КЦ";

  private static (CommandTranslationManager Analyzer, string Prefix, string Suffix) Command(string command)
  {
    const string points = " *Х1/1,Х1/2*";
    return command switch
    {
      "ПТ" or "ОТ" => (CommandTranslationManager.CreateBusPointsRegressionAnalyzer(), $"50 {command} ", " *A1:Х1/1*"),
      "СИ" => (CommandTranslationManager.CreatePiRegressionAnalyzer(), "50 СИ R>20МОм,100В, ", points),
      "ПИ-СИ" => (CommandTranslationManager.CreatePiRegressionAnalyzer(), "50 ПИ R>20МОм,100В, ", " 438В,1с" + points),
      "ПИ" => (CommandTranslationManager.CreatePiRegressionAnalyzer(), "50 ПИ R>20МОм,100В,5с 438В, ", points),
      "ПР" => (CommandTranslationManager.CreateResistanceRegressionAnalyzer(), "50 ПР Ом<20, ", points),
      "КС" => (CommandTranslationManager.CreateResistanceRegressionAnalyzer(), "50 КС Ом<20, ", points),
      "ЭТ" => (CommandTranslationManager.CreateResistanceRegressionAnalyzer(), "50 ЭТ 0.15Ом,1<Ом<2,50мА, ", points),
      _ => (CommandTranslationManager.CreateResistanceRegressionAnalyzer(), "50 ПЭ ", points)
    };
  }
}
