using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Device.Runtime.Device;
using Ask.UI.Components.DeviceSelectorPanel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Components.InputField;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ModuleSelfPanelTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task DeviceSelectionKeepsSelfTestTypeRestrictedToAdmins() =>
    wpf.RunAsync(VerifyPanelAsync, TimeSpan.FromSeconds(20));

  private static async Task VerifyPanelAsync()
  {
    var dictionaries = Application.Current.Resources.MergedDictionaries;
    var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
    var previousAdmin = AdminConfig.GetAdminRights();
    dictionaries.Add(resources);
    try
    {
      AdminConfig.SetAdminRights(false);
      var panel = new DeviceSelectorPanel(loadConfiguredDevices: false) { Width = 472 };
      var device = Assert.IsType<ChoiceDevice>(panel.FindName("RelayData"));
      var checkType = Assert.IsType<ChoiceDevice>(panel.FindName("PartData"));
      var selected = new B5108 { Id = 1, Number = 2 };
      device.ItemsSource = new[] { selected };
      device.DisplayFields = ["Power supply 1.2"];
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

      Assert.False(panel.HasSelectedDevice);
      Assert.Equal(Visibility.Collapsed, panel.SelfControlPartSelectionVisibility);
      Assert.NotEmpty(device.Placeholder);
      Assert.Equal(device.Placeholder, device.SelectedDisplayText);

      Assert.Equal(18d, Assert.IsType<TextBlock>(panel.FindName("RelayDataLabel")).FontSize);
      var options = Assert.IsType<ListView>(device.FindName("deviceList"));
      var itemLabel = Assert.IsType<TextBlock>(options.ItemTemplate.LoadContent());
      Assert.Equal(18d, itemLabel.FontSize);
      Assert.Equal(TextWrapping.Wrap, itemLabel.TextWrapping);
      Assert.Equal(18d, Assert.IsType<TextBlock>(device.FindName("SelectedLabel")).FontSize);
      options.SelectedIndex = 0;
      Assert.True(panel.HasSelectedDevice);
      Assert.Same(selected, panel.GetSelectedRelayDeviceByTypeSafe());
      Assert.Equal(DeviceType.PowerSupply, panel.GetSelectedRelayDeviceType());
      Assert.Equal("Power supply 1.2", device.SelectedDisplayText);
      Assert.Equal(Visibility.Collapsed, panel.SelfControlPartSelectionVisibility);

      AdminConfig.SetAdminRights(true);
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.Equal(Visibility.Visible, panel.SelfControlPartSelectionVisibility);
      Assert.NotNull(panel.GetSelectedSelfControlEnumUntypedSafe());
      panel.Measure(new Size(472, 600));
      panel.Arrange(new Rect(0, 0, 472, 600));
      panel.UpdateLayout();
      Assert.Equal(device.ActualWidth, checkType.ActualWidth);
      Assert.True(device.ActualWidth >= 230);
      Assert.True(device.ActualHeight >= 44);
      Assert.IsType<ToggleButton>(device.FindName("toggleButton")).ApplyTemplate();

      device.SelectedItem = null!;
      Assert.False(panel.HasSelectedDevice);
      Assert.Equal(Visibility.Collapsed, panel.SelfControlPartSelectionVisibility);
      Assert.Equal(device.Placeholder, device.SelectedDisplayText);
    }
    finally
    {
      AdminConfig.SetAdminRights(previousAdmin);
      dictionaries.Remove(resources);
    }
  }
}
