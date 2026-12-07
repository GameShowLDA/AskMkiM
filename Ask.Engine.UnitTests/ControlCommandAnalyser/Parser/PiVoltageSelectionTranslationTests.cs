using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.ParserContext;
using Ask.Device.Runtime.Device;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Processors.Pi;
using Ask.Engine.ControlCommandAnalyser.Parser.Pi;
using Ask.Engine.ControlCommandExecutor.Execution;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser;

public sealed class PiVoltageSelectionTranslationTests
{
  [Theory]
  [InlineData("70 ПИ R>20МОм,100В,С 438В(372В) *^40*", "R>20МОм, 100В, С", "438В(372В) *^40*")]
  [InlineData("70 ПИ 50<МОм, 250В, С, П 300В, 1с, Г *Х1,Х2*", "50<МОм, 250В, С, П", "300В, 1с, Г *Х1,Х2*")]
  [InlineData("70 ПИ R>20МОм, 100В +438В (372В), 1с *Х1-*12(2)*", "R>20МОм, 100В", "+438В (372В), 1с *Х1-*12(2)*")]
  [InlineData("70 ПИ 438В(372В) *Х1,Х2*", "", "438В(372В) *Х1,Х2*")]
  public void SplitKeepsVoltagePairAndPointsTogether(string source, string expectedSi, string expectedPi)
  {
    var (si, pi, errors) = PiSiSplitter.SplitSiFromPiStrict(source);
    Assert.Empty(errors);
    Assert.Equal(expectedSi, si);
    Assert.Equal(expectedPi, pi);
  }

  [Theory]
  [InlineData("438В(372В)", "438В(372В)", "372")]
  [InlineData("438В(372В,250В,100В)", "438В(372В, 250В, 100В)", "372,250,100")]
  public void ParsesPiWithVoltageChoiceAndReferencedSchemeWithoutSelectingVoltage(
    string options, string display, string expectedAlternatives)
  {
    using var device = new GPT79904();
    using var scope = CommandsModel.BeginAnalysisScope();
    var rm = new RmCommandModel
    {
      CommandNumber = "30", StartLineNumber = 3,
      PointsMap = { ["Х1"] = "1.4.1", ["Х2"] = "1.4.2" }
    };
    CommandsModel.CommandModels.Add(rm);
    var pr = new PrCommandModel { CommandNumber = "40", StartLineNumber = 4 };
    var points = "*Х1,Х2*";
    pr.Scheme = SchemeManager.GetScheme(pr, rm, 4, ref points);
    CommandsModel.CommandModels.Add(pr);

    var pi = Assert.IsType<PiCommandModel>(new ParserWithDevice(device).Parse("70", "ПИ", 7,
      [$"70 ПИ R>20МОм,100В,С {options}  *^40*"]));

    Assert.Empty(pi.Errors);
    Assert.Equal(100d, pi.SiCommand.Voltage);
    Assert.Equal(20d, pi.SiCommand.Resistance);
    Assert.Contains("С", pi.SiCommand.AlgorithmKey);
    Assert.Equal(display, pi.VoltageSource);
    Assert.NotNull(pi.VoltageOptions);
    Assert.Equal(438, pi.VoltageOptions.Primary);
    Assert.Equal(expectedAlternatives.Split(',').Select(value => double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)),
      pi.VoltageOptions.Alternatives);
    Assert.Null(pi.Voltage);
    Assert.Equal(2, Assert.Single(Assert.Single(pi.Scheme.GroupModels).ChainModels).PointModels.Count);
    Assert.Same(pi.Scheme, pi.SiCommand.Scheme);
    Assert.Throws<InputValidationException>(() => BreakdownInputValidator.ValidateCommand(device, pi));
  }

  [Theory]
  [InlineData("438В(372В, 250В, 100В)", "438В(372В, 250В, 100В)")]
  [InlineData("438В(372,0В, 0,25кВ)", "438В(372В, 250В)")]
  public void KeepsAllOptionsInOrderWithoutSelectingVoltage(string parameter, string display)
  {
    using var device = new GPT79904();
    var model = new PiCommandModel { CommandNumber = "70" };
    var rest = new PiVoltageProcessor().Process(model, parameter + " *^40*", new ParameterContext("70", "ПИ", 7, device));
    Assert.Empty(model.Errors);
    Assert.Equal(display, model.VoltageSource);
    Assert.Null(model.Voltage);
    Assert.Equal("*^40*", rest);
  }

  [Theory]
  [InlineData("438В(373В)")]
  [InlineData("438В(800В)")]
  [InlineData("439В(372В)")]
  [InlineData("438В(372В")]
  [InlineData("438В(+372В)")]
  [InlineData("438В(372В,,250В)")]
  [InlineData("438В(372В,250В,)")]
  [InlineData("438В(372В,250В,801В)")]
  [InlineData("438В(372В)(250В)")]
  public void RejectsUnsupportedOrMalformedVoltageOptions(string parameter)
  {
    using var device = new GPT79904();
    var model = new PiCommandModel { CommandNumber = "70" };
    new PiVoltageProcessor().Process(model, parameter + " *^40*", new ParameterContext("70", "ПИ", 7, device));
    Assert.NotEmpty(model.Errors);
    Assert.Null(model.Voltage);
  }

  [Fact]
  public void ReportsTheSpecificUnsupportedAlternative()
  {
    using var device = new GPT79904();
    var model = new PiCommandModel { CommandNumber = "70" };
    new PiVoltageProcessor().Process(model, "438В(372В, 250В, 801В) *^40*",
      new ParameterContext("70", "ПИ", 7, device));
    Assert.Equal("801В", Assert.Single(model.Errors).SourceFragment);
    Assert.Null(model.Voltage);
  }

  private sealed class ParserWithDevice(GPT79904 device) : PiCommandParser
  {
    protected override bool BeforeCheckRm(PiCommandModel model, string commandNumber, string mnemonic, int numberLine, List<string> lines)
      => true;

    protected override ParameterContext CreateContext(string commandNumber, string mnemonic, int numberLine, PiCommandModel model)
      => new(commandNumber, mnemonic, numberLine, device);
  }
}
