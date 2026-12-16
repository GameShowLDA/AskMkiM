using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.UI.Controls.ProtocolNew;
using Ask.UI.Features.ProtocolNew.Hotkeys;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ProtocolNew;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolUIEscapeTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public Task EscapeCancelsRunOnFirstPressEvenWithHiddenControls(bool autoHide, bool duringPreparation) =>
    wpf.RunAsync(() => VerifyAsync(autoHide, duringPreparation), TimeSpan.FromSeconds(30));

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public Task StopButtonAndEscapeTakePriorityOverProtocolOutput(bool mouse) =>
    wpf.RunAsync(() => VerifyAsync(autoHide: true, duringPreparation: false, underLoad: true, mouse: mouse),
      TimeSpan.FromSeconds(30));

  private static async Task VerifyAsync(bool autoHide, bool duringPreparation, bool underLoad = false, bool mouse = false)
  {
    var dictionaries = Application.Current.Resources.MergedDictionaries;
    var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
    var previousExecution = ExecutionConfig.GetExecutionModelSnapshot();
    var previousPrint = ProtocolConfig.GetPrintProtocol();
    var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
    var allowCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? run = null;
    dictionaries.Add(resources);
    try
    {
      ExecutionConfig.SetIdleMode(true);
      ProtocolConfig.SetPrintProtocol(false);
      var protocol = new ProtocolUI
      {
        AutoHideInputPanelDuringExecution = autoHide,
        UseMetrologyExecutionButtonStyle = mouse
      };
      async Task SimulateOperation(CancellationToken token)
      {
        entered.TrySetResult(token);
        await allowCompletion.Task;
        token.ThrowIfCancellationRequested();
      }

      var controller = new ProtocolHotkeyController((IProtocolHotkeyContext)protocol);
      KeyEventArgs Escape() => new(InputManager.Current.PrimaryKeyboardDevice, new TestSource(), 0, Key.Escape)
        { RoutedEvent = Keyboard.PreviewKeyDownEvent };
      var idleKey = Escape();
      controller.HandleKeyDown(protocol, idleKey, ModifierKeys.None);
      Assert.False(idleKey.Handled);

      protocol.SetSettings(new ActionSettings
      {
        CheckType = CheckType.SelfTest,
        CheckPower = false,
        PreActionDelegate = duringPreparation ? SimulateOperation : null,
        StartDelegate = (_, _, _, _, token) => duringPreparation ? Task.CompletedTask : SimulateOperation(token)
      });
      run = protocol.StartAsync();
      var cancellationToken = await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
      if (!mouse) protocol.SetNonVisibleAllButton();

      void Stop()
      {
        if (mouse)
        {
          protocol.StopButtonTop.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, protocol.StopButtonTop));
        }
        else
        {
          var key = Escape();
          controller.HandleKeyDown(protocol, key, ModifierKeys.None);
          Assert.True(key.Handled);
        }
        Assert.True(cancellationToken.IsCancellationRequested);
      }

      if (underLoad)
      {
        var points = Enumerable.Range(1, 350).Select(point => new ShowMessageModel { Header = $"Point {point}" }).ToArray();
        var producer = Task.Factory.StartNew(() => points.Select(point => protocol.protocolTextBox.AppendLineAsync(point)).ToArray(),
          CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        Assert.True(producer.Wait(TimeSpan.FromSeconds(3)), "Queueing protocol output must not wait for the UI.");
        var queued = producer.GetAwaiter().GetResult();
        await protocol.Dispatcher.InvokeAsync(() =>
        {
          Assert.All(queued, line => Assert.False(line.IsCompleted));
          Stop();
        }, DispatcherPriority.Input);
        await Task.WhenAll(queued);
      }
      else
      {
        Stop();
      }
      Assert.False(run.IsCompleted);
      Assert.Equal(Visibility.Visible, protocol.StoppingNotice.Visibility);

      var repeatedStop = Escape();
      controller.HandleKeyDown(protocol, repeatedStop, ModifierKeys.None);
      Assert.False(repeatedStop.Handled);
      allowCompletion.TrySetResult();
      await run.WaitAsync(TimeSpan.FromSeconds(10));
      Assert.False(protocol.IsTopMenuVisible);
      Assert.Equal(Visibility.Collapsed, protocol.StoppingNotice.Visibility);
    }
    finally
    {
      allowCompletion.TrySetResult();
      if (run != null)
        await run.WaitAsync(TimeSpan.FromSeconds(10));
      await ExecutionConfig.SetExecutionModel(previousExecution);
      ProtocolConfig.SetPrintProtocol(previousPrint);
      dictionaries.Remove(resources);
    }
  }

  private sealed class TestSource : PresentationSource
  {
    public override Visual RootVisual { get; set; } = null!;
    public override bool IsDisposed => false;
    protected override CompositionTarget GetCompositionTargetCore() => null!;
  }
}
