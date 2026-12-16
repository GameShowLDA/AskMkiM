using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Ask.UI.Components.ProtocolListBox;

internal sealed class ProtocolDisplayCollection : ObservableCollection<ProtocolDisplayItem>
{
  private bool _appendBatch;
  private NotifyCollectionChangedEventArgs? _singleAppend;
  private int _changes;

  internal int AppendResetStart { get; private set; } = -1;
  internal (int Start, int Removed, int Added)? RangeChange { get; private set; }

  internal void EditRange(int start, int remove, IReadOnlyList<ProtocolDisplayItem>? insert = null)
  {
    CheckReentrancy();
    int added = insert?.Count ?? 0;
    if (remove == 0 && added == 0) return;
    if (Items is List<ProtocolDisplayItem> list)
    {
      if (remove > 0) list.RemoveRange(start, remove);
      if (insert != null && added > 0) list.InsertRange(start, insert);
    }
    else
    {
      for (int i = 0; i < remove; i++) Items.RemoveAt(start);
      for (int i = 0; i < added; i++) Items.Insert(start + i, insert![i]);
    }
    base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
    base.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
    RangeChange = (start, remove, added);
    try { base.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)); }
    finally { RangeChange = null; }
  }

  internal void BeginAppendBatch()
  {
    _appendBatch = true;
    _changes = 0;
    _singleAppend = null;
  }

  internal void EndAppendBatch()
  {
    _appendBatch = false;
    if (_changes == 0) return;

    base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
    base.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
    if (_changes == 1)
    {
      base.OnCollectionChanged(_singleAppend!);
      return;
    }

    // WPF's list view does not consume multi-item Add notifications.
    AppendResetStart = Count - _changes;
    try { base.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)); }
    finally { AppendResetStart = -1; }
  }

  protected override void OnPropertyChanged(PropertyChangedEventArgs e)
  {
    if (!_appendBatch) base.OnPropertyChanged(e);
  }

  protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
  {
    if (!_appendBatch)
    {
      base.OnCollectionChanged(e);
      return;
    }

    _changes++;
    if (_changes == 1) _singleAppend = e;
  }
}
