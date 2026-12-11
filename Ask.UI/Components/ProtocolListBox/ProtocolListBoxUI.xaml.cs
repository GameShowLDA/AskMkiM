using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Config.Base;
using Ask.Core.Services.Protocols;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.UI.Controls.TextEditorControl;
using Ask.UI.Services.Notifications;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Components.ProtocolListBox
{
  /// <summary>
  /// Плоский и виртуализируемый вывод протокола.
  /// Главные команды отображаются отдельными строками-заголовками,
  /// а их содержимое вставляется в общий список только пока команда раскрыта.
  /// </summary>
  public partial class ProtocolListBoxUI : UserControl, IMessageOutputService
  {
    private const double MinFontSize = 12.0;
    private const double MaxFontSize = 48.0;
    private const double ZoomStep = 1.0;
    private const double DefaultFontSize = 20.0;
    private const double MouseWheelScrollStep = 48.0;
    private const double ScrollEndTolerance = 2.0;
    private readonly List<ShowMessageModel> _historyMessages = new();
    private readonly List<(int LineNumber, ErrorOverviewSeverity Severity, string Message)> _errorOverviewDiagnostics = new();
    private readonly List<(int LineNumber, ErrorOverviewSeverity Severity, string Message)> _overviewDiagnostics = new();
    private ScrollViewer? _protocolScrollViewer;
    private bool _protocolScrollViewerSubscribed;
    private ProtocolCommandGroup? _currentGroup;
    private ProtocolCommandGroup? _pendingGroup;
    private int _errorOverviewIndex = -1;
    private ShowMessageModel? _activeErrorMessage;
    private readonly Dictionary<ShowMessageModel, int> _messageIndices = new();
    private readonly DispatcherTimer _overviewUpdateTimer;
    private bool _overviewDiagnosticsDirty;
    private bool _visibleIndicesDirty = true;
    private readonly Dictionary<ProtocolDisplayItem, int> _visibleIndices = new();
    private readonly Dictionary<ShowMessageModel, ProtocolDisplayItem> _messageItems = new();
    private readonly Dictionary<ProtocolDisplayItem, ProtocolCommandGroup> _itemGroups = new();
    private ProtocolDisplayItem? _lastMessageItem;
    private bool _scrollMetricsUpdateRequested;
    private bool _scrollToEndRequested;
    private bool _followTail = true;
    private bool _settingsSubscribed;
    private bool _themeSubscribed;

    public static readonly DependencyProperty ProtocolFontSizeProperty =
      DependencyProperty.Register(
        nameof(ProtocolFontSize),
        typeof(double),
        typeof(ProtocolListBoxUI),
        new PropertyMetadata(DefaultFontSize));

    /// <summary>
    /// Размер шрифта строк протокола.
    /// </summary>
    public double ProtocolFontSize
    {
      get => (double)GetValue(ProtocolFontSizeProperty);
      set => SetValue(ProtocolFontSizeProperty, value);
    }

    /// <summary>
    /// Видимые строки плоского списка.
    /// </summary>
    public ObservableCollection<ProtocolDisplayItem> DisplayItems { get; } = new ProtocolDisplayCollection();

    public string Header { get; set; } = string.Empty;

    public bool HasRetryAction => throw new NotImplementedException();

    public bool ClickRetry
    {
      get => throw new NotImplementedException();
      set => throw new NotImplementedException();
    }

    public IButtonService ButtonService
    {
      get => throw new NotImplementedException();
      set => throw new NotImplementedException();
    }

    public ProtocolListBoxUI()
    {
      InitializeComponent();
      _overviewUpdateTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
      {
        Interval = TimeSpan.FromMilliseconds(100)
      };
      _overviewUpdateTimer.Tick += (_, _) => FlushOverviewUpdate();
      InitializeOutputQueue();
      InitializeDrawingRenderer();
      errorOverviewBar.SetPositionPreviewFactory(GetOverviewPreview);
      DisplayItems.CollectionChanged += DisplayItems_CollectionChanged;
      PreviewKeyDown += ProtocolListBoxUI_PreviewKeyDown;
      Loaded += ProtocolListBoxUI_Loaded;
      Unloaded += ProtocolListBoxUI_Unloaded;
    }

    private void DisplayItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
      if (!_visibleIndicesDirty && DisplayItems is ProtocolDisplayCollection { AppendResetStart: >= 0 } batch)
      {
        for (int i = batch.AppendResetStart; i < DisplayItems.Count; i++)
          _visibleIndices[DisplayItems[i]] = i;
      }
      else if (!_visibleIndicesDirty && e.Action == NotifyCollectionChangedAction.Add &&
          e.NewItems != null && e.NewStartingIndex == DisplayItems.Count - e.NewItems.Count)
      {
        for (int i = 0; i < e.NewItems.Count; i++)
          _visibleIndices[(ProtocolDisplayItem)e.NewItems[i]!] = e.NewStartingIndex + i;
      }
      else if (!_visibleIndicesDirty && e.Action == NotifyCollectionChangedAction.Remove &&
               e.OldItems != null && e.OldStartingIndex == DisplayItems.Count)
      {
        foreach (ProtocolDisplayItem item in e.OldItems)
          _visibleIndices.Remove(item);
      }
      else
      {
        _visibleIndicesDirty = true;
      }

      var drawingRows = (ProtocolDisplayCollection)DisplayItems;
      DrawingViewport.RowsChanged(e, drawingRows.AppendResetStart, drawingRows.RangeChange);
      RequestOverviewUpdate(diagnosticsChanged: false);
    }

    private void ProtocolListBoxUI_Loaded(object sender, RoutedEventArgs e)
    {
      EnablePreferredDrawingRenderer();
      if (!UsesDrawingRenderer) ConnectLegacyScrollViewer();
      RefreshErrorOverviewViewport();
      RefreshVerticalScrollBar();
      Dispatcher.BeginInvoke(
        () => RefreshOverviewPositions(_protocolScrollViewer?.ExtentHeight ?? 0),
        DispatcherPriority.ContextIdle);

      if (!_themeSubscribed)
      {
        ThemeSettings.ThemeChanged += ProtocolListBoxUI_ThemeChanged;
        _themeSubscribed = true;
      }

      if (!_settingsSubscribed)
      {
        UserInterfaceConfig.SaveUserInterfaceEvent += ProtocolListBoxUI_UserInterfaceSettingsSaved;
        ProtocolConfig.SaveProtocolEvent += ProtocolListBoxUI_ProtocolSettingsSaved;
        _settingsSubscribed = true;
      }
    }

    private void ProtocolListBoxUI_Unloaded(object sender, RoutedEventArgs e)
    {
      _tailTimer.Stop();
      if (_protocolScrollViewerSubscribed && _protocolScrollViewer != null)
      {
        _protocolScrollViewer.ScrollChanged -= ProtocolScrollViewer_ScrollChanged;
        _protocolScrollViewerSubscribed = false;
      }

      if (!_themeSubscribed)
      {
        return;
      }

      ThemeSettings.ThemeChanged -= ProtocolListBoxUI_ThemeChanged;
      _themeSubscribed = false;

      if (_settingsSubscribed)
      {
        UserInterfaceConfig.SaveUserInterfaceEvent -= ProtocolListBoxUI_UserInterfaceSettingsSaved;
        ProtocolConfig.SaveProtocolEvent -= ProtocolListBoxUI_ProtocolSettingsSaved;
        _settingsSubscribed = false;
      }
    }

    private void ProtocolListBoxUI_ThemeChanged(ThemeMode theme)
    {
      Dispatcher.BeginInvoke(
        new Action(RefreshThemeColors),
        DispatcherPriority.Loaded);
    }

    private void ProtocolListBoxUI_UserInterfaceSettingsSaved(UserInterfaceDto _)
    {
      Dispatcher.BeginInvoke(
        new Action(RefreshVisibleState),
        DispatcherPriority.Loaded);
    }

    private void ProtocolListBoxUI_ProtocolSettingsSaved(SettingsProtocolDto _)
    {
      Dispatcher.BeginInvoke(
        new Action(RefreshVisibleState),
        DispatcherPriority.Loaded);
    }

    private async void ProtocolListBoxUI_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (HandleZoomShortcuts(e))
      {
        return;
      }

      if (e.Key == Key.F8 &&
          (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
      {
        NavigateToOverviewError(Keyboard.Modifiers == ModifierKeys.Shift);
        e.Handled = true;
        return;
      }

      if (Keyboard.FocusedElement is ProtocolServiceLogsBox &&
          Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.A || e.Key == Key.C))
      {
        return;
      }

      if (e.OriginalSource is TextBox textBox)
      {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
        {
          textBox.SelectAll();
          e.Handled = true;
          return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C && textBox.SelectionLength > 0)
        {
          Clipboard.SetText(textBox.SelectedText);
          e.Handled = true;
          return;
        }
      }

      if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
      {
        if (UsesDrawingRenderer) DrawingViewport.SelectAllRows();
        else ProtocolListBox.SelectAll();
        e.Handled = true;
        return;
      }

      if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
      {
        CopySelectedLines();
        e.Handled = true;
        return;
      }

      if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.P)
      {
        e.Handled = true;

        var text = GetText();
        await PrintOperationNotificationService.PrintTextAsync(text, "Печать протокола");
      }
    }

    private void CopySelectedLines()
    {
      if (UsesDrawingRenderer)
      {
        string renderedSelection = DrawingViewport.GetSelectedText(FormatDisplayItemForClipboard);
        if (renderedSelection.Length > 0) Clipboard.SetText(renderedSelection);
        return;
      }

      var selected = ProtocolListBox.SelectedItems
        .OfType<ProtocolDisplayItem>()
        .ToHashSet();
      if (selected.Count == 0)
        return;

      string text = string.Join(
        Environment.NewLine,
        DisplayItems
          .Where(selected.Contains)
          .Select(item => FormatDisplayItemForClipboard(item.Message)));

      if (!string.IsNullOrEmpty(text))
        Clipboard.SetText(text);
    }

    private static string FormatDisplayItemForClipboard(ShowMessageModel message)
    {
      string line = ExecutionProtocolLineFormatter.Format(message);
      if (string.IsNullOrEmpty(message.Debug))
        return line;

      return string.IsNullOrEmpty(line)
        ? message.Debug.TrimStart('\r', '\n')
        : line + message.Debug;
    }

    private void ProtocolListBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
      if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
      {
        if (e.Delta > 0)
        {
          Zoom(true);
        }
        else if (e.Delta < 0)
        {
          Zoom(false);
        }

        e.Handled = true;
        return;
      }

      if (_protocolScrollViewer != null)
      {
        double delta = -e.Delta / 120.0 * (SystemParameters.WheelScrollLines < 0
          ? _protocolScrollViewer.ViewportHeight
          : SystemParameters.WheelScrollLines * MouseWheelScrollStep / 3.0);
        _protocolScrollViewer.ScrollToVerticalOffset(_protocolScrollViewer.VerticalOffset + delta);
        e.Handled = true;
      }
    }

    private void ProtocolScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
      if (UsesDrawingRenderer) return;
      if (e.VerticalChange != 0 && e.ExtentHeightChange == 0)
      {
        _followTail = IsScrolledToEnd();
      }

      RequestScrollMetricsUpdate();
    }

    private void RequestScrollMetricsUpdate()
    {
      if (_scrollMetricsUpdateRequested)
      {
        return;
      }

      _scrollMetricsUpdateRequested = true;
      Dispatcher.BeginInvoke(() =>
      {
        _scrollMetricsUpdateRequested = false;
        RefreshVerticalScrollBar();
        RefreshErrorOverviewViewport();
      }, DispatcherPriority.Render);
    }

    private void RefreshVerticalScrollBar()
    {
      if (SyncDrawingScrollBar()) return;
      if (_protocolScrollViewer == null) return;
      ProtocolVerticalScrollBar.Maximum = _protocolScrollViewer.ScrollableHeight;
      ProtocolVerticalScrollBar.ViewportSize = _protocolScrollViewer.ViewportHeight;
      ProtocolVerticalScrollBar.LargeChange = _protocolScrollViewer.ViewportHeight;
      ProtocolVerticalScrollBar.SmallChange = MouseWheelScrollStep;
      ProtocolVerticalScrollBar.Value = _protocolScrollViewer.VerticalOffset;
      ProtocolVerticalScrollBar.Visibility = _protocolScrollViewer.ScrollableHeight > 0
        ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ProtocolVerticalScrollBar_Scroll(object sender, ScrollEventArgs e)
    {
      if (ScrollDrawingViewport(e)) return;
      // Отпускание ползунка не меняет позицию и не отменяет последнее решение о прокрутке.
      if (_protocolScrollViewer == null || e.ScrollEventType == ScrollEventType.EndScroll)
      {
        return;
      }

      _followTail = e.ScrollEventType == ScrollEventType.Last ||
        e.NewValue >= ProtocolVerticalScrollBar.Maximum - ScrollEndTolerance;

      if (_followTail)
      {
        _protocolScrollViewer.ScrollToVerticalOffset(_protocolScrollViewer.ExtentHeight);
        // Высота журнала может увеличиться между перетаскиванием и обновлением разметки.
        RequestScrollToEnd();
      }
      else
      {
        _protocolScrollViewer.ScrollToVerticalOffset(e.NewValue);
      }
    }

    private void RefreshErrorOverviewViewport()
    {
      if (UpdateDrawingOverviewViewport()) return;
      if (_protocolScrollViewer == null || _protocolScrollViewer.ExtentHeight <= 0)
      {
        errorOverviewBar.SetViewport(0, 1);
        return;
      }

      double extent = _protocolScrollViewer.ExtentHeight;
      errorOverviewBar.SetViewport(_protocolScrollViewer.VerticalOffset / extent,
        (_protocolScrollViewer.VerticalOffset + _protocolScrollViewer.ViewportHeight) / extent);

    }

    private void RefreshOverviewPositions(double extent)
    {
      if (_visibleIndicesDirty)
      {
        _visibleIndices.Clear();
        for (int i = 0; i < DisplayItems.Count; i++) _visibleIndices[DisplayItems[i]] = i;
        _visibleIndicesDirty = false;
      }

      if (UsesDrawingRenderer)
      {
        PositionDrawingOverviewMarkers();
        return;
      }

      if (_protocolScrollViewer == null || extent <= 0) return;
      if (_overviewDiagnostics.Count == 0)
      {
        errorOverviewBar.SetLinePositions(_emptyOverviewPositions, ScrollToOverviewPosition);
        return;
      }

      var samples = new SortedDictionary<int, double> { [0] = 0, [DisplayItems.Count] = extent };
      var panel = FindVisualChild<VirtualizingStackPanel>(ProtocolListBox);
      var presenter = FindVisualChild<ScrollContentPresenter>(_protocolScrollViewer!);
      if (panel != null && presenter != null)
      {
        foreach (var container in panel.Children.OfType<ListBoxItem>())
        {
          if (container.DataContext is not ProtocolDisplayItem item ||
              !_visibleIndices.TryGetValue(item, out int index)) continue;
          double offset = container.TranslatePoint(new Point(), presenter).Y + _protocolScrollViewer!.VerticalOffset;
          if (index > 0) samples[index] = Math.Clamp(offset, 0, extent);
          if (index + 1 < DisplayItems.Count)
            samples[index + 1] = Math.Clamp(offset + container.ActualHeight, 0, extent);
        }
      }
      var anchors = samples.Select(pair => (Index: pair.Key, Offset: pair.Value)).ToArray();
      var positions = new Dictionary<int, double>();
      foreach (var diagnostic in _overviewDiagnostics)
      {
        var message = _historyMessages[diagnostic.LineNumber - 1];
        if (!_messageItems.TryGetValue(message, out var item)) continue;
        if (_itemGroups.TryGetValue(item, out var group) && !group.IsExpanded) item = group.HeaderItem;
        if (_visibleIndices.TryGetValue(item, out int index))
          positions[diagnostic.LineNumber] = ProjectOverviewOffset(index, anchors) / extent;
      }
      errorOverviewBar.SetLinePositions(positions, ScrollToOverviewPosition);
    }

    private static readonly IReadOnlyDictionary<int, double> _emptyOverviewPositions = new Dictionary<int, double>();

    private void ScrollToOverviewPosition(double fraction)
    {
      if (_protocolScrollViewer == null) return;
      _followTail = false;
      _protocolScrollViewer.ScrollToVerticalOffset(Math.Max(0,
        fraction * _protocolScrollViewer.ExtentHeight - _protocolScrollViewer.ViewportHeight / 2));
    }

    // Нереализованные строки виртуализированного списка оцениваются между измеренными границами.
    internal static double ProjectOverviewOffset(int index, IReadOnlyList<(int Index, double Offset)> anchors)
    {
      int low = 0;
      int high = anchors.Count - 1;
      while (high - low > 1)
      {
        int middle = (low + high) / 2;
        if (anchors[middle].Index <= index) low = middle;
        else high = middle;
      }
      var start = anchors[low];
      var end = anchors[high];
      if (end.Index == start.Index) return start.Offset;
      double fraction = Math.Clamp((double)(index - start.Index) / (end.Index - start.Index), 0, 1);
      return start.Offset + fraction * (end.Offset - start.Offset);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
      if (parent == null)
      {
        return null;
      }

      int childrenCount = VisualTreeHelper.GetChildrenCount(parent);

      for (int i = 0; i < childrenCount; i++)
      {
        var child = VisualTreeHelper.GetChild(parent, i);

        if (child is T typedChild)
        {
          return typedChild;
        }

        var result = FindVisualChild<T>(child);
        if (result != null)
        {
          return result;
        }
      }

      return null;
    }

    public IReadOnlyList<ShowMessageModel> GetMessagesSnapshot()
    {
      return Dispatcher.CheckAccess() ? SnapshotOutput() : Dispatcher.Invoke(SnapshotOutput);
    }

    /// <summary>
    /// Загружает сохранённые сообщения в представление протокола.
    /// </summary>
    public void LoadMessages(IEnumerable<ShowMessageModel> messages)
    {
      ArgumentNullException.ThrowIfNull(messages);

      _historyMessages.Clear();
      bool useSyntaxHighlighting = UserInterfaceConfig.GetSyntaxHighlighting();
      bool useCommandBackgroundHighlighting = UserInterfaceConfig.GetCommandBodyBackgroundHighlighting();
      bool useChainPointBackgroundHighlighting = UserInterfaceConfig.GetChainPointBodyBackgroundHighlighting();

      foreach (var message in messages)
      {
        ApplyThemeColors(
          message,
          useSyntaxHighlighting,
          useCommandBackgroundHighlighting,
          useChainPointBackgroundHighlighting);
        _historyMessages.Add(message);
      }

      RestoreVisibleItems();
      UpdateOutputCount();
    }

    private bool HandleZoomShortcuts(KeyEventArgs e)
    {
      if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
      {
        return false;
      }

      switch (e.Key)
      {
        case Key.OemPlus:
        case Key.Add:
          Zoom(true);
          e.Handled = true;
          return true;

        case Key.OemMinus:
        case Key.Subtract:
          Zoom(false);
          e.Handled = true;
          return true;

        case Key.D0:
        case Key.NumPad0:
          ResetZoom();
          e.Handled = true;
          return true;
      }

      return false;
    }

    private void Zoom(bool zoomIn)
    {
      var candidate = zoomIn
        ? ProtocolFontSize + ZoomStep
        : ProtocolFontSize - ZoomStep;

      SetProtocolFontSize(Clamp(candidate, MinFontSize, MaxFontSize));
    }

    private void ResetZoom()
    {
      SetProtocolFontSize(DefaultFontSize);
    }

    private void SetProtocolFontSize(double size)
    {
      ProtocolFontSize = size;
      if (UsesDrawingRenderer) DrawingViewport.UpdateAppearance(size);
    }

    private static double Clamp(double value, double min, double max)
      => Math.Max(min, Math.Min(max, value));

    public Task<int> RemoveLastLinesAsync(int count = 1)
    {
      return QueueOutput(() => RemoveLastLines(count));
    }

    private int RemoveLastLines(int count)
    {
      int linesToRemove = Math.Min(count, _historyMessages.Count);
      if (linesToRemove <= 0)
        return 0;

      int remaining = _historyMessages.Count - linesToRemove;
      for (int i = _historyMessages.Count - 1; i >= remaining; i--)
      {
        var message = _historyMessages[i];
        RemoveLastVisibleMessage(message);
        if (_messageItems.TryGetValue(message, out var item) &&
            ReferenceEquals(item.Message, message)) _itemGroups.Remove(item);
        _messageItems.Remove(message);
        _messageIndices.Remove(message);
        if (ReferenceEquals(_activeErrorMessage, message)) _activeErrorMessage = null;
      }

      _historyMessages.RemoveRange(remaining, linesToRemove);
      _lastMessageItem = remaining > 0 &&
        _messageItems.TryGetValue(_historyMessages[^1], out var tailItem) ? tailItem : null;

      // Tail changes leave all earlier line numbers intact; update only removed markers.
      bool removedDiagnostic = _overviewDiagnostics.Count > 0 && _overviewDiagnostics[^1].LineNumber > remaining;
      while (_overviewDiagnostics.Count > 0 && _overviewDiagnostics[^1].LineNumber > remaining)
        _overviewDiagnostics.RemoveAt(_overviewDiagnostics.Count - 1);
      while (_errorOverviewDiagnostics.Count > 0 && _errorOverviewDiagnostics[^1].LineNumber > remaining)
        _errorOverviewDiagnostics.RemoveAt(_errorOverviewDiagnostics.Count - 1);
      if (_errorOverviewIndex >= _errorOverviewDiagnostics.Count) _errorOverviewIndex = -1;
      RequestOverviewUpdate(diagnosticsChanged: removedDiagnostic);
      return linesToRemove;
    }

    private void RemoveLastVisibleMessage(ShowMessageModel removedMessage)
    {
      if (_pendingGroup != null && ReferenceEquals(_pendingGroup.HeaderItem.Message, removedMessage))
      {
        RemoveVisibleTailItem(_pendingGroup.HeaderItem);
        _pendingGroup = null;
        return;
      }

      if (_currentGroup != null && _currentGroup.BodyItems.Count > 0)
      {
        var lastBodyItem = _currentGroup.BodyItems[^1];
        if (ReferenceEquals(lastBodyItem.Message, removedMessage))
        {
          if (RemoveVisibleTailItem(lastBodyItem))
          {
            _currentGroup.VisibleBodyCount--;
          }

          _currentGroup.RemoveLastBodyItem(removedMessage);
          return;
        }
      }

      var lastDisplayItem = DisplayItems.LastOrDefault();
      if (lastDisplayItem != null && ReferenceEquals(lastDisplayItem.Message, removedMessage))
      {
        RemoveVisibleTailItem(lastDisplayItem);
      }
    }

    private bool RemoveVisibleTailItem(ProtocolDisplayItem item)
    {
      if (DisplayItems.Count == 0 || !ReferenceEquals(DisplayItems[^1], item))
      {
        return false;
      }

      DisplayItems.RemoveAt(DisplayItems.Count - 1);
      return true;
    }

    public async Task ClearAsync()
    {
      await QueueOutput(() =>
      {
        _historyMessages.Clear();
        DisplayItems.Clear();
        _currentGroup = null;
        _pendingGroup = null;
        _lastMessageItem = null;
        _activeErrorMessage = null;
        _followTail = true;
        _messageItems.Clear();
        _itemGroups.Clear();
        RefreshErrorOverview();
        LogInformation("Протокол полностью очищен.");
        return true;
      });
    }

    public async Task<bool> RemoveLineContainingTextAsync(string textToRemove)
    {
      return await QueueOutput(() =>
      {
        try
        {
          var target = _historyMessages.FirstOrDefault(m =>
            (!string.IsNullOrEmpty(m.Header) && m.Header.Contains(textToRemove, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(m.Message) && m.Message.Contains(textToRemove, StringComparison.OrdinalIgnoreCase)));

          if (target == null)
          {
            LogWarning($"Строка '{textToRemove}' не найдена.");
            return false;
          }

          _historyMessages.Remove(target);
          RestoreVisibleItems();
          LogInformation($"Строка '{textToRemove}' найдена и удалена.");
          return true;
        }
        catch (Exception ex)
        {
          LogException("Ошибка при удалении строки", ex);
          return false;
        }
      });
    }

    public Task AppendLineAsync(ShowMessageModel showMessageModel, bool lastMessage = false)
    {
      return AppendExecutionLineAsync(showMessageModel, lastMessage, deferDisplay: false, replacePrevious: false);
    }

    private void AppendVisibleMessage(ShowMessageModel model)
    {
      if (IsStandaloneServiceLog(model) && _lastMessageItem != null)
      {
        _lastMessageItem.AddServiceLog(model.Debug!);
        _messageItems[model] = _lastMessageItem;
        return;
      }

      if (model.Status == ShowMessageModel.MessageType.Command)
      {
        StartCommandGroup(model);
        return;
      }

      AppendLineItem(model);
    }

    private void AppendLineItem(ShowMessageModel model)
    {
      EnsureCurrentGroupStarted();

      var lineItem = ProtocolDisplayItem.CreateLine(model, isInsideCommandGroup: _currentGroup != null);
      _lastMessageItem = lineItem;
      _messageItems[model] = lineItem;

      if (_currentGroup != null)
      {
        _itemGroups[lineItem] = _currentGroup;
        _currentGroup.AddBodyItem(lineItem);

        if (_currentGroup.IsExpanded)
        {
          DisplayItems.Add(lineItem);
          _currentGroup.VisibleBodyCount++;
        }

        return;
      }

      DisplayItems.Add(lineItem);
    }

    private void StartCommandGroup(ShowMessageModel model)
    {
      model.Header = model.Header?.TrimStart() ?? string.Empty;

      FinalizeLatestCommandGroup();

      if (!ProtocolConfig.GetCommandHeadersInProtocol())
      {
        return;
      }

      var group = new ProtocolCommandGroup(model);
      _lastMessageItem = group.HeaderItem;
      _messageItems[model] = group.HeaderItem;
      _pendingGroup = group;

      DisplayItems.Add(group.HeaderItem);
    }

    private void EnsureCurrentGroupStarted()
    {
      if (_pendingGroup == null)
      {
        return;
      }

      _currentGroup = _pendingGroup;
      _pendingGroup = null;
    }

    private void FinalizeLatestCommandGroup()
    {
      bool useCommandAutoCollapse =
        ProtocolConfig.GetCommandHeadersInProtocol() &&
        UserInterfaceConfig.GetCommandAutoCollapse();

      if (_currentGroup != null)
      {
        if (useCommandAutoCollapse)
        {
          CollapseGroup(_currentGroup);
        }

        _currentGroup = null;
      }

      if (_pendingGroup != null)
      {
        if (useCommandAutoCollapse)
        {
          _pendingGroup.SetExpanded(false);
        }

        _pendingGroup = null;
      }
    }

    private void CollapseGroup(ProtocolCommandGroup group)
    {
      if (!group.IsExpanded)
      {
        return;
      }

      if (group.VisibleBodyCount > 0)
      {
        int startIndex = DisplayItems.IndexOf(group.HeaderItem) + 1;

        if (UsesDrawingRenderer)
        {
          ((ProtocolDisplayCollection)DisplayItems).EditRange(startIndex, group.VisibleBodyCount);
        }
        else
        {
          for (int i = 0; i < group.VisibleBodyCount; i++) DisplayItems.RemoveAt(startIndex);
        }

        group.VisibleBodyCount = 0;
      }

      group.SetExpanded(false);
    }

    private void ExpandGroup(ProtocolCommandGroup group)
    {
      if (group.IsExpanded)
      {
        return;
      }

      group.SetExpanded(true);

      if (group.BodyItems.Count == 0)
      {
        return;
      }

      int headerIndex = DisplayItems.IndexOf(group.HeaderItem);
      if (headerIndex < 0)
      {
        return;
      }

      if (UsesDrawingRenderer)
      {
        ((ProtocolDisplayCollection)DisplayItems).EditRange(headerIndex + 1, 0, group.BodyItems);
      }
      else
      {
        for (int i = 0; i < group.BodyItems.Count; i++) DisplayItems.Insert(headerIndex + i + 1, group.BodyItems[i]);
      }

      group.VisibleBodyCount = group.BodyItems.Count;
    }

    private void ProtocolCommandHeaderToggleButton_Click(object sender, RoutedEventArgs e)
    {
      if (sender is not ToggleButton { DataContext: ProtocolDisplayItem { IsCommandHeader: true, Group: not null } item })
      {
        return;
      }

      if (item.IsExpanded)
      {
        CollapseGroup(item.Group);
      }
      else
      {
        ExpandGroup(item.Group);
      }

      e.Handled = true;
    }

    private void ServiceLogsToggleButton_Click(object sender, RoutedEventArgs e)
    {
      if (sender is ToggleButton { DataContext: ProtocolDisplayItem item })
        item.AreServiceLogsExpanded = !item.AreServiceLogsExpanded;

      e.Handled = true;
    }

    private static bool IsStandaloneServiceLog(ShowMessageModel message)
      => string.IsNullOrWhiteSpace(message.Header) &&
         string.IsNullOrWhiteSpace(message.Message) &&
         message.Debug?.TrimStart().StartsWith("[ЛОГ ROOT]", StringComparison.Ordinal) == true;

    private void RestoreVisibleItems()
    {
      DisplayItems.Clear();
      _currentGroup = null;
      _pendingGroup = null;
      _lastMessageItem = null;
      _messageItems.Clear();
      _itemGroups.Clear();
      for (int i = 0; i < _historyMessages.Count; i++)
      {
        AppendVisibleMessage(_historyMessages[i]);
      }

      FinalizeLatestCommandGroup();
      RefreshErrorOverview();
      RefreshErrorOverviewViewport();
    }

    private void RefreshErrorOverview()
    {
      _errorOverviewDiagnostics.Clear();
      _overviewDiagnostics.Clear();
      _messageIndices.Clear();
      for (int i = 0; i < _historyMessages.Count; i++)
      {
        _messageIndices[_historyMessages[i]] = i;
        AddOverviewDiagnostic(_historyMessages[i], i + 1);
      }
      RequestOverviewUpdate(immediate: true);
    }

    private bool AddOverviewDiagnostic(ShowMessageModel message, int lineNumber)
    {
      var severity = GetOverviewSeverity(message);
      if (severity == null) return false;
      var diagnostic = (lineNumber, severity.Value, ExecutionProtocolLineFormatter.Format(message));
      _overviewDiagnostics.Add(diagnostic);
      if (severity == ErrorOverviewSeverity.Error) _errorOverviewDiagnostics.Add(diagnostic);
      return true;
    }

    internal static ErrorOverviewSeverity? GetOverviewSeverity(ShowMessageModel message)
      => IsOverviewError(message) ? ErrorOverviewSeverity.Error
        : message.Status == ShowMessageModel.MessageType.Command
          ? ErrorOverviewSeverity.Information : null;

    internal static bool IsOverviewError(ShowMessageModel message)
      => message.Status is ShowMessageModel.MessageType.Error or ShowMessageModel.MessageType.NoResponse || message.ExecutionError ||
        ((message.Status == null || message.Status == ShowMessageModel.MessageType.Info) &&
         (ContainsErrorMarker(message.Header) || ContainsErrorMarker(message.Message)));

    private static bool ContainsErrorMarker(string? text)
      => text?.Contains("[ERR]", StringComparison.OrdinalIgnoreCase) == true ||
         text?.Contains("[БРАК]", StringComparison.OrdinalIgnoreCase) == true;

    private void RequestOverviewUpdate(bool diagnosticsChanged = true, bool immediate = false)
    {
      _overviewDiagnosticsDirty |= diagnosticsChanged;
      if (immediate)
      {
        FlushOverviewUpdate();
      }
      else if (!_overviewUpdateTimer.IsEnabled)
      {
        _overviewUpdateTimer.Start();
      }
    }

    private void FlushOverviewUpdate()
    {
      _overviewUpdateTimer.Stop();
      if (_overviewDiagnosticsDirty)
      {
        _overviewDiagnosticsDirty = false;
        errorOverviewBar.SetLineDiagnostics(_historyMessages.Count,
          _overviewDiagnostics, NavigateToErrorOverviewLine);
      }
      else
      {
        errorOverviewBar.UpdateExternalLineCount(_historyMessages.Count);
      }
      RefreshOverviewPositions(_protocolScrollViewer?.ExtentHeight ?? 0);
      UpdateOverviewSelection();
      RefreshErrorOverviewViewport();
    }

    private void UpdateOverviewSelection()
    {
      int line = _activeErrorMessage != null && _messageIndices.TryGetValue(_activeErrorMessage, out int index)
        ? index + 1 : -1;
      _errorOverviewIndex = _errorOverviewDiagnostics.FindIndex(d => d.LineNumber == line);
      errorOverviewBar.SetActiveLine(line);
    }

    private void PreviousErrorButton_Click(object sender, RoutedEventArgs e) => NavigateToOverviewError(true);
    private void NextErrorButton_Click(object sender, RoutedEventArgs e) => NavigateToOverviewError(false);

    internal string? GetOverviewPreview(double fraction)
    {
      if (_overviewDiagnostics.Count == 0) return null;
      int target = 1 + (int)Math.Round(Math.Clamp(fraction, 0, 1) * (_historyMessages.Count - 1));
      int left = 0, right = _overviewDiagnostics.Count;
      while (left < right)
      {
        int middle = left + (right - left) / 2;
        if (_overviewDiagnostics[middle].LineNumber < target) left = middle + 1;
        else right = middle;
      }

      int centerPosition = Math.Min(left, _overviewDiagnostics.Count - 1);
      if (centerPosition > 0 &&
          Math.Abs(target - _overviewDiagnostics[centerPosition - 1].LineNumber) <=
          Math.Abs(_overviewDiagnostics[centerPosition].LineNumber - target))
        centerPosition--;

      int startPosition = Math.Max(0, centerPosition - 1);
      int endPosition = Math.Min(_overviewDiagnostics.Count - 1, centerPosition + 1);
      int centerLine = _overviewDiagnostics[centerPosition].LineNumber;
      var lines = new List<string> { $"Команды и ошибки · строка {centerLine}" };
      for (int position = startPosition; position <= endPosition; position++)
      {
        int index = _overviewDiagnostics[position].LineNumber - 1;
        string line = ExecutionProtocolLineFormatter.Format(_historyMessages[index]);
        line = line.Replace("\r", " ").Replace("\n", " ").Trim();
        if (line.Length > 180) line = line[..177] + "...";
        lines.Add($"{(position == centerPosition ? "▸" : " ")} {index + 1,5}: {line}");
      }
      return string.Join(Environment.NewLine, lines);
    }

    internal void NavigateToErrorOverviewLine(int lineNumber)
    {
      int messageIndex = lineNumber - 1;
      if (messageIndex < 0 || messageIndex >= _historyMessages.Count)
      {
        return;
      }

      var targetMessage = _historyMessages[messageIndex];
      // Пересчёт высоты виртуализированных строк при переходе не должен возвращать список в конец.
      _followTail = false;
      _activeErrorMessage = targetMessage;
      _errorOverviewIndex = _errorOverviewDiagnostics.FindIndex(diagnostic =>
        diagnostic.LineNumber == lineNumber);
      _messageItems.TryGetValue(targetMessage, out var item);
      if (item == null)
        item = DisplayItems.FirstOrDefault(displayItem =>
          _messageIndices.TryGetValue(displayItem.Message, out int index) && index >= messageIndex)
          ?? DisplayItems.LastOrDefault();
      if (item?.Group != null) ExpandGroup(item.Group);
      if (item != null && _itemGroups.TryGetValue(item, out var ownerGroup)) ExpandGroup(ownerGroup);
      if (IsStandaloneServiceLog(targetMessage) && item != null) item.AreServiceLogsExpanded = true;

      if (item == null)
      {
        return;
      }

      RevealDisplayItem(item, focus: true);
      UpdateOverviewSelection();
    }

    private void NavigateToOverviewError(bool previous)
    {
      if (_errorOverviewDiagnostics.Count == 0)
      {
        return;
      }

      int nextIndex;
      if (_errorOverviewIndex < 0)
      {
        nextIndex = previous ? _errorOverviewDiagnostics.Count - 1 : 0;
      }
      else
      {
        int direction = previous ? -1 : 1;
        nextIndex = (_errorOverviewIndex + direction + _errorOverviewDiagnostics.Count) %
          _errorOverviewDiagnostics.Count;
      }

      NavigateToErrorOverviewLine(_errorOverviewDiagnostics[nextIndex].LineNumber);
    }

    private void RefreshThemeColors()
    {
      bool useSyntaxHighlighting = UserInterfaceConfig.GetSyntaxHighlighting();
      bool useCommandBackgroundHighlighting = UserInterfaceConfig.GetCommandBodyBackgroundHighlighting();
      bool useChainPointBackgroundHighlighting = UserInterfaceConfig.GetChainPointBodyBackgroundHighlighting();

      foreach (var message in _historyMessages)
      {
        ApplyThemeColors(
          message,
          useSyntaxHighlighting,
          useCommandBackgroundHighlighting,
          useChainPointBackgroundHighlighting);
      }

      RestoreVisibleItems();
    }

    private void RefreshVisibleState()
    {
      RestoreVisibleItems();
      _followTail = true;
      RequestScrollToEnd();
    }

    private static void ApplyThemeColors(
      ShowMessageModel message,
      bool useSyntaxHighlighting,
      bool useCommandBackgroundHighlighting,
      bool useChainPointBackgroundHighlighting)
    {
      if (message.HeaderColor == Colors.Transparent && message.MessageColor == Colors.Transparent)
      {
        message.HeaderBackgroundColor = null;
        return;
      }

      bool hadBackground = message.HeaderBackgroundColor.HasValue;
      Color headerForeground = GetThemeColor("TestsProtocolHeaderForeground", Colors.Black);
      Color messageForeground = GetThemeColor("TestsProtocolMessageForeground", headerForeground);
      Color timeForeground = GetThemeColor("TestsProtocolTimeForeground", headerForeground);

      message.HeaderColor = headerForeground;
      message.MessageColor = messageForeground;
      message.TimeColor = timeForeground;
      message.HeaderBackgroundColor = null;

      if (!useSyntaxHighlighting)
      {
        message.MessageColor = headerForeground;
        message.TimeColor = headerForeground;
        return;
      }

      if (message.UseSuccessColorForEntireMessage)
      {
        Color successColor = GetThemeColor("TestsProtocolMessageSuccesForeground", Colors.Green);
        message.HeaderColor = successColor;
        message.MessageColor = successColor;
        message.TimeColor = successColor;
        return;
      }

      switch (message.Status)
      {
        case ShowMessageModel.MessageType.Success:
        case ShowMessageModel.MessageType.Error:
          message.MessageColor = message.GetColorMessage();
          break;

        case ShowMessageModel.MessageType.Command:
          var commandColor = message.GetColorMessage();
          if (commandColor.HasValue)
          {
            message.HeaderColor = commandColor.Value;
            message.MessageColor = commandColor.Value;
            message.HeaderBackgroundColor = useCommandBackgroundHighlighting
              ? BuildPaleTextBackground(commandColor.Value)
              : null;
          }

          break;

        case ShowMessageModel.MessageType.CommandBlock:
          var commandBlockColor = message.GetColorMessage();
          if (commandBlockColor.HasValue)
          {
            message.MessageColor = commandBlockColor.Value;
            message.HeaderBackgroundColor = hadBackground && useChainPointBackgroundHighlighting
              ? BuildPaleTextBackground(commandBlockColor.Value)
              : null;
          }

          break;
      }
    }

    private static Color BuildPaleTextBackground(Color textColor)
    {
      const byte paleAlpha = 70;
      return Color.FromArgb(paleAlpha, textColor.R, textColor.G, textColor.B);
    }

    private static Color GetThemeColor(string resourceKey, Color fallbackColor)
    {
      if (Application.Current?.Resources[resourceKey] is SolidColorBrush brush)
      {
        return brush.Color;
      }

      return fallbackColor;
    }

    private void RequestScrollToEnd(bool buffered = false)
    {
      if (!_followTail) return;
      if (UsesDrawingRenderer)
      {
        DrawingViewport.FollowTail();
        return;
      }
      if (buffered && IsLoaded)
      {
        if (!_tailTimer.IsEnabled) _tailTimer.Start();
        return;
      }

      if (_scrollToEndRequested) return;
      _scrollToEndRequested = true;
      void HandleLayoutUpdated(object? sender, EventArgs e)
      {
        ProtocolListBox.LayoutUpdated -= HandleLayoutUpdated;
        _scrollToEndRequested = false;
        ScrollProtocolToEnd();
      }

      ProtocolListBox.LayoutUpdated += HandleLayoutUpdated;
    }

    private void ScrollProtocolToEnd()
    {
      if (!_followTail) return;
      if (UsesDrawingRenderer)
      {
        DrawingViewport.FollowTail();
        return;
      }
      _protocolScrollViewer ??= FindVisualChild<ScrollViewer>(ProtocolListBox);
      _protocolScrollViewer?.ScrollToVerticalOffset(_protocolScrollViewer.ExtentHeight);
    }

    /// <summary>
    /// Проверяет, находится ли область просмотра у последней строки протокола.
    /// </summary>
    /// <returns>
    /// <see langword="true"/>, если включена автоматическая прокрутка к новым строкам.
    /// В противном случае — <see langword="false"/>.
    /// </returns>
    private bool IsScrolledToEnd()
    {
      _protocolScrollViewer ??= FindVisualChild<ScrollViewer>(ProtocolListBox);
      if (_protocolScrollViewer == null)
      {
        return true;
      }

      return _protocolScrollViewer.VerticalOffset >=
        _protocolScrollViewer.ScrollableHeight - ScrollEndTolerance;
    }

    public Task AppendEmptyLineAsync(int indentLevel = 0)
    {
      var emptyLine = new ShowMessageModel
      {
        Header = string.Empty,
        Message = string.Empty,
        Time = string.Empty,
        HeaderColor = Colors.Transparent,
        MessageColor = Colors.Transparent,
        IndentLevel = indentLevel
      };

      return AppendLineAsync(emptyLine);
    }

    public Task CompleteCommandAsync(bool hasErrors)
    {
      return QueueOutput(() =>
      {
        var activeGroup = _currentGroup ?? _pendingGroup;
        activeGroup?.SetExecutionResult(hasErrors);
        return true;
      });
    }

    /// <summary>
    /// Завершает текущую группу команды, чтобы последующие сообщения отображались вне неё.
    /// </summary>
    public Task FinalizeCurrentCommandGroupAsync()
    {
      return QueueOutput(() =>
      {
        FinalizeLatestCommandGroup();
        return true;
      });
    }

    public async Task ShowMessageAsync(
      ShowMessageModel model,
      bool IsBlockStart = false,
      bool SkipStepModeCheck = false,
      bool skipPause = false,
      bool ignoreOutputValidation = false,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0)
    {
      await AppendLineAsync(model);
    }

    public string GetText()
    {
      return string.Join(Environment.NewLine, GetMessagesSnapshot()
        .Where(message => ProtocolConfig.GetCommandHeadersInProtocol() || message.Status != ShowMessageModel.MessageType.Command)
        .Select(Ask.Core.Services.Protocols.ExecutionProtocolLineFormatter.Format));
    }

    public int GetLastLineNumber()
    {
      lock (_outputGate)
        return Math.Max(-1, _renderedOutputCount + _pendingOutputDelta - 1);
    }

    public async Task MoveToLineAsync(int lineNumber)
    {
      await QueueOutput(() =>
      {
        if (DisplayItems.Count == 0) return false;
        int index = Math.Max(0, Math.Min(lineNumber, DisplayItems.Count - 1));
        var item = DisplayItems[index];
        _followTail = false;
        RevealDisplayItem(item, focus: false);
        return true;
      });
    }
  }
}
