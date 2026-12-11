using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Components.ProtocolListBox;

public partial class ProtocolListBoxUI
{
  public static readonly DependencyProperty PreferDrawingRendererProperty =
    DependencyProperty.Register(nameof(PreferDrawingRenderer), typeof(bool), typeof(ProtocolListBoxUI),
      new PropertyMetadata(false));

  public bool PreferDrawingRenderer
  {
    get => (bool)GetValue(PreferDrawingRendererProperty);
    set => SetValue(PreferDrawingRendererProperty, value);
  }

  private bool _drawingRendererAttempted;
  internal bool UsesDrawingRenderer { get; private set; }

  private void InitializeDrawingRenderer()
  {
    DrawingViewport.MetricsChanged += () =>
    {
      RefreshVerticalScrollBar();
      RefreshErrorOverviewViewport();
    };
    DrawingViewport.FollowChanged += follow => _followTail = follow;
    DrawingViewport.RenderFailed += FallBackToList;
    DrawingViewport.FoldRequested += item =>
    {
      if (item.Group is not { } group) return;
      if (group.IsExpanded) CollapseGroup(group);
      else ExpandGroup(group);
    };
    DrawingViewport.LogFoldRequested += item => item.AreServiceLogsExpanded = !item.AreServiceLogsExpanded;
  }

  private void EnablePreferredDrawingRenderer()
  {
    if (!PreferDrawingRenderer || _drawingRendererAttempted) return;

    _drawingRendererAttempted = true;
    UsesDrawingRenderer = true;
    ProtocolListBox.ItemsSource = null;
    ProtocolListBox.Visibility = Visibility.Collapsed;
    DrawingViewport.Visibility = Visibility.Visible;
    try
    {
      DrawingViewport.Activate(DisplayItems, ProtocolFontSize, _followTail);
    }
    catch (Exception error)
    {
      FallBackToList(error);
    }
  }

  private void FallBackToList(Exception error)
  {
    if (!UsesDrawingRenderer) return;
    bool focus = DrawingViewport.IsKeyboardFocusWithin;
    int anchor = DrawingViewport.Top;
    bool follow = _followTail;

    UsesDrawingRenderer = false;
    DrawingViewport.Deactivate();
    DrawingViewport.Visibility = Visibility.Collapsed;
    ProtocolListBox.ItemsSource = DisplayItems;
    ProtocolListBox.Visibility = Visibility.Visible;
    LogException("Не удалось отрисовать протокол. Используется резервный список.", error);

    Dispatcher.BeginInvoke(() =>
    {
      ConnectLegacyScrollViewer();
      _followTail = follow;
      if (follow) RequestScrollToEnd();
      else if (anchor >= 0 && anchor < DisplayItems.Count) ProtocolListBox.ScrollIntoView(DisplayItems[anchor]);
      if (focus) ProtocolListBox.Focus();
      RequestOverviewUpdate(diagnosticsChanged: false);
      RequestScrollMetricsUpdate();
    }, DispatcherPriority.Loaded);
  }

  private void ConnectLegacyScrollViewer()
  {
    ProtocolListBox.ApplyTemplate();
    _protocolScrollViewer ??= FindVisualChild<ScrollViewer>(ProtocolListBox);
    if (_protocolScrollViewer == null || _protocolScrollViewerSubscribed) return;
    _protocolScrollViewer.ScrollChanged += ProtocolScrollViewer_ScrollChanged;
    _protocolScrollViewerSubscribed = true;
  }

  private void DrawingViewport_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
  {
    if (e.OriginalSource is TextBox || DrawingViewport.IsInlineEditorFocused) return;
    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
    {
      if (e.Delta != 0) Zoom(e.Delta > 0);
      e.Handled = true;
      return;
    }
    if (e.Delta == 0) return;
    int direction = -Math.Sign(e.Delta);
    if (!DrawingViewport.ScrollServiceLog(e.GetPosition(DrawingViewport), direction))
    {
      int step = SystemParameters.WheelScrollLines < 0 ? DrawingViewport.ViewportRows
        : Math.Max(1, SystemParameters.WheelScrollLines);
      int target = DrawingViewport.Top + direction * step;
      DrawingViewport.MoveTo(target, direction > 0 && target >= DrawingViewport.MaximumTop);
    }
    e.Handled = true;
  }

  private bool SyncDrawingScrollBar()
  {
    if (!UsesDrawingRenderer) return false;
    var bar = ProtocolVerticalScrollBar;
    bar.Maximum = DrawingViewport.MaximumTop;
    bar.ViewportSize = DrawingViewport.ViewportRows;
    bar.LargeChange = DrawingViewport.ViewportRows;
    bar.SmallChange = 1;
    bar.Value = DrawingViewport.Top;
    bar.Visibility = bar.Maximum > 0 ? Visibility.Visible : Visibility.Collapsed;
    return true;
  }

  private bool ScrollDrawingViewport(ScrollEventArgs e)
  {
    if (!UsesDrawingRenderer) return false;
    if (e.ScrollEventType != ScrollEventType.EndScroll)
    {
      int top = (int)Math.Round(e.NewValue);
      DrawingViewport.MoveTo(top, e.ScrollEventType == ScrollEventType.Last || top >= DrawingViewport.MaximumTop);
    }
    return true;
  }

  private bool UpdateDrawingOverviewViewport()
  {
    if (!UsesDrawingRenderer) return false;
    double count = Math.Max(1, DrawingViewport.RowCount);
    errorOverviewBar.SetViewport(DrawingViewport.Top / count,
      Math.Clamp((DrawingViewport.Top + DrawingViewport.ViewportRows) / count, 0, 1));
    return true;
  }

  private void PositionDrawingOverviewMarkers()
  {
    int count = Math.Max(1, DisplayItems.Count - 1);
    var positions = new Dictionary<int, double>();
    foreach (var diagnostic in _overviewDiagnostics)
    {
      if (diagnostic.LineNumber < 1 || diagnostic.LineNumber > _historyMessages.Count) continue;
      if (!_messageItems.TryGetValue(_historyMessages[diagnostic.LineNumber - 1], out var item)) continue;
      if (_itemGroups.TryGetValue(item, out var group) && !group.IsExpanded) item = group.HeaderItem;
      if (_visibleIndices.TryGetValue(item, out int index)) positions[diagnostic.LineNumber] = index / (double)count;
    }
    errorOverviewBar.SetLinePositions(positions, fraction => DrawingViewport.MoveTo(
      (int)Math.Round(fraction * count) - DrawingViewport.ViewportRows / 2));
  }

  private void RevealDisplayItem(ProtocolDisplayItem item, bool focus)
  {
    if (UsesDrawingRenderer)
    {
      int index = !_visibleIndicesDirty && _visibleIndices.TryGetValue(item, out int known)
        ? known : DisplayItems.IndexOf(item);
      DrawingViewport.Reveal(index, focus);
      return;
    }

    ProtocolListBox.SelectedItem = item;
    ProtocolListBox.ScrollIntoView(item);
    if (focus) ProtocolListBox.Focus();
  }
}
