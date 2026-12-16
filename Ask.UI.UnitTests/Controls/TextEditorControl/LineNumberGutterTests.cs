using Ask.Core.Shared.Metadata.Enums.FileEnums;
using ICSharpCode.AvalonEdit.Editing;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using global::UI.Controls.TextEditorControl;

namespace Ask.UI.UnitTests.Controls.TextEditorControl;

public sealed class LineNumberGutterTests
{
  [Theory]
  [InlineData(FileType.PK)]
  [InlineData(FileType.OPKW)]
  public void GutterKeepsEightPixelsBetweenMarginsAndTextAndFollowsBackground(FileType fileType)
  {
    Exception? failure = null;
    var thread = new Thread(() =>
    {
      try
      {
        var control = new TextEditorUI(fileType);
        control.SetLiveDiagnosticsEnabled(false);
        const string source = "10 ОК ТЕСТ";
        control.Text = source;
        var editor = control.TextEditor;
        var margins = editor.TextArea.LeftMargins;
        var strip = Assert.IsType<Border>(margins.Last());
        Assert.Contains(margins, margin => margin is LineNumberMargin);
        Assert.False(strip.IsHitTestVisible);
        var window = new Window { Content = control, Width = 460, Height = 240, Opacity = 0,
          ShowActivated = false, ShowInTaskbar = false };
        try
        {
          window.Show();
          foreach (var background in new[] { Brushes.Black, Brushes.White })
          {
            editor.Background = background;
            window.UpdateLayout();
            Assert.Same(background, strip.Background);
            Assert.Equal(8d, strip.ActualWidth, precision: 3);
            Assert.Equal(0d, strip.TranslatePoint(new Point(8, 0), editor.TextArea.TextView).X, precision: 3);
          }
          editor.ShowLineNumbers = false;
          window.UpdateLayout();
          Assert.Equal(Visibility.Collapsed, strip.Visibility);
          Assert.Equal(source, editor.Text);
        }
        finally { window.Close(); }
      }
      catch (Exception e) { failure = e; }
      finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
    if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
  }
}
