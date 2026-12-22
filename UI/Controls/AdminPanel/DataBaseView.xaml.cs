using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Settings;
using Ask.DataBase.Provider.Context;
using Ask.UI.Features.ProtocolNew.Execution;
using Message;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace UI.Controls.AdminPanel;

/// <summary>Открывает таблицы конфигурации и сохраняет правки только из активной административной сессии.</summary>
public partial class DataBaseView : UserControl, IDisposable
{
  private static readonly MethodInfo LoadRowsMethod = typeof(DataBaseView)
    .GetMethod(nameof(LoadRows), BindingFlags.Instance | BindingFlags.NonPublic)!;
  private readonly AppDbContext _context;
  private readonly Func<bool> _hasAccess;
  private DatabaseTableView? _activeTableView;
  private TableItem? _currentTable;
  private bool _suppressSelectionChange;

  /// <summary>Создаёт редактор рабочей конфигурации для текущей административной сессии.</summary>
  public DataBaseView() : this(new AppDbContext(), CaptureAccess()) { }

  internal DataBaseView(AppDbContext context, Func<bool> hasAccess)
  {
    _context = context;
    _hasAccess = hasAccess;
    _context.Database.SetCommandTimeout(3);
    InitializeComponent();

    if (!_hasAccess())
    {
      TableContent.Content = BuildState("Доступ к базе данных есть только у администратора.");
      return;
    }

    TablesList.ItemsSource = _context.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
      .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
      .Select(p => new TableItem(p.Name, p.PropertyType.GetGenericArguments()[0]))
      .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
      .ToArray();
    if (TablesList.Items.Count > 0)
      TablesList.SelectedIndex = 0;
    else
      TableContent.Content = BuildState("Таблицы не найдены.");
  }

  /// <summary>Показывает, что редактор закрыл контекст и не может быть открыт повторно.</summary>
  public bool IsDisposed { get; private set; }

  private static Func<bool> CaptureAccess()
  {
    var role = RoleAuthorizationConfig.CurrentRole;
    return () => role.HasValue && role == RoleAuthorizationConfig.CurrentRole && AdminConfig.GetAdminRights();
  }

  private void TablesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
  {
    if (_suppressSelectionChange || IsDisposed || !_hasAccess() || TablesList.SelectedItem is not TableItem selected)
      return;
    if (!ConfirmPendingChanges("Сохранить изменения перед открытием другой таблицы?"))
    {
      _suppressSelectionChange = true;
      TablesList.SelectedItem = _currentTable;
      _suppressSelectionChange = false;
      return;
    }
    LoadTable(selected);
  }

  private void LoadTable(TableItem selected)
  {
    _context.ChangeTracker.Clear();
    _currentTable = selected;
    _activeTableView = null;

    try
    {
      var entity = _context.Model.FindEntityType(selected.EntityType)
        ?? throw new InvalidOperationException("Таблица не входит в модель базы данных.");
      var keys = entity.GetKeys().SelectMany(key => key.Properties).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
      var fields = entity.GetProperties().Where(p => p.PropertyInfo != null)
        .Select(p => new DatabaseTableField(p.Name, p.ClrType,
          keys.Contains(p.Name) || p.GetAfterSaveBehavior() != PropertySaveBehavior.Save))
        .ToArray();
      var view = new DatabaseTableView();
      TableContent.Content = view;
      view.SetData(selected.Name, LoadTableRows(selected), fields);
      view.SaveRequested += (_, _) => TrySaveChanges();
      view.ResetRequested += (_, _) =>
      {
        if (!view.HasPendingChanges || MessageBoxCustom.Show("Отменить несохранённые правки в этой таблице?",
          "База данных", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
          if (!IsDisposed && _hasAccess())
            LoadTable(selected);
        }
      };
      _activeTableView = view;
    }
    catch (Exception)
    {
      _context.ChangeTracker.Clear();
      var panel = new StackPanel { Margin = new Thickness(12) };
      panel.Children.Add(BuildState($"Не удалось загрузить таблицу «{selected.Name}». Проверьте доступ к базе данных."));
      var retry = new Button { Content = "Повторить", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6) };
      retry.Click += (_, _) => { if (!IsDisposed && _hasAccess()) LoadTable(selected); };
      panel.Children.Add(retry);
      TableContent.Content = panel;
    }
  }

