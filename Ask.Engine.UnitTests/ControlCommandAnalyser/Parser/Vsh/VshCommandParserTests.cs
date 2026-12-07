using Ask.Core.Services.Translator;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.ComandBody;
using Ask.Engine.ControlCommandAnalyser.Parser.Vsh;
using Ask.Engine.UnitTests.Fixtures;
using System.Text;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Vsh
{
  public class VshCommandParserTests : IClassFixture<VshParserDbFixture>
  {
    public VshCommandParserTests(VshParserDbFixture fixture)
    {
    }

    [Fact]
    public void CanParse_VshMnemonic_ReturnsTrue()
    {
      var parser = new VshCommandParser();

      Assert.True(parser.CanParse(new MnemonicIdentifier("ВШ")));
      Assert.False(parser.CanParse(new MnemonicIdentifier("ПТ")));
    }

    [Fact]
    public void Parse_2BusWithRack_ParsesCorrectly()
    {
      var parser = new VshCommandParser();

      var model = Assert.IsType<VshCommandModel>(
          parser.Parse(
              "30",
              "ВШ",
              1,
              new List<string>
              {
                "30 ВШ *2Ш:1*"
              }));

      Assert.NotNull(model.BusStructure);
      Assert.True(model.BusStructure.ContainsKey(BusStructureEnum.Type.Bus2));
      Assert.Contains(1, model.BusStructure[BusStructureEnum.Type.Bus2]);
    }

    [Fact]
    public void Parse_RackBlocksAndSchemes_ParsesRangesAndChains()
    {
      var parser = new VshCommandParser();

      var model = Assert.IsType<VshCommandModel>(
          parser.Parse(
              "30",
              "ВШ",
              1,
              new List<string>
              {
                "30 ВШ *2Ш:1 *4Ш:3 *КШ:2 (А1,В1:1,5,9,11-16 А2,В2:2,6,10 А3,В3:3,7 А4,В4:4,8 *1,2,3,4*5,6,7*9,10*)*"
              }));

      Assert.Equal(new[] { 1, 5, 9, 11, 12, 13, 14, 15, 16 }, model.RackBlockConnections[1]);
      Assert.Equal(new[] { 2, 6, 10 }, model.RackBlockConnections[2]);
      Assert.Equal(new[] { 3, 7 }, model.RackBlockConnections[3]);
      Assert.Equal(new[] { 4, 8 }, model.RackBlockConnections[4]);
      Assert.Equal(3, model.BlockConnectionSchemes.Count);
      Assert.Equal(new[] { 1, 2, 3, 4 }, model.BlockConnectionSchemes[0]);
      Assert.DoesNotContain(
        model.Errors,
        error => error.Code == Ask.Core.Services.Errors.Models.ErrorCode.Vsh_BlocksFromSameRack);
    }

    [Fact]
    public void Parse_SchemeConnectsBlocksFromSameRack_AddsError()
    {
      var parser = new VshCommandParser();

      var model = Assert.IsType<VshCommandModel>(
        parser.Parse(
          "30",
          "ВШ",
          1,
          new List<string>
          {
            "30 ВШ *КШ:1(А1,В1:1,5 А2,В2:2 *1,5,2*)*"
          }));

      var error = Assert.Single(
        model.Errors,
        error => error.Code == Ask.Core.Services.Errors.Models.ErrorCode.Vsh_BlocksFromSameRack);
      Assert.Equal("1,5,2", error.SourceFragment);
      Assert.Contains("1, 5", error.Description);
    }

    [Fact]
    public void Parse_RackBlocksWithoutScheme_ParsesConnections()
    {
      var parser = new VshCommandParser();

      var model = Assert.IsType<VshCommandModel>(
        parser.Parse("30", "ВШ", 1, new List<string> { "30 ВШ *КШ:1(А1,В1:1)*" }));

      Assert.Equal(new[] { 1 }, model.RackBlockConnections[1]);
      Assert.Empty(model.BlockConnectionSchemes);
      Assert.DoesNotContain(
        model.Errors,
        error => error.Code == Ask.Core.Services.Errors.Models.ErrorCode.Vsh_BlocksFromSameRack);
    }

    [Fact]
    public void CommandBodyBuilder_WithRackBlocksAndSchemes_PreservesExtendedSyntax()
    {
      var model = new VshCommandModel
      {
        BusStructure = new()
        {
          [BusStructureEnum.Type.BusCombined] = new List<int?> { 1 }
        },
        RackBlockConnections = new()
        {
          [1] = new List<int> { 1, 5 },
          [2] = new List<int> { 2 }
        },
        BlockConnectionSchemes = new()
        {
          new List<int> { 1, 2 }
        }
      };

      string source = new VshCommandBodyBuilder()
        .Create(model, new StringBuilder("30 ВШ "))
        .ToString();

      Assert.Equal("30 ВШ *КШ:1(А1,В1:1,5 А2,В2:2 *1,2*)*", source);
    }

    [Fact]
    public void Parse_InvalidRack_AddsError()
    {
      var parser = new VshCommandParser();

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

    [Fact]
    public void Parse_EmptyBody_AddsError()
    {
      var parser = new VshCommandParser();

      var model = Assert.IsType<VshCommandModel>(
          parser.Parse(
              "30",
              "ВШ",
              1,
              new List<string>()));

      Assert.NotEmpty(model.Errors);
    }
  }
}
