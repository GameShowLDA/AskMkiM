using Ask.Core.Shared.DTO.Settings;
using Ask.DataBase.Provider.Context;
using Message;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace UI.Controls.AdminPanel
{
  /// <summary>
  /// Логика взаимодействия для DataBaseView.xaml
  /// </summary>
  public partial class DataBaseView : UserControl
  {
    private readonly DbContext _context;
    private static readonly MethodInfo LoadRowsMethod = typeof(DataBaseView)
      .GetMethod(nameof(LoadRows), BindingFlags.Instance | BindingFlags.NonPublic)!;
    private readonly List<TableItem> _tables = new();
    private DatabaseTableView? _activeTableView;
    private TableItem? _currentTable;
    private bool _suppressSelectionChange;

    public DataBaseView() : this(new AppDbContext()) { }

    internal DataBaseView(AppDbContext context)
    {
      InitializeComponent();
      _context = context;

      LoadTableList();
      TablesList.ItemsSource = _tables;

      if (_tables.Count > 0)
      {
        TablesList.SelectedIndex = 0;
      }
      else
      {
        TableContent.Content = BuildEmptyState("Таблицы не найдены.");
      }
    }

    private void LoadTableList()
    {
      var dbSetProperties = _context
          .GetType()
          .GetProperties(BindingFlags.Public | BindingFlags.Instance)
          .Where(p => p.PropertyType.IsGenericType &&
                      p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
          .ToList();

      foreach (var p in dbSetProperties)
      {
        var entityType = p.PropertyType.GetGenericArguments()[0];
        _tables.Add(new TableItem(p.Name, entityType));
      }

      _tables.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private void TablesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
      if (_suppressSelectionChange)
      {
        return;
      }

      if (TablesList.SelectedItem is not TableItem selected)
      {
        TableContent.Content = BuildEmptyState("Выберите таблицу.");
        return;
      }

      if (_activeTableView?.HasPendingChanges == true)
      {
        var result = MessageBoxCustom.Show(
          "Есть несохраненные изменения. Сохранить перед переключением?",
          "База данных",
          MessageBoxButton.YesNoCancel,
          MessageBoxImage.Question);

        if (result == MessageBoxResult.Cancel)
        {
          _suppressSelectionChange = true;
          TablesList.SelectedItem = _currentTable;
          _suppressSelectionChange = false;
          return;
        }

        if (result == MessageBoxResult.Yes && !TrySaveChanges())
        {
          _suppressSelectionChange = true;
          TablesList.SelectedItem = _currentTable;
          _suppressSelectionChange = false;
          return;
        }

        if (result == MessageBoxResult.No)
        {
          _context.ChangeTracker.Clear();
        }
      }

      LoadTable(selected);
    }

    private void LoadTable(TableItem selected)
    {
      _currentTable = selected;
      var data = LoadTableRows(selected);
      var tableView = new DatabaseTableView();
      tableView.SetData(selected.Name, data, selected.IsReadOnly);
      if (!selected.IsReadOnly)
      {
        tableView.SetReadOnlyProperties(GetKeyPropertyNames(selected.EntityType));
        tableView.SaveRequested += OnSaveRequested;
        tableView.ResetRequested += OnResetRequested;
      }
      _activeTableView = tableView;
      TableContent.Content = tableView;
    }

    private IList LoadTableRows(TableItem table) =>
      (IList)LoadRowsMethod.MakeGenericMethod(table.EntityType).Invoke(this, new object[] { table.IsReadOnly })!;

    private IList LoadRows<TEntity>(bool readOnly) where TEntity : class
    {
      var rows = _context.Set<TEntity>();
      if (typeof(TEntity) == typeof(UiLayoutDto))
      {
        return _context.Set<UiLayoutDto>().AsNoTracking().AsEnumerable()
          .Select(row => new
          {
            row.Workspace,
            row.Role,
            LayoutJson = DecodeLayoutText(row.LayoutJson),
            DisplayXml = DecodeLayoutText(row.DisplayXml)
          })
          .ToList();
      }
      return (readOnly ? rows.AsNoTracking() : rows).ToList();
    }

    private static string? DecodeLayoutText(byte[]? bytes)
    {
      if (bytes == null)
        return null;

      using var stream = new System.IO.MemoryStream(bytes, writable: false);
      using var reader = new System.IO.StreamReader(stream);
      return reader.ReadToEnd();
    }

    private IEnumerable<string> GetKeyPropertyNames(Type entityType)
    {
      var modelEntity = _context.Model.FindEntityType(entityType);
      return modelEntity?.FindPrimaryKey()?.Properties.Select(p => p.Name)
             ?? Enumerable.Empty<string>();
    }

    private void OnSaveRequested(object? sender, EventArgs e)
    {
      if (TrySaveChanges())
      {
        _activeTableView?.MarkSaved();
      }
    }

    private void OnResetRequested(object? sender, EventArgs e)
    {
      if (_currentTable == null || _activeTableView == null)
      {
        return;
      }

      _context.ChangeTracker.Clear();
      var data = LoadTableRows(_currentTable);
      _activeTableView.ReplaceRows(data);
    }

    private bool TrySaveChanges()
    {
      try
      {
        _context.SaveChanges();
        return true;
      }
      catch (Exception ex)
      {
        MessageBoxCustom.Show($"Не удалось сохранить изменения: {ex.Message}",
          "Ошибка сохранения",
          MessageBoxButton.OK,
          MessageBoxImage.Error);
        return false;
      }
    }

    private static TextBlock BuildEmptyState(string text)
    {
      return new TextBlock
      {
        Text = text,
        Margin = new Thickness(12),
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.TryFindResource("SettingsDescriptionStyle")
      };
    }

    private sealed class TableItem
    {
      public TableItem(string name, Type entityType)
      {
        Name = name;
        EntityType = entityType;
      }

      public string Name { get; }

      public Type EntityType { get; }

      public bool IsReadOnly =>
        EntityType == typeof(RoleSettingsDto) || EntityType == typeof(UiLayoutDto);
    }
  }
}
