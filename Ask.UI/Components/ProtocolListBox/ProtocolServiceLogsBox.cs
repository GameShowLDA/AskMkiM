using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ask.UI.Components.ProtocolListBox;

/// <summary>
/// Отображает журнал ROOT с цветными уровнями и маркерами записей.
/// </summary>
public sealed class ProtocolServiceLogsBox : RichTextBox
{
  private static readonly Regex EntryPrefix = new(
    @"(?m)^(\[ЛОГ ROOT\] [^\r\n\[]*)\[([^\]\r\n]+)\]",
    RegexOptions.Compiled);
  private bool _documentDirty = true;
  private bool _streamUpdateScheduled;
  private ProtocolDisplayItem? _subscribedSource;
  private Paragraph? _streamParagraph;
  private int _streamedEntries;

  public static readonly DependencyProperty LogSourceProperty = DependencyProperty.Register(
    nameof(LogSource), typeof(ProtocolDisplayItem), typeof(ProtocolServiceLogsBox),
    new PropertyMetadata(null, (sender, _) => ((ProtocolServiceLogsBox)sender).ResetStream()));

  public ProtocolDisplayItem? LogSource
  {
    get => (ProtocolDisplayItem?)GetValue(LogSourceProperty);
    set => SetValue(LogSourceProperty, value);
  }

  public static readonly DependencyProperty LogTextProperty = DependencyProperty.Register(
    nameof(LogText), typeof(string), typeof(ProtocolServiceLogsBox),
    new PropertyMetadata(string.Empty, OnLogTextChanged));

  /// <summary>Текст служебного журнала.</summary>
  public string LogText
  {
    get => (string)GetValue(LogTextProperty);
    set => SetValue(LogTextProperty, value);
  }

  public ProtocolServiceLogsBox()
  {
    IsReadOnly = true;
    IsUndoEnabled = false;
    IsDocumentEnabled = false;
    Document.PagePadding = new Thickness(0);
    IsVisibleChanged += (_, _) => UpdateSourceSubscription();
    Loaded += (_, _) => UpdateSourceSubscription();
    Unloaded += (_, _) => DetachStream();
  }

  private static void OnLogTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
  {
    var control = (ProtocolServiceLogsBox)sender;
    control._documentDirty = true;
    control.RefreshDocument();
  }

  private void RefreshDocument()
  {
    // Свёрнутые блоки не создают форматированный документ до первого раскрытия.
    if (!IsVisible || !_documentDirty || LogSource != null)
      return;

    Document.Blocks.Clear();
    Document.Blocks.Add(CreateParagraph(LogText ?? string.Empty));
    _documentDirty = false;
  }

  private void ResetStream()
  {
    DetachStream();
    _streamParagraph = null;
    _streamedEntries = 0;
    _documentDirty = true;
    UpdateSourceSubscription();
  }

  private void DetachStream()
  {
    if (_subscribedSource != null)
      _subscribedSource.ServiceLogAdded -= RequestStreamUpdate;
    _subscribedSource = null;
  }

  private void UpdateSourceSubscription()
  {
    var source = IsVisible && IsLoaded ? LogSource : null;
    if (!ReferenceEquals(_subscribedSource, source))
    {
      DetachStream();
      _subscribedSource = source;
      if (source != null)
        source.ServiceLogAdded += RequestStreamUpdate;
    }

    if (source != null)
      RequestStreamUpdate();
    else
      RefreshDocument();
  }

  private void RequestStreamUpdate()
  {
    if (_streamUpdateScheduled) return;
    _streamUpdateScheduled = true;
    Dispatcher.BeginInvoke(() =>
    {
      _streamUpdateScheduled = false;
      AppendStreamedLogs();
    }, DispatcherPriority.Background);
  }

  private void AppendStreamedLogs()
  {
    var source = _subscribedSource;
    if (source == null || !IsVisible) return;

    BeginChange();
    try
    {
      if (_streamParagraph == null)
      {
        Document.Blocks.Clear();
        _streamParagraph = new Paragraph { Margin = new Thickness(0) };
        Document.Blocks.Add(_streamParagraph);
      }

      int limit = Math.Min(source.ServiceLogs.Count, _streamedEntries + 128);
      while (_streamedEntries < limit)
      {
        if (_streamedEntries > 0) _streamParagraph.Inlines.Add(new LineBreak());
        AppendInlines(_streamParagraph, source.ServiceLogs[_streamedEntries++]);
      }
    }
    finally { EndChange(); }

    if (_streamedEntries < source.ServiceLogs.Count) RequestStreamUpdate();
  }

  internal static Paragraph CreateParagraph(string text)
  {
    var paragraph = new Paragraph { Margin = new Thickness(0) };
    AppendInlines(paragraph, text);
    return paragraph;
  }

  private static void AppendInlines(Paragraph paragraph, string text)
  {
    int position = 0;
    foreach (Match match in EntryPrefix.Matches(text))
    {
      paragraph.Inlines.Add(new Run(text[position..match.Index]));
      var color = GetLevelBrush(match.Groups[2].Value);
      paragraph.Inlines.Add(new Run("● ") { Foreground = color });
      paragraph.Inlines.Add(new Run(match.Groups[1].Value));
      paragraph.Inlines.Add(new Run($"[{match.Groups[2].Value}]") { Foreground = color });
      position = match.Index + match.Length;
    }
    if (position < text.Length) paragraph.Inlines.Add(new Run(text[position..]));
  }

  internal static (string Text, IReadOnlyList<(int Start, int Length, Brush Brush)> Spans) GetDrawingParts(string text)
  {
    var result = new StringBuilder(text.Length);
    var spans = new List<(int Start, int Length, Brush Brush)>();
    int position = 0;
    foreach (Match match in EntryPrefix.Matches(text))
    {
      var brush = GetLevelBrush(match.Groups[2].Value);
      result.Append(text, position, match.Index - position);
      spans.Add((result.Length, 2, brush));
      result.Append("● ");
      result.Append(match.Groups[1].Value);
      int start = result.Length;
      result.Append('[').Append(match.Groups[2].Value).Append(']');
      spans.Add((start, result.Length - start, brush));
      position = match.Index + match.Length;
    }
    result.Append(text, position, text.Length - position);
    return (result.ToString(), spans);
  }

  private static Brush GetLevelBrush(string level) => level.ToUpperInvariant() switch
  {
    "ERROR" or "EXCEPTION" => Brushes.OrangeRed,
    "WARN" or "WARNING" => Brushes.Goldenrod,
    "DEBUG" => Brushes.Gray,
    "INFO" => Brushes.White,
    _ => Brushes.LightGray
  };
}
