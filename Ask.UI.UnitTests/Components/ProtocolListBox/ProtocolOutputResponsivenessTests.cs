using Ask.Core.Shared.DTO.Protocol;
using Ask.UI.Components.ProtocolListBox;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Components.ProtocolListBox;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolOutputResponsivenessTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task InputRunsBeforeQueuedProtocolLines() =>
    wpf.RunAsync(async () =>
    {
      var protocol = new ProtocolListBoxUI();
      var messages = Enumerable.Range(1, 350).Select(index => new ShowMessageModel { Header = $"Point {index}" }).ToArray();

      // Wait only for the producer to enqueue, not for the dispatcher to display the lines.
      var producer = Task.Factory.StartNew(() => messages.Select(message => protocol.AppendLineAsync(message)).ToArray(),
        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
      Assert.True(producer.Wait(TimeSpan.FromSeconds(3)), "Queueing protocol output must not wait for the UI.");
      var queued = producer.GetAwaiter().GetResult();

      await protocol.Dispatcher.InvokeAsync(() => Assert.Empty(protocol.GetMessagesSnapshot()), DispatcherPriority.Input);
      await Task.WhenAll(queued);
      Assert.Equal(messages, protocol.GetMessagesSnapshot());
    }, TimeSpan.FromSeconds(15));

  [Fact]
  public Task ReplacingProgressTailKeepsEarlierErrorsAndRemovesTailMarkers() =>
    wpf.RunAsync(async () =>
    {
      var protocol = new ProtocolListBoxUI();
      var retained = new ShowMessageModel { Header = "Retained error", Status = ShowMessageModel.MessageType.Error };
      await protocol.AppendLineAsync(retained);
      await protocol.AppendLineAsync(new ShowMessageModel { Header = "Removed error", Status = ShowMessageModel.MessageType.Error });
      await protocol.AppendLineAsync(new ShowMessageModel { Header = "Old progress" });

      var producer = Task.Factory.StartNew(() => protocol.RemoveLastLinesAsync(2),
        CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
      Assert.True(producer.Wait(TimeSpan.FromSeconds(3)), "Queueing a tail update must not wait for the UI.");
      var removal = producer.GetAwaiter().GetResult();
      await protocol.Dispatcher.InvokeAsync(() => Assert.Equal(3, protocol.GetMessagesSnapshot().Count), DispatcherPriority.Input);
      Assert.Equal(2, await removal);
      await protocol.AppendLineAsync(new ShowMessageModel { Header = "New progress" });

      Assert.Equal(new[] { "Retained error", "New progress" }, protocol.GetMessagesSnapshot().Select(message => message.Header));
      protocol.NavigateToErrorOverviewLine(1);
      Assert.Same(retained, Assert.IsType<ProtocolDisplayItem>(protocol.ProtocolListBox.SelectedItem).Message);
    }, TimeSpan.FromSeconds(15));
}
