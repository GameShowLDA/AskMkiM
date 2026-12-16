using Ask.Core.Shared.Metadata.Enums.RoleEnums;

namespace Ask.Core.Shared.DTO.Settings;

public sealed class RoleSettingsDto
{
  public RoleType Role { get; set; }
  public string Section { get; set; } = string.Empty;
  public string Payload { get; set; } = string.Empty;
}
