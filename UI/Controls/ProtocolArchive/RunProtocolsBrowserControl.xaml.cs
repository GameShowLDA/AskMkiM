using Ask.Core.Services.Protocols;
using Ask.Core.Shared.Metadata.Static;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UI.Controls.ProtocolArchive;

public partial class RunProtocolsBrowserControl : UserControl
{
  private sealed record ProtocolRow(
    string Path,
    DateTime StartedAt,
    string ObjectDisplay,
    string ProgramDisplay,
    string DurationDisplay,
    string SearchText,
    bool HasExecution,
    bool HasInspection)
  {
    public string SerialNumber => "—";
    public string StartedDisplay => StartedAt.ToString("dd.MM.yyyy\nHH:mm", CultureInfo.CurrentCulture);
  }

  private IReadOnlyList<ProtocolRow> _items = [];
  private int _page = 1;
  private bool _isLoading;
  private bool _hasLoadedHistory;

  public event Action<string>? OpenArchiveRequested;

  public RunProtocolsBrowserControl()
  {
    InitializeComponent();
    Loaded += OnLoaded;
  }

  private async void OnLoaded(object sender, RoutedEventArgs e) => await ReloadHistoryAsync();

  private void ResultsContent_SizeChanged(object sender, SizeChangedEventArgs e)
  {
    if (sender is not Grid content)
      return;

    // CornerRadius rounds the frame but does not clip the contents.
    double radius = ResultsFrame.CornerRadius.TopLeft - ResultsFrame.BorderThickness.Left / 2;
    content.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
  }

  private async void Refresh_Click(object sender, RoutedEventArgs e) => await ReloadHistoryAsync();

  private async Task ReloadHistoryAsync()
  {
    if (_isLoading)
      return;

    _isLoading = true;
    RefreshButton.IsEnabled = false;
    RefreshButton.Content = "Обновление…";
    if (!_hasLoadedHistory)
      EmptyResultsText.Text = "Загрузка истории протоколов…";

    try
    {
      _items = await Task.Run(ReadHistory);
      if (!_hasLoadedHistory)
        EmptyResultsText.Text = "Укажите корректный период, чтобы показать проверки.";

      _hasLoadedHistory = true;
      var selectedPath = (ResultsGrid.SelectedItem as ProtocolRow)?.Path;
      RefreshPage(1, selectedPath);
    }
    catch (Exception exception)
    {
      Ask.LogLib.LoggerUtility.LogException("Не удалось загрузить историю протоколов.", exception);
      if (_hasLoadedHistory)
        FoundLabel.Text = "Не удалось обновить историю протоколов";
      else
        EmptyResultsText.Text = "Не удалось загрузить историю. Нажмите «Обновить», чтобы повторить.";
    }
    finally
    {
      _isLoading = false;
      RefreshButton.Content = "Обновить";
      RefreshButton.IsEnabled = true;
    }
  }

  private static List<ProtocolRow> ReadHistory()
  {
    string root = ExecutionProtocolHistoryService.GetHistoryDirectory();
    var items = new List<ProtocolRow>();
    if (!Directory.Exists(root))
      return items;

    var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
    foreach (string path in Directory.EnumerateFiles(root, $"*{ProtocolFileExtensions.RunArchive}", options))
    {
      try
      {
        items.Add(ReadRow(path));
      }
      catch (Exception exception) when (exception is IOException or InvalidDataException
        or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException
        or System.Security.Cryptography.CryptographicException)
      {
        Ask.LogLib.LoggerUtility.LogException($"Не удалось прочитать метаданные архива {path}.", exception);
      }
    }

    return items;
  }

