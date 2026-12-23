using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;
using Ask.Engine.ControlCommandAnalyser.Testing;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using UI.Controls.TextEditorControl;
using UI.Services;
using static Ask.LogLib.LoggerUtility;

namespace MainWindowProgram.Views.AutoTests;

public partial class AutoTestsView : UserControl
{
  private readonly string _root = Path.Combine(AppContext.BaseDirectory, "Archives", "AutoTestsTranslation");
  private const string ComparisonZoomWorkspace = "translation-autotests-comparison-font";
  private const double ComparisonDefaultFont = 14;
  private const double ComparisonMinFont = 10;
  private const double ComparisonMaxFont = 48;
  private readonly TextEditorUI _sourcePreview;
  private IReadOnlyList<TranslationTestCase> _cases = [];
  private TranslationCommandNode? _selectedCommand;
  private TranslationScenarioNode? _selectedCase;
  private TranslationTestCase? _displayedComparisonCase;
  private TranslationTestResult? _displayedComparisonResult;
  private readonly Dictionary<Guid, TranslationTestResult> _results = new();
  private CancellationTokenSource? _run;
  private Guid? _runningCaseId;
  private bool _loading;
  private bool _operationBusy;
  private bool _reading;
  private int _readVersion;

  public AutoTestsView()
  {
    InitializeComponent();
    _sourcePreview = TextEditorUI.CreateReadOnlyProgramPreview();
    AutomationProperties.SetName(_sourcePreview.TextEditor, "Исходный текст выбранного сценария");
    SourceHost.Content = _sourcePreview;
    Loaded += (_, _) =>
    {
      if (!IsRoot) return;
      LoadComparisonFont();
      if (CommandTree.ItemsSource == null) RefreshCommands();
    };
  }

  private void Comparison_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
  {
    if (!IsRoot || (Keyboard.Modifiers & ModifierKeys.Control) == 0 || e.Delta == 0) return;

    ChangeComparisonFont(e.Delta > 0);
    e.Handled = true;
  }

  private void LoadComparisonFont()
  {
    double size = ComparisonDefaultFont;
    try
    {
      if (new UiLayoutStorage().Read(ComparisonZoomWorkspace, RoleType.Root)?.LayoutJson is { Length: > 0 } bytes)
      {
        double saved = JsonSerializer.Deserialize<double>(bytes);
        if (saved is >= ComparisonMinFont and <= ComparisonMaxFont) size = saved;
      }
    }
    catch (Exception ex)
    {
      LogWarning($"Could not load auto-test comparison font size: {ex.Message}");
    }
    ComparisonSurface.SetValue(TextElement.FontSizeProperty, size);
  }

  private void ChangeComparisonFont(bool increase)
  {
    var current = (double)ComparisonSurface.GetValue(TextElement.FontSizeProperty);
    var next = Math.Clamp(current + (increase ? 1 : -1), ComparisonMinFont, ComparisonMaxFont);
    if (next == current) return;
    ComparisonSurface.SetValue(TextElement.FontSizeProperty, next);

    try
    {
      new UiLayoutStorage().Save(ComparisonZoomWorkspace, RoleType.Root,
        new UiLayoutData(JsonSerializer.SerializeToUtf8Bytes(next), null));
    }
    catch (Exception ex)
    {
      LogWarning($"Could not save auto-test comparison font size: {ex.Message}");
    }
  }

  private static bool IsRoot => RoleAuthorizationConfig.CurrentRole == RoleType.Root;
  private TranslationCommandNode? SelectedCommand => _selectedCommand;

  internal void RevokeAccess()
  {
    _run?.Cancel();
    Visibility = Visibility.Collapsed;
    IsEnabled = false;
    _cases = [];
    _results.Clear();
    _selectedCommand = null;
    _selectedCase = null;
    CommandTree.ItemsSource = null;
    ClearComparison(string.Empty);
    _sourcePreview.Text = string.Empty;
  }

