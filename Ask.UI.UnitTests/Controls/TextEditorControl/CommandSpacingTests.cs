using Ask.Core.Services.Config.Base;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using ICSharpCode.AvalonEdit;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Rendering;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using global::UI.Controls.TextEditorControl;

namespace Ask.UI.UnitTests.Controls.TextEditorControl;

public sealed class CommandSpacingTests
{
  private const string Source = """
    { пояснение до первой команды }
    10 ОК ТЕСТ
    20 ЦУ Проверить
       продолжение
    { блок
    70 БП 310
    }
    30 ПР Ом<10 *X1/1*
    """;

  [Theory]
  [InlineData(14)]
  [InlineData(24)]
  public void EditorAddsOnlyTheChosenGapAndKeepsTextOffsets(double fontSize)
  {
    RunInSta(() =>
    {
      var editor = new TextEditor { Text = Source, FontSize = fontSize, WordWrap = true };
      var view = editor.TextArea.TextView;
      var spacing = new CommandSpacingGenerator();
      view.ElementGenerators.Add(spacing);
      var window = new Window { Content = editor, Width = 760, Height = 520, Opacity = 0,
        ShowInTaskbar = false, ShowActivated = false };
      try
      {
        window.Show();
        var normal = Measure(0);
        foreach (int halfLines in new[] { 1, 2, 3, 0 })
        {
          var current = Measure(halfLines);
          for (int line = 1; line <= editor.Document.LineCount; line++)
          {
            double expected = line is 2 or 7 ? view.DefaultLineHeight * halfLines / 2 : 0;
            Assert.InRange(current[line] - normal[line], expected - 0.6, expected + 0.6);
            var visual = view.GetVisualLine(line);
            Assert.NotNull(visual);
            Assert.Equal(0, visual!.GetRelativeOffset(visual.GetVisualColumn(0)));
            var start = visual.GetTextLineVisualYPosition(visual.TextLines[0], VisualYPosition.TextTop);
            Assert.InRange(start - visual.VisualTop, -0.6, 0.6);
            var lastCaret = visual.GetNextCaretPosition(visual.VisualLength + 1,
              System.Windows.Documents.LogicalDirection.Backward,
              ICSharpCode.AvalonEdit.Document.CaretPositioningMode.Normal, false);
            Assert.Equal(editor.Document.GetLineByNumber(line).Length, visual.GetRelativeOffset(lastCaret));
          }
          Assert.Equal(Source, editor.Text);
          Assert.Equal(8, editor.Document.LineCount);
        }

        Dictionary<int, double> Measure(int halfLines)
        {
          spacing.Update(editor.Document, halfLines);
          view.Redraw();
          window.UpdateLayout();
          view.EnsureVisualLines();
          return view.VisualLines.ToDictionary(
            line => line.FirstDocumentLine.LineNumber, line => line.Height);
        }
      }
      finally { window.Close(); }
    });
  }

  [Fact]
  public void ChangedSettingUpdatesBothOpenSourceEditorsAndDoesNotAffectOtherFiles()
  {
    RunInSta(() =>
    {
      var original = UserInterfaceConfig.GetParameterModel().GetAwaiter().GetResult();
      var settings = UserInterfaceConfig.GetParameterModel().GetAwaiter().GetResult();
      var panel = new StackPanel();
      var editors = new[] { FileType.PK, FileType.PKW, FileType.None }.Select(fileType =>
      {
        var control = new global::UI.Controls.TextEditorControl.TextEditorUI(fileType) { Height = 220 };
        control.SetLiveDiagnosticsEnabled(false);
        var editor = Assert.IsType<TextEditor>(control.FindName("textEditor"));
        editor.Text = "10 ОК ТЕСТ\n20 ЦУ Проверить";
        panel.Children.Add(control);
        return editor;
      }).ToArray();
      var window = new Window { Content = panel, Width = 600, Height = 700, Opacity = 0,
        ShowInTaskbar = false, ShowActivated = false };

      try
      {
        settings.CommandSpacing = 0;
        UserInterfaceConfig.SetUserInterfaceModel(settings).GetAwaiter().GetResult();
        window.Show();
        var before = Measure();
        settings.CommandSpacing = 2;
        UserInterfaceConfig.SetUserInterfaceModel(settings).GetAwaiter().GetResult();
        var after = Measure();
        for (int i = 0; i < editors.Length; i++)
        {
          var expected = i == 2 ? 0 : editors[i].TextArea.TextView.DefaultLineHeight;
          Assert.InRange(after[i] - before[i], expected - 0.6, expected + 0.6);
          Assert.Equal("10 ОК ТЕСТ\n20 ЦУ Проверить", editors[i].Text);
        }
        editors[0].FontSize += 6;
        var zoomed = Measure();
        settings.CommandSpacing = 0;
        UserInterfaceConfig.SetUserInterfaceModel(settings).GetAwaiter().GetResult();
        double zoomedGap = zoomed[0] - Measure()[0];
        double zoomedLineHeight = editors[0].TextArea.TextView.DefaultLineHeight;
        Assert.InRange(zoomedGap, zoomedLineHeight - 0.6, zoomedLineHeight + 0.6);
        editors[0].FontSize -= 6;
        settings.CommandSpacing = 4;
        UserInterfaceConfig.SetUserInterfaceModel(settings).GetAwaiter().GetResult();
        Assert.Equal(before, Measure());
      }
      finally
      {
        window.Close();
        UserInterfaceConfig.SetUserInterfaceModel(original).GetAwaiter().GetResult();
      }

      double[] Measure()
      {
        window.UpdateLayout();
        return editors.Select(editor =>
        {
          var view = editor.TextArea.TextView;
          view.EnsureVisualLines();
          return view.GetVisualLine(1)!.Height;
        }).ToArray();
      }
    });
  }

  private static void RunInSta(Action action)
  {
    Exception? failure = null;
    var thread = new Thread(() =>
    {
      try { action(); }
      catch (Exception error) { failure = error; }
      finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
    if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
  }
}
