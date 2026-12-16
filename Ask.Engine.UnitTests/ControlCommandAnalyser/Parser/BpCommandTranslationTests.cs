using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Formatter;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

public sealed class BpCommandTranslationTests
{
  [Theory]
  [InlineData("125 БП 310", "310")]
  [InlineData("125 бп 10", "10")]
  [InlineData("125 БП\n    310  { комментарий }", "310")]
  public void AcceptsTargetAboveOrBelowAndFormatsTheCommand(string source, string expectedLabel)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var manager = new CommandTranslationManager();
    var jump = Assert.IsType<BpCommandModel>(Assert.Single(manager.ParseAll(source, emitMessages: false)));

    Analyze(jump);

    Assert.Empty(jump.Errors);
    Assert.Equal(expectedLabel, jump.TargetLabel);
    Assert.Contains($"125 БП  {expectedLabel}", manager.BuildFormattedSourceText(source));
    var formatter = new BpCommandFormatter();
    Assert.Equal($"125 БП {expectedLabel}", formatter.Format(jump).First());
  }

  [Theory]
  [InlineData("125 БП", ErrorCode.Bp_InvalidTargetLabel)]
  [InlineData("125 БП КЦ", ErrorCode.Bp_InvalidTargetLabel)]
  [InlineData("125 БП 10 310", ErrorCode.Bp_MultipleTargetLabels)]
  [InlineData("125 БП 10,310", ErrorCode.Bp_MultipleTargetLabels)]
  [InlineData("125 БП 80, 310 410", ErrorCode.Bp_MultipleTargetLabels)]
  [InlineData("125 БП 80\n    310", ErrorCode.Bp_MultipleTargetLabels)]
  [InlineData("125 БП 80 КЦ", ErrorCode.Bp_InvalidTargetLabel)]
  [InlineData("125 БП +10", ErrorCode.Bp_InvalidTargetLabel)]
  [InlineData("125 БП 125", ErrorCode.Bp_SelfReferenceJump)]
  [InlineData("125 БП 999", ErrorCode.Bp_TargetLabelNotFound)]
  public void ReportsOneSpecificError(string source, ErrorCode expectedError)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var manager = new CommandTranslationManager();
    var jump = Assert.IsType<BpCommandModel>(Assert.Single(manager.ParseAll(source, emitMessages: false)));

    Analyze(jump);

    var error = Assert.Single(jump.Errors);
    Assert.Equal(expectedError, error.Code);
    Assert.Equal(1, error.SourceLineNumber);
    Assert.Equal("125 БП", error.Command);
    if (expectedError == ErrorCode.Bp_MultipleTargetLabels)
      Assert.Equal("В команде БП можно указать только одну метку команды.", error.Description);
  }

  private static void Analyze(BpCommandModel jump)
  {
    CommandPostAnalyzer.Analyze([
      new OkCommandModel { CommandNumber = "10" },
      new RmCommandModel { CommandNumber = "30" },
      new VshCommandModel { CommandNumber = "31" },
      jump,
      new KscCommandModel { CommandNumber = "310" }
    ]);
  }
}