  private void RefreshCommands()
  {
    if (!IsRoot) return;
    string? selected = SelectedCommand?.Command;
    var rows = TranslationTestCatalog.Commands.Select(command =>
      new TranslationCommandNode(command, File.Exists(Path.Combine(_root, command + TranslationTestCatalog.Extension)))).ToArray();
    var next = rows.FirstOrDefault(row => row.Command == selected)
      ?? rows.FirstOrDefault(row => row.CanExpand)
      ?? rows.FirstOrDefault(row => row.Command == "БП")
      ?? rows.FirstOrDefault();
    _loading = true;
    CommandTree.ItemsSource = rows;
    _loading = false;
    if (next != null) LoadSelection(next);
  }

  private async void LoadSelection(TranslationCommandNode selected)
  {
    if (!IsRoot || !IsEnabled) return;
    int version = ++_readVersion;
    _reading = true;
    _loading = true;
    if (_selectedCommand != null && _selectedCommand != selected)
    {
      _selectedCommand.IsSelected = false;
      _selectedCommand.IsExpanded = false;
      _selectedCommand.Cases = [];
    }
    _selectedCommand = selected;
    if (_selectedCase != null) _selectedCase.IsSelected = false;
    _selectedCase = null;
    selected.IsSelected = true;
    _loading = false;
    PackageTitle.Text = selected.Command + TranslationTestCatalog.Extension;
    _results.Clear();
    _cases = [];
    StatusText.Text = "Чтение набора…";
    ShowDetails();
    try
    {
      var cases = await Task.Run(() => TranslationTestCatalog.Read(_root, selected.Command));
      if (!IsRoot || !IsEnabled || version != _readVersion) return;
      _cases = cases;
      StatusText.Text = cases.Count == 0 ? "Набор пуст. Добавьте файлы программ контроля." : $"Сценариев: {cases.Count}.";
    }
    catch (Exception ex)
    {
      if (IsRoot && IsEnabled && version == _readVersion)
        StatusText.Text = "Не удалось открыть набор: " + ex.Message;
    }
    if (!IsRoot || !IsEnabled || version != _readVersion) return;
    _reading = false;
    _loading = true;
    selected.Cases = _cases.Select((item, index) => new TranslationScenarioNode(item, GetCaseStatus(item), index)).ToArray();
    selected.IsExpanded = selected.Cases.Count != 0;
    var first = selected.Cases.FirstOrDefault();
    SelectCase(first);
    _loading = false;
    if (first != null)
      _ = Dispatcher.InvokeAsync(() => RevealFirstScenario(selected, first), DispatcherPriority.Loaded);
  }

  private void RevealFirstScenario(TranslationCommandNode command, TranslationScenarioNode scenario)
  {
    if (_selectedCase == scenario) RevealScenario(command, scenario);
  }

  private void RevealScenario(TranslationCommandNode command, TranslationScenarioNode scenario)
  {
    if (!IsRoot || !IsEnabled || _selectedCommand != command || !command.IsExpanded) return;

    int index = command.IndexOfCase(scenario);
    if (index < 0) return;

    CommandTree.UpdateLayout();
    if (CommandTree.ItemContainerGenerator.ContainerFromItem(command) is not TreeViewItem)
    {
      FindItemsPanel(CommandTree)?.BringIndexIntoViewPublic(CommandTree.Items.IndexOf(command));
      CommandTree.UpdateLayout();
    }
    if (CommandTree.ItemContainerGenerator.ContainerFromItem(command) is not TreeViewItem group) return;

    FindItemsPanel(group)?.BringIndexIntoViewPublic(index);
    if (group.ItemContainerGenerator.ContainerFromItem(scenario) is TreeViewItem item)
      item.BringIntoView();
  }

  private static VirtualizingStackPanel? FindItemsPanel(DependencyObject root)
  {
    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
    {
      var child = VisualTreeHelper.GetChild(root, i);
      if ((child as VirtualizingStackPanel ?? FindItemsPanel(child)) is { } panel) return panel;
    }
    return null;
  }

  private void CommandTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
  {
    if (_loading || _operationBusy || !IsRoot) return;
    if (e.NewValue is TranslationCommandNode command)
    {
      if (command != SelectedCommand) LoadSelection(command);
      else SelectCase(null);
    }
    else if (e.NewValue is TranslationScenarioNode scenario)
    {
      SelectCase(scenario);
    }
  }

