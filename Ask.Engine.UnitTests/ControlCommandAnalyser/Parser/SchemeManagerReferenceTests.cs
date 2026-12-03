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
  [Fact(DisplayName = "СИ: ссылка на команду использует её точки вместе с результатом ключа С")]
  public void GetScheme_WithCommandReference_UsesReferencedSchemeAfterKeys()
  {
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
    CommandsModel.CommandModels.Add(referenced);

    var current = new SiCommandModel
    {
      CommandNumber = "50",
      StartLineNumber = 50
    };
    var remainder = "*^40*";

    current.Scheme = SchemeManager.GetScheme(
      current, rm, current.StartLineNumber, ref remainder);

    Assert.Empty(current.Errors);
    Assert.NotNull(current.Scheme);
    Assert.Equal(new[] { "1.1.1", "1.1.2" },
      current.Scheme.EnumeratePoints().Select(point => point.ToString()).ToArray());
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
