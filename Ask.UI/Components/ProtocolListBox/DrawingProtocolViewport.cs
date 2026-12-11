using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Ask.Core.Services.Config.Base;
using Ask.Core.Shared.DTO.Protocol;

namespace Ask.UI.Components.ProtocolListBox;

/// <summary>Experimental live view. Only rows measured for the current viewport are drawn.</summary>
public sealed class DrawingProtocolViewport : FrameworkElement
{
  private readonly DrawingVisual _drawing = new();
  private readonly Dictionary<Color, SolidColorBrush> _brushes = new();
  private readonly List<HitRow> _hits = new();
  private readonly Dictionary<ProtocolDisplayItem, int> _logOffsets = new();
  private readonly HashSet<ProtocolDisplayItem> _observed = new();
  private IReadOnlyList<ProtocolDisplayItem> _rows = Array.Empty<ProtocolDisplayItem>();
  private bool _active, _scheduled, _dirty, _follow = true;
  private int _top, _anchor = -1, _selected = -1;
  private int _tailTop = -1;
  private bool _selectAll, _dragging;
  private TextBox? _inlineEditor;
  private Rect _editorBounds;
  private double _size = 20;
  private static readonly FontFamily Face = new("Consolas");
  private static readonly Typeface Regular = new(Face, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
  private static readonly Typeface Bold = new(Face, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

  internal event Action? MetricsChanged;
  internal event Action<Exception>? RenderFailed;
  internal event Action<bool>? FollowChanged;
  internal event Action<ProtocolDisplayItem>? FoldRequested;
  internal event Action<ProtocolDisplayItem>? LogFoldRequested;
  internal bool IsInlineEditorFocused => _inlineEditor?.IsKeyboardFocusWithin == true;
  internal int RowsRendered => _hits.Count;
  internal int FramesDrawn { get; private set; }
  internal int Top => _top;
  internal int ViewportRows => _hits.Count > 0 ? _hits.Count : Math.Max(1, (int)(ActualHeight / Math.Max(1, _size + 6)));
  internal int MaximumTop => Math.Max(_top, _tailTop >= 0 ? _tailTop : Math.Max(0, _rows.Count - ViewportRows));
  internal int RowCount => _rows.Count;

  private sealed record HitRow(int Index, ProtocolDisplayItem Item, Rect Bounds, Rect Header, Rect ToggleLogs, Rect Logs, int LogCount);
  private sealed record RowLayout(ProtocolDisplayItem Item, double X, double Width,
    FormattedText Main, FormattedText? Debug, FormattedText? LogTitle, IReadOnlyList<FormattedText> Logs,
    double LogHeight, double Height);

  public DrawingProtocolViewport()
  {
    AddVisualChild(_drawing);
    ClipToBounds = true;
    Focusable = true;
    SizeChanged += (_, _) => { _tailTop = -1; RequestFrame(); };
    Loaded += (_, _) => RequestFrame();
    IsVisibleChanged += (_, _) => { if (IsVisible) RequestFrame(); };
    Unloaded += (_, _) => DetachRows();
  }

  protected override int VisualChildrenCount => _inlineEditor == null ? 1 : 2;
  protected override Visual GetVisualChild(int index) => index switch
  {
    0 => _drawing,
    1 when _inlineEditor != null => _inlineEditor,
    _ => throw new ArgumentOutOfRangeException(nameof(index)),
  };

  protected override Size MeasureOverride(Size available)
  {
    _inlineEditor?.Measure(_editorBounds.Size);
    return new Size();
  }

  protected override Size ArrangeOverride(Size finalSize)
  {
    _inlineEditor?.Arrange(_editorBounds);
    return finalSize;
  }

  protected override AutomationPeer OnCreateAutomationPeer() => new ViewportPeer(this);

  private sealed class ViewportPeer(DrawingProtocolViewport owner) : FrameworkElementAutomationPeer(owner)
  {
    protected override string GetClassNameCore() => nameof(DrawingProtocolViewport);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
  }

  internal void Activate(IReadOnlyList<ProtocolDisplayItem> rows, double fontSize, bool follow)
  {
    _rows = rows;
    _size = fontSize;
    _active = true;
    _follow = follow;
    _top = 0;
    _tailTop = -1;
    ClearSelection();
    RequestFrame();
  }

  internal void Deactivate()
  {
    _active = false;
    CloseEditor();
    DetachRows();
    _rows = Array.Empty<ProtocolDisplayItem>();
    _hits.Clear();
    _logOffsets.Clear();
    _brushes.Clear();
    using var context = _drawing.RenderOpen();
  }

  internal void UpdateAppearance(double fontSize)
  {
    _size = fontSize;
    _tailTop = -1;
    _brushes.Clear();
    CloseEditor();
    RequestFrame();
  }

  internal void RowsChanged(NotifyCollectionChangedEventArgs change, int appendResetStart,
    (int Start, int Removed, int Added)? rangeChange)
  {
    if (!_active) return;
    int oldEnd = _hits.Count == 0 ? _top : _hits[^1].Index;
    bool tailAppend = appendResetStart >= 0 ||
      (change.Action == NotifyCollectionChangedAction.Add && change.NewItems is { } items &&
       change.NewStartingIndex == _rows.Count - items.Count);

    _tailTop = -1;
    if (tailAppend)
    {
      RequestFrame(redraw: _follow || oldEnd >= (appendResetStart >= 0 ? appendResetStart : change.NewStartingIndex) - 1);
      return;
    }

    if (rangeChange.HasValue || change.Action == NotifyCollectionChangedAction.Add || change.Action == NotifyCollectionChangedAction.Remove)
    {
      int index = rangeChange?.Start ?? (change.Action == NotifyCollectionChangedAction.Add ? change.NewStartingIndex : change.OldStartingIndex);
      int added = rangeChange?.Added ?? (change.NewItems?.Count ?? 0);
      int removed = rangeChange?.Removed ?? (change.OldItems?.Count ?? 0);
      int Shift(int position) => position < index ? position
        : position < index + removed ? index : position + added - removed;
      if (!_follow) _top = Math.Clamp(Shift(_top), 0, Math.Max(0, _rows.Count - 1));
      _anchor = Shift(_anchor);
      _selected = Shift(_selected);
      if (!(_selected >= 0 && _selected < _rows.Count)) ClearSelection();
      if (change.OldItems != null)
        foreach (ProtocolDisplayItem item in change.OldItems) _logOffsets.Remove(item);
    }
    else
    {
      ClearSelection();
      _logOffsets.Clear();
      _top = Math.Clamp(_top, 0, Math.Max(0, _rows.Count - 1));
    }
    CloseEditor();
    RequestFrame();
  }

  internal void FollowTail()
  {
    _follow = true;
    RequestFrame();
  }

  internal void MoveTo(int index, bool seekEnd = false)
  {
    CloseEditor();
    _follow = seekEnd;
    if (!seekEnd) _top = Math.Clamp(index, 0, Math.Max(0, _rows.Count - 1));
    RequestFrame();
    FollowChanged?.Invoke(_follow);
  }

  internal void Reveal(int index, bool focus)
  {
    if (index < 0 || index >= _rows.Count) return;
    _selectAll = false;
    _anchor = _selected = index;
    MoveTo(index);
    if (focus) Focus();
  }

  internal void SelectAllRows()
  {
    _selectAll = _rows.Count > 0;
    RequestFrame();
  }

  internal string GetSelectedText(Func<ShowMessageModel, string> format)
  {
    if (_rows.Count == 0 || (!_selectAll && _selected < 0)) return string.Empty;
    int first = _selectAll ? 0 : Math.Min(_anchor, _selected);
    int last = _selectAll ? _rows.Count - 1 : Math.Min(Math.Max(_anchor, _selected), _rows.Count - 1);
    var text = new System.Text.StringBuilder();
    for (int index = Math.Max(0, first); index <= last; index++)
    {
      if (index > first) text.AppendLine();
      text.Append(format(_rows[index].Message));
    }
    return text.ToString();
  }

  internal bool ScrollServiceLog(Point position, int direction)
  {
    var target = _hits.FirstOrDefault(x => !x.Logs.IsEmpty && x.Logs.Contains(position));
    if (target == null) return false;
    int offset = _logOffsets.GetValueOrDefault(target.Item);
    int next = Math.Clamp(offset + direction * 3, 0, Math.Max(0, target.Item.ServiceLogs.Count - 1));
    if (next != offset) { _logOffsets[target.Item] = next; RequestFrame(); }
    return next != offset;
  }

  private void ClearSelection()
  {
    _anchor = _selected = -1;
    _selectAll = false;
  }

  private void RequestFrame(bool redraw = true)
  {
    if (!_active) return;
    _dirty |= redraw;
    if (_scheduled) return;
    _scheduled = true;
    Dispatcher.BeginInvoke(new Action(() =>
    {
      _scheduled = false;
      if (!_active) return;
      try
      {
        if (_dirty && IsLoaded && IsVisible && ActualWidth >= 1 && ActualHeight >= 1) Paint();
        MetricsChanged?.Invoke();
      }
      catch (Exception error) { RenderFailed?.Invoke(error); }
    }), DispatcherPriority.Background);
  }

  private void Paint()
  {
    _dirty = false;
    FramesDrawn++;
    _hits.Clear();
    using var context = _drawing.RenderOpen();
    context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
    var visible = new HashSet<ProtocolDisplayItem>();
    if (_rows.Count == 0)
    {
      UpdateObserved(visible);
      return;
    }

    var layouts = new List<RowLayout>();
    double y = 0;
    if (_follow)
    {
      double h = 0;
      int start = _rows.Count - 1;
      for (int i = start; i >= 0; i--)
      {
        var layout = MakeLayout(_rows[i]);
        if (layouts.Count > 0 && h + layout.Height > ActualHeight) break;
        h += layout.Height;
        start = i;
        layouts.Add(layout);
      }
      layouts.Reverse();
      _top = _tailTop = start;
      if (_top > 0) y = Math.Max(0, ActualHeight - h);
    }
    else
    {
      _top = Math.Clamp(_top, 0, _rows.Count - 1);
      double h = 0;
      for (int i = _top; i < _rows.Count && h < ActualHeight; i++)
      {
        var layout = MakeLayout(_rows[i]);
        h += layout.Height;
        layouts.Add(layout);
      }
    }

    for (int i = 0; i < layouts.Count && y < ActualHeight; i++)
    {
      RowLayout layout = layouts[i];
      visible.Add(layout.Item);
      DrawRow(context, _top + i, y, layout);
      y += layout.Height;
    }
    UpdateObserved(visible);
  }

  private RowLayout MakeLayout(ProtocolDisplayItem item)
  {
    var m = item.Message;
    double gutter = item.GutterWidth.Value;
    double x = Math.Clamp(5 + gutter + m.IndentLevel * 20d, 0, Math.Max(0, ActualWidth - 10));
    double width = Math.Max(2, ActualWidth - x - 5);
    var foreground = ResolveThemeBrush("TestsProtocolHeaderForeground", Brushes.White);
    var muted = ResolveThemeBrush("TextEditorLineNumberBrush", foreground);
    var header = m.Header ?? string.Empty;
    var body = m.Message ?? string.Empty;
    var time = m.Time ?? string.Empty;
    var colon = !string.IsNullOrWhiteSpace(header) && !string.IsNullOrWhiteSpace(body) ? ":" : string.Empty;
    var timed = time.Length > 0 ? "|" + time : string.Empty;
    var headerBrush = header.Length > 0 && body.Length == 0 && UserInterfaceConfig.GetSyntaxHighlighting()
      ? BrushFor(ShowMessageModel.SuccessMessage.TitleColor, foreground)
      : BrushFor(m.HeaderColor, foreground);
    var main = Format(header + colon + body + timed, foreground, width, item.CommandFontWeight);
    SpanBrush(main, headerBrush, 0, header.Length);
    SpanBrush(main, BrushFor(m.HeaderColor, foreground), header.Length, colon.Length);
    SpanBrush(main, BrushFor(m.MessageColor, foreground), header.Length + colon.Length, body.Length);
    SpanBrush(main, BrushFor(m.TimeColor, foreground), header.Length + colon.Length + body.Length, timed.Length);
    FormattedText? debug = null, title = null;
    List<FormattedText> logs = new();
    double logHeight = 0;
    if (!item.HasServiceLogs && !string.IsNullOrEmpty(item.DisplayDebug))
      debug = Format(item.DisplayDebug, muted, width, item.CommandFontWeight);
    if (item.HasServiceLogs)
    {
      title = Format(item.DisplayDebug.Length > 0 ? item.DisplayDebug : "Служебный журнал", muted,
        Math.Max(2, width - 18), item.CommandFontWeight);
      if (item.AreServiceLogsExpanded)
      {
        int from = _logOffsets.GetValueOrDefault(item);
        double cap = Math.Min(420, Math.Max(_size, ActualHeight / 2));
        for (int i = from; i < item.ServiceLogs.Count && logHeight < cap; i++)
        {
          var (text, spans) = ProtocolServiceLogsBox.GetDrawingParts(item.ServiceLogs[i]);
          var run = Format(text, muted, Math.Max(2, width - 18), FontWeights.Normal);
          foreach (var span in spans) SpanBrush(run, span.Brush, span.Start, span.Length);
          logHeight += run.Height;
          logs.Add(run);
        }
        logHeight = Math.Min(cap, logHeight);
      }
    }

    double height = main.Height + (debug?.Height ?? 0) + (title?.Height ?? 0) +
      logHeight + item.OuterMargin.Top + item.OuterMargin.Bottom;
    return new RowLayout(item, x, width, main, debug, title, logs, logHeight, Math.Max(_size, height));
  }

  private void DrawRow(DrawingContext context, int index, double top, RowLayout layout)
  {
    var item = layout.Item;
    var background = item.Message.HeaderBackgroundColor;
    double y = top + item.OuterMargin.Top;
    double height = Math.Max(1, layout.Height - item.OuterMargin.Top - item.OuterMargin.Bottom);
    if (background.HasValue) context.DrawRectangle(BrushFor(background, Brushes.Transparent), null,
      new Rect(5 + item.GutterWidth.Value, y, Math.Max(0, ActualWidth - 5 - item.GutterWidth.Value), height));
    if (_selectAll || (_selected >= 0 && index >= Math.Min(_selected, _anchor) && index <= Math.Max(_selected, _anchor)))
      context.DrawRectangle(BrushFor(Color.FromArgb(102, 58, 120, 161), Brushes.Transparent), null,
        new Rect(0, y, ActualWidth, height));

    Rect header = Rect.Empty;
    if (item.IsCommandHeader && item.HasChildItems)
    {
      header = new Rect(5, y, 24, Math.Max(_size, layout.Main.Height));
      Chevron(context, header.X + 8, y + Math.Min(_size, layout.Main.Height) / 2, item.IsExpanded);
      if (item.IsExpanded)
      {
        var pen = new Pen(ResolveThemeBrush("TextEditorLineNumberBrush", Brushes.Gray), 1);
        context.DrawLine(pen, new Point(17, y + Math.Min(_size, height)), new Point(17, y + height));
      }
    }
    context.DrawText(layout.Main, new Point(layout.X, y));
    y += layout.Main.Height;
    if (layout.Debug != null)
    {
      context.DrawText(layout.Debug, new Point(layout.X, y));
      y += layout.Debug.Height;
    }

    Rect toggle = Rect.Empty, logRect = Rect.Empty;
    if (layout.LogTitle != null)
    {
      toggle = new Rect(layout.X, y, layout.Width, layout.LogTitle.Height);
      Chevron(context, layout.X + 5, y + _size / 2, item.AreServiceLogsExpanded);
      context.DrawText(layout.LogTitle, new Point(layout.X + 18, y));
      y += layout.LogTitle.Height;
      if (layout.LogHeight > 0)
      {
        logRect = new Rect(layout.X + 18, y, Math.Max(2, layout.Width - 18), layout.LogHeight);
        context.PushClip(new RectangleGeometry(logRect));
        foreach (var text in layout.Logs)
        {
          context.DrawText(text, new Point(logRect.X, y));
          y += text.Height;
        }
        context.Pop();
      }
    }
    _hits.Add(new HitRow(index, item, new Rect(0, top, ActualWidth, layout.Height), header, toggle, logRect, layout.Logs.Count));
  }

  private FormattedText Format(string text, Brush brush, double width, FontWeight weight)
    => new(text.Length == 0 ? " " : text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
      weight == FontWeights.Bold ? Bold : Regular, _size, brush,
      VisualTreeHelper.GetDpi(this).PixelsPerDip)
    {
      MaxTextWidth = width, MaxTextHeight = Math.Max(_size * 2, ActualHeight)
    };

  private static void SpanBrush(FormattedText value, Brush brush, int start, int length)
  {
    if (length > 0) value.SetForegroundBrush(brush, start, length);
  }

  private Brush BrushFor(Color? color, Brush fallback)
  {
    if (color is not { } value) return fallback;
    if (_brushes.TryGetValue(value, out var brush)) return brush;
    brush = new SolidColorBrush(value);
    brush.Freeze();
    if (_brushes.Count >= 128) _brushes.Clear();
    _brushes[value] = brush;
    return brush;
  }

  private Brush ResolveThemeBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

  private void Chevron(DrawingContext dc, double x, double y, bool open)
  {
    var pen = new Pen(ResolveThemeBrush("TextEditorFoldingChevronBrush", Brushes.Gray), 1.5);
    if (open) { dc.DrawLine(pen, new Point(x-3,y-2), new Point(x,y+1)); dc.DrawLine(pen,new Point(x,y+1),new Point(x+3,y-2)); }
    else { dc.DrawLine(pen, new Point(x-1,y-3), new Point(x+2,y)); dc.DrawLine(pen,new Point(x+2,y),new Point(x-1,y+3)); }
  }

  private void UpdateObserved(HashSet<ProtocolDisplayItem> next)
  {
    foreach (var item in _observed.ToArray())
    {
      if (next.Contains(item)) continue;
      item.PropertyChanged -= RowChanged;
      item.Message.PropertyChanged -= RowChanged;
      item.ServiceLogAdded -= ServiceLogChanged;
      _observed.Remove(item);
    }
    foreach (var item in next)
    {
      if (!_observed.Add(item)) continue;
      item.PropertyChanged += RowChanged;
      item.Message.PropertyChanged += RowChanged;
      item.ServiceLogAdded += ServiceLogChanged;
    }
  }

  private void DetachRows() => UpdateObserved(new HashSet<ProtocolDisplayItem>());
  private void RowChanged(object? sender, EventArgs args)
  {
    if (Dispatcher.CheckAccess()) RequestFrame();
    else Dispatcher.BeginInvoke(new Action(() => RequestFrame()), DispatcherPriority.Background);
  }
  private void ServiceLogChanged()
  {
    if (_hits.Any(row => row.Item.AreServiceLogsExpanded)) RequestFrame();
  }

  protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
  {
    base.OnMouseLeftButtonDown(e);
    if (_inlineEditor?.IsKeyboardFocusWithin == true) return;
    var p = e.GetPosition(this);
    var hit = _hits.FirstOrDefault(row => row.Bounds.Contains(p));
    if (hit == null) return;
    Focus();
    if (!hit.Header.IsEmpty && hit.Header.Contains(p)) { FoldRequested?.Invoke(hit.Item); e.Handled = true; return; }
    if (!hit.ToggleLogs.IsEmpty && hit.ToggleLogs.Contains(p)) { LogFoldRequested?.Invoke(hit.Item); e.Handled = true; return; }
    if (e.ClickCount == 2)
    {
      OpenEditor(hit, !hit.Logs.IsEmpty && hit.Logs.Contains(p));
      e.Handled = true;
      return;
    }
    CloseEditor();
    _selectAll = false;
    if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || _anchor < 0) _anchor = hit.Index;
    _selected = hit.Index;
    _dragging = CaptureMouse();
    RequestFrame();
    e.Handled = true;
  }

  protected override void OnMouseMove(MouseEventArgs e)
  {
    base.OnMouseMove(e);
    if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
    var p = e.GetPosition(this);
    var hit = _hits.FirstOrDefault(row => row.Bounds.Contains(p));
    if (hit == null)
    {
      if (p.Y < 0) { MoveTo(_top - 1); _selected = _top; }
      else if (p.Y >= ActualHeight) { MoveTo(_top + 1); _selected = Math.Min(_rows.Count - 1, _top + ViewportRows - 1); }
      return;
    }
    if (_selected == hit.Index) return;
    _selected = hit.Index;
    RequestFrame();
  }

  protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
  {
    base.OnMouseLeftButtonUp(e);
    if (!_dragging) return;
    _dragging = false;
    ReleaseMouseCapture();
  }

  protected override void OnLostMouseCapture(MouseEventArgs e)
  {
    base.OnLostMouseCapture(e);
    _dragging = false;
  }

  protected override void OnKeyDown(KeyEventArgs e)
  {
    base.OnKeyDown(e);
    if (_inlineEditor?.IsKeyboardFocusWithin == true || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
    switch (e.Key)
    {
      case Key.Home: MoveTo(0); break;
      case Key.End: MoveTo(MaximumTop, true); break;
      case Key.PageUp: MoveTo(_top - ViewportRows); break;
      case Key.PageDown: MoveTo(_top + ViewportRows, _top + ViewportRows >= MaximumTop); break;
      case Key.Up:
      case Key.Down:
        if (_rows.Count == 0) break;
        _selected = Math.Clamp((_selected < 0 ? _top : _selected) + (e.Key == Key.Up ? -1 : 1), 0, _rows.Count - 1);
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || _anchor < 0) _anchor = _selected;
        _selectAll = false;
        if (_selected < _top || (_hits.Count > 0 && _selected > _hits[^1].Index)) MoveTo(_selected);
        else RequestFrame();
        break;
      case Key.Enter:
      case Key.Space:
      case Key.Left:
      case Key.Right:
        if (_selected < 0 || _selected >= _rows.Count) return;
        var row = _rows[_selected];
        if (row.IsCommandHeader && row.HasChildItems) FoldRequested?.Invoke(row);
        else if (row.HasServiceLogs) LogFoldRequested?.Invoke(row);
        else return;
        break;
      default: return; // Including Esc: the executor must receive it.
    }
    e.Handled = true;
  }

  private void OpenEditor(HitRow hit, bool logs)
  {
    CloseEditor();
    _inlineEditor = new TextBox
    {
      IsReadOnly = true, IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap,
      AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
      FontFamily = Face, FontSize = _size,
      Text = logs ? hit.Item.ServiceLogText : hit.Item.SelectableText,
      Background = ResolveThemeBrush("TestsProtocolBackgroundBrush", Brushes.Black),
      Foreground = ResolveThemeBrush("TestsProtocolHeaderForeground", Brushes.White)
    };
    double y = Math.Clamp(hit.Bounds.Top, 0, Math.Max(0, ActualHeight - _size * 2));
    _editorBounds = new Rect(5, y, Math.Max(1, ActualWidth - 10), Math.Max(1, Math.Min(420, ActualHeight - y)));
    _inlineEditor.LostKeyboardFocus += (_, _) => CloseEditor();
    AddVisualChild(_inlineEditor);
    AddLogicalChild(_inlineEditor);
    InvalidateMeasure();
    Dispatcher.BeginInvoke(new Action(() => _inlineEditor?.Focus()), DispatcherPriority.Input);
  }

  private void CloseEditor()
  {
    if (_inlineEditor is not { } editor) return;
    _inlineEditor = null;
    RemoveVisualChild(editor);
    RemoveLogicalChild(editor);
    InvalidateMeasure();
  }
}
