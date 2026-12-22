using Ask.Core.Shared.Metadata.Enums.DeviceEnums;

namespace Ask.Core.Shared.DTO.Devices.Base;

/// <summary>
/// DTO устройства с независимым набором доступных пар шин.
/// У МКР этот набор определяется только его BusType.
/// </summary>
public class BusConfigurableDeviceDto : AttachableDeviceDto
{
  /// <summary>
  /// Получает или задаёт пары структурных шин, доступные устройству.
  /// </summary>
  public SupportedBusPairs SupportedBusPairs { get; set; }
}
