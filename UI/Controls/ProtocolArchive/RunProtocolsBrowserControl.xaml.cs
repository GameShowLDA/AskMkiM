using Ask.Core.Services.Protocols;
using Ask.Core.Shared.Metadata.Static;
using Ask.UI.Features.Notifications.Models;
using Ask.UI.Infrastructure.UI.Overlay.Notifications.Runtime;
using Microsoft.Win32;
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
  private bool _isSavingArchive;
  private bool _isImportingArchives;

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
    ImportArchivesButton.IsEnabled = false;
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
      RefreshButton.IsEnabled = !_isImportingArchives;
      ImportArchivesButton.IsEnabled = !_isImportingArchives;
    }
  }

  /// <summary>
  /// Добавляет выбранные архивы в историю и перечитывает таблицу.
  /// </summary>
  private async void ImportArchives_Click(object sender, RoutedEventArgs e)
  {
    if (_isLoading || _isImportingArchives)
      return;

    _isImportingArchives = true;
    ImportArchivesButton.IsEnabled = false;
    RefreshButton.IsEnabled = false;
    try
    {
      string extension = ProtocolFileExtensions.RunArchive;
      var dialog = new OpenFileDialog
      {
        Title = "Импортировать архивы проверок",
        Filter = $"Архивы проверок (*{extension})|*{extension}",
        CheckFileExists = true,
        Multiselect = true,
      };

      var owner = Window.GetWindow(this);
      if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true)
        return;

      var paths = dialog.FileNames;
      var result = await Task.Run(() => ImportArchives(paths));
      if (result.Imported > 0)
        await ReloadHistoryAsync();

      string message = $"Добавлено: {result.Imported}. Уже в истории: {result.Duplicates}. Не удалось: {result.Failed}.";
      if (result.FirstError is not null)
        message += $"\n{result.FirstError}";

      NotificationHostService.Instance.Show("Импорт архивов", message,
        result.Failed > 0 ? NotificationType.Warning : NotificationType.Success);
    }
    finally
    {
      _isImportingArchives = false;
      ImportArchivesButton.IsEnabled = !_isLoading;
      RefreshButton.IsEnabled = !_isLoading;
    }
  }

  /// <summary>
  /// Проверяет архивы по одному и копирует их в папки истории по датам проверок.
  /// </summary>
  private static (int Imported, int Duplicates, int Failed, string? FirstError) ImportArchives(IEnumerable<string> paths)
  {
    int imported = 0, duplicates = 0, failed = 0;
    string? firstError = null;
    foreach (string path in paths)
    {
      try
      {
        var row = ReadRow(path);
        if (!row.HasExecution && !row.HasInspection)
          throw new InvalidDataException("В архиве нет протоколов проверки.");

        string history = ExecutionProtocolHistoryService.GetHistoryDirectory();
        string relative = Path.GetRelativePath(history, Path.GetFullPath(path));
        if (!Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
          duplicates++;
          continue;
        }

        string directory = Path.Combine(history, row.StartedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        string name = Path.GetFileNameWithoutExtension(path);
        string extension = ProtocolFileExtensions.RunArchive;
        string destination = Path.Combine(directory, name + extension);

        byte[]? sourceHash = null;
        for (int suffix = 2; File.Exists(destination); suffix++)
        {
          sourceHash ??= ReadArchiveHash(path);
          if (sourceHash.AsSpan().SequenceEqual(ReadArchiveHash(destination)))
          {
            destination = string.Empty;
            break;
          }

          destination = Path.Combine(directory, $"{name} ({suffix}){extension}");
        }

        if (destination.Length == 0)
        {
          duplicates++;
          continue;
        }

        SaveArchiveCopy(path, destination, overwrite: false);
        imported++;
      }
      catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
        or JsonException or FormatException or InvalidOperationException or ArgumentException
        or System.Security.Cryptography.CryptographicException)
      {
        failed++;
        firstError ??= $"{Path.GetFileName(path)}: {exception.Message}";
        Ask.LogLib.LoggerUtility.LogException("Не удалось импортировать архив проверки.", exception);
      }
    }

    return (imported, duplicates, failed, firstError);
  }

  /// <summary>
  /// Вычисляет контрольную сумму файла без загрузки всего архива в память.
  /// </summary>
  private static byte[] ReadArchiveHash(string path)
  {
    using var stream = File.OpenRead(path);
    return System.Security.Cryptography.SHA256.HashData(stream);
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

  /// <summary>
  /// Предлагает сохранить копию исходного архива проверки из выбранной строки.
  /// </summary>
  private async void SaveArchive_Click(object sender, RoutedEventArgs e)
  {
    if (_isSavingArchive || sender is not Button { DataContext: ProtocolRow row })
      return;

    _isSavingArchive = true;
    try
    {
      string extension = ProtocolFileExtensions.RunArchive;
      var dialog = new SaveFileDialog
      {
        Title = "Сохранить архив проверки",
        Filter = $"Архив проверки (*{extension})|*{extension}",
        DefaultExt = extension,
        AddExtension = true,
        OverwritePrompt = true,
        FileName = Path.GetFileName(row.Path),
      };

      var owner = Window.GetWindow(this);
      if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true)
        return;

      string sourcePath = Path.GetFullPath(row.Path);
      string destinationPath = Path.GetFullPath(dialog.FileName);
      if (!string.Equals(Path.GetExtension(destinationPath), extension, StringComparison.OrdinalIgnoreCase))
        throw new IOException($"Имя файла должно заканчиваться на {extension}.");

      if (string.Equals(sourcePath, destinationPath, StringComparison.OrdinalIgnoreCase))
        throw new IOException("Выберите другое имя или папку: это исходный архив.");

      await Task.Run(() => SaveArchiveCopy(sourcePath, destinationPath, overwrite: true));
      NotificationHostService.Instance.Show("Архив сохранён", destinationPath, NotificationType.Success);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
    {
      Ask.LogLib.LoggerUtility.LogException("Не удалось сохранить копию архива проверки.", exception);
      NotificationHostService.Instance.Show("Не удалось сохранить архив", exception.Message, NotificationType.Error);
    }
    finally
    {
      _isSavingArchive = false;
    }
  }

  /// <summary>
  /// Копирует архив без переупаковки и заменяет файл назначения только после успешного копирования.
  /// </summary>
  private static void SaveArchiveCopy(string sourcePath, string destinationPath, bool overwrite)
  {
    string directory = Path.GetDirectoryName(destinationPath)
      ?? throw new IOException("Не удалось определить папку сохранения.");
    string temporaryPath = Path.Combine(directory, $".askrun-{Guid.NewGuid():N}.tmp");
    bool temporaryCreated = false;
    try
    {
      using (var source = File.OpenRead(sourcePath))
      using (var destination = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
      {
        temporaryCreated = true;
        source.CopyTo(destination);
      }

      File.Move(temporaryPath, destinationPath, overwrite);
      temporaryCreated = false;
    }
    finally
    {
      if (temporaryCreated)
      {
        try
        {
          File.Delete(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
          Ask.LogLib.LoggerUtility.LogException("Не удалось удалить временную копию архива.", exception);
        }
      }
    }
  }

  private void OpenArchive_Click(object sender, RoutedEventArgs e)
  {
    if (sender is Button { DataContext: ProtocolRow { HasExecution: true } row })
      OpenArchiveRequested?.Invoke(row.Path);
  }
}
