using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Features.ProtocolNew.Execution;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ProtocolNew;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolUIFinalizationTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public Task BoardShowsProgressAndArchiveFailuresWithoutBlockingTheProtocol(bool archiveFails) =>
    wpf.RunAsync(() => VerifyAsync(archiveFails), TimeSpan.FromSeconds(15));

  private static async Task VerifyAsync(bool archiveFails)
  {
    var dictionaries = Application.Current.Resources.MergedDictionaries;
    var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
    dictionaries.Add(resources);
    try
    {
      var protocol = new ProtocolUI();
      var board = Assert.IsType<Border>(protocol.FindName("FinalizationBoard"));
      var progress = Assert.IsType<ProgressBar>(protocol.FindName("FinalizationProgress"));
      var text = Assert.IsType<TextBlock>(protocol.FindName("FinalizationStatusText"));
      var list = Assert.IsType<Ask.UI.Components.ProtocolListBox.ProtocolListBoxUI>(protocol.FindName("protocolTextBox"));
      Assert.True(list.PreferDrawingRenderer);
      Assert.Equal(Visibility.Collapsed, board.Visibility);

      protocol.SetFinalizationStage(ExecutionFinalizationStage.Finishing);
      string finishing = text.Text;
      protocol.SetFinalizationStage(ExecutionFinalizationStage.CollectingProtocol);
      string collecting = text.Text;
      Assert.NotEqual(finishing, collecting);

      var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var save = ExecutionFinalizer.SaveArchiveWithStatusAsync(() =>
      {
        protocol.SetFinalizationStage(ExecutionFinalizationStage.SavingArchive);
        return saved.Task;
      }, protocol.SetFinalizationStage);
      await Dispatcher.Yield(DispatcherPriority.Background);
      Assert.False(save.IsCompleted);
      Assert.Equal(Visibility.Visible, board.Visibility);
      Assert.Equal(Visibility.Visible, progress.Visibility);
      Assert.True(progress.IsIndeterminate);
      Assert.NotEqual(collecting, text.Text);
      Assert.False(board.IsHitTestVisible);
      Assert.True(list.IsHitTestVisible);
      Assert.Equal(Visibility.Visible, list.Visibility);

      if (archiveFails)
      {
        saved.SetException(new IOException("write failed"));
        await Assert.ThrowsAsync<IOException>(() => save);
        Assert.Equal(Visibility.Visible, board.Visibility);
        Assert.Equal(Visibility.Collapsed, progress.Visibility);
        Assert.NotEqual(collecting, text.Text);
        protocol.SetFinalizationStage(ExecutionFinalizationStage.None);
      }
      else
      {
        saved.SetResult();
        await save;
      }
      Assert.Equal(Visibility.Collapsed, board.Visibility);
    }
    finally
    {
      dictionaries.Remove(resources);
    }
  }
}
