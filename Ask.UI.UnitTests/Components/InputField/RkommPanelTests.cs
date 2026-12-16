using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.UI.Components.InputField.Controls;
using Ask.UI.Controls.ExecutorControls.TestsControls;
using Ask.UI.Controls.ProtocolNew;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Components.InputField;

[Collection(nameof(WpfApplicationCollection))]
public sealed class RkommPanelTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task NewPanelUsesExistingBusSelectionAndRequiresPointsAndResistance() =>
    wpf.RunAsync(VerifyPanelAsync, TimeSpan.FromSeconds(20));

  private static async Task VerifyPanelAsync()
  {
    var dictionaries = Application.Current.Resources.MergedDictionaries;
    var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
    dictionaries.Add(resources);
    try
    {
      var panel = new RkommConnectionControl();
      var protocol = Assert.IsType<ProtocolUI>(panel.FindName("ProtocolSelfCheckControl"));
      var input = Assert.IsType<Ask.UI.Components.InputField.InputField>(protocol.ContentView);
      Assert.True(input.UseMeasurementPointCards);
      Assert.True(input.UseModeParameterCard);
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

      var legacy = Assert.IsType<BusInput>(input.FindName("BusGroupSelector"));
      var segments = Assert.IsType<Border>(input.FindName("BusGroupSegments"));
      Assert.Equal(Visibility.Collapsed, legacy.Visibility);
      Assert.Equal(Visibility.Visible, segments.Visibility);
      var options = Assert.IsType<UniformGrid>(segments.Child).Children.OfType<RadioButton>().ToArray();
      Assert.Equal(Enum.GetValues<SwitchingBusNew>(), options.Select(button => (SwitchingBusNew)button.Tag));

      foreach (var button in options)
      {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal((SwitchingBusNew)button.Tag, input.GetPairBus());
        Assert.Same(button, Assert.Single(options.Where(option => option.IsChecked == true)));

        input.Measure(new Size(input.Width, 600));
        input.Arrange(new Rect(0, 0, input.Width, 600));
        input.UpdateLayout();
        Assert.True(button.ActualWidth >= 55);
        var content = Assert.IsType<StackPanel>(button.Content);
        var label = Assert.IsType<TextBlock>(content.Children[0]);
        var check = Assert.IsType<System.Windows.Shapes.Path>(content.Children[1]);
        Assert.Equal(Visibility.Visible, check.Visibility);
        var gap = check.TranslatePoint(new Point(), content).X -
          label.TranslatePoint(new Point(label.ActualWidth, 0), content).X;
        Assert.True(gap >= 4.9, $"Label and check gap was {gap} DIP.");
      }

      legacy.IsExecuting = true;
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.All(options, button => Assert.False(button.IsEnabled));
      options[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
      Assert.Equal(SwitchingBusNew.AB4, input.GetPairBus());

      var resistance = Assert.IsType<ElectricalInput>(input.FindName("ElectricalTextBox"));
      resistance.Text = string.Empty;
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.False(protocol.CanStartWithCurrentInputs);
      resistance.Text = "0.1";
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.True(protocol.CanStartWithCurrentInputs);

      Assert.IsType<PointInput>(input.FindName("LastPointTextBox")).Text = string.Empty;
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.False(protocol.CanStartWithCurrentInputs);
    }
    finally
    {
      dictionaries.Remove(resources);
    }
  }
}
