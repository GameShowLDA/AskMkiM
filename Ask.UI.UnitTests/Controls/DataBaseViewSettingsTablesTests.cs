using System.Collections;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows.Controls;
using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UI.Controls.AdminPanel;

namespace Ask.UI.UnitTests.Controls;

public sealed class DataBaseViewSettingsTablesTests
{
  [Fact]
  public void ExistingSettingsTables_AppearInAdminListAndAreReadOnly()
  {
    Exception? failure = null;
    var thread = new Thread(() =>
    {
      try
      {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var context = new AppDbContext(
          new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();

        // Seed through SQLite with the same types and keys used by existing installations.
        var roleJson = """{"Language":"ru"}""";
        var layoutJson = Encoding.UTF8.GetBytes("""{"height":3}""");
        var displayXml = Encoding.UTF8.GetBytes("<Display />");
        context.Database.ExecuteSqlInterpolated($"""
          INSERT INTO RoleSettings (Role, Section, Payload) VALUES (3, 'interface', {roleJson});
          INSERT INTO UiLayouts (Workspace, Role, LayoutJson, DisplayXml) VALUES ('runner', 3, {layoutJson}, {displayXml});
          """);

        var view = new DataBaseView(context);
        var tables = Assert.IsType<ListBox>(view.FindName("TablesList"));
        var content = Assert.IsType<ContentControl>(view.FindName("TableContent"));
        var roleGrid = SelectGrid("RoleSettings");
        var roles = Assert.IsAssignableFrom<IList>(roleGrid.ItemsSource);
        var row = Assert.IsType<RoleSettingsDto>(Assert.Single(roles.Cast<object>()));
        Assert.Equal(RoleType.Developer, row.Role);
        Assert.Equal("interface", row.Section);
        Assert.True(roleGrid.IsReadOnly);

        var layoutsGrid = SelectGrid("UiLayouts");
        Assert.True(layoutsGrid.IsReadOnly);
        var layout = Assert.Single(layoutsGrid.ItemsSource.Cast<object>());
        Assert.Equal("""{"height":3}""", layout.GetType().GetProperty("LayoutJson")!.GetValue(layout));
        Assert.Equal("<Display />", layout.GetType().GetProperty("DisplayXml")!.GetValue(layout));

        Assert.False(SelectGrid("UserInterface").IsReadOnly);
        Assert.Empty(context.ChangeTracker.Entries<RoleSettingsDto>());
        Assert.Empty(context.ChangeTracker.Entries<UiLayoutDto>());

        DataGrid SelectGrid(string name)
        {
          tables.SelectedItem = tables.Items.Cast<object>()
            .Single(item => string.Equals(name, item.GetType().GetProperty("Name")!.GetValue(item)));
          var table = Assert.IsType<DatabaseTableView>(content.Content);
          return Assert.IsType<DataGrid>(table.FindName("Grid"));
        }
      }
      catch (Exception exception)
      {
        failure = exception;
      }
    }) { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
    if (failure != null)
      ExceptionDispatchInfo.Capture(failure).Throw();
  }
}
