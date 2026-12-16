using Message;
using Message.Icon;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls;

public sealed class MessageBoxThemeTests
{
  [Theory]
  [InlineData("dark", "#212A36", "#F0EBF5", "#7453A6", "#4E3D61", "#4D5B70")]
  [InlineData("light", "#F2EDF5", "#2C2532", "#704C9B", "#665073", "#B7AFBD")]
  public void QuestionDialogUsesCurrentThemePalette(
    string theme,
    string cardColor,
    string textColor,
    string accentColor,
    string headerColor,
    string borderColor) => RunInSta(() =>
  {
    var window = new MessageBoxCustom(MessageBoxButton.YesNo, MessageBoxImage.Question);
    window.Resources.MergedDictionaries.Add(new ResourceDictionary
    {
      Source = new Uri($"/UI;component/Resources/Theme/{theme}.xaml", UriKind.Relative),
    });

    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

    var card = Assert.IsType<Border>(window.FindName("BorderWin"));
    var headerPanel = Assert.IsType<Border>(window.FindName("TopPanel"));
    var message = Assert.IsType<TextBlock>(window.FindName("MessageText"));
    var iconContainer = Assert.IsType<StackPanel>(window.FindName("IconContainer"));
    var question = Assert.IsType<QuestionIcon>(Assert.Single(iconContainer.Children));

    Assert.Equal(ToColor(cardColor), Assert.IsType<SolidColorBrush>(card.Background).Color);
    Assert.Equal(ToColor(borderColor), Assert.IsType<SolidColorBrush>(card.BorderBrush).Color);
    Assert.Equal(ToColor(headerColor), Assert.IsType<SolidColorBrush>(headerPanel.Background).Color);
    Assert.Equal(ToColor(textColor), Assert.IsType<SolidColorBrush>(message.Foreground).Color);
    Assert.Equal(ToColor(accentColor), Assert.IsType<SolidColorBrush>(question.CircleColor).Color);
  });

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void DiagramKeepsColumnsAndScrollsWithoutMovingActions(bool veryWide) => RunInSta(() =>
  {
    var window = new MessageBoxCustom(MessageBoxButton.YesNoCancel, MessageBoxImage.Question)
    {
      ShowActivated = false
    };
    var message = Assert.IsType<TextBlock>(window.FindName("MessageText"));
    string line = "\u2502  " + new string('\u2500', veryWide ? 240 : 62) + "  \u2502";
    message.Text = string.Join(Environment.NewLine, Enumerable.Repeat(line, 140));
    try
    {
      ((Window)window).Show();
      window.UpdateLayout();
      var scroll = Assert.IsType<ScrollViewer>(window.FindName("MessageScroll"));
      var actions = Assert.IsType<Border>(window.FindName("ActionsPanel"));

      Assert.Equal("Consolas", message.FontFamily.Source);
      Assert.Equal(TextWrapping.NoWrap, message.TextWrapping);
      Assert.True(window.ActualWidth > Math.Min(560, window.MaxWidth) - 1);
      Assert.True(window.ActualHeight <= window.MaxHeight + 1);
      Assert.True(scroll.ScrollableHeight > 0);
      Assert.Equal(ScrollBarVisibility.Auto, scroll.HorizontalScrollBarVisibility);
      if (veryWide)
        Assert.True(scroll.ScrollableWidth > 0);

      Point actionsBefore = actions.TranslatePoint(new Point(), window);
      Assert.InRange(actionsBefore.Y + actions.ActualHeight, 0, window.ActualHeight);
      Assert.True(Assert.IsType<Button>(window.FindName("YesButton")).IsVisible);
      scroll.ScrollToBottom();
      window.UpdateLayout();
      Assert.True(scroll.VerticalOffset > 0);
      Assert.Equal(actionsBefore, actions.TranslatePoint(new Point(), window));
    }
    finally
    {
      window.Close();
    }
  });

  [Fact]
  public void ShortTextKeepsNormalWrapping() => RunInSta(() =>
  {
    var window = new MessageBoxCustom(MessageBoxButton.OK, MessageBoxImage.None)
    {
      ShowActivated = false
    };
    var message = Assert.IsType<TextBlock>(window.FindName("MessageText"));
    message.Text = "Continue?";
    try
    {
      ((Window)window).Show();
      window.UpdateLayout();
      var scroll = Assert.IsType<ScrollViewer>(window.FindName("MessageScroll"));
      Assert.Equal(TextWrapping.Wrap, message.TextWrapping);
      Assert.Equal(0, scroll.ScrollableHeight);
      Assert.Equal(0, scroll.ScrollableWidth);
    }
    finally
    {
      window.Close();
    }
  });

  [Fact]
  public void TallDialogCentersUsingItsFinalSize() => RunInSta(() =>
  {
    Rect screen = SystemParameters.WorkArea;
    var owner = new Window
    {
      ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
      Left = screen.Left + 24, Top = screen.Top + 24, Width = 320, Height = 220
    };
    owner.Show();
    try
    {
      var dialog = new MessageBoxCustom(MessageBoxButton.YesNoCancel, MessageBoxImage.Question)
      {
        Owner = owner, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
      };
      var message = Assert.IsType<TextBlock>(dialog.FindName("MessageText"));
      message.Text = string.Join(Environment.NewLine, Enumerable.Repeat("\u2502" + new string('\u2500', 80), 140));
      bool rendered = false;
      dialog.ContentRendered += (_, _) => rendered = true;
      try
      {
        ((Window)dialog).Show();
        dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.True(rendered);
        Assert.InRange(Math.Abs(dialog.Left + dialog.ActualWidth / 2 - (screen.Left + screen.Width / 2)), 0, 2);
        Assert.InRange(Math.Abs(dialog.Top + dialog.ActualHeight / 2 - (screen.Top + screen.Height / 2)), 0, 2);
      }
      finally { dialog.Close(); }
    }
    finally { owner.Close(); }
  });

  private static Color ToColor(string value) =>
    (Color)ColorConverter.ConvertFromString(value);

  private static void RunInSta(Action action)
  {
    Exception? exception = null;
    var thread = new Thread(() =>
    {
      try
      {
        action();
      }
      catch (Exception error)
      {
        exception = error;
      }
    }) { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
    if (exception != null)
    {
      throw new InvalidOperationException("Проверка темы диалога завершилась ошибкой.", exception);
    }
  }
}
