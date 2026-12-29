using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Vsh;

public sealed class ExplicitBusTranslationTests
{
  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void ExplicitBusRoutesLogicalPointsToAssignedModule(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 2), Module(1, 1, 1)]));
    var result = analyzer.BuildTranslation($"10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 {mnemonic} *А2:1,3,4*В1:1*\n90 КЦ");
    var model = result.Models.Single(m => m.Mnemonic == mnemonic);
    Assert.Empty(model.Errors);
    var groups = model is PtCommandModel pt ? pt.BusPointsDictionary : Assert.IsType<OtCommandModel>(model).BusPointsDictionary;
    Assert.Equal(new[] { "1.2.1", "1.2.3", "1.2.4" }, groups[SwitchingBus.A2].Select(p => p.ToString()));
    Assert.Equal(new[] { "1", "3", "4" }, groups[SwitchingBus.A2].Select(p => p.Mnemonic));
    Assert.Equal("1.1.1", Assert.Single(groups[SwitchingBus.B1]).ToString());
    Assert.Contains("\t\t1. *1[1.2.1],3[1.2.3],4[1.2.4]", result.FormattedText);
    Assert.Contains("\t\t2. *1[1.1.1]", result.FormattedText);
    Assert.DoesNotContain("\n\t\t3[1.2.3]", result.FormattedText);
    Assert.DoesNotContain("3 = 1.2.3", result.FormattedText);
  }

  [Theory]
  [InlineData(4, "A2", 9)]
  [InlineData(6, "B3", 12)]
  [InlineData(8, "A4", 15)]
  public void UsesConfiguredOrderingAndCompoundAddresses(int mode, string bus, int target)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1,15,4), Module(1,4,1), Module(1,9,2), Module(1,12,3), Module(1,6,1)]));
    string source = $"10 ОК TEST\n30 РМ X1:1-3=1.6.1-3\n40 ВШ {mode}Ш\n50 ПТ *{bus}:X1:1-3*\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var pt = Assert.Single(result.Models.OfType<PtCommandModel>());
    Assert.Empty(pt.Errors);
    Assert.Equal(new[] { $"1.{target}.1", $"1.{target}.2", $"1.{target}.3" }, Assert.Single(pt.BusPointsDictionary).Value.Select(p => p.ToString()));
  }

  [Theory]
  [InlineData("40 ВШ 2Ш\n")]
  [InlineData("")]
  public void UnavailableBusRejectsTheCommandInTranslationAndEditor(string vsh)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 4), Module(1, 2, 4)]));
    string source = "10 ОК TEST\n30 РМ 1-6=1.1.1-6\n" + vsh + "50 ПТ *A2:1*\n90 КЦ";
    var pt = Assert.Single(analyzer.BuildTranslation(source).Models.OfType<PtCommandModel>());
    Assert.Contains(pt.Errors, e => e.Code == ErrorCode.Gen_BusPointConfiguration);
    Assert.Empty(pt.BusPointsDictionary);
    Assert.Contains(analyzer.AnalyzeSource(source), d => d.Code == nameof(ErrorCode.Gen_BusPointConfiguration));
  }

  [Fact]
  public void MultipleGroupsAndRacksKeepTheirOwnTargetsAndRepeatedLogicalPoint()
  {
    var modules = new[] { Module(1, 6, 1), Module(1, 9, 2), Module(1, 12, 1), Module(1, 15, 2),
      Module(2, 3, 1), Module(2, 8, 2) };
    modules[4].NumberRack = modules[5].NumberRack = 3;
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(new BusInventory([1], [3], modules));
    string source = "10 ОК TEST\n30 РМ 1==X1:1=1.6.1 2=1.12.2 3=2.3.3\n40 ВШ 4Ш\n50 ПТ *A2:X1:1,2,3*B1:1*\n90 КЦ";
    var pt = Assert.Single(analyzer.BuildTranslation(source).Models.OfType<PtCommandModel>());
    Assert.Empty(pt.Errors);
    Assert.Equal(new[] { "1.9.1", "1.15.2", "2.8.3" }, pt.BusPointsDictionary[SwitchingBus.A2].Select(p => p.ToString()));
    Assert.Equal("1.6.1", Assert.Single(pt.BusPointsDictionary[SwitchingBus.B1]).ToString());
    Assert.Equal("1.6.1", pt.BusPointsDictionary[SwitchingBus.A2][0].RmAddress);
  }

  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void CompatibilityModeKeepsOriginalAndActualRmAddresses(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 6, 1), Module(1, 9, 2)]), legacy: true);
    string source = $"10 ОК TEST\n30 РМ 1=1.1.1\n40 ВШ 4Ш\n50 {mnemonic} *А2:1*\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var command = result.Models.Single(m => m.Mnemonic == mnemonic);
    Assert.Empty(command.Errors);
    var groups = command is PtCommandModel pt ? pt.BusPointsDictionary : Assert.IsType<OtCommandModel>(command).BusPointsDictionary;
    var point = Assert.Single(groups[SwitchingBus.A2]);
    Assert.Equal("1.9.1", point.ToString());
    Assert.Equal("1.6.1", point.RmAddress);
    Assert.Equal("1.1.1", point.LegacyRmAddress);
    Assert.Contains("1[1.9.1]", result.FormattedText);
    Assert.DoesNotContain("(РМ: 1.1.1)", result.FormattedText);
  }

  [Fact]
  public void AuxiliaryPointOutsideItsModuleIsRejectedWithoutPartialPlan()
  {
    var secondary = Module(1, 2, 2);
    secondary.PointCount = 2;
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), secondary]));
    var pt = Assert.Single(analyzer.BuildTranslation("10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 ПТ *A2:1,3*\n90 КЦ").Models.OfType<PtCommandModel>());
    Assert.Contains(pt.Errors, e => e.Code == ErrorCode.Gen_BusPointConfiguration && e.Description.Contains("1.2"));
    Assert.Empty(pt.BusPointsDictionary);
  }

  [Theory]
  [InlineData("*AB2:1*")]
  [InlineData("*A5:1*")]
  [InlineData("*A2:1,,3*")]
  [InlineData("*A2:1,1000*")]
  [InlineData("**")]
  public void MalformedOrUnknownPointsAreRejected(string expression)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    var pt = Assert.Single(analyzer.BuildTranslation($"10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 ПТ {expression}\n90 КЦ").Models.OfType<PtCommandModel>());
    Assert.NotEmpty(pt.Errors);
    Assert.Empty(pt.BusPointsDictionary);
  }

  [Theory]
  [InlineData("*А1,В2*", true)]
  [InlineData("*A1,B3*", false)]
  [InlineData("*A1,AB2*", false)]
  [InlineData("*UNKNOWN*", false)]
  public void ResetValidatesOnlyExplicitSingleBuses(string expression, bool valid)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    var ck = Assert.Single(analyzer.BuildTranslation($"10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 СК {expression}\n90 КЦ").Models.OfType<CkCommandModel>());
    Assert.Equal(valid, ck.Errors.Count == 0);
    if (valid)
      Assert.Equal(new[] { SwitchingBus.A1, SwitchingBus.B2 }, ck.BusList);
  }

  [Fact]
  public void CanonicalSourceKeepsValidLogicalPointOrderAndImplicitReset()
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    var formatted = analyzer.BuildFormattedSourceText("10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 ПТ *A2:1,3,4*\n60 СК\n90 КЦ");
    Assert.Contains("*A2:1,3,4*", formatted);
    Assert.DoesNotContain("*A1,A2", formatted);
    var result = analyzer.BuildTranslation(formatted);
    var pt = Assert.Single(result.Models.OfType<PtCommandModel>());
    Assert.Empty(pt.Errors);
    Assert.Equal(new[] { "1.2.1", "1.2.3", "1.2.4" }, pt.BusPointsDictionary[SwitchingBus.A2].Select(p => p.ToString()));
    Assert.Empty(Assert.Single(result.Models.OfType<CkCommandModel>()).Errors);
  }

  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void ExplicitPointsBeforeVshAreRejected(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    string source = $"10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 {mnemonic} *A2:1*\n50 ВШ 4Ш\n90 КЦ";
    var command = analyzer.BuildTranslation(source).Models.Single(m => m.Mnemonic == mnemonic);
    Assert.Contains(command.Errors, e => e.Code == ErrorCode.Gen_BusPointConfiguration);
    Assert.Empty(command is PtCommandModel pt ? pt.BusPointsDictionary : Assert.IsType<OtCommandModel>(command).BusPointsDictionary);
    Assert.Contains(analyzer.AnalyzeSource(source), d => d.Code == nameof(ErrorCode.Gen_BusPointConfiguration));
  }

  [Fact]
  public void ResetListRoundTripKeepsExplicitBusesAndEditorChecksImplicitVsh()
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    const string source = "10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 СК *А1,В2*\n90 КЦ";
    string formatted = analyzer.BuildFormattedSourceText(source);
    Assert.Contains("*A1,B2*", formatted);
    Assert.Empty(Assert.Single(analyzer.BuildTranslation(formatted).Models.OfType<CkCommandModel>()).Errors);
    string implicitVsh = source.Replace("40 ВШ 4Ш\n", "");
    Assert.Contains(analyzer.AnalyzeSource(implicitVsh), d => d.Code == nameof(ErrorCode.Gen_BusPointConfiguration));
    Assert.Contains(Assert.Single(analyzer.BuildTranslation(implicitVsh).Models.OfType<CkCommandModel>()).Errors,
      e => e.Code == ErrorCode.Gen_BusPointConfiguration);
  }

  [Fact]
  public void SupplyPairIsCheckedAgainstActiveRackRatherThanJustSourceChassis()
  {
    var first = Module(1, 1, 1);
    var second = Module(2, 2, 2);
    first.NumberRack = second.NumberRack = 3;
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1, 2], [3], [first, second]), supplies:
      [new(3, 17, 1, 0m, 150m, 0.1m, 0m, 5m, 0.001m)]);
    const string source = "10 ОК TEST\n30 РМ 1=1.1.1\n40 ВШ 4Ш:3\n50 ВИ *3,24В,100мА,+A2,-B2*\n90 КЦ";
    var vi = Assert.Single(analyzer.BuildTranslation(source).Models.OfType<ViCommandModel>());
    Assert.Empty(vi.Errors);
    string implicitVsh = source.Replace("40 ВШ 4Ш:3\n", "");
    var invalid = Assert.Single(analyzer.BuildTranslation(implicitVsh).Models.OfType<ViCommandModel>());
    Assert.NotEmpty(invalid.Errors);
    Assert.Contains(analyzer.AnalyzeSource(implicitVsh), d => !d.IsWarning && d.LineNumber == 3);
  }

  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void FormattingErroneousTimedCommandCannotTurnItIntoDelay(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1), Module(1, 2, 2)]));
    string source = $"10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 {mnemonic} 100мс *A2:1,999*\n90 КЦ";
    string formatted = analyzer.BuildFormattedSourceText(source);
    Assert.Contains("*A2:1,999*", formatted);
    Assert.NotEmpty(analyzer.BuildTranslation(formatted).Models.Single(m => m.Mnemonic == mnemonic).Errors);
  }

  [Theory]
  [InlineData("ПТ", true)]
  [InlineData("ПТ", false)]
  [InlineData("ОТ", true)]
  [InlineData("ОТ", false)]
  public void TwoBusModePermitsA1B1ForExplicitAndGeneratedVsh(string mnemonic, bool explicitVsh)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 1, 1)]));
    string vsh = explicitVsh ? "40 ВШ 2Ш\n" : string.Empty;
    string source = $"10 ОК TEST\n30 РМ 1-3=1.1.1-3\n{vsh}50 {mnemonic} *А1:1,2*В1:1*\n90 КЦ";
    var command = analyzer.BuildTranslation(source).Models.Single(m => m.Mnemonic == mnemonic);
    Assert.Empty(command.Errors);
    var buses = command is PtCommandModel pt ? pt.BusPointsDictionary : Assert.IsType<OtCommandModel>(command).BusPointsDictionary;
    Assert.Equal(new[] { "1.1.1", "1.1.2" }, buses[SwitchingBus.A1].Select(p => p.ToString()));
    Assert.Equal("1.1.1", Assert.Single(buses[SwitchingBus.B1]).ToString());
    Assert.DoesNotContain(analyzer.AnalyzeSource(source), d => !d.IsWarning && d.Code == nameof(ErrorCode.Gen_BusPointConfiguration));
  }

  [Theory]
  [InlineData("ПТ", "*А3:2*", ErrorCode.Gen_BusPointConfiguration)]
  [InlineData("ОТ", "*А3:2*", ErrorCode.Gen_BusPointConfiguration)]
  [InlineData("ПТ", "*А2:1,99*", ErrorCode.Gen_UnknownPoint)]
  [InlineData("ОТ", "*А2:1,99*", ErrorCode.Gen_UnknownPoint)]
  public void InvalidExplicitBusFormatsConcreteDiagnostic(string mnemonic, string expression, ErrorCode code)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 1), Module(1, 3, 2)]));
    string source = $"10 ОК TEST\n30 РМ 1-6=1.2.1-6\n40 ВШ 4Ш:1\n50 {mnemonic} {expression}\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var command = result.Models.Single(m => m.Mnemonic == mnemonic);
    var error = Assert.Single(command.Errors.Where(e => e.Code == code));
    Assert.Contains($"! {code.GetTag()}: {error.Description}", result.FormattedText);
    Assert.DoesNotContain("не заданы!", result.FormattedText);
    Assert.DoesNotContain("1[1.3.1]", result.FormattedText);
  }

  [Theory]
  [InlineData("ПТ", "Точки, подключаемые к шине не заданы!")]
  [InlineData("ОТ", "Точки, отключаемые от шины не заданы!")]
  public void GenuinelyEmptyBusPointsKeepMissingPointsMessage(string mnemonic, string expected)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 1), Module(1, 3, 2)]));
    string source = $"10 ОК TEST\n30 РМ 1-6=1.2.1-6\n40 ВШ 4Ш:1\n50 {mnemonic} **\n90 КЦ";
    Assert.Contains(expected, analyzer.BuildTranslation(source).FormattedText);
  }

  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void FormatsCompoundPointNamesAndMultipleBuses(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 1), Module(1, 3, 2)]));
    string source = $"10 ОК TEST\n30 РМ Х1:1-3=1.2.1-3\n40 ВШ 4Ш:1\n50 {mnemonic} *A2:Х1:2*B1:Х1:2*\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    Assert.Empty(result.Models.Single(m => m.Mnemonic == mnemonic).Errors);
    Assert.Contains("\t\t1. *Х1:2[1.3.2]", result.FormattedText);
    Assert.Contains("\t\t2. *Х1:2[1.2.2]", result.FormattedText);
    Assert.DoesNotContain("\t\tХ1:2 = ", result.FormattedText);
  }

  [Theory]
  [InlineData("ПТ")]
  [InlineData("ОТ")]
  public void CriticalRmVshErrorDoesNotPresentAnUnresolvedPlan(string mnemonic)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 1), Module(1, 3, 2)]));
    string source = $"10 ОК TEST\n30 РМ 1=1.2.1 2=1.3.1\n40 ВШ 4Ш:1\n50 {mnemonic} *А2:1*\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    Assert.Contains(result.Models.SelectMany(model => model.Errors), error => error.Code == ErrorCode.Vsh_AuxiliaryModuleInRm);
    var command = result.Models.Single(m => m.Mnemonic == mnemonic);
    Assert.Contains(command.Errors, error => error.Code == ErrorCode.Gen_BusPointConfiguration);
    Assert.Empty(command is PtCommandModel pt ? pt.BusPointsDictionary : Assert.IsType<OtCommandModel>(command).BusPointsDictionary);
    Assert.DoesNotContain("1[1.2.1]", result.FormattedText);
  }

  [Fact]
  public void BusPointChainNumberingRestartsForEveryCommand()
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [Module(1, 2, 1), Module(1, 3, 2)]));
    string source = "10 ОК TEST\n30 РМ 1-6=1.2.1-6\n40 ВШ 4Ш:1\n50 ПТ *A2:1,3,4*B1:1*\n60 ОТ *A2:1,3,4*B1:1*\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    Assert.Empty(result.Models.OfType<PtCommandModel>().Single().Errors);
    Assert.Empty(result.Models.OfType<OtCommandModel>().Single().Errors);
    string first = "\t\t1. *1[1.3.1],3[1.3.3],4[1.3.4]";
    string second = "\t\t2. *1[1.2.1]";
    Assert.Equal(2, result.FormattedText.Split('\n').Count(line => line.TrimEnd('\r') == first));
    Assert.Equal(2, result.FormattedText.Split('\n').Count(line => line.TrimEnd('\r') == second));
    Assert.DoesNotContain("\t\t3. *", result.FormattedText);
  }

  private static RelaySwitchModuleDto Module(int chassis, int number, int pairs) =>
    new() { NumberChassis = chassis, Number = number, PointCount = 100, BusType = (SwitchingBusNew)pairs, Name = "Test" };
}
