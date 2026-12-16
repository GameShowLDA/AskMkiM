using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services;
using Ask.UI.ThirdParty.Docking.Integration.ExecutionWorkspace;
using AvalonDock;
using AvalonDock.Layout;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using UI.Controls.Runner;

namespace Ask.UI.UnitTests.Controls.ExecutionWorkspace;

public sealed class RunnerWorkspaceLayoutPersistenceTests
{
  [Fact]
  public void Restore_ImportsLegacyPairOnceAndKeepsFiles() => Run((storage, directory) =>
  {
    var path = LegacyPath(directory, RoleType.Developer);
    var legacy = new ExecutionWorkspaceControl();
    SetProtocolHeight(legacy, 7);
    legacy.SaveLayout(path);

    var json = File.ReadAllBytes(path);
    var displayPath = FloatingWindowPlacementStore.GetCompanionPath(path);
    var display = File.ReadAllBytes(displayPath);
    var workspace = new ExecutionWorkspaceControl();
    var persistence = new RunnerWorkspaceLayoutPersistence(storage, directory);
    persistence.Restore(RoleType.Developer, workspace);

    Assert.Equal(7d, GetProtocolHeight(workspace));
    var imported = Assert.IsType<UiLayoutData>(storage.Read("runner", RoleType.Developer));
    Assert.Equal(json, imported.LayoutJson);
    Assert.Equal(display, imported.DisplayXml);
    Assert.Equal(json, File.ReadAllBytes(path));
    Assert.Equal(display, File.ReadAllBytes(displayPath));

    SetProtocolHeight(legacy, 9);
    legacy.SaveLayout(path);
    var reopened = new ExecutionWorkspaceControl();
    persistence.Restore(RoleType.Developer, reopened);
    Assert.Equal(7d, GetProtocolHeight(reopened));
  });

  [Fact]
  public void Save_SeparatesRolesAndResetDoesNotReimportLegacy() => Run((storage, directory) =>
  {
    var persistence = new RunnerWorkspaceLayoutPersistence(storage, directory);
    var workspace = new ExecutionWorkspaceControl();
    SetProtocolHeight(workspace, 5);
    persistence.Save(RoleType.Root, workspace);
    SetProtocolHeight(workspace, 7);
    persistence.Save(RoleType.Developer, workspace);
    var path = LegacyPath(directory, RoleType.Administrator);
    workspace.SaveLayout(path);

    // Reset while no executor is open, even before this role's first legacy import.
    persistence.Reset(RoleType.Administrator);
    var reopened = new ExecutionWorkspaceControl();
    persistence.Restore(RoleType.Administrator, reopened);
    Assert.Equal(3d, GetProtocolHeight(reopened));
    Assert.True(File.Exists(path));
    var reset = Assert.IsType<UiLayoutData>(storage.Read("runner", RoleType.Administrator));
    Assert.Null(reset.LayoutJson);
    Assert.Null(reset.DisplayXml);

    persistence.Restore(RoleType.Root, reopened);
    Assert.Equal(5d, GetProtocolHeight(reopened));
    persistence.Restore(RoleType.Developer, reopened);
    Assert.Equal(7d, GetProtocolHeight(reopened));

    SetProtocolHeight(reopened, 8);
    persistence.Save(RoleType.Administrator, reopened);
    Assert.NotNull(storage.Read("runner", RoleType.Administrator)?.DisplayXml);
    reopened.ResetLayout();
    persistence.Restore(RoleType.Administrator, reopened);
    Assert.Equal(8d, GetProtocolHeight(reopened));
  });

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Restore_DamagedLayoutUsesDefaults(bool inDatabase) => Run((storage, directory) =>
  {
    var path = LegacyPath(directory, RoleType.Developer);
    var workspace = new ExecutionWorkspaceControl();
    if (inDatabase)
    {
      SetProtocolHeight(workspace, 7);
      workspace.SaveLayout(path);
      storage.Save("runner", RoleType.Developer, new UiLayoutData("broken"u8.ToArray(), null));
    }
    else
    {
      File.WriteAllText(path, "broken");
    }

    var persistence = new RunnerWorkspaceLayoutPersistence(storage, directory);
    persistence.Restore(RoleType.Developer, workspace);
    Assert.Equal(3d, GetProtocolHeight(workspace));
    if (!inDatabase)
      Assert.Null(storage.Read("runner", RoleType.Developer));
  });

  [Fact]
  public void Restore_MalformedDisplayDoesNotDiscardValidLayout() => Run((storage, directory) =>
  {
    var path = LegacyPath(directory, RoleType.Developer);
    var workspace = new ExecutionWorkspaceControl();
    SetProtocolHeight(workspace, 6);
    workspace.SaveLayout(path);
    File.WriteAllText(FloatingWindowPlacementStore.GetCompanionPath(path), "broken");

    var reopened = new ExecutionWorkspaceControl();
    new RunnerWorkspaceLayoutPersistence(storage, directory).Restore(RoleType.Developer, reopened);
    Assert.Equal(6d, GetProtocolHeight(reopened));
  });

  private static string LegacyPath(string directory, RoleType role) =>
    Path.Combine(directory, $"{role}.avalondock.json");

  private static LayoutAnchorablePane GetProtocolPane(ExecutionWorkspaceControl workspace) =>
    ((DockingManager)((Grid)workspace.Content).Children[0]).Layout.Descendents()
      .OfType<LayoutAnchorablePane>()
      .Single(pane => pane.Children.Any(child => child.ContentId == "runner.protocol"));

  private static double GetProtocolHeight(ExecutionWorkspaceControl workspace) =>
    GetProtocolPane(workspace).DockHeight.Value;

  private static void SetProtocolHeight(ExecutionWorkspaceControl workspace, double height) =>
    GetProtocolPane(workspace).DockHeight = new GridLength(height, GridUnitType.Star);

  private static void Run(Action<UiLayoutStorage, string> action)
  {
    var directory = Directory.CreateTempSubdirectory("askmkim-runner-layout-");
    var path = Path.Combine(directory.FullName, "app.db");
    var connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
    try
    {
      const string migration = "20261210100000_AddUiLayouts";
      // Simulate an existing migration history so EF runs only the layout migration.
      using (var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
               .UseSqlite(connectionString).Options))
      {
        context.Database.ExecuteSqlRaw("""
          CREATE TABLE "__EFMigrationsHistory" (MigrationId TEXT PRIMARY KEY, ProductVersion TEXT NOT NULL);
          """);
        foreach (var applied in context.Database.GetMigrations().TakeWhile(id => id != migration))
        {
          context.Database.ExecuteSqlInterpolated($"""
            INSERT INTO "__EFMigrationsHistory" VALUES ({applied}, '9.0.4');
            """);
        }
        context.GetService<IMigrator>().Migrate(migration);
      }

      Exception? failure = null;
      var thread = new Thread(() =>
      {
        try { action(new UiLayoutStorage(path), directory.FullName); }
        catch (Exception exception) { failure = exception; }
      }) { IsBackground = true };
      thread.SetApartmentState(ApartmentState.STA);
      thread.Start();
      Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Runner workspace test timed out");
      if (failure != null)
        ExceptionDispatchInfo.Capture(failure).Throw();
    }
    finally
    {
      SqliteConnection.ClearAllPools();
      directory.Delete(recursive: true);
    }
  }
}
