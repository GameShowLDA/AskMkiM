using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser.Model.Ie;
using Ask.Engine.ControlCommandAnalyser.Parser.Ie;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Ie;

public class IeCommandParserTests
{
  [Theory]
  [InlineData("-1<нФ<2")]
  [InlineData("1<нФ<-2")]
  [InlineData("-2<нФ<-1")]
  public void Parse_NegativeCapacityLimit_AddsRangeError(string range)
  {
    var model = Assert.IsType<IeCommandModel>(new IeCommandParser(referenceMeter: true).Parse(
      "10",
      "ИЕ",
      1,
      [
        $"10 ИЕ {range}"
      ]));

    Assert.Contains(model.Errors, error => error.Code == ErrorCode.Ie_CapacityLimitsConflict);
    Assert.DoesNotContain(model.Errors, error => error.Code == ErrorCode.Gen_UnrecognizedParameters);
  }
}
