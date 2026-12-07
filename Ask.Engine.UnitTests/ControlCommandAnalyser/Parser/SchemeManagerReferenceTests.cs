using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Chains;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using static Ask.Core.Shared.Metadata.Enums.TranslationEnums.AlgorithmKey;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

public sealed class SchemeManagerReferenceTests : IDisposable
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void GetScheme_WithCommandReference_IgnoresOnlyTargetKeyS(bool currentHasKeyS)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);

    var referenced = new PrCommandModel
    {
      CommandNumber = "40",
      StartLineNumber = 40,
      AlgorithmKey = { С.ToString() }
    };
    var referencedRemainder = "*X1*";
    referenced.Scheme = SchemeManager.GetScheme(
      referenced, rm, referenced.StartLineNumber, ref referencedRemainder);
    Assert.Empty(referenced.Errors);
    Assert.Equal(new[] { "1.1.1", "1.1.2" },
      referenced.Scheme.EnumeratePoints().Select(point => point.ToString()));
    CommandsModel.CommandModels.Add(referenced);

    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 50 };
    if (currentHasKeyS)
      current.AlgorithmKey.Add(С.ToString());
    var remainder = "*^40*";

    current.Scheme = SchemeManager.GetScheme(
      current, rm, current.StartLineNumber, ref remainder);

    Assert.Empty(current.Errors);
    Assert.NotNull(current.Scheme);
    Assert.Equal(currentHasKeyS ? new[] { "1.1.1", "1.1.2" } : new[] { "1.1.1" },
      current.Scheme.EnumeratePoints().Select(point => point.ToString()));
    Assert.Equal(2, referenced.Scheme.CountPoints());
  }

  [Fact]
  public void GetScheme_WithReferenceToKeySOnly_ReportsMissingExplicitPoints()
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);

    var referenced = new PrCommandModel
    {
      CommandNumber = "40",
      StartLineNumber = 40,
      AlgorithmKey = { С.ToString() }
    };
    var targetSource = string.Empty;
    referenced.Scheme = SchemeManager.GetScheme(referenced, rm, 40, ref targetSource);
    Assert.Empty(referenced.Errors);
    Assert.Equal(2, referenced.Scheme.CountPoints());
    CommandsModel.CommandModels.Add(referenced);

    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 50 };
    var source = "*^40*";
    var scheme = SchemeManager.GetScheme(current, rm, 50, ref source);

    Assert.Null(scheme);
    var error = Assert.Single(current.Errors);
    Assert.Equal(ErrorCode.Gen_InvalidReference, error.Code);
    Assert.Equal("^40", error.SourceFragment);
  }

  [Fact(DisplayName = "СИ: ссылка на команду без точек даёт ошибку ссылки")]
  public void GetScheme_WithReferenceWithoutPoints_ReturnsReferenceError()
  {
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);
    CommandsModel.CommandModels.Add(new PrCommandModel
    {
      CommandNumber = "40",
      StartLineNumber = 40
    });

    var current = new SiCommandModel
    {
      CommandNumber = "50",
      StartLineNumber = 50
    };
    var remainder = "*^40*";

    current.Scheme = SchemeManager.GetScheme(
      current, rm, current.StartLineNumber, ref remainder);

    var error = Assert.Single(
      current.Errors,
      item => item.Code == ErrorCode.Gen_InvalidReference);
    Assert.Equal("^40", error.SourceFragment);
    Assert.Contains("не содержит ССИРТ", error.Description);
  }

  [Fact(DisplayName = "СИ: ссылка на отсутствующую команду даёт ошибку ссылки")]
  public void GetScheme_WithMissingCommandReference_ReturnsReferenceError()
  {
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);

    var current = new SiCommandModel
    {
      CommandNumber = "50",
      StartLineNumber = 50
    };
    var remainder = "*^40*";

    current.Scheme = SchemeManager.GetScheme(
      current, rm, current.StartLineNumber, ref remainder);

    var error = Assert.Single(
      current.Errors,
      item => item.Code == ErrorCode.Gen_InvalidReference);
    Assert.Equal("^40", error.SourceFragment);
    Assert.Contains("не найдена", error.Description);
  }

  [Theory]
  [InlineData("*\u041A1-*\u041A17*")]
  [InlineData("*\u041A1-*17*")]
  public void GetScheme_WithReferenceToPrRange_UsesAll17Points(string prRemainder)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    rm.PointsMap = Enumerable.Range(1, 17).ToDictionary(i => $"\u041A{i}", i => $"1.1.{i}");
    CommandsModel.CommandModels.Add(rm);

    var pr = new PrCommandModel { CommandNumber = "40", StartLineNumber = 3 };
    pr.Scheme = SchemeManager.GetScheme(pr, rm, pr.StartLineNumber, ref prRemainder);
    Assert.Empty(pr.Errors);
    Assert.NotNull(pr.Scheme);
    Assert.Equal(17, pr.Scheme.GroupModels.Count);
    Assert.All(pr.Scheme.GroupModels, group => Assert.Single(Assert.Single(group.ChainModels).PointModels));
    CommandsModel.CommandModels.Add(pr);

    var si = new SiCommandModel { CommandNumber = "50", StartLineNumber = 5 };
    var siRemainder = "* ^40 *";
    si.Scheme = SchemeManager.GetScheme(si, rm, si.StartLineNumber, ref siRemainder);
    Assert.Empty(si.Errors);
    Assert.NotNull(si.Scheme);
    Assert.Equal(Enumerable.Range(1, 17).Select(i => $"1.1.{i}"),
      si.Scheme.EnumeratePoints().Select(point => point.ToString()));
  }

  [Theory]
  [InlineData("*^4*^40*", "1.1.1,1.1.2")]
  [InlineData("*^40*X3*^4*", "1.1.2,1.1.3,1.1.1")]
  [InlineData("* ^4 * ^ 40 * X3 *", "1.1.1,1.1.2,1.1.3")]
  public void GetScheme_WithMultipleReferences_CombinesGroupsInSourceOrder(string source, string expected)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);
    rm.PointsMap.Add("X3", "1.1.3");
    AddPrTarget(rm, "4", 2, "*X1*");
    AddPrTarget(rm, "40", 3, "*X2*");
    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 4 };

    var scheme = SchemeManager.GetScheme(current, rm, current.StartLineNumber, ref source);

    Assert.Empty(current.Errors);
    Assert.NotNull(scheme);
    Assert.Equal(expected.Split(','), scheme.EnumeratePoints().Select(point => point.ToString()));
    Assert.Equal(expected.Split(',').Length, scheme.GroupModels.Count);
    Assert.All(scheme.GroupModels, group => Assert.Single(Assert.Single(group.ChainModels).PointModels));
  }

  [Theory]
  [InlineData("*^40*^45*^60*", "^45,^60")]
  [InlineData("*^45*^40*", "^45")]
  [InlineData("*^40*^99999999999999999999*", "^99999999999999999999")]
  public void GetScheme_WithInvalidReferences_ReportsTheirTokensWithoutPartialScheme(string source, string expected)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);
    AddPrTarget(rm, "40", 2, "*X1*");
    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 3 };

    var scheme = SchemeManager.GetScheme(current, rm, current.StartLineNumber, ref source);

    Assert.Null(scheme);
    Assert.Equal(expected.Split(','), current.Errors.Select(issue => issue.SourceFragment));
    Assert.All(current.Errors, issue => Assert.Equal(ErrorCode.Gen_InvalidReference, issue.Code));
  }

  [Theory]
  [InlineData("*X1*X2*~(X2)*", "*^40*")]
  [InlineData("*X1*X2* ~ ( X2 ) *", "*^45*^40*")]
  public void GetScheme_WithReferenceToTargetWithExclusions_RejectsExactReference(string targetSource, string source)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);
    AddPrTarget(rm, "40", 2, targetSource);
    AddPrTarget(rm, "45", 3, "*X2*");
    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 4 };

    var scheme = SchemeManager.GetScheme(current, rm, current.StartLineNumber, ref source);

    Assert.Null(scheme);
    var error = Assert.Single(current.Errors);
    Assert.Equal(ErrorCode.Gen_InvalidReference, error.Code);
    Assert.Equal("^40", error.SourceFragment);
    Assert.Contains("\u0438\u0441\u043a\u043b\u044e\u0447\u0435\u043d\u0438\u044f", error.Description, StringComparison.Ordinal);
  }

  [Fact]
  public void GetScheme_WithExclusionsInReferringCommand_FiltersReferencedGroups()
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = CreateRmCommand();
    CommandsModel.CommandModels.Add(rm);
    AddPrTarget(rm, "40", 2, "*X1*X2*");
    var current = new SiCommandModel { CommandNumber = "50", StartLineNumber = 3 };
    string source = "*^40*~(X2)*";

    var scheme = SchemeManager.GetScheme(current, rm, current.StartLineNumber, ref source);

    Assert.Empty(current.Errors);
    Assert.NotNull(scheme);
    Assert.Equal(new[] { "1.1.1" }, scheme.EnumeratePoints().Select(point => point.ToString()));
  }

  private static void AddPrTarget(RmCommandModel rm, string number, int line, string source)
  {
    var target = new PrCommandModel { CommandNumber = number, StartLineNumber = line };
    target.Scheme = SchemeManager.GetScheme(target, rm, line, ref source);
    Assert.Empty(target.Errors);
    CommandsModel.CommandModels.Add(target);
  }

  public void Dispose() => CommandsModel.Clear();

  private static RmCommandModel CreateRmCommand() => new()
  {
    CommandNumber = "30",
    StartLineNumber = 30,
    PointsMap = new Dictionary<string, string>
    {
      ["X1"] = "1.1.1",
      ["X2"] = "1.1.2"
    }
  };
}
