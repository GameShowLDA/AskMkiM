using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Pe;
using Ask.Engine.UnitTests.Fixtures;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Pe;

public sealed class PeCommandParserTests : IClassFixture<FastMeterDbFixture>, IDisposable
{
  private readonly PeCommandParser parser = new();

  public PeCommandParserTests(FastMeterDbFixture fixture)
  {
    CommandsModel.Clear();
    CommandsModel.CommandModels.Add(CreateRmCommand());
  }

  [Theory(DisplayName = "ПЭ→ПР: без сопротивления используется стандарт ПР 10 Ом")]
  [InlineData("ЗР")]
  [InlineData("ЗС")]
  public void Parse_WithoutResistance_UsesPrDefault(string key)
  {
    var model = ParseBody($"{key} *X1*X2*");

    Assert.Empty(model.Errors);
    Assert.Equal(10, model.DisconnectedLowerLimitResistance);
    Assert.Equal("10 Ом", model.DisconnectedLowerLimitResistanceSource);
  }

  [Fact(DisplayName = "ПЭ→ПР: явно заданное сопротивление сохраняется")]
  public void Parse_WithExplicitResistance_PreservesValue()
  {
    var model = ParseBody("ЗР R>25Ом *X1*X2*");

    Assert.Empty(model.Errors);
    Assert.Equal(25, model.DisconnectedLowerLimitResistance);
    Assert.Equal("25 Ом", model.DisconnectedLowerLimitResistanceSource);
  }

  public void Dispose() => CommandsModel.Clear();

  private PrCommandModel ParseBody(string body)
  {
    var line = $"10 ПЭ {body}";
    return Assert.IsType<PrCommandModel>(
      parser.Parse("10", "ПЭ", 10, new List<string> { line }));
  }

  private static RmCommandModel CreateRmCommand() => new()
  {
    CommandNumber = "1",
    StartLineNumber = 1,
    PointsMap = new Dictionary<string, string>
    {
      ["X1"] = "1.1.1",
      ["X2"] = "1.1.2"
    }
  };
}