  private void CommandTree_Expanded(object sender, RoutedEventArgs e)
  {
    if (!_loading && !_operationBusy && IsRoot &&
        e.OriginalSource is TreeViewItem { DataContext: TranslationCommandNode command } &&
        command != SelectedCommand)
      LoadSelection(command);
  }

  private void SelectCase(TranslationScenarioNode? scenario)
  {
    // A virtualized container can be recycled before WPF writes its deselection back.
    bool wasLoading = _loading;
    _loading = true;
    if (_selectedCase != null && _selectedCase != scenario)
      _selectedCase.IsSelected = false;
    _selectedCase = scenario;
    if (scenario != null)
    {
      if (_selectedCommand != null) _selectedCommand.IsSelected = false;
      scenario.IsSelected = true;
    }
    _loading = wasLoading;
    ShowDetails();
  }
  private void Refresh_Click(object sender, RoutedEventArgs e)
  {
    if (IsRoot && _run == null) RefreshCommands();
  }

  private async void Import_Click(object sender, RoutedEventArgs e)
  {
    if (!IsRoot || _run != null || SelectedCommand is not { } selected) return;
    var dialog = new OpenFileDialog
    {
      Title = $"Добавить сценарии {selected.Command}", Filter = "Программы контроля (*.pk;*.pkw;*.txt)|*.pk;*.pkw;*.txt",
      Multiselect = true, CheckFileExists = true,
    };
    if (dialog.ShowDialog(Window.GetWindow(this)) != true || !IsRoot) return;
    SetBusy(true);
    try
    {
      var imported = await Task.Run(() => dialog.FileNames.Select(path =>
        new TranslationTestCase(Guid.NewGuid(), Path.GetFileName(path),
          new FileInfo(path).Length > 2 * 1024 * 1024
            ? throw new InvalidDataException($"Файл {Path.GetFileName(path)} слишком большой.")
            : EncodingService.ReadFile(path, Encoding.UTF8, encrypted: false).Text)).ToArray());
      if (!IsRoot || !IsEnabled) return;
      var existing = TranslationTestCatalog.Read(_root, selected.Command);
      TranslationTestCatalog.Save(_root, selected.Command, existing.Concat(imported).ToArray());
      RefreshCommands();
    }
    catch (Exception ex)
    {
      if (IsRoot && IsEnabled) StatusText.Text = "Не удалось добавить сценарии: " + ex.Message;
    }
    finally { SetBusy(false); }
  }

  private async void Run_Click(object sender, RoutedEventArgs e) => await RunCasesAsync(null);

  private async void RunSelected_Click(object sender, RoutedEventArgs e)
  {
    if (_selectedCase != null) await RunCasesAsync(_selectedCase.Item.Id);
  }

  private async void RunCase_Click(object sender, RoutedEventArgs e)
  {
    if (sender is Button { DataContext: TranslationScenarioNode row })
      await RunCasesAsync(row.Item.Id);
  }

