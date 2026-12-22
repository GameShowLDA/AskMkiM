using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
  public void RelayModuleShowsOneBusFieldAndPersistsSelection()
  {
    OnSta((view, context, _) =>
    {
      context.RelaySwitchModules.Add(new Ask.Core.Shared.DTO.Devices.RelaySwitchModule.RelaySwitchModuleDto
      {
        Name = "Test", Number = 1, NumberChassis = 1, PointCount = 350,
        BusType = Ask.Core.Shared.Metadata.Enums.DeviceEnums.SwitchingBusNew.AB1
      });
      context.SaveChanges();
      var grid = SelectGrid(view, "RelaySwitchModules");
      Assert.DoesNotContain(grid.Columns, c => c.SortMemberPath == "SupportedBusPairs");
      var column = Assert.Single(grid.Columns.Where(c => c.SortMemberPath == "BusType"));
      var row = Assert.Single(grid.ItemsSource.Cast<Ask.Core.Shared.DTO.Devices.RelaySwitchModule.RelaySwitchModuleDto>());
      view.Measure(new Size(1400, 650));
      view.Arrange(new Rect(0, 0, 1400, 650));
      view.UpdateLayout();
      grid.ScrollIntoView(row, column);
      grid.UpdateLayout();
      grid.CurrentCell = new DataGridCellInfo(row, column);
      Assert.True(grid.BeginEdit());
      var editor = Assert.IsType<ComboBox>(column.GetCellContent(row));
      editor.SelectedItem = Ask.Core.Shared.Metadata.Enums.DeviceEnums.SwitchingBusNew.AB4;
      Assert.True(view.TrySaveChanges());
      Assert.Equal(Ask.Core.Shared.Metadata.Enums.DeviceEnums.SwitchingBusNew.AB4,
        context.RelaySwitchModules.AsNoTracking().Single().BusType);
    });
  }

  [Fact]
  public void SavesNewRolePayloadAndPreviouslyEmptyLayoutThroughEditor()
  {
    OnSta((view, context, _) =>
    {
      var roleGrid = SelectGrid(view, "RoleSettings");
      var row = Assert.IsType<RoleSettingsDto>(Assert.Single(roleGrid.ItemsSource.Cast<object>()));
      Assert.False(roleGrid.IsReadOnly);
      Assert.True(roleGrid.Columns.Single(c => c.SortMemberPath == "Role").IsReadOnly);
      row.Payload = """{"Language":"en"}""";
      Assert.True(view.TrySaveChanges());
      Assert.Equal(row.Payload, context.RoleSettings.AsNoTracking().Single().Payload);

      var layoutGrid = SelectGrid(view, "UiLayouts");
      var layout = Assert.IsType<DatabaseLayoutRow>(Assert.Single(layoutGrid.ItemsSource.Cast<object>()));
      var column = layoutGrid.Columns.Single(c => c.SortMemberPath == "LayoutJson");
      Assert.False(column.IsReadOnly);
      Assert.Equal(Visibility.Visible, column.Visibility);
      Assert.Null(layout.LayoutJson);
      layout.LayoutJson = """{"height":3}""";
      layout.DisplayXml = "<Display />";
      Assert.True(view.TrySaveChanges());
      var persisted = context.UiLayouts.AsNoTracking().Single();
      Assert.Equal(layout.LayoutJson, Encoding.UTF8.GetString(persisted.LayoutJson!));
      Assert.Equal(layout.DisplayXml, Encoding.UTF8.GetString(persisted.DisplayXml!));
    });
  }

  [Fact]
  public void RejectsInvalidPayloadAndXmlWithoutSavingAnyPartOfTheEdit()
  {
    OnSta((view, context, _) =>
    {
      var role = Assert.IsType<RoleSettingsDto>(Assert.Single(SelectGrid(view, "RoleSettings").ItemsSource.Cast<object>()));
      role.Payload = """{"Language":4}""";
      Assert.False(view.TrySaveChanges());
      Assert.Equal("""{"Language":"ru"}""", context.RoleSettings.AsNoTracking().Single().Payload);

      // Return the failed row to its stored value before switching tables.
      role.Payload = """{"Language":"ru"}""";
      Assert.True(view.TrySaveChanges());
      var row = Assert.IsType<DatabaseLayoutRow>(Assert.Single(SelectGrid(view, "UiLayouts").ItemsSource.Cast<object>()));
      row.LayoutJson = """{"height":3}""";
      row.DisplayXml = "<!DOCTYPE Display SYSTEM 'file:///not-read'><Display />";
      Assert.False(view.TrySaveChanges());
      Assert.Null(context.UiLayouts.AsNoTracking().Single().LayoutJson);
      row.LayoutJson = null;
      row.DisplayXml = "<Display />";
      Assert.True(view.TrySaveChanges());
      Assert.Null(context.UiLayouts.AsNoTracking().Single().LayoutJson);
    });
  }

  [Fact]
  public void RefusesToOverwriteConcurrentChangeOrSaveAfterRoleChanges()
  {
    OnSta((view, context, setAccess) =>
    {
      var role = Assert.IsType<RoleSettingsDto>(Assert.Single(SelectGrid(view, "RoleSettings").ItemsSource.Cast<object>()));
      role.Payload = """{"Language":"en"}""";
      context.Database.ExecuteSqlInterpolated($"""
        UPDATE RoleSettings SET Payload = {"{}"} WHERE Role = {(int)RoleType.Developer} AND Section = {"interface"}
        """);
      Assert.False(view.TrySaveChanges());
      Assert.Equal("{}", context.RoleSettings.AsNoTracking().Single().Payload);
      setAccess(false);
      Assert.False(view.TrySaveChanges());
      Assert.Equal("{}", context.RoleSettings.AsNoTracking().Single().Payload);
    });
  }

  [Fact]
  public void SavesLiveGridEditUsingVisibleSaveButton()
  {
    OnSta((view, context, _) =>
    {
      var grid = SelectGrid(view, "RoleSettings");
      var row = Assert.Single(grid.ItemsSource.Cast<object>());
      var payload = grid.Columns.Single(c => c.SortMemberPath == "Payload");
      view.Measure(new Size(1100, 650));
      view.Arrange(new Rect(0, 0, 1100, 650));
      view.UpdateLayout();
      grid.ScrollIntoView(row, payload);
      grid.UpdateLayout();
      grid.CurrentCell = new DataGridCellInfo(row, payload);
      Assert.True(grid.BeginEdit());
      var input = Assert.IsType<TextBox>(payload.GetCellContent(row));
      input.Text = """{"Language":"en"}""";
      var table = Assert.IsType<DatabaseTableView>(Assert.IsType<ContentControl>(view.FindName("TableContent")).Content);
      var button = Assert.IsType<Button>(table.FindName("SaveButton"));
      Assert.True(button.IsEnabled);
      button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      Assert.False(button.IsEnabled);
      Assert.Equal(input.Text, context.RoleSettings.AsNoTracking().Single().Payload);
    });
  }

  [Theory]
  [InlineData("dark")]
  [InlineData("light")]
  public void UsesApplicationEditorsAndAlignsCellContent(string theme)
  {
    OnSta((_, _, _) =>
    {
      var table = new DatabaseTableView();
      table.Resources.MergedDictionaries.Add(new ResourceDictionary
      {
        Source = new Uri("/UI;component/Style.xaml", UriKind.Relative)
      });
      table.Resources.MergedDictionaries.Add(new ResourceDictionary
      {
        Source = new Uri($"/UI;component/Resources/Theme/{theme}.xaml", UriKind.Relative)
      });
      var row = new StyledRow();
      table.SetData("Стиль таблицы", new[] { row },
      [
        new DatabaseTableField(nameof(StyledRow.Text), typeof(string), false),
        new DatabaseTableField(nameof(StyledRow.Enabled), typeof(bool), false),
        new DatabaseTableField(nameof(StyledRow.Format), typeof(DayOfWeek), false)
      ]);
      var grid = Assert.IsType<DataGrid>(table.FindName("Grid"));
      table.Measure(new Size(850, 450));
      table.Arrange(new Rect(0, 0, 850, 450));
      table.UpdateLayout();

      var text = Assert.IsType<TextBlock>(grid.Columns[0].GetCellContent(row));
      var check = Assert.IsType<CheckBox>(grid.Columns[1].GetCellContent(row));
      var combo = Assert.IsAssignableFrom<ComboBox>(grid.Columns[2].GetCellContent(row));
      Assert.Equal("Текст", text.Text);
      Assert.True(check.IsChecked);
      Assert.Same(table.FindResource("ModernDataGridCheckBoxStyle"), check.Style.BasedOn);
      Assert.Equal(DayOfWeek.Monday, combo.SelectedItem);
      var enumText = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(combo, 0));
      Assert.Equal(nameof(DayOfWeek.Monday), enumText.Text);
      AssertCentered(text);
      AssertCentered(check);
      AssertCentered(enumText);

      var save = Assert.IsType<Button>(table.FindName("SaveButton"));
      var reset = Assert.IsType<Button>(table.FindName("ResetButton"));
      Assert.IsType<global::UI.Icon.SuccessIconControlV2>(save.Content);
      Assert.False(save.IsEnabled);
      Assert.Same(table.FindResource("DbRefreshIcon"), reset.ContentTemplate);

      grid.CurrentCell = new DataGridCellInfo(row, grid.Columns[2]);
      Assert.True(grid.BeginEdit());
      var editor = Assert.IsType<ComboBox>(grid.Columns[2].GetCellContent(row));
      Assert.Same(table.FindResource("CustomComboBoxStyle"), editor.Style.BasedOn);
      Assert.Same(table.FindResource("DbDiscardIcon"), reset.ContentTemplate);
      editor.ApplyTemplate();
      Assert.NotNull(editor.Template.FindName("PART_Popup", editor));
      editor.SelectedItem = DayOfWeek.Friday;
      Assert.True(table.TryCommitEdits());
      Assert.Equal(DayOfWeek.Friday, row.Format);
      grid.CurrentCell = new DataGridCellInfo(row, grid.Columns[1]);
      Assert.True(grid.BeginEdit());
      var checkEditor = Assert.IsType<CheckBox>(grid.Columns[1].GetCellContent(row));
      Assert.Same(table.FindResource("ModernDataGridCheckBoxStyle"), checkEditor.Style.BasedOn);
      checkEditor.IsChecked = false;
      Assert.True(table.TryCommitEdits());
      Assert.False(row.Enabled);
    });
  }

  private static void AssertCentered(FrameworkElement element)
  {
    DependencyObject parent = element;
    while (parent is not DataGridCell)
      parent = VisualTreeHelper.GetParent(parent) ?? throw new InvalidOperationException("Expected a grid cell.");
    var cell = (DataGridCell)parent;
    var center = element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), cell);
    Assert.InRange(Math.Abs(center.Y - (cell.ActualHeight / 2)), 0, 2);
  }

  public sealed class StyledRow
  {
    public string Text { get; set; } = "Текст";
    public bool Enabled { get; set; } = true;
    public DayOfWeek Format { get; set; } = DayOfWeek.Monday;
  }

  private static DataGrid SelectGrid(DataBaseView view, string name)
  {
    var tables = Assert.IsType<ListBox>(view.FindName("TablesList"));
    var content = Assert.IsType<ContentControl>(view.FindName("TableContent"));
    tables.SelectedItem = tables.Items.Cast<object>()
      .Single(item => Equals(name, item.GetType().GetProperty("Name")!.GetValue(item)));
    var table = Assert.IsType<DatabaseTableView>(content.Content);
    return Assert.IsType<DataGrid>(table.FindName("Grid"));
  }

  private static void OnSta(Action<DataBaseView, AppDbContext, Action<bool>> test)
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
        context.RoleSettings.Add(new RoleSettingsDto
        {
          Role = RoleType.Developer, Section = "interface", Payload = """{"Language":"ru"}"""
        });
        context.UiLayouts.Add(new UiLayoutDto { Workspace = "runner", Role = RoleType.Developer });
        context.SaveChanges();
        bool authorized = true;
        using var view = new DataBaseView(context, () => authorized);
        test(view, context, value => authorized = value);
      }
      catch (Exception exception) { failure = exception; }
    }) { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
    if (failure != null)
      ExceptionDispatchInfo.Capture(failure).Throw();
  }
}