  private static ProtocolRow ReadRow(string path)
  {
    var archive = ExecutionProtocolHistoryService.ReadRunArchiveMetadata(path);
    using var document = JsonDocument.Parse(archive.MetadataJson);
    JsonElement metadata = document.RootElement;

    string designation = JoinLabels(" — ", ReadString(metadata, "ControlObjectCode"),
      ReadString(metadata, "ControlObjectName"));
    string process = ReadString(metadata, "ProcessName");
    string checkType = TranslateCheckType(ReadString(metadata, "CheckType"));
    string program = process.StartsWith(checkType, StringComparison.OrdinalIgnoreCase)
      ? process
      : JoinLabels(" · ", process, checkType);
    if (string.IsNullOrWhiteSpace(program))
      program = Path.GetFileNameWithoutExtension(path);

    DateTime startedAt = DateTimeOffset.TryParse(ReadString(metadata, "StartedAt"), out var start)
      ? start.LocalDateTime
      : File.GetLastWriteTime(path);
    string duration = TimeSpan.TryParse(ReadString(metadata, "Duration"), CultureInfo.InvariantCulture, out var elapsed)
      ? elapsed.ToString(elapsed.Days > 0 ? @"d\.hh\:mm\:ss" : @"hh\:mm\:ss", CultureInfo.InvariantCulture)
      : "—";

    return new ProtocolRow(
      path,
      startedAt,
      string.IsNullOrWhiteSpace(designation) ? "—" : designation,
      program,
      duration,
      $"{designation} {program} {ReadString(metadata, "Name")} {Path.GetFileName(path)}",
      archive.HasExecution,
      archive.HasInspection);
  }

  private static string ReadString(JsonElement metadata, string key) =>
    metadata.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
      ? value.GetString() ?? string.Empty
      : string.Empty;

  private static string JoinLabels(string separator, params string[] labels) =>
    string.Join(separator, labels.Where(label => !string.IsNullOrWhiteSpace(label)));

  private static string TranslateCheckType(string value) => value switch
  {
    "ControlProgram" => "Программа контроля",
    "SelfTest" => "Самоконтроль",
    "Metrology" => "Метрология",
    "Test" => "Тест",
    _ => value
  };

  private IEnumerable<ProtocolRow> FilterRows(string? filter, DateTime? periodStart, DateTime? periodEnd)
  {
    string query = SearchBox.Text.Trim();
    DateTime today = DateTime.Today;
    DateTime? from = filter switch
    {
      "today" => today,
      "7" => today.AddDays(-6),
      "30" => today.AddDays(-29),
      "period" => periodStart,
      _ => null
    };
    DateTime? through = filter switch
    {
      "today" or "7" or "30" => today,
      "period" => periodEnd,
      _ => null
    };

    var rows = _items.Where(row => row.SearchText.Contains(query, StringComparison.CurrentCultureIgnoreCase)
      && (from == null || row.StartedAt.Date >= from.Value)
      && (through == null || row.StartedAt.Date <= through.Value));

    return (SortBox.SelectedItem as ComboBoxItem)?.Tag switch
    {
      "old" => rows.OrderBy(row => row.StartedAt),
      "name" => rows.OrderBy(row => row.ObjectDisplay, StringComparer.CurrentCultureIgnoreCase)
                    .ThenByDescending(row => row.StartedAt),
      _ => rows.OrderByDescending(row => row.StartedAt)
    };
  }