  private async Task RunCasesAsync(Guid? caseId)
  {
    if (!IsRoot || !IsEnabled || _run != null || _operationBusy || _reading ||
        SelectedCommand is not { } command) return;

    var cases = caseId == null ? _cases : _cases.Where(item => item.Id == caseId.Value).ToArray();
    if (cases.Count == 0) return;
    if (caseId != null) SelectCase(command.Cases.FirstOrDefault(row => row.Item.Id == caseId));
    using var run = new CancellationTokenSource();
    _run = run;
    _runningCaseId = caseId;
    SetBusy(true);
    if (caseId == null) _results.Clear();
    RefreshResults();
    int total = cases.Count;
    int completed = 0;
    StatusText.Text = caseId == null ? $"Выполняется: 0 из {total}" : $"Выполняется: {cases[0].Name}";
    CancelButton.Visibility = Visibility.Visible;
    try
    {
      foreach (var item in cases)
      {
        run.Token.ThrowIfCancellationRequested();
        if (!IsRoot || !IsEnabled) break;
        var result = await Task.Run(() => TranslationTestCatalog.Run(item, run.Token, command.Command), run.Token);
        if (!IsRoot || !IsEnabled || run.IsCancellationRequested) break;
        _results[item.Id] = result;
        completed++;
        if (caseId == null && (completed % 10 == 0 || completed == total))
        {
          StatusText.Text = $"Выполняется: {completed} из {total}";
          RefreshResults();
        }
      }

      if (IsRoot && IsEnabled)
      {
        int Count(TranslationTestStatus status) => _results.Values.Count(result => result.Status == status);
        StatusText.Text = run.IsCancellationRequested ? $"Остановлено: {completed} из {total}." :
          $"Прошло: {Count(TranslationTestStatus.Passed)} · Не прошло: {Count(TranslationTestStatus.Mismatch)} · " +
          $"Без эталона: {Count(TranslationTestStatus.NoExpectation)} · Ошибки прогона: {Count(TranslationTestStatus.Error)}";
      }
    }
    catch (OperationCanceledException)
    {
      if (IsRoot && IsEnabled) StatusText.Text = $"Остановлено: {completed} из {total}.";
    }
    finally
    {
      _run = null;
      _runningCaseId = null;
      CancelButton.Visibility = Visibility.Collapsed;
      if (IsRoot && IsEnabled)
      {
        RefreshResults();
        PrioritizeFailures(command, revealFirstFailure: caseId == null || IsFailed(cases[0].Id));
      }
      SetBusy(false);
    }
  }

  private void Cancel_Click(object sender, RoutedEventArgs e) => _run?.Cancel();

