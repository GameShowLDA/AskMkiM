using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

public sealed class PrSteppedRangeTests
{
  [Theory]
  [InlineData("*X1:1-11(2)*", "X1:1,X1:3,X1:5,X1:7,X1:9,X1:11", false)]
  [InlineData("*X1/11-1(-2)*", "X1/11,X1/9,X1/7,X1/5,X1/3,X1/1", false)]
  [InlineData("*X1/1-11(+2)*", "X1/1,X1/3,X1/5,X1/7,X1/9,X1/11", false)]
  [InlineData("*X1/11-*1(-2)*", "X1/11,X1/9,X1/7,X1/5,X1/3,X1/1", true)]
  [InlineData("*1.00-8.50(1.50)*", "1.00,2.50,4.00,5.50,7.00,8.50", false)]
  [InlineData("*X1.0-X3.0(0.5)*", "X1.0,X1.5,X2.0,X2.5,X3.0", false)]
  [InlineData("*X3.0-1.0(-0.5)*", "X3.0,X2.5,X2.0,X1.5,X1.0", false)]
  [InlineData("*X1:1-3*", "X1:1,X1:2,X1:3", false)]
  public void TranslatePrScheme_WithRange_ExpandsExactPoints(string body, string expectedText, bool disconnected)
  {
    var expected = expectedText.Split(',');
    var rm = new RmCommandModel();
    for (int i = 0; i < expected.Length; i++)
      rm.PointsMap.Add(expected[i], $"1.4.{i + 1}");

    var pr = new PrCommandModel { CommandNumber = "40", StartLineNumber = 4 };
    var scheme = SchemeManager.GetScheme(pr, rm, 4, ref body);

    Assert.Empty(pr.Errors);
    Assert.NotNull(scheme);
    Assert.Equal(disconnected ? expected.Length : 1, scheme.GroupModels.Count);
    Assert.Equal(expected, scheme.GroupModels.SelectMany(g => Assert.Single(g.ChainModels).PointModels)
      .Select(p => p.Mnemonic));
  }

  [Theory]
  [InlineData("X1:1-11(0)")]
  [InlineData("X1:1-11(-2)")]
  [InlineData("X1:11-1(2)")]
  [InlineData("X1:1-11(3)")]
  [InlineData("X1:1-11(2")]
  [InlineData("X1:1-11(q)")]
  [InlineData("X1:1-X2:11(2)")]
  [InlineData("X1.0-X3.0(0.50)")]
  [InlineData("X1.0-X3.0(0.3)")]
  [InlineData("X1:1-2147483647(1)")]
  public void TranslatePrScheme_WithInvalidRangeStep_ReportsRange(string token)
  {
    var rm = new RmCommandModel();
    rm.PointsMap.Add("X1:1", "1.4.1");
    var pr = new PrCommandModel { CommandNumber = "40", StartLineNumber = 4 };
    var body = $"*{token}*";

    var scheme = SchemeManager.GetScheme(pr, rm, 4, ref body);

    Assert.Null(scheme);
    var error = Assert.Single(pr.Errors, error => error.Code == ErrorCode.Gen_InvalidRange);
    Assert.Equal(token, error.SourceFragment);
  }
}
