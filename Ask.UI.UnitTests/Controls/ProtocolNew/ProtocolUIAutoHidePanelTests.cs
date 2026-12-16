using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.UI.Controls.ExecutorControls.MetrologyControls;
using Ask.UI.Controls.ExecutorControls.SelfControl;
using Ask.UI.Controls.ExecutorControls.TestsControls;
using Ask.UI.Controls.ProtocolNew;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ProtocolNew;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolUIAutoHidePanelTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData("metrology", true, false)]
  [InlineData("cross-test", true, true)]
  [InlineData("system-self-test", true, false)]
  [InlineData("legacy", false, false)]
  public Task PanelAndToolbarFollowTheExecutionLifecycle(string mode, bool autoHide, bool abort) =>
    wpf.RunAsync(() => VerifyAsync(mode, autoHide, abort), TimeSpan.FromSeconds(30));

  private static async Task VerifyAsync(string mode, bool autoHide, bool abort)
  {
    var dictionaries = Application.Current.Resources.MergedDictionaries;
    var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
    var previousExecution = ExecutionConfig.GetExecutionModelSnapshot();
    var previousPrint = ProtocolConfig.GetPrintProtocol();
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? run = null;
    dictionaries.Add(resources);
    try
    {
      ExecutionConfig.SetIdleMode(true);
      ProtocolConfig.SetPrintProtocol(false);
      var protocol = mode switch
      {
        "metrology" => (ProtocolUI)new KcMetrologyControl().FindName("ProtocolUI"),
        "cross-test" => (ProtocolUI)new CrossConnectionControl().FindName("ProtocolSelfCheckControl"),
        "system-self-test" => (ProtocolUI)new SystemSelfControl().FindName("ProtocolUI"),
        _ => new ProtocolUI()
      };

      Assert.Equal(autoHide, protocol.AutoHideInputPanelDuringExecution);
      Assert.Equal(mode == "metrology", protocol.IsMetrologyPanel);
      protocol.CanStartWithCurrentInputs = true;
      protocol.BeforeStartAsync = () => Task.FromResult(true);
      protocol.SetSettings(new ActionSettings
      {
        CheckType = CheckType.SelfTest,
        CheckPower = false,
        StartDelegate = async (_, _, _, _, token) =>
        {
          entered.TrySetResult();
          await finish.Task.WaitAsync(token);
        }
      });
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      var panel = Assert.IsType<Border>(protocol.FindName("MenuButton"));
      var toolbar = Assert.IsType<Grid>(protocol.FindName("TopMenuButton"));
      Assert.Equal(Visibility.Visible, panel.Visibility);
      Assert.Equal(Visibility.Collapsed, toolbar.Visibility);

      run = protocol.StartAsync();
      await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.Equal(autoHide ? Visibility.Collapsed : Visibility.Visible, panel.Visibility);
      Assert.Equal(autoHide ? Visibility.Visible : Visibility.Collapsed, toolbar.Visibility);
      if (autoHide)
      {
        Assert.Equal(Visibility.Visible, ((Button)protocol.FindName("PauseButtonTop")).Visibility);
        Assert.Equal(Visibility.Visible, ((Button)protocol.FindName("StopButtonTop")).Visibility);
        protocol.ShowButtonsOnPause();
        Assert.Equal(Visibility.Collapsed, panel.Visibility);
        Assert.Equal(Visibility.Visible, ((Button)protocol.FindName("ContinueButtonTop")).Visibility);
      }

      if (abort)
        await protocol.AbortExecution().WaitAsync(TimeSpan.FromSeconds(10));
      else
        finish.TrySetResult();
      await run.WaitAsync(TimeSpan.FromSeconds(10));
      await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
      Assert.Equal(Visibility.Visible, panel.Visibility);
      Assert.Equal(Visibility.Collapsed, toolbar.Visibility);
      Assert.Equal(Visibility.Visible, ((Button)protocol.FindName("StartButton")).Visibility);
    }
    finally
    {
      finish.TrySetResult();
      if (run != null)
        await run.WaitAsync(TimeSpan.FromSeconds(10));
      await ExecutionConfig.SetExecutionModel(previousExecution);
      ProtocolConfig.SetPrintProtocol(previousPrint);
      dictionaries.Remove(resources);
    }
  }
}