  private void Save_Click(object sender, RoutedEventArgs e)
  {
    if (!IsRoot || _run != null || SelectedCommand is not { } command ||
        _selectedCase is not { } row || !_results.TryGetValue(row.Item.Id, out var result) ||
        result.Status == TranslationTestStatus.Error) return;

    if (System.Windows.MessageBox.Show(Window.GetWindow(this),
          $"Сохранить фактическую диагностику «{row.Name}» как ожидаемую?",
          "Сохранение эталона", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes || !IsRoot)
      return;
    try
    {
      var current = TranslationTestCatalog.Read(_root, command.Command);
      var original = current.SingleOrDefault(item => item.Id == row.Item.Id);
      if (original == null || original.Source != row.Item.Source ||
          !(original.Expected ?? []).SequenceEqual(row.Item.Expected ?? []) ||
          (original.Expected == null) != (row.Item.Expected == null) ||
          !(original.ExpectedRmPairs ?? []).SequenceEqual(row.Item.ExpectedRmPairs ?? []) ||
          (original.ExpectedRmPairs == null) != (row.Item.ExpectedRmPairs == null) ||
          !(original.ExpectedSi ?? []).SequenceEqual(row.Item.ExpectedSi ?? []) ||
          (original.ExpectedSi == null) != (row.Item.ExpectedSi == null) || original.ExpectedErrorLine != row.Item.ExpectedErrorLine ||
          !(original.ExpectedPi ?? []).SequenceEqual(row.Item.ExpectedPi ?? []) ||
          (original.ExpectedPi == null) != (row.Item.ExpectedPi == null) ||
          !(original.ExpectedBp ?? []).SequenceEqual(row.Item.ExpectedBp ?? []) ||
          (original.ExpectedBp == null) != (row.Item.ExpectedBp == null) ||
          !(original.ExpectedUp ?? []).SequenceEqual(row.Item.ExpectedUp ?? []) ||
          (original.ExpectedUp == null) != (row.Item.ExpectedUp == null) ||
            !(original.ExpectedText ?? []).SequenceEqual(row.Item.ExpectedText ?? []) ||
            (original.ExpectedText == null) != (row.Item.ExpectedText == null) ||
            original.ExpectationReason != row.Item.ExpectationReason || original.VshProfile != row.Item.VshProfile)
        throw new InvalidDataException("Сценарий изменился на диске. Обновите набор и повторите прогон.");
      var saved = original with { Expected = TranslationTestCatalog.ToExpected(result.Diagnostics), ExpectedRmPairs = result.RmPairs?.ToArray(), ExpectedSi = result.Si?.ToArray(), ExpectedErrorLine = null, ExpectedPi = result.Pi?.ToArray(), ExpectedBp = result.Bp?.ToArray(), ExpectedUp = result.Up?.ToArray(), ExpectedText = result.TextFields?.ToArray(), ExpectationReason = null };
      var cases = current.Select(item => item.Id == saved.Id ? saved : item).ToArray();
      TranslationTestCatalog.Save(_root, command.Command, cases);
      _cases = cases;
      _results.Remove(saved.Id);
      row.Item = saved;
      PrioritizeFailures(command);
      RefreshResults();
      StatusText.Text = "Эталон сохранён. Запустите повторную проверку.";
    }
    catch (Exception ex) { StatusText.Text = "Не удалось сохранить эталон: " + ex.Message; }
  }

  private void SetBusy(bool busy)
  {
    _operationBusy = busy;
    CommandTree.IsEnabled = CategoryPicker.IsEnabled = RefreshButton.IsEnabled = !busy;
    UpdateActions(busy);
  }

  private void UpdateActions(bool busy = false)
  {
    bool available = IsRoot && IsEnabled && _run == null && !busy && !_operationBusy && !_reading;
    RunButton.IsEnabled = available && _cases.Count > 0;
    CommandTree.Tag = available;
    RunSelectedButton.IsEnabled = available && _selectedCase != null;
    ImportButton.IsEnabled = available && SelectedCommand != null;
    SaveButton.IsEnabled = available && _selectedCase is { } row &&
      _results.TryGetValue(row.Item.Id, out var result) && result.Status != TranslationTestStatus.Error;
  }

  private bool IsFailed(Guid id) =>
    _results.TryGetValue(id, out var result) &&
    result.Status is TranslationTestStatus.Error or TranslationTestStatus.Mismatch;

  private void PrioritizeFailures(TranslationCommandNode command, bool revealFirstFailure = false)
  {
    var selected = _selectedCase;
    bool wasLoading = _loading;
    _loading = true;
    try
    {
      command.PrioritizeFailures(IsFailed);
      if (selected != null) selected.IsSelected = true;
    }
    finally { _loading = wasLoading; }

    if (revealFirstFailure && command.Cases.FirstOrDefault() is { } first && IsFailed(first.Item.Id))
      _ = Dispatcher.InvokeAsync(() => RevealScenario(command, first), DispatcherPriority.Loaded);
  }

  private void RefreshResults()
  {
    if (SelectedCommand != null)
    {
      foreach (var row in SelectedCommand.Cases)
        row.Status = GetCaseStatus(row.Item);
    }
    ShowDetails();
  }

  private string GetCaseStatus(TranslationTestCase item) =>
    _runningCaseId == item.Id ? "Выполняется"
    : _results.TryGetValue(item.Id, out var result) ? LocalStatus(result.Status)
    : item.Expected != null || item.ExpectedRmPairs != null || item.ExpectedSi != null || item.ExpectedErrorLine != null || item.ExpectedPi != null || item.ExpectedBp != null || item.ExpectedUp != null || item.ExpectedText != null ? "Не запускался" : "Без эталона";
  private void ShowDetails()
  {
    if (Details == null || _sourcePreview == null) return;
    ScenarioTitle.Text = _selectedCase?.Name ?? "Выберите сценарий в дереве";
    if (!IsRoot || _selectedCase is not { } row)
    {
      if (_sourcePreview.Text.Length != 0) _sourcePreview.Text = string.Empty;
      ClearComparison(IsRoot ? "Выберите сценарий в дереве." : string.Empty);
      UpdateActions();
      return;
    }
    if (_sourcePreview.Text != row.Item.Source)
    {
      _sourcePreview.Text = row.Item.Source;
      _sourcePreview.TextEditor.ScrollToHome();
    }
    _results.TryGetValue(row.Item.Id, out var result);
    if (!ReferenceEquals(_displayedComparisonCase, row.Item) || !ReferenceEquals(_displayedComparisonResult, result))
    {
      var rows = TranslationResultComparison.Build(row.Item, result);
      Details.ItemsSource = rows;
      int matched = rows.Count(line => line.Kind == "Match");
      int missing = rows.Count(line => line.Kind is "Missing" or "Changed");
      int added = rows.Count(line => line.ActualMarker.Length != 0);
      ComparisonSummary.Text = result?.Status switch
      {
        null => "Сравнение появится после запуска сценария.",
        TranslationTestStatus.Error => "Сравнение недоступно: ошибка прогона.",
        TranslationTestStatus.NoExpectation => "Сравнение недоступно: нет эталона.",
        _ => $"Совпало: {matched}     − Не хватило: {missing}     + Лишнее: {added}",
      };
      _displayedComparisonCase = row.Item;
      _displayedComparisonResult = result;
      FindComparisonScrollViewer(Details)?.ScrollToTop();
    }
    UpdateActions();
  }

  private void ClearComparison(string message)
  {
    _displayedComparisonCase = null;
    _displayedComparisonResult = null;
    Details.ItemsSource = null;
    ComparisonSummary.Text = message;
  }

  private static ScrollViewer? FindComparisonScrollViewer(ItemsControl details) =>
    VisualTreeHelper.GetChildrenCount(details) > 0 ? VisualTreeHelper.GetChild(details, 0) as ScrollViewer : null;
  private static string LocalStatus(TranslationTestStatus status) => status switch
  {
    TranslationTestStatus.Passed => "Прошёл",
    TranslationTestStatus.Mismatch => "Не прошёл",
    TranslationTestStatus.NoExpectation => "Без эталона",
    _ => "Ошибка прогона",
  };
}

internal abstract class TranslationTreeNode : INotifyPropertyChanged
{
  private bool _isSelected;
  private bool _isExpanded;

