using Ask.UI.Controls.ExecutorControls.SelfControl;
using Ask.UI.Controls.ProtocolNew;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Components.InputField;

[Collection(nameof(WpfApplicationCollection))]
public sealed class SystemSelfPanelTests(WpfApplicationFixture wpf)
{
  [Fact]
  public Task FullSystemCheckUsesSharedPanelAndNeedsNoDeviceSelection() =>
    wpf.RunAsync(async () =>
    {
      var dictionaries = Application.Current.Resources.MergedDictionaries;
      var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
      dictionaries.Add(resources);
      try
      {
        var view = new SystemSelfControl();
        var protocol = Assert.IsType<ProtocolUI>(view.FindName("ProtocolUI"));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        Assert.Equal("self-control-system", protocol.DockedProtocolWorkspaceKey);
        Assert.True(protocol.UseMetrologyExecutionButtonStyle);
        Assert.True(protocol.CanStartWithCurrentInputs);
        var card = Assert.IsType<Border>(protocol.ContentView);
        var sections = Assert.IsType<StackPanel>(card.Child);
        var header = Assert.IsType<Border>(sections.Children[0]);
        var title = Assert.Single(Assert.IsType<StackPanel>(header.Child).Children.OfType<TextBlock>());
        var description = Assert.Single(Assert.IsType<Grid>(sections.Children[1]).Children.OfType<TextBlock>());
        Assert.NotEmpty(title.Text);
        Assert.NotEmpty(description.Text);
        Assert.Equal(20d, title.FontSize);
        Assert.Equal(18d, description.FontSize);
        Assert.Equal(TextWrapping.Wrap, description.TextWrapping);
      }
      finally
      {
        dictionaries.Remove(resources);
      }
    }, TimeSpan.FromSeconds(20));
}
