using Ask.Core.Shared.DTO.Devices.ChassisManager;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Device.Runtime.Device;
using System.IO;
using System.Text.Json;
using UI.Controls.Settings.Configuration;

namespace Ask.UI.UnitTests;

public sealed class RelayBusConfigurationTests
{
  [Theory]
  [InlineData("AB1", "AB2", SwitchingBusNew.AB1)]
  [InlineData("AB3", "AB4", SwitchingBusNew.AB3)]
  public void LegacyConfiguration_OnlyBusTypeIsAuthoritative(string busType, string duplicate, SwitchingBusNew expected)
  {
    var json = $$"""
      {
        "Version": 4,
        "Chassis": [{ "Number": 1, "DeviceClass": "{{typeof(ManagerChassis).FullName}}" }],
        "RelaySwitchModules": [{
          "NumberChassis": 1, "Number": 2,
          "DeviceClass": "{{typeof(ModuleRelayControl).FullName}}",
          "PointCount": 350, "BusType": "{{busType}}", "SupportedBusPairs": "{{duplicate}}"
        }]
      }
      """;
    var config = DeviceConfigurationService.ParseConfigurationFile(json);
    DeviceConfigurationService.ValidateImportedConfiguration(config);
    var relay = Assert.Single(config.RelaySwitchModules);
    Assert.Equal(expected, relay.BusType);
    Assert.DoesNotContain("SupportedBusPairs", JsonSerializer.Serialize(relay));
    relay.BusType = (SwitchingBusNew)0;
    Assert.Throws<InvalidDataException>(() => DeviceConfigurationService.ValidateImportedConfiguration(config));
  }
}