  public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
  public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
  public abstract bool CanExpand { get; }
  public event PropertyChangedEventHandler? PropertyChanged;

  protected bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
  {
    if (EqualityComparer<T>.Default.Equals(field, value)) return false;
    field = value;
    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    return true;
  }

  protected void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

internal sealed class TranslationCommandNode(string command, bool hasPackage) : TranslationTreeNode
{
  private ObservableCollection<TranslationScenarioNode> _cases = [];

  public string Command { get; } = command;
  public override bool CanExpand => hasPackage;
  public string State => !hasPackage ? "Нет набора" : Cases.Count == 0 ? "APKTT" : Cases.Count.ToString();
  public IReadOnlyList<TranslationScenarioNode> Cases
  {
    get => _cases;
    set { if (Set(ref _cases, new ObservableCollection<TranslationScenarioNode>(value))) Notify(nameof(State)); }
  }

  public int IndexOfCase(TranslationScenarioNode scenario) => _cases.IndexOf(scenario);

  public void PrioritizeFailures(Func<Guid, bool> isFailed)
  {
    var ordered = _cases.OrderByDescending(row => isFailed(row.Item.Id)).ThenBy(row => row.CatalogIndex).ToArray();
    for (int target = 0; target < ordered.Length; target++)
    {
      if (ReferenceEquals(_cases[target], ordered[target])) continue;
      _cases.Move(_cases.IndexOf(ordered[target]), target);
    }
  }
}

internal sealed class TranslationScenarioNode(TranslationTestCase item, string status, int catalogIndex) : TranslationTreeNode
{
  private string _status = status;

  public TranslationTestCase Item { get; set; } = item;
  public string Name => Item.Name;
  public int CatalogIndex { get; } = catalogIndex;
  public override bool CanExpand => false;
  public string Status
  {
    get => _status;
    set { if (Set(ref _status, value)) Notify(nameof(Badge)); }
  }
  public string Badge => Status switch
  {
    "Прошёл" => "OK",
    "Не прошёл" => "Сбой",
    "Ошибка прогона" => "Ошибка",
    "Выполняется" => "…",
    "Без эталона" => "Нет эт.",
    _ => "—",
  };
}