  private void RefreshPage(int requestedPage, string? selectedPath = null)
  {
    string? filter = (DateFilter.SelectedItem as ComboBoxItem)?.Tag as string;
    DateTime? periodStart = null;
    DateTime? periodEnd = null;
    DateRangeError.Text = string.Empty;
    if (filter == "period")
    {
      if (!DateFrom.TryGetDate(out periodStart) || !DateTo.TryGetDate(out periodEnd))
      {
        DateRangeError.Text = "Введите даты в формате ДД.ММ.ГГГГ";
        return;
      }

      if (periodStart > periodEnd)
      {
        DateRangeError.Text = "Дата начала позже даты окончания";
        return;
      }
    }

    var rows = FilterRows(filter, periodStart, periodEnd).ToList();
    int pageSize = int.TryParse((PageSizeBox.SelectedItem as ComboBoxItem)?.Content as string, out int size)
      ? size
      : 20;
    int pageCount = Math.Max(1, (rows.Count + pageSize - 1) / pageSize);
    int selectedIndex = selectedPath == null
      ? -1
      : rows.FindIndex(row => string.Equals(row.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
    if (selectedIndex >= 0)
      requestedPage = selectedIndex / pageSize + 1;

    _page = Math.Clamp(requestedPage, 1, pageCount);

    int offset = (_page - 1) * pageSize;
    ResultsGrid.ItemsSource = rows.Skip(offset).Take(pageSize).ToArray();
    if (selectedIndex >= 0)
    {
      var selectedRow = rows[selectedIndex];
      ResultsGrid.SelectedItem = selectedRow;
      ResultsGrid.ScrollIntoView(selectedRow);
    }

    bool hasResults = rows.Count != 0;
    PaginationPanel.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
    EmptyResultsPanel.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
    if (!hasResults)
    {
      bool hasHistory = _items.Count != 0;
      EmptyResultsText.Text = hasHistory
        ? "По выбранным фильтрам ничего не найдено."
        : "Сохранённых проверок пока нет.";
      EmptyResetButton.Visibility = hasHistory ? Visibility.Visible : Visibility.Collapsed;
    }

    FoundLabel.Text = $"Найдено: {rows.Count}";
    PageSummary.Text = $"Показано {offset + 1}–{Math.Min(offset + pageSize, rows.Count)} из {rows.Count}";
    PageLabel.Text = $"{_page} / {pageCount}";
    PreviousPageButton.IsEnabled = _page > 1;
    NextPageButton.IsEnabled = _page < pageCount;
  }

  private void RefreshFromStart()
  {
    if (!IsLoaded || !_hasLoadedHistory)
      return;

    RefreshPage(1);
  }

  private void Search_Click(object sender, RoutedEventArgs e) => RefreshFromStart();

  private void SearchBox_KeyDown(object sender, KeyEventArgs e)
  {
    if (e.Key != Key.Enter)
      return;

    e.Handled = true;
    RefreshFromStart();
  }

  private void Reset_Click(object sender, RoutedEventArgs e) => ResetFilters();

  private void EmptyReset_Click(object sender, RoutedEventArgs e)
  {
    SearchBox.Focus();
    ResetFilters();
  }

  private void ResetFilters()
  {
    SearchBox.Clear();
    DateFrom.Clear();
    DateTo.Clear();
    DateFilter.SelectedIndex = 0;
    RefreshFromStart();
  }

  private void Filter_Changed(object sender, SelectionChangedEventArgs e)
  {
    if (!IsLoaded)
      return;

    DateRange.Visibility = (DateFilter.SelectedItem as ComboBoxItem)?.Tag is "period"
      ? Visibility.Visible
      : Visibility.Collapsed;
    RefreshFromStart();
  }

  private void Sort_Changed(object sender, SelectionChangedEventArgs e) => RefreshFromStart();

  private void PageSize_Changed(object sender, SelectionChangedEventArgs e) => RefreshFromStart();

  private void PreviousPage_Click(object sender, RoutedEventArgs e) => RefreshPage(_page - 1);

  private void NextPage_Click(object sender, RoutedEventArgs e) => RefreshPage(_page + 1);

  private void ResultsGrid_PreviewKeyDown(object sender, KeyEventArgs e)
  {
    if (e.Key != Key.Enter || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None)
      return;

    if (e.OriginalSource is DataGridCell { DataContext: ProtocolRow { HasExecution: true } row })
    {
      e.Handled = true;
      OpenArchiveRequested?.Invoke(row.Path);
    }
  }

  private void ProtocolCell_DoubleClick(object sender, MouseButtonEventArgs e)
  {
    if (e.ChangedButton == MouseButton.Left
      && sender is DataGridCell { Column: DataGridTextColumn, DataContext: ProtocolRow { HasExecution: true } row })
    {
      e.Handled = true;
      OpenArchiveRequested?.Invoke(row.Path);
    }
  }

  private void OpenArchive_Click(object sender, RoutedEventArgs e)
  {
    if (sender is Button { DataContext: ProtocolRow { HasExecution: true } row })
      OpenArchiveRequested?.Invoke(row.Path);
  }
}
