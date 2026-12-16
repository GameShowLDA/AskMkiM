using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Validation;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Validation;

public class CkCommandValidatorTests
{
  [Theory]
  [InlineData("20 ВШ *2Ш:999*", true, false)]
  [InlineData("20 ВШ *2Ш:1* *2Ш:999*", true, true)]
  [InlineData("20 ВШ *4Ш:1*", false, false)]
  [InlineData("20 ВШ *2Ш:999*\n25 ВШ *2Ш:1*", true, true)]
  [InlineData("", false, true)]
  public void AnalyzeSource_OnlyResolvedExplicitTwoBusRackForbidsCk(
    string vsh, bool invalidRack, bool ckForbidden)
  {
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer();
    var diagnostics = analyzer.AnalyzeSource($"10 ОК TEST\n15 РМ Х1/1=1.1.1\n{vsh}\n30 СК\n40 КЦ");
    Assert.Equal(invalidRack, diagnostics.Any(d => d.Code == nameof(ErrorCode.Vsh_InvalidRackNumber)));
    Assert.Equal(ckForbidden, diagnostics.Any(d => d.Code == nameof(ErrorCode.Ck_ForbiddenForTwoBusStructure)));
  }

  [Theory]
  [InlineData(1, true)]
  [InlineData(0, false)]
  [InlineData(-1, false)]
  public void ValidateVshCompatibility_RequiresResolvedTwoBusStand(int standCount, bool forbidden)
  {
    var ck = new CkCommandModel { CommandNumber = "30", StartLineNumber = 3 };
    var vsh = new VshCommandModel
    {
      CommandNumber = "20",
      StartLineNumber = 2,
      BusStructure =
      {
        [BusStructureEnum.Type.Bus2] = standCount switch { 1 => [1], -1 => [null], _ => [] },
      },
    };

    CkCommandValidator.ValidateVshCompatibility([vsh, ck]);

    Assert.Equal(forbidden, ck.Errors.Any(error => error.Code == ErrorCode.Ck_ForbiddenForTwoBusStructure));
  }

  [Fact(DisplayName = "СК валидатор: ВШ 4Ш допускает команду СК")]
  public void ValidateVshCompatibility_WithFourBusStructure_DoesNotAddCkError()
  {
    var ck = new CkCommandModel
    {
      CommandNumber = "30",
      StartLineNumber = 3
    };

    var models = new List<BaseCommandModel>
    {
      new VshCommandModel
      {
        CommandNumber = "20",
        StartLineNumber = 2,
        BusStructure = new Dictionary<BusStructureEnum.Type, List<int?>>
        {
          { BusStructureEnum.Type.Bus4, new List<int?>() }
        }
      },
      ck
    };

    CkCommandValidator.ValidateVshCompatibility(models);

    Assert.DoesNotContain(ck.Errors, error => error.Code == ErrorCode.Ck_ForbiddenForTwoBusStructure);
  }
}
