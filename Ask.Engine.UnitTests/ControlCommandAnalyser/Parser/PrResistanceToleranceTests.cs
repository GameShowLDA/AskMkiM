using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.Measurements;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Core.Shared.ParserContext;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Pipeline;
using Ask.Engine.ControlCommandExecutor.BaseStrategies.Data;
using Ask.Engine.ControlCommandExecutor.Executors;
using Ask.Engine.UnitTests.Services.Config;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

[Collection(nameof(ExecutionConfigCollection))]
public class PrResistanceToleranceTests
{
  [Theory]
  [InlineData("R=3.3 кОм+-7%", 3069, 3531)]
  [InlineData("Р = 3,3 кОм ± 7 %", 3069, 3531)]
  [InlineData("R=1 кОм ± 20 %", 800, 1200)]
  [InlineData("R=10 Ом+-2,5%", 9.75, 10.25)]
  [InlineData("R=5 Ом+-0%", 5, 5)]
  [InlineData("R=5 Ом+-100%", 0, 10)]
  public void TranslatesNominalAndKeepsSchemeButRejectsTime(string parameter, double lower, double upper)
  {
    var pr = Translate(parameter);
    Assert.Empty(pr.Errors);
    Assert.Equal(parameter, pr.ResistanceToleranceSource);
    Assert.Equal(lower, pr.ConnectedLowerLimitResistance);
    Assert.Equal(upper, pr.ConnectedHigherLimitResistance);
    Assert.Equal(upper, pr.DisconnectedLowerLimitResistance);
    Assert.Null(pr.DisconnectedHigherLimitResistance);
    Assert.Null(pr.Time);
    Assert.Equal(2, Assert.Single(Assert.Single(pr.Scheme.GroupModels).ChainModels).PointModels.Count);
    Assert.NotNull(pr.NominalResistanceOhms);

    var timed = Translate(parameter + ", 100мс");
    Assert.Contains(timed.Errors, error => error.Code == ErrorCode.Gen_UnrecognizedParameters && error.SourceFragment?.Contains("100мс") == true);
    Assert.Equal(lower, timed.ConnectedLowerLimitResistance);
    Assert.Equal(upper, timed.ConnectedHigherLimitResistance);
    Assert.Null(timed.Time);
  }

  [Theory]
  [InlineData("R=3.3 кОм+-7")]
  [InlineData("R=3.3 кОм+-xyz%")]
  [InlineData("R=3.3 кОм+-101%")]
  [InlineData("R=100 кОм+-7%")]
  [InlineData("R=0 Ом+-7%")]
  [InlineData("R=10 В+-7%")]
  public void RejectsInvalidToleranceAtResistanceParameter(string parameter)
  {
    var pr = Translate(parameter);
    var error = Assert.Single(pr.Errors);
    Assert.Equal(ErrorCode.Pr_CannotParseParameters, error.Code);
    Assert.Equal(parameter, error.SourceFragment);
    Assert.Null(pr.ConnectedHigherLimitResistance);
  }

  [Theory]
  [InlineData(2903.199, false)]
  [InlineData(2903.2, true)]
  [InlineData(3069, true)]
  [InlineData(3300, true)]
  [InlineData(3531, true)]
  [InlineData(3696.8, true)]
  [InlineData(3696.801, false)]
  public void TranslatedLimitsAreAppliedWhenEvaluatingMeasurement(double measured, bool expected)
  {
    var pr = Translate("R=3.3 кОм+-7%");
    var originalIdle = ExecutionConfig.GetIsIdleModeEnabled();
    try
    {
      ExecutionConfig.SetIdleMode(false);
      var (lower, upper) = PrCommandExecutor.GetConnectedAcceptanceLimits(pr,
        pr.ConnectedLowerLimitResistance!.Value, pr.ConnectedHigherLimitResistance!.Value);
      Assert.Equal(2903.2, lower, precision: 9);
      Assert.Equal(3696.8, upper, precision: 9);
      var result = MeasurementResultEvaluator.Evaluate(new MeasurementRange(measured, lower, upper));
      Assert.Equal(expected, result.IsSuccessful);
    }
    finally
    {
      ExecutionConfig.SetIdleMode(originalIdle);
    }
  }

  [Fact]
  public void OrdinaryPrKeepsOriginalLimits()
  {
    var pr = Translate("Ом<10");
    Assert.Empty(pr.Errors);
    Assert.Null(pr.ResistanceToleranceSource);
    Assert.Equal(0, pr.ConnectedLowerLimitResistance);
    Assert.Equal(10, pr.ConnectedHigherLimitResistance);
    Assert.Equal((0d, 10d), PrCommandExecutor.GetConnectedAcceptanceLimits(pr, 0, 10));
  }

  private static PrCommandModel Translate(string parameter)
  {
    const int line = 6;
    var rm = new RmCommandModel
    {
      PointsMap = { ["X2/1"] = "1.4.1", ["X1/21"] = "1.4.2" },
    };
    List<string> lines = [$"80 ПР {parameter}", "    *X2/1,X1/21* { R1 }"];
    var pr = new PrCommandModel
    {
      CommandNumber = "80",
      StartLineNumber = line,
      SourceLines = lines,
    };

    // The test controls the mapping and does not need a configured meter or an equipment database.
    var body = TextRemoveManager.RemoveCommandPrefix(PreprocessSourceLines.GetClearCommandBody(pr, lines));
    string remainder = PrParameterPipeline.Execute(pr, body, ParameterContext.Create("80", "ПР", line), null!);
    pr.Scheme = SchemeManager.GetScheme(pr, rm, line, ref remainder);
    UnparsedParametersManager.HandleUnparsedParameters(pr, line, remainder);
    return pr;
  }
}
