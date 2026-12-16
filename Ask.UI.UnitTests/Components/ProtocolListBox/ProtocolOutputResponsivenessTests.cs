using Ask.Core.Shared.DTO.Protocol;
using Ask.UI.Components.ProtocolListBox;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Components.ProtocolListBox;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolOutputResponsivenessTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task ThemedWorkerMessagesDoNotWaitForDispatcherPerLine() =>
    wpf.RunAsync(() =>
    {
      var resources = System.Windows.Application.Current.Resources;
      const string key = "TestsProtocolHeaderForeground";
      object? previous = resources.Contains(key) ? resources[key] : null;
      var expected = System.Windows.Media.Colors.MediumPurple;
      try
      {
        resources[key] = new System.Windows.Media.SolidColorBrush(expected);
        ShowMessageModel.RefreshThemePalette();
        var worker = Task.Factory.StartNew(() => Enumerable.Range(0, 500)
          .Select(i => new ShowMessageModel($"Sample {i}").HeaderColor).ToArray(),
          CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        Assert.True(worker.Wait(TimeSpan.FromSeconds(3)), "Color lookup must not dispatch from each worker row.");
        Assert.All(worker.Result, color => Assert.Equal(expected, color));
      }
      finally
      {
        if (previous != null) resources[key] = previous;
        else resources.Remove(key);
        ShowMessageModel.RefreshThemePalette();
      }
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(12));

  [Fact]
  public void OnlyOrdinaryOutputCanBeDeferred()
  {
    var ordinary = new ShowMessageModel("measurement");
    Assert.True(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, false, false, false));
    Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, true, false, false, false));
    Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, true, false, false));
    Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, false, true, false));
    Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, false, false, true));
    ordinary.IsStepModeCheckpoint = true;
    Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, false, false, false));
    ordinary.IsStepModeCheckpoint = false;
    foreach (var status in new[] { ShowMessageModel.MessageType.Command, ShowMessageModel.MessageType.Error, ShowMessageModel.MessageType.NoResponse })
    {
      ordinary.Status = status;
      Assert.False(Ask.UI.Controls.ProtocolNew.ProtocolUI.CanDeferProtocolOutput(ordinary, false, false, false, false));
    }
  }

  [Fact]
  public void AppendedRowsPublishOneResetAndKeepTheirIdentityAndOrder()
  {
    var display = new ProtocolDisplayCollection();
    var previous = ProtocolDisplayItem.CreateLine(new ShowMessageModel("previous"), false);
    display.Add(previous);
    var next = Enumerable.Range(0, 128)
      .Select(index => ProtocolDisplayItem.CreateLine(new ShowMessageModel($"new {index}"), false)).ToArray();
    var notifications = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
    display.CollectionChanged += (_, args) =>
    {
      Assert.Equal(1, display.AppendResetStart);
      notifications.Add(args.Action);
    };
    display.BeginAppendBatch();
    foreach (var item in next) display.Add(item);
    Assert.Empty(notifications);
    display.EndAppendBatch();
    Assert.Equal(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, Assert.Single(notifications));
    Assert.Equal(next.Prepend(previous), display);
  }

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
  public Task BufferedOutputYieldsToInputAndRemainsInSnapshots() =>
    wpf.RunAsync(async () =>
    {
      var protocol = new ProtocolListBoxUI();
      var messages = Enumerable.Range(1, 300)
        .Select(index => new ShowMessageModel { Header = $"Row {index}" }).ToArray();

      foreach (var message in messages)
        Assert.True(protocol.AppendExecutionLineAsync(message, false, true, false).IsCompletedSuccessfully);

      await protocol.Dispatcher.InvokeAsync(() =>
      {
        Assert.Empty(protocol.DisplayItems);
        Assert.Equal(messages, protocol.GetMessagesSnapshot());
        Assert.Equal(messages.Length - 1, protocol.GetLastLineNumber());
      }, DispatcherPriority.Input);

      var checkpoint = new ShowMessageModel { Header = "Checkpoint", Status = ShowMessageModel.MessageType.Error };
      await protocol.AppendExecutionLineAsync(checkpoint, false, false, false);
      Assert.Equal(messages.Append(checkpoint), protocol.GetMessagesSnapshot());
      Assert.Equal(messages.Append(checkpoint), protocol.DisplayItems.Select(item => item.Message));
    }, TimeSpan.FromSeconds(15));

  [Fact]
  public Task PendingProgressReplacementAndClearPreserveFifo() =>
    wpf.RunAsync(async () =>
    {
      var protocol = new ProtocolListBoxUI();
      var first = new ShowMessageModel { Header = "First" };
      var oldProgress = new ShowMessageModel { Header = "10%", CanBeDeleted = true };
      var latestProgress = new ShowMessageModel { Header = "50%", CanBeDeleted = true };
      await protocol.AppendExecutionLineAsync(first, false, true, false);
      await protocol.AppendExecutionLineAsync(oldProgress, false, true, false);
      await protocol.AppendExecutionLineAsync(latestProgress, false, true, true);
      Assert.Equal(new[] { first, latestProgress }, protocol.GetMessagesSnapshot());
      Assert.Equal(1, protocol.GetLastLineNumber());
      Assert.Equal(1, await protocol.RemoveLastLinesAsync());
      Assert.Equal(first, Assert.Single(protocol.GetMessagesSnapshot()));
      await protocol.AppendExecutionLineAsync(oldProgress, false, true, false);
      await protocol.ClearAsync();
      Assert.Empty(protocol.GetMessagesSnapshot());
      Assert.Empty(protocol.DisplayItems);
      Assert.Equal(-1, protocol.GetLastLineNumber());
    }, TimeSpan.FromSeconds(15));

  [Fact]
  public Task StreamedRootLogAppendsToExistingDocumentAndResetsForRecycledRow() =>
    wpf.RunAsync(async () =>
    {
      var row = ProtocolDisplayItem.CreateLine(new ShowMessageModel("Measurement"), false);
      var box = new ProtocolServiceLogsBox { LogSource = row };
      var window = new System.Windows.Window
      {
        Content = box, Width = 400, Height = 200, ShowInTaskbar = false,
        ShowActivated = false, Opacity = 0,
      };
      try
      {
        window.Show();
        row.AddServiceLog("[Лог ROOT] 08:00 [INFO] first");
        await box.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var paragraph = box.Document.Blocks.FirstBlock;
        row.AddServiceLog("[Лог ROOT] 08:00 [ERROR] second");
        await box.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Assert.Same(paragraph, box.Document.Blocks.FirstBlock);
        string ReadText() => new System.Windows.Documents.TextRange(
          box.Document.ContentStart, box.Document.ContentEnd).Text;
        Assert.Contains("first", ReadText());
        Assert.Contains("second", ReadText());
        var other = ProtocolDisplayItem.CreateLine(new ShowMessageModel("Recycled row"), false);
        other.AddServiceLog("fresh");
        box.LogSource = other;
        await box.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Assert.DoesNotContain("first", ReadText());
        Assert.Contains("fresh", ReadText());
      }
      finally { window.Close(); }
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
