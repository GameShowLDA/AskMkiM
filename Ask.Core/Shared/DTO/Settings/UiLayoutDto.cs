using Ask.Core.Shared.Metadata.Enums.RoleEnums;

namespace Ask.Core.Shared.DTO.Settings;

public sealed class UiLayoutDto
{
  public string Workspace { get; set; } = string.Empty;
  public RoleType Role { get; set; }
  public byte[]? LayoutJson { get; set; }
  public byte[]? DisplayXml { get; set; }
}