  private IList LoadTableRows(TableItem table) =>
    (IList)LoadRowsMethod.MakeGenericMethod(table.EntityType).Invoke(this, null)!;

  private IList LoadRows<TEntity>() where TEntity : class
  {
    if (typeof(TEntity) == typeof(UiLayoutDto))
      return _context.UiLayouts.ToList().Select(row => new DatabaseLayoutRow(row)).ToList();
    return _context.Set<TEntity>().ToList();
  }

  private bool ConfirmPendingChanges(string question)
  {
    if (_activeTableView?.HasPendingChanges != true || !_hasAccess())
      return true;
    return MessageBoxCustom.Show(question, "Несохранённые изменения", MessageBoxButton.YesNoCancel,
      MessageBoxImage.Question) switch
    {
      MessageBoxResult.Yes => TrySaveChanges(),
      MessageBoxResult.No => true,
      _ => false
    };
  }

  /// <summary>Проверяет незаписанные правки перед закрытием вкладки.</summary>
  public bool CanClose() => ConfirmPendingChanges("Сохранить изменения перед закрытием вкладки?");

  internal bool TrySaveChanges()
  {
    if (IsDisposed || !_hasAccess() || _activeTableView is not { } view)
      return false;
    if (ExecutionRunGuard.GetActivity().IsBusy || SystemStateManager.GetIsLocked())
      return view.ReportError("Сохранение недоступно во время выполнения или блокировки программы.");
    if (!view.TryCommitEdits())
      return view.ReportError("Исправьте значение в выделенной ячейке и повторите сохранение.");

    try
    {
      if (view.Rows is IEnumerable<DatabaseLayoutRow> layouts)
        foreach (var row in layouts)
          row.Apply();

      var changed = _context.ChangeTracker.Entries().Where(e => e.State == EntityState.Modified).ToArray();
      foreach (var entry in changed)
        DatabaseEditValidation.Validate(entry);
      if (changed.Length > 0)
      {
        using var transaction = _context.Database.BeginTransaction();
        foreach (var entry in changed)
        {
          var persisted = entry.GetDatabaseValues();
          if (persisted == null || entry.Properties.Any(p => p.IsModified &&
              !p.Metadata.GetValueComparer().Equals(p.OriginalValue, persisted[p.Metadata])))
            return view.ReportError("Эти данные уже изменены в другом окне. Отмените свои правки и загрузите таблицу заново.");
        }
        _context.SaveChanges(acceptAllChangesOnSuccess: false);
        transaction.Commit();
        _context.ChangeTracker.AcceptAllChanges();
      }
      if (view.Rows is IEnumerable<DatabaseLayoutRow> savedLayouts)
        foreach (var row in savedLayouts)
          row.AcceptChanges();
      view.MarkSaved(changed.Length);
      return true;
    }
    catch (ValidationException ex)
    {
      return view.ReportError(ex.Message);
    }
    catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
    {
      return view.ReportError("База данных не сохранила изменения. Проверьте ограничения, связанные записи и доступ к файлу. Правки не сброшены.");
    }
  }

  private static TextBlock BuildState(string text) => new()
  {
    Text = text,
    Margin = new Thickness(12),
    TextWrapping = TextWrapping.Wrap,
    FontSize = 15
  };

  /// <summary>Очищает данные редактора и освобождает контекст без записи в базу.</summary>
  public void Dispose()
  {
    if (IsDisposed)
      return;
    IsDisposed = true;
    TableContent.Content = null;
    TablesList.ItemsSource = null;
    _activeTableView = null;
    _context.Dispose();
  }

  private sealed record TableItem(string Name, Type EntityType);
}
