using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;

namespace Ask.Engine.ControlCommandAnalyser.Model
{
  public sealed class BpCommandModel : BaseCommandModel
  {
    public override string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.BP).DisplayName;

    public string TargetLabel { get; init; } = string.Empty;
  }
}
