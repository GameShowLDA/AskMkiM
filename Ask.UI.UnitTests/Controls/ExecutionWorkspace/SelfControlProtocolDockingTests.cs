using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.UI.Controls.ProtocolNew;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;
using AvalonDock;
using AvalonDock.Layout;
using Microsoft.Data.Sqlite;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ask.UI.UnitTests.Controls.ExecutionWorkspace;

[Collection(nameof(WpfApplicationCollection))]
public sealed class SelfControlProtocolDockingTests(WpfApplicationFixture wpf)
{
  [Theory]
  [InlineData("self-control-module")]
  [InlineData("self-control-system")]
  public Task ProtocolView_UsesTabsAndActivatesTheResult(string key)
    => wpf.RunAsync(() =>
    {
      var dictionaries = Application.Current.Resources.MergedDictionaries;
      var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
      dictionaries.Add(resources);
      var previousRole = RoleAuthorizationConfig.CurrentRole;
      var previousName = RoleAuthorizationConfig.CurrentRoleDisplayName;
      ProtocolUI? protocol = null;
      try
      {
        // No role means no production database layout reads or writes.
        RoleAuthorizationConfig.Clear();
        protocol = new ProtocolUI { DockedProtocolWorkspaceKey = key };
        protocol.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var area = Assert.IsType<Grid>(protocol.FindName("ProtocolArea"));
        var workspace = Assert.Single(area.Children.OfType<ExecutionWorkspaceControl>());
        var dock = GetDock(workspace);
        Assert.True(workspace.IsPaneVisible(ExecutionWorkspacePane.Protocol));
        Assert.False(workspace.IsPaneVisible(ExecutionWorkspacePane.Result));
        Assert.Equal(0, ((ColumnDefinition)protocol.FindName("InspectionProtocolColumn")).Width.Value);

        protocol.ShowInspectionProtocol("Synthetic final protocol");
        Assert.True(workspace.IsPaneVisible(ExecutionWorkspacePane.Result));
        var execution = FindPane(dock, "runner.protocol");
        var result = FindPane(dock, "runner.result");
        Assert.Same(execution.Parent, result.Parent);
        Assert.True(result.IsActive);
        Assert.Same(protocol.FindName("ExecutionProtocolPanel"), execution.Content);
        Assert.Same(protocol.FindName("InspectionProtocolPanel"), result.Content);

        foreach (bool isDark in new[] { false, true })
        {
          workspace.IsDarkTheme = isDark;
          protocol.Measure(new Size(1050, 650));
          protocol.Arrange(new Rect(0, 0, 1050, 650));
          protocol.UpdateLayout();
          Assert.True(workspace.ActualWidth > 200);
          Assert.Equal(isDark, dock.Theme is AvalonDock.Themes.ArcDarkTheme);
          Assert.Same(execution.Parent, result.Parent);
        }

        workspace.ActivatePane(ExecutionWorkspacePane.Protocol);
        Assert.True(execution.IsSelected);
        workspace.ActivatePane(ExecutionWorkspacePane.Result);
        Assert.True(result.IsSelected);
        protocol.ClearInspectionProtocol();
        Assert.False(workspace.IsPaneVisible(ExecutionWorkspacePane.Result));
        Assert.True(execution.IsActive);
      }
      finally
      {
        protocol?.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        if (previousRole.HasValue)
          RoleAuthorizationConfig.SetCurrentRole(previousRole.Value, previousName);
        else
          RoleAuthorizationConfig.Clear();
        dictionaries.Remove(resources);
      }
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(20));

  [Fact]
  public Task SavedLayout_RestoresSplitAndSeparatesRolesAndWorkspaces()
    => wpf.RunAsync(() =>
    {
      var directory = Directory.CreateTempSubdirectory("askmkim-selfcontrol-layout-");
      var database = Path.Combine(directory.FullName, "app.db");
      try
      {
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database }.ToString()))
        {
          connection.Open();
          using var command = connection.CreateCommand();
          command.CommandText = """
            CREATE TABLE UiLayouts (
              Workspace TEXT NOT NULL, Role INTEGER NOT NULL, LayoutJson BLOB NULL, DisplayXml BLOB NULL,
              PRIMARY KEY (Workspace, Role)
            );
            """;
          command.ExecuteNonQuery();
        }

        var storage = new UiLayoutStorage(database);
        var persistence = new SelfControlProtocolLayoutPersistence(storage);
        var workspace = new ExecutionWorkspaceControl(protocolsOnly: true);
        workspace.SetContent(ExecutionWorkspacePane.Protocol, new Border());
        workspace.SetContent(ExecutionWorkspacePane.Result, new Border());
        SplitResult(workspace);
        persistence.Save("self-control-module", RoleType.Developer, workspace);

        var reopened = new ExecutionWorkspaceControl(protocolsOnly: true);
        var originalExecution = new Border();
        var originalResult = new Border();
        reopened.SetContent(ExecutionWorkspacePane.Protocol, originalExecution);
        reopened.SetContent(ExecutionWorkspacePane.Result, originalResult);
        persistence.Restore("self-control-module", RoleType.Developer, reopened);
        var dock = GetDock(reopened);
        Assert.NotSame(FindPane(dock, "runner.protocol").Parent, FindPane(dock, "runner.result").Parent);
        Assert.Same(originalExecution, FindPane(dock, "runner.protocol").Content);
        Assert.Same(originalResult, FindPane(dock, "runner.result").Content);

        reopened.HidePane(ExecutionWorkspacePane.Result);
        persistence.Save("self-control-module", RoleType.Developer, reopened);
        persistence.Restore("self-control-module", RoleType.Developer, reopened);
        Assert.False(reopened.IsPaneVisible(ExecutionWorkspacePane.Result));
        reopened.ShowPane(ExecutionWorkspacePane.Result);
        Assert.NotSame(FindPane(dock, "runner.protocol").Parent, FindPane(dock, "runner.result").Parent);

        persistence.Restore("self-control-system", RoleType.Developer, reopened);
        AssertSameGroup(reopened);
        persistence.Restore("self-control-module", RoleType.Root, reopened);
        AssertSameGroup(reopened);
        storage.Save("self-control-system", RoleType.Root, new UiLayoutData("broken"u8.ToArray(), null));
        persistence.Restore("self-control-system", RoleType.Root, reopened);
        AssertSameGroup(reopened);
      }
      finally
      {
        SqliteConnection.ClearAllPools();
        directory.Delete(recursive: true);
      }
      return Task.CompletedTask;
    }, TimeSpan.FromSeconds(20));

  [Theory]
  [InlineData("self-control-module", false)]
  [InlineData("self-control-system", true)]
  public Task FloatingResult_SuspendsResumesAndClosesWithoutLeavingAnOrphan(string key, bool closeHidden)
    => wpf.RunAsync(async () =>
    {
      var dictionaries = Application.Current.Resources.MergedDictionaries;
      var resources = new ResourceDictionary { Source = new Uri("/UI;component/Style.xaml", UriKind.Relative) };
      dictionaries.Add(resources);
      var previousRole = RoleAuthorizationConfig.CurrentRole;
      var previousName = RoleAuthorizationConfig.CurrentRoleDisplayName;
      var container = new Grid();
      var host = new Window
      {
        Content = container,
        Width = 1050,
        Height = 650,
        ShowActivated = false,
        ShowInTaskbar = false,
        WindowStyle = WindowStyle.ToolWindow
      };
      ProtocolUI? protocol = null;
      try
      {
        RoleAuthorizationConfig.Clear();
        protocol = new ProtocolUI { DockedProtocolWorkspaceKey = key };
        container.Children.Add(protocol);
        host.Show();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        protocol.ShowInspectionProtocol("Synthetic final protocol");
        var dock = GetDock(Assert.Single(((Grid)protocol.FindName("ProtocolArea")).Children.OfType<ExecutionWorkspaceControl>()));
        FindPane(dock, "runner.result").Float();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var floating = Assert.Single(dock.FloatingWindows);
        bool closed = false;
        floating.Closed += (_, _) => closed = true;
        Assert.True(floating.IsVisible);

        protocol.Visibility = Visibility.Collapsed;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.False(floating.IsVisible);
        protocol.Visibility = Visibility.Visible;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(floating.IsVisible);

        if (closeHidden)
        {
          protocol.Visibility = Visibility.Collapsed;
          await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        protocol.CloseDockedProtocolWorkspace();
        container.Children.Remove(protocol);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(closed);
        Assert.Empty(dock.FloatingWindows);
        Assert.DoesNotContain(floating, Application.Current.Windows.Cast<Window>());
        // A delayed completion notification must not re-create a window for the removed tab.
        protocol.ShowInspectionProtocol("Late synthetic result");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Empty(dock.FloatingWindows);

        protocol = new ProtocolUI { DockedProtocolWorkspaceKey = key };
        container.Children.Add(protocol);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        protocol.ShowInspectionProtocol("New tab");
        var reopenedDock = GetDock(Assert.Single(((Grid)protocol.FindName("ProtocolArea")).Children.OfType<ExecutionWorkspaceControl>()));
        FindPane(reopenedDock, "runner.result").Float();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.True(Assert.Single(reopenedDock.FloatingWindows).IsVisible);
        protocol.CloseDockedProtocolWorkspace();
        container.Children.Remove(protocol);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Empty(reopenedDock.FloatingWindows);
      }
      finally
      {
        protocol?.CloseDockedProtocolWorkspace();
        host.Close();
        if (previousRole.HasValue)
          RoleAuthorizationConfig.SetCurrentRole(previousRole.Value, previousName);
        else
          RoleAuthorizationConfig.Clear();
        dictionaries.Remove(resources);
      }
    }, TimeSpan.FromSeconds(30));


  private static DockingManager GetDock(ExecutionWorkspaceControl workspace) =>
    Assert.IsType<DockingManager>(Assert.Single(Assert.IsType<Grid>(workspace.Content).Children));

  private static LayoutAnchorable FindPane(DockingManager manager, string id) =>
    manager.Layout.Descendents().OfType<LayoutAnchorable>().Single(pane => pane.ContentId == id);

  private static void SplitResult(ExecutionWorkspaceControl workspace)
  {
    var dock = GetDock(workspace);
    var result = FindPane(dock, "runner.result");
    var originalPane = Assert.IsType<LayoutAnchorablePane>(result.Parent);
    originalPane.Children.Remove(result);
    var right = new LayoutAnchorablePane { DockWidth = new GridLength(1, GridUnitType.Star) };
    right.Children.Add(result);
    dock.Layout.RootPanel.Children.Add(right);
  }

  private static void AssertSameGroup(ExecutionWorkspaceControl workspace)
  {
    var dock = GetDock(workspace);
    Assert.Same(FindPane(dock, "runner.protocol").Parent, FindPane(dock, "runner.result").Parent);
    Assert.Equal(2, dock.Layout.Descendents().OfType<LayoutAnchorable>().Count());
  }
}
