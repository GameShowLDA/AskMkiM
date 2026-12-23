using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.UI.Controls.ProtocolNew;
using Message;
using System.Windows;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ProtocolNew;

[Collection(nameof(WpfApplicationCollection))]
public sealed class ProtocolUICuConfirmationTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public Task CuWaitHidesRepeatAndAllowsContinueOnBothPanels(bool top) =>
    wpf.RunAsync(async () =>
    {
      var dictionaries = Application.Current.Resources.MergedDictionaries;
      var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
      dictionaries.Add(resources);
      try
      {
        var protocol = new ProtocolUI(top);
        string suffix = top ? "Top" : "";
        var hotkeys = (IProtocolHotkeyContext)protocol;
        var wait = protocol.WaitForCuResumeAsync();
        Assert.False(wait.IsCompleted);
        Assert.Equal(Visibility.Collapsed, ((UIElement)protocol.FindName("RepeatButton" + suffix)).Visibility);
        Assert.Equal(Visibility.Visible, ((UIElement)protocol.FindName("ContinueButton" + suffix)).Visibility);
        Assert.Equal(Visibility.Visible, ((UIElement)protocol.FindName("StopButton" + suffix)).Visibility);
        Assert.False(hotkeys.CanRepeat);
        Assert.True(hotkeys.CanContinue);

        protocol.UpdateStepButtonsForCurrentState(true);
        Assert.False(hotkeys.CanRepeat);
        hotkeys.Continue();
        Assert.Equal(UserAction.Continue, await wait.WaitAsync(TimeSpan.FromSeconds(5)));

        // The same panel remains reusable for another rejection.
        var secondWait = protocol.WaitForCuResumeAsync();
        Assert.False(secondWait.IsCompleted);
        Assert.False(hotkeys.CanRepeat);
        protocol.Resume();
        Assert.Equal(UserAction.Continue, await secondWait.WaitAsync(TimeSpan.FromSeconds(5)));

        protocol.ShowInteractiveActionButtons(true);
        Assert.True(hotkeys.CanRepeat); // All other interaction states preserve Repeat.
      }
      finally { dictionaries.Remove(resources); }
    }, TimeSpan.FromSeconds(30));

  [Theory]
  [InlineData(MessageBoxButton.YesNo, Visibility.Collapsed)]
  [InlineData(MessageBoxButton.YesNoCancel, Visibility.Visible)]
  public Task ExistingQuestionDialogShowsOnlyRequestedActions(MessageBoxButton buttons, Visibility cancel) =>
    wpf.RunAsync(() =>
    {
      var window = new MessageBoxCustom(buttons, MessageBoxImage.Question);
      try
      {
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Assert.Equal(Visibility.Visible, ((UIElement)window.FindName("YesButton")).Visibility);
        Assert.Equal(Visibility.Visible, ((UIElement)window.FindName("NoButton")).Visibility);
        Assert.Equal(cancel, ((UIElement)window.FindName("CancelButton")).Visibility);
      }
      finally { window.Close(); }
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(30));
}
