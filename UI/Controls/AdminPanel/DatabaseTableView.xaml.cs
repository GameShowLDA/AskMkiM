using Ask.Core.Shared.DTO.Devices.Breakdown;
using System.Collections;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace UI.Controls.AdminPanel;

/// <summary>Таблица редактора с явным сохранением и видимой подсказкой о состоянии правок.</summary>
public partial class DatabaseTableView : UserControl
{
  private bool _hasPendingChanges;

  public DatabaseTableView() => InitializeComponent();

  internal IList? Rows { get; private set; }
  public bool HasPendingChanges => _hasPendingChanges;
  public event EventHandler? SaveRequested;
  public event EventHandler? ResetRequested;

  internal void SetData(string name, IList rows, IEnumerable<DatabaseTableField> fields)
  {
    Rows = rows;
    TableTitle.Text = name;
    RowCount.Text = $"Записей: {rows.Count}";
    EmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    Grid.Columns.Clear();
    foreach (var field in fields.OrderByDescending(f => f.ReadOnly))
      Grid.Columns.Add(CreateColumn(field));
    Grid.ItemsSource = rows;
    UpdateState(false, "F2 или двойной щелчок для изменения. Ctrl+S для записи в базу.");
  }

  private DataGridColumn CreateColumn(DatabaseTableField field)
  {
    var underlying = Nullable.GetUnderlyingType(field.FieldType);
    var type = underlying ?? field.FieldType;
    var binding = new Binding(field.Name)
    {
      Mode = field.ReadOnly ? BindingMode.OneWay : BindingMode.TwoWay,
      ValidatesOnExceptions = true
    };
    bool longText = field.Name is "Payload" or "LayoutJson" or "DisplayXml" || type == typeof(VoltageRange);
    DataGridColumn column;
    if (!field.ReadOnly && type.IsEnum && underlying == null)
      column = new DataGridComboBoxColumn
      {
        ItemsSource = Enum.GetValues(type),
        SelectedItemBinding = binding,
        ElementStyle = (Style)Grid.Resources["DbComboDisplayStyle"],
        EditingElementStyle = BuildEnumEditorStyle(field.Name)
      };
    else if (type == typeof(bool))
    {
      var checkBox = new DataGridCheckBoxColumn { Binding = binding, IsThreeState = underlying != null };
      if (Grid.TryFindResource("ModernDataGridCheckBoxStyle") is Style sharedStyle)
      {
        var checkStyle = new Style(typeof(CheckBox), sharedStyle);
        checkStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, field.Name));
        var displayStyle = new Style(typeof(CheckBox), sharedStyle);
        displayStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, field.Name));
        displayStyle.Setters.Add(new Setter(FocusableProperty, false));
        displayStyle.Setters.Add(new Setter(IsHitTestVisibleProperty, false));
        checkBox.ElementStyle = displayStyle;
        checkBox.EditingElementStyle = checkStyle;
      }
      column = checkBox;
    }
    else
    {
      if (type == typeof(VoltageRange))
      {
        binding.Converter = new VoltageRangeTextConverter();
        binding.ValidationRules.Add(new VoltageRangeRule());
      }
      if (type == typeof(string) && field.Name is "Payload" or "LayoutJson" or "DisplayXml")
        binding.TargetNullValue = string.Empty;
      var text = new DataGridTextColumn { Binding = binding };
      var textStyle = new Style(typeof(TextBlock), Grid.TryFindResource("AdminDbDataGridTextStyle") as Style);
      textStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
      textStyle.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
      textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
      textStyle.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self }));
      text.ElementStyle = textStyle;
      text.EditingElementStyle = (Style)Grid.Resources[longText ? "DbMultilineTextStyle" : "DbEditTextStyle"];
      column = text;
    }
    column.Header = field.Name + (field.ReadOnly ? " · только чтение" : string.Empty);
    column.IsReadOnly = field.ReadOnly;
    column.MinWidth = 110;
    column.MaxWidth = 430;
    column.Width = DataGridLength.SizeToHeader;
    if (longText)
      column.Width = new DataGridLength(340);
    column.SortMemberPath = field.Name;
    if (type == typeof(VoltageRange))
      column.CanUserSort = false;
    return column;
  }

  private Style BuildEnumEditorStyle(string fieldName)
  {
    var style = new Style(typeof(ComboBox), Grid.TryFindResource("CustomComboBoxStyle") as Style);
    style.Setters.Add(new Setter(FontSizeProperty, 14d));
    style.Setters.Add(new Setter(MinHeightProperty, 32d));
    style.Setters.Add(new Setter(PaddingProperty, new Thickness(8, 2, 29, 2)));
    style.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
    style.Setters.Add(new Setter(AutomationProperties.NameProperty, fieldName));
    return style;
  }

  internal bool TryCommitEdits() =>
    Grid.CommitEdit(DataGridEditingUnit.Cell, true) && Grid.CommitEdit(DataGridEditingUnit.Row, true);

  internal void MarkSaved(int count) => UpdateState(false,
    count == 0 ? "Нет изменений для сохранения." : $"Сохранено записей: {count}. Общие настройки и раскладки применятся при повторном открытии или перезапуске.");

  internal bool ReportError(string text)
  {
    UpdateState(true, text, isError: true);
    return false;
  }

  private void Grid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e) =>
    UpdateState(true, "Есть несохранённые изменения.");

  private void SaveButton_Click(object sender, RoutedEventArgs e) => RequestSave();

  private void RequestSave()
  {
    if (_hasPendingChanges)
      SaveRequested?.Invoke(this, EventArgs.Empty);
  }

  private void ResetButton_Click(object sender, RoutedEventArgs e) => ResetRequested?.Invoke(this, EventArgs.Empty);

  private void Table_PreviewKeyDown(object sender, KeyEventArgs e)
  {
    if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
    {
      e.Handled = true;
      RequestSave();
    }
  }

  private void UpdateState(bool dirty, string text, bool isError = false)
  {
    _hasPendingChanges = dirty;
    SaveButton.IsEnabled = dirty;
    ResetButton.Content = dirty ? "Отменить правки" : "Обновить таблицу";
    ResetButton.ContentTemplate = (DataTemplate)Resources[dirty ? "DbDiscardIcon" : "DbRefreshIcon"];
    StatusText.Text = isError ? "Не сохранено. " + text : text;
  }

  private sealed class VoltageRangeTextConverter : IValueConverter
  {
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
      value is VoltageRange range ? JsonSerializer.Serialize(range) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
      ParseRange(value);
  }

  private sealed class VoltageRangeRule : ValidationRule
  {
    public override ValidationResult Validate(object value, CultureInfo cultureInfo)
    {
      try { ParseRange(value); return ValidationResult.ValidResult; }
      catch (ValidationException ex) { return new ValidationResult(false, ex.Message); }
    }
  }

  private static VoltageRange ParseRange(object value)
  {
    try
    {
      var range = JsonSerializer.Deserialize<VoltageRange>(value as string ?? string.Empty)
        ?? throw new JsonException();
      DatabaseEditValidation.ValidateVoltageRange(range);
      return range;
    }
    catch (JsonException ex) { throw new ValidationException("Введите корректный JSON диапазона напряжений.", ex); }
  }
}
