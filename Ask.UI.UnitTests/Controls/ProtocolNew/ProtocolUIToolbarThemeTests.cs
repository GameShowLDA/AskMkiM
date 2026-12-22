using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Shared.Components.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ProtocolNew;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolUIToolbarThemeTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData("")]
  [InlineData(".custom")]
  public Task ToolbarRemainsReadableAfterSwitchingTheme(string suffix) =>
    wpf.RunAsync(async () =>
    {
      var dictionaries = Application.Current.Resources.MergedDictionaries;
      var styles = new ResourceDictionary
      {
        Source = new Uri("/UI;component/Style.xaml", UriKind.Relative)
      };
      dictionaries.Add(styles);
      ResourceDictionary? theme = null;
      Window? host = null;
      try
      {
        // Construct once; changing resources must update the existing control.
        var protocol = new ProtocolUI(true) { Header = "Test.asktrace" };
        var toolbar = Assert.IsType<Grid>(protocol.FindName("TopMenuButton"));
        var background = Assert.IsType<Border>(protocol.FindName("ExecutionToolbarBackground"));
        var header = Assert.IsType<TextBlock>(protocol.FindName("headerFile"));
        var mode = Assert.IsType<TextBlock>(protocol.FindName("ExecutionModeLabel"));
        var settings = Assert.IsType<Button>(protocol.FindName("ExecutionSettingsButtonTop"));
        var gear = Assert.IsType<SettingsGearIcon>(settings.Content);
        var pauseButton = Assert.IsType<Button>(protocol.FindName("PauseButtonTop"));
        var pause = Assert.IsType<PauseIcon>(pauseButton.Content);
        host = new Window { Content = protocol, Width = 1000, Height = 600,
          ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        host.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        toolbar.Visibility = Visibility.Visible;
        settings.Visibility = Visibility.Visible;
        pauseButton.Visibility = Visibility.Visible;
        settings.ApplyTemplate();
        pauseButton.ApplyTemplate();
        foreach (var name in new[] { "dark", "light", "dark" })
        {
          if (theme != null) dictionaries.Remove(theme);
          theme = new ResourceDictionary
          {
            Source = new Uri($"/UI;component/Resources/Theme/{name}{suffix}.xaml", UriKind.Relative)
          };
          dictionaries.Add(theme);
          settings.Visibility = Visibility.Visible;
          pauseButton.Visibility = Visibility.Visible;
          host.UpdateLayout();
          await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
          Assert.Equal(name == "light", Luminance(background.Background) > 0.5);
          Assert.Equal("Test.asktrace", header.Text);
          Assert.False(string.IsNullOrWhiteSpace(mode.Text));
          Assert.True(Contrast(background.Background, header.Foreground) >= 4.5);
          Assert.True(Contrast(background.Background, mode.Foreground) >= 4.5);
          Assert.True(Contrast(background.Background, gear.Foreground) >= 3, $"Gear contrast in {name}{suffix}: {background.Background} / {gear.Foreground}");
          var gearPath = Assert.Single(VisualDescendants<System.Windows.Shapes.Path>(gear));
          Assert.True(Contrast(background.Background, gearPath.Fill) >= 3);
          var rectangles = VisualDescendants<Rectangle>(pause).ToArray();
          Assert.Equal(2, rectangles.Length);
          Assert.All(rectangles, part => Assert.True(Contrast(background.Background, part.Fill) >= 3));
        }
      }
      finally
      {
        host?.Close();
        if (theme != null) dictionaries.Remove(theme);
        dictionaries.Remove(styles);
      }
    }, TimeSpan.FromSeconds(30));

  private static IEnumerable<T> VisualDescendants<T>(DependencyObject root) where T : DependencyObject
  {
    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
    {
      var child = VisualTreeHelper.GetChild(root, i);
      if (child is T match) yield return match;
      foreach (var descendant in VisualDescendants<T>(child)) yield return descendant;
    }
  }

  private static double Contrast(Brush first, Brush second)
  {
    double a = Luminance(first), b = Luminance(second);
    return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
  }

  private static double Luminance(Brush brush)
  {
    var color = Assert.IsType<SolidColorBrush>(brush).Color;
    static double Linear(byte channel)
    {
      double value = channel / 255d;
      return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
    return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
  }
}
