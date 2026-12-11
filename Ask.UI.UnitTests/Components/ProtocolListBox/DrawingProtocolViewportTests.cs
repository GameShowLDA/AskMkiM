using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Protocol;
using Ask.UI.Components.ProtocolListBox;

namespace Ask.UI.UnitTests.Components.ProtocolListBox;

[Collection(nameof(WpfApplicationCollection))]
public sealed class DrawingProtocolViewportTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task DrawingViewStartsAutomaticallyAndFallsBackWithoutLosingRows() => wpf.RunAsync(async () =>
  {
    var control = new ProtocolListBoxUI { PreferDrawingRenderer = true };
    var window = new Window { Content = control, Width = 650, Height = 400, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
    try
    {
      window.Show();
      var row = new ShowMessageModel { Header = "Красный", HeaderColor = Colors.Red,
        Message = "Синий", MessageColor = Colors.Blue, Time = "00:01", TimeColor = Colors.Lime };
      await control.AppendLineAsync(row);
      var list = (ListBox)control.FindName("ProtocolListBox");
      var view = (DrawingProtocolViewport)control.FindName("DrawingViewport");
      Assert.Null(control.FindName("DrawingRendererToggle"));
      await Idle(control);
      Assert.True(control.UsesDrawingRenderer);
      Assert.Null(list.ItemsSource);
      Assert.Equal(1, view.RowsRendered);
      Assert.Same(row, Assert.Single(control.GetMessagesSnapshot()));

      int width = (int)view.ActualWidth, height = (int)view.ActualHeight;
      var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
      image.Render(view);
      var pixels = new byte[checked(width * height * 4)];
      image.CopyPixels(pixels, width * 4, 0);
      bool red = false, blue = false, green = false;
      for (int i = 0; i < pixels.Length; i += 4)
      {
        red |= pixels[i + 2] > 150 && pixels[i + 1] < 65 && pixels[i] < 65;
        green |= pixels[i + 1] > 150 && pixels[i + 2] < 65 && pixels[i] < 65;
        blue |= pixels[i] > 150 && pixels[i + 1] < 65 && pixels[i + 2] < 65;
      }
      Assert.True(red && blue && green, "Expected all three protocol brushes in the drawing.");
      view.SelectAllRows();
      Assert.Equal("Красный:Синий", view.GetSelectedText(m => m.Header + ":" + m.Message));

      // Force an actual rendering exception in WPF, not a manual mode change.
      view.UpdateAppearance(-1);
      await Idle(control);
      Assert.False(control.UsesDrawingRenderer);
      Assert.Same(control.DisplayItems, list.ItemsSource);
      Assert.Same(row, Assert.Single(control.GetMessagesSnapshot()));
      var next = new ShowMessageModel { Header = "Next row" };
      await control.AppendLineAsync(next);
      Assert.Equal(new[] { row, next }, control.GetMessagesSnapshot());
      control.LoadMessages(Enumerable.Range(0, 120)
        .Select(i => new ShowMessageModel { Header = $"Fallback row {i}" }));
      await Idle(control);
      var scrollBar = Assert.IsType<System.Windows.Controls.Primitives.ScrollBar>(
        control.FindName("ProtocolVerticalScrollBar"));
      Assert.True(scrollBar.Maximum > 0);

      window.Content = null;
      await Idle(control);
      window.Content = control;
      await Idle(control);
      Assert.False(control.UsesDrawingRenderer);
    }
    finally { window.Close(); }
  }, TimeSpan.FromSeconds(20));

  [Fact]
  public Task F8RevealAndFoldOperateOnTheSharedCommandGroup() => wpf.RunAsync(async () =>
  {
    bool original = ProtocolConfig.GetCommandHeadersInProtocol();
    var control = new ProtocolListBoxUI { PreferDrawingRenderer = true };
    var window = new Window { Content = control, Width = 650, Height = 400, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
    try
    {
      ProtocolConfig.SetCommandHeadersInProtocol(true);
      window.Show();
      var command = new ShowMessageModel { Header = "30 ПР", Status = ShowMessageModel.MessageType.Command };
      var fault = new ShowMessageModel { Header = "Ошибка", Message = "[ERR]", Status = ShowMessageModel.MessageType.Error };
      await control.AppendLineAsync(command);
      await control.AppendLineAsync(fault);
      await Idle(control);
      var view = (DrawingProtocolViewport)control.FindName("DrawingViewport");
      var header = control.DisplayItems[0];
      Assert.True(header.HasChildItems);
      await control.MoveToLineAsync(0);
      var source = PresentationSource.FromVisual(view)!;
      view.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
        { RoutedEvent = Keyboard.KeyDownEvent });
      await Idle(control);
      Assert.False(header.IsExpanded);
      Assert.Single(control.DisplayItems);
      control.NavigateToErrorOverviewLine(2);
      await Idle(control);
      Assert.True(header.IsExpanded);
      Assert.Equal("Ошибка", view.GetSelectedText(m => m.Header));
      Assert.Equal(new[] { command, fault }, control.GetMessagesSnapshot());
    }
    finally
    {
      ProtocolConfig.SetCommandHeadersInProtocol(original);
      window.Close();
    }
  }, TimeSpan.FromSeconds(20));

  [Fact]
  public Task ReadingOlderRowsKeepsItsAnchorWhileTheLiveTailGrows() => wpf.RunAsync(async () =>
  {
    var control = new ProtocolListBoxUI { PreferDrawingRenderer = true };
    var window = new Window { Content = control, Width = 650, Height = 400, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
    try
    {
      window.Show();
      control.LoadMessages(Enumerable.Range(0, 200)
        .Select(i => new ShowMessageModel { Header = $"Row {i}", Message = "42 Ohm" }));
      var viewport = (DrawingProtocolViewport)control.FindName("DrawingViewport");
      viewport.MoveTo(20);
      await Idle(control);
      int frames = viewport.FramesDrawn;
      for (int i = 0; i < 30; i++)
        await control.AppendExecutionLineAsync(new ShowMessageModel { Header = $"New {i}", Message = "42 Ohm" }, false, true, false);
      await control.FinalizeCurrentCommandGroupAsync();
      await Idle(control);
      Assert.Equal(20, viewport.Top);
      Assert.Equal(frames, viewport.FramesDrawn);
      Assert.Equal(230, control.GetMessagesSnapshot().Count);
      viewport.MoveTo(viewport.MaximumTop, seekEnd: true);
      await Idle(control);
      Assert.True(viewport.Top > 200);
    }
    finally { window.Close(); }
  }, TimeSpan.FromSeconds(20));

  private static Task Idle(FrameworkElement element) =>
    element.Dispatcher.InvokeAsync(() => element.UpdateLayout(), DispatcherPriority.ApplicationIdle).Task;
}
