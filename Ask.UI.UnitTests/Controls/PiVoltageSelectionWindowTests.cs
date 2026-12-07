using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.UI.Windows;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls;

public sealed class PiVoltageSelectionWindowTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void ArrowsNavigateAndEnterConfirmsOnlyAfterSelection(bool confirmWithMouseButton)
  {
    OnSta(() =>
    {
      var window = CreateWindow();
      var result = RunDialog(window, (list, confirm) =>
      {
        Assert.Equal(-1, list.SelectedIndex);
        Assert.False(confirm.IsEnabled);
        Assert.Null(window.SelectedVoltage);
        Press(window, Key.Enter);
        Assert.True(window.IsVisible);

        Press(window, Key.Down);
        Assert.Equal(0, list.SelectedIndex);
        Assert.True(confirm.IsEnabled);
        Press(window, Key.Down);
        Press(window, Key.Down);
        Press(window, Key.Down);
        Assert.Equal(2, list.SelectedIndex);
        Press(window, Key.Up);
        Assert.Equal(1, list.SelectedIndex);
        list.UpdateLayout();
        var row = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(1));
        Assert.Equal("372 В", System.Windows.Automation.AutomationProperties.GetName(row));
        var marker = Assert.IsType<TextBlock>(row.Template.FindName("SelectionMark", row));
        Assert.Equal(Visibility.Visible, marker.Visibility);
        Assert.Null(window.SelectedVoltage);

        if (confirmWithMouseButton)
          confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, confirm));
        else
          Press(window, Key.Enter);
      });
      Assert.True(result);
      Assert.Equal(372d, window.SelectedVoltage);
    });
  }

  [Fact]
  public void EscapeClosesWithoutConfirmingHighlightedOption()
  {
    OnSta(() =>
    {
      var window = CreateWindow();
      var result = RunDialog(window, (list, _) =>
      {
        Press(window, Key.Up);
        Assert.Equal(0, list.SelectedIndex);
        Press(window, Key.Escape);
      });
      Assert.False(result);
      Assert.Null(window.SelectedVoltage);
    });
  }

  [Fact]
  public void CloseButtonDoesNotConfirmHighlightedVoltage()
  {
    OnSta(() =>
    {
      var window = CreateWindow();
      var result = RunDialog(window, (_, _) =>
      {
        Press(window, Key.Down);
        var close = Assert.IsType<Button>(window.FindName("CloseButton"));
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, close));
      });
      Assert.False(result);
      Assert.Null(window.SelectedVoltage);
    });
  }

  [Theory]
  [InlineData("light", true)]
  [InlineData("dark", false)]
  public void ThemeKeepsTheShellAndVoltageRowsReadable(string theme, bool light) => OnSta(() =>
  {
    var window = CreateWindow();
    window.Resources.MergedDictionaries.Add(new ResourceDictionary
    {
      Source = new Uri($"/UI;component/Resources/Theme/{theme}.custom.xaml", UriKind.Relative),
    });

    RunDialog(window, (list, confirm) =>
    {
      list.UpdateLayout();
      var shell = Assert.IsType<Border>(window.FindName("DialogCard"));
      var header = Assert.IsType<Border>(window.FindName("TitleBar"));
      var row = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(0));

      double shellLuminance = Luminance(shell.Background);
      double rowLuminance = Luminance(row.Background);
      Assert.Equal(light, shellLuminance > 0.5);
      Assert.Equal(light, rowLuminance > 0.5);
      Assert.True(Contrast(header.Background, window.Foreground) >= 4.5);
      Assert.True(Contrast(shell.Background, window.Foreground) >= 4.5);
      Assert.True(Contrast(row.Background, row.Foreground) >= 4.5);
      Assert.True(confirm.FontSize >= 16);
      Press(window, Key.Down);
      Assert.True(Contrast(row.Background, row.Foreground) >= 4.5);
    });
  });

  private static double Contrast(Brush first, Brush second)
  {
    double a = Luminance(first);
    double b = Luminance(second);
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

  private static PiVoltageSelectionWindow CreateWindow() => new(new PiVoltageOptions(438, new[] { 372d, 250d }))
  {
    ShowActivated = false
  };

  private static bool? RunDialog(PiVoltageSelectionWindow window, Action<ListBox, Button> interact)
  {
    ExceptionDispatchInfo? failure = null;
    window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
    {
      try
      {
        interact((ListBox)window.FindName("VoltageList"), (Button)window.FindName("ConfirmButton"));
      }
      catch (Exception exception)
      {
        failure = ExceptionDispatchInfo.Capture(exception);
      }
      finally
      {
        if (window.IsVisible)
          window.Close();
      }
    }));

    bool? result = window.ShowDialog();
    failure?.Throw();
    return result;
  }

  private static void Press(Window window, Key key)
  {
    var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key)
    {
      RoutedEvent = Keyboard.PreviewKeyDownEvent
    };
    window.RaiseEvent(args);
    Assert.True(args.Handled);
  }

  private static void OnSta(Action run)
  {
    ExceptionDispatchInfo? failure = null;
    var thread = new Thread(() =>
    {
      try { run(); }
      catch (Exception exception) { failure = ExceptionDispatchInfo.Capture(exception); }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    failure?.Throw();
  }
}
