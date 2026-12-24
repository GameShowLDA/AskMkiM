using Ask.Core.Shared.DTO.Devices.PowerSourceModule;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using System.Windows.Controls;
using UI.Controls.Settings.DeviceConfig.Controls;
using UI.Controls.Settings.DeviceConfig.DeviceManager;

namespace Ask.UI.UnitTests.Controls.Settings.DeviceConfig;

[Collection(nameof(WpfApplicationCollection))]
public sealed class DeviceModuleOrderingTests(WpfApplicationFixture wpf)
{
  /// <summary>
  /// Verifies the visible order for initial loading and subsequent additions, independently per group.
  /// </summary>
  [Fact]
  public Task AddDevice_OrdersVisibleModulesByNumericNumber()
    => wpf.RunAsync(() =>
    {
      var manager = new DeviceManagerControl();
      foreach (int number in new[] { 6, 4, 5, 2, 3, 7, 8, 15, 10 })
      {
        manager.AddDevice(new RelaySwitchModuleDto
        {
          Id = 100 - number,
          Number = number,
          Name = "MKR"
        });
      }

      manager.AddDevice(new PowerSourceModuleDto { Number = 12, Name = "Source" });
      manager.AddDevice(new PowerSourceModuleDto { Number = 3, Name = "Source" });

      AssertOrder(manager, "RelaySwitchModuleControl", 2, 3, 4, 5, 6, 7, 8, 10, 15);
      AssertOrder(manager, "PowerSourceModuleControl", 3, 12);

      manager.AddDevice(new RelaySwitchModuleDto { Number = 1, Name = "MKR" });
      AssertOrder(manager, "RelaySwitchModuleControl", 1, 2, 3, 4, 5, 6, 7, 8, 10, 15);
      AssertOrder(manager, "PowerSourceModuleControl", 3, 12);
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(15));

  /// <summary>
  /// Verifies the list stays sorted when the configuration is reloaded after editing or removing a module.
  /// </summary>
  [Fact]
  public Task ClearAndReload_OrdersChangedModuleNumbers()
    => wpf.RunAsync(() =>
    {
      var manager = new DeviceManagerControl();
      var first = new RelaySwitchModuleDto { Number = 6 };
      var second = new RelaySwitchModuleDto { Number = 3 };
      var third = new RelaySwitchModuleDto { Number = 10 };
      foreach (var module in new[] { first, second, third })
      {
        manager.AddDevice(module);
      }

      AssertOrder(manager, "RelaySwitchModuleControl", 3, 6, 10);

      manager.ClearDevice(first);
      first.Number = 12;
      manager.AddDevice(first);
      manager.AddDevice(third);
      AssertOrder(manager, "RelaySwitchModuleControl", 10, 12);

      var list = (DeviceListControl)manager.FindName("RelaySwitchModuleControl");
      list.Devices.Remove(list.Devices.Single(wrapper => ReferenceEquals(wrapper.Device, third)));
      AssertOrder(manager, "RelaySwitchModuleControl", 12);
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(15));

  /// <summary>
  /// Checks the actual WPF items and the backing UI collection.
  /// </summary>
  private static void AssertOrder(DeviceManagerControl manager, string groupName, params int[] expected)
  {
    var group = (DeviceListControl)manager.FindName(groupName);
    var items = (ItemsControl)group.FindName("DeviceList");

    Assert.Equal(expected, group.Devices.Select(wrapper => wrapper.Device.Number));
    Assert.Equal(expected, items.Items.Cast<DeviceWrapper>().Select(wrapper => wrapper.Device.Number));
  }
}
