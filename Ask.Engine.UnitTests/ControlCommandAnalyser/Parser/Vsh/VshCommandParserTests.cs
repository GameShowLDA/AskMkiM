using Ask.Core.Services.Translator;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Vsh;
using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser.ComandBody;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using System.Text;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Vsh
{
  public class VshCommandParserTests
  {
    [Fact]
    public void CanParse_VshMnemonic_ReturnsTrue()
    {
      var parser = new VshCommandParser { Inventory = new BusInventory([1], [3]) };

      Assert.True(parser.CanParse(new MnemonicIdentifier("ВШ")));
      Assert.False(parser.CanParse(new MnemonicIdentifier("ПТ")));
    }

    [Theory]
    [InlineData("*2Ш:1* *4Ш:3*")]
    [InlineData("*2Ш:1*4Ш:3*")]
    [InlineData("2ш : 1 4Ш : 3")]
    [InlineData("*2Ш:1,4Ш:3*")]
    [InlineData("Д *2Ш:1* *4Ш:3*")]
    [InlineData("д *2Ш:1* *4Ш:3*")]
    public void Parse_MixedOrdinaryStructures(string body)
    {
      var model = Parse(body);
      Assert.Empty(model.Errors);
      Assert.Equal(new int?[] { 1 }, model.BusStructure[BusStructureEnum.Type.Bus2]);
      Assert.Equal(new int?[] { 3 }, model.BusStructure[BusStructureEnum.Type.Bus4]);
      var rebuilt = new VshCommandBodyBuilder().Create(model, new StringBuilder()).ToString();
      var roundTrip = Parse(rebuilt);
      Assert.Empty(roundTrip.Errors);
      Assert.Equal(model.BusStructure.Keys, roundTrip.BusStructure.Keys);
      foreach (var type in model.BusStructure.Keys)
        Assert.Equal(model.BusStructure[type], roundTrip.BusStructure[type]);
    }

    [Fact]
    public void Parse_BareAndLegacyInventory()
    {
      var model = Parse("2Ш");
      Assert.Empty(model.Errors);
      Assert.Equal(new int?[] { 1, 3 }, model.BusStructure[BusStructureEnum.Type.Bus2]);
      var noInventory = Parse("2Ш", new BusInventory([], []));
      Assert.Empty(noInventory.Errors);
      Assert.Empty(noInventory.BusStructure);
      var mixed = Parse("*6Ш:2* *8Ш:3*");
      Assert.Empty(mixed.Errors);
      Assert.Equal(new int?[] { 2 }, mixed.BusStructure[BusStructureEnum.Type.Bus6]);
      Assert.Equal(new int?[] { 3 }, mixed.BusStructure[BusStructureEnum.Type.Bus8]);
      var legacy = Parse("*6Ш:2* *8Ш:1*", new BusInventory([1, 2], []));
      Assert.Empty(legacy.Errors);
      Assert.Equal(new int?[] { 2 }, legacy.BusStructure[BusStructureEnum.Type.Bus6]);
      Assert.Equal(new int?[] { 1 }, legacy.BusStructure[BusStructureEnum.Type.Bus8]);
    }

    [Theory]
    [InlineData("2Ш:")]
    [InlineData("*2Ш : *")]
    [InlineData("2Ш:2147483648")]
    [InlineData("2Ш:1suffix")]
    [InlineData("ABC2Ш")]
    [InlineData("2Ш 4Ш:3 trailing")]
    [InlineData("*2Ш:1* *кш:3*")]
    [InlineData("КШ")]
    [InlineData("Д")]
    [InlineData("Д *")]
    [InlineData("2Ш:1 Д")]
    [InlineData("Б *2Ш:1*")]
    public void Parse_InvalidSyntaxProducesNoPartialStructure(string body)
    {
      var model = Parse(body);
      Assert.Empty(model.BusStructure);
      Assert.Equal(ErrorCode.Vsh_InvalidVshBusStructure, Assert.Single(model.Errors).Code);
    }

    private static VshCommandModel Parse(string body, BusInventory? inventory = null) =>
      Assert.IsType<VshCommandModel>(new VshCommandParser
      {
        Inventory = inventory ?? new BusInventory([1, 2], [3]),
      }.Parse("30", "ВШ", 1, [$"30\u00A0ВШ {body}"]));

    [Theory]
    [InlineData("*2Ш:1", "2Ш:1")]
    [InlineData("Д *2Ш:1*4Ш:3", "4Ш:3")]
    [InlineData("*2Ш:1   // комментарий", "2Ш:1")]
    public void Parse_UnclosedStarList_ReportsMissingClosingSeparator(string body, string lastOperand)
    {
      var model = Parse(body);

      var error = Assert.Single(model.Errors);
      Assert.Equal(ErrorCode.Vsh_InvalidVshBusStructure, error.Code);
      Assert.Equal(lastOperand, error.SourceFragment);
      Assert.Contains("закрывающей звёздочки", error.Description);
      Assert.Empty(model.BusStructure);
    }

    [Theory]
    [InlineData("*2Ш:1*")]
    [InlineData("2Ш:1")]
    [InlineData("*2Ш:1* // комментарий")]
    public void Parse_ClosedListOrNoSeparators_KeepsExplicitStand(string body)
    {
      var model = Parse(body);
      Assert.Empty(model.Errors);
      Assert.Equal(new int?[] { 1 }, model.BusStructure[BusStructureEnum.Type.Bus2]);
    }

    [Theory]
    [InlineData("*2Ш:1*2Ш:1*", "2Ш:1")]
    [InlineData("*2Ш:1*4Ш:1*", "4Ш:1")]
    public void Parse_DuplicateStand_KeepsFirstAssignment(string body, string duplicate)
    {
      var parser = new VshCommandParser { Inventory = new BusInventory([1], [3]) };
      var model = Assert.IsType<VshCommandModel>(parser.Parse("50", "ВШ", 4, [$"50 ВШ {body}"]));

      var error = Assert.Single(model.Errors);
      Assert.Equal(ErrorCode.Vsh_DuplicateStand, error.Code);
      Assert.Equal(4, error.SourceLineNumber);
      Assert.Equal(duplicate, error.SourceFragment);
      Assert.Single(model.BusStructure);
      Assert.Equal(new int?[] { 1 }, model.BusStructure[BusStructureEnum.Type.Bus2]);
    }

    [Fact]
    public void Parse_DefaultOverlappingExplicitStand_KeepsFirstAssignmentAndAddsOtherStands()
    {
      var model = Parse("*4Ш:1*2Ш*");

      var error = Assert.Single(model.Errors);
      Assert.Equal(ErrorCode.Vsh_DuplicateStand, error.Code);
      Assert.Equal("2Ш", error.SourceFragment);
      Assert.Equal(new int?[] { 1 }, model.BusStructure[BusStructureEnum.Type.Bus4]);
      Assert.Equal(new int?[] { 3 }, model.BusStructure[BusStructureEnum.Type.Bus2]);
    }

    [Fact]
    public void Parse_InvalidRack_AddsError()
    {
      var parser = new VshCommandParser { Inventory = new BusInventory([1], [3]) };

      var model = Assert.IsType<VshCommandModel>(
          parser.Parse(
              "30",
              "ВШ",
              1,
              new List<string>
              {
                "30 ВШ *2Ш:999*"
              }));

      Assert.Equal(
        "2Ш:999",
        Assert.Single(model.Errors, error => error.Code == Ask.Core.Services.Errors.Models.ErrorCode.Vsh_InvalidRackNumber)
          .SourceFragment);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" // пояснение")]
    public void AnalyzeSource_ReportsMissingBusStructureOnCommandLine(string suffix)
    {
      var analyzer = Ask.Engine.ControlCommandAnalyser.CommandTranslationManager.CreateVshRegressionAnalyzer();
      var diagnostics = analyzer.AnalyzeSource(
        $"10 ОК TEST\n20 СП Тест\n30 РМ Х1/1=1.1.1\n50 ВШ{suffix}\n60 КЦ");

      var error = Assert.Single(diagnostics, diagnostic => diagnostic.Code == nameof(ErrorCode.Vsh_NoneVshBusStructure));
      Assert.Equal(4, error.LineNumber);
      Assert.False(error.IsWarning);
      Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Code == nameof(ErrorCode.Si_EmptyCommandBody));
    }

    [Fact]
    public void Parse_EmptyBody_AddsMissingBusStructureError()
    {
      var parser = new VshCommandParser { Inventory = new BusInventory([1], [3]) };

      var model = Assert.IsType<VshCommandModel>(
          parser.Parse(
              "30",
              "ВШ",
              1,
              new List<string>()));

      var error = Assert.Single(model.Errors);
      Assert.Equal(ErrorCode.Vsh_NoneVshBusStructure, error.Code);
      Assert.True(CriticalTranslationErrorClassifier.IsCriticalStructural(error));
      Assert.Empty(model.BusStructure);
    }
  }
}
