using Ask.Core.Shared.DTO.Protocol;
using System.Diagnostics;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Components.ProtocolListBox;

public partial class ProtocolListBoxUI
{
  private const int MaxPendingOutput = 1024;
  private readonly object _outputGate = new();
  private readonly LinkedList<OutputWork> _output = new();
  private DispatcherTimer _outputTimer = null!;
  private DispatcherTimer _tailTimer = null!;
  private bool _outputScheduled;
  private bool _drainingOutput;
  private int _pendingOutputDelta;
  private int _renderedOutputCount;

  private sealed record OutputAppend(ShowMessageModel Message, bool ReplacePrevious)
  {
    public int Delta => ReplacePrevious ? 0 : 1;
  }

  private sealed record OutputWork(Action Run, OutputAppend? Append, Action? Complete);

  private void InitializeOutputQueue()
  {
    _outputTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
    {
      Interval = TimeSpan.FromMilliseconds(12),
    };
    _outputTimer.Tick += (_, _) => DrainOutput();

    _tailTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
    {
      Interval = TimeSpan.FromMilliseconds(65),
    };
    _tailTimer.Tick += (_, _) =>
    {
      _tailTimer.Stop();
      if (IsLoaded) ScrollProtocolToEnd();
    };
  }

  internal Task AppendExecutionLineAsync(ShowMessageModel message, bool lastMessage,
    bool deferDisplay, bool replacePrevious)
  {
    var append = new OutputAppend(message, replacePrevious);
    if (deferDisplay)
    {
      lock (_outputGate)
      {
        if (replacePrevious && _output.Last?.Value is
            { Complete: null, Append: { Message.CanBeDeleted: true } previous })
        {
          // An undisplayed transient progress row would be immediately removed.
          append = append with { ReplacePrevious = previous.ReplacePrevious };
          _pendingOutputDelta -= previous.Delta;
          _output.RemoveLast();
        }

        if (_output.Count < MaxPendingOutput)
        {
          EnqueueOutputLocked(new OutputWork(() => ApplyOutputAppend(append, lastMessage, buffered: true), append, null));
          return Task.CompletedTask;
        }
      }
    }

    return QueueOutput(() => ApplyOutputAppend(append, lastMessage, buffered: deferDisplay), append);
  }

  private bool ApplyOutputAppend(OutputAppend append, bool lastMessage, bool buffered)
  {
    if (append.ReplacePrevious)
      RemoveLastLines(1);

    var message = append.Message;
    _historyMessages.Add(message);
    AppendVisibleMessage(message);
    _messageIndices[message] = _historyMessages.Count - 1;
    RequestOverviewUpdate(diagnosticsChanged: AddOverviewDiagnostic(message, _historyMessages.Count));

    if (lastMessage)
      FinalizeLatestCommandGroup();

    if (_followTail)
      RequestScrollToEnd(buffered);
    return true;
  }

  private Task<T> QueueOutput<T>(Func<T> action, OutputAppend? append = null)
  {
    lock (_outputGate)
    {
      if (Dispatcher.CheckAccess() && !_drainingOutput && _output.Count == 0)
      {
        try { return Task.FromResult(action()); }
        catch (Exception error) { return Task.FromException<T>(error); }
        finally { _renderedOutputCount = _historyMessages.Count; }
      }

      var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
      T result = default!;
      Exception? failure = null;
      EnqueueOutputLocked(new OutputWork(() =>
      {
        try { result = action(); }
        catch (Exception error) { failure = error; }
      }, append, () =>
      {
        if (failure != null) completion.TrySetException(failure);
        else completion.TrySetResult(result);
      }));
      return completion.Task;
    }
  }

  private void EnqueueOutputLocked(OutputWork work)
  {
    _output.AddLast(work);
    if (work.Complete == null) _pendingOutputDelta += work.Append?.Delta ?? 0;
    if (_outputScheduled) return;
    _outputScheduled = true;
    Dispatcher.BeginInvoke(() =>
    {
      DrainOutput();
      lock (_outputGate)
      {
        if (_outputScheduled) _outputTimer.Start();
      }
    }, DispatcherPriority.Background);
  }

  private void DrainOutput()
  {
    var timer = Stopwatch.StartNew();
    int max = UsesDrawingRenderer ? 192 : IsLoaded ? 24 : 128;
    ProtocolDisplayCollection? appendBatch = null;
    bool editingRow = ProtocolListBox.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBoxBase;
    if (!UsesDrawingRenderer && IsLoaded && _followTail && !editingRow && ProtocolListBox.SelectedItems.Count == 0)
    {
      lock (_outputGate)
      {
        // Reset only when following the live tail, with no focused row or selection to preserve.
        // Commands, progress replacement and command boundaries retain their individual notifications.
        int appendCount = _output.Take(160).TakeWhile(work => work is
          { Complete: null, Append: { ReplacePrevious: false } }).Count();
        if (appendCount >= 32)
        {
          max = appendCount;
          appendBatch = (ProtocolDisplayCollection)DisplayItems;
          appendBatch.BeginAppendBatch();
        }
      }
    }

    _drainingOutput = true;
    try
    {
      for (int processed = 0; processed < max && (processed == 0 || timer.ElapsedMilliseconds < 3); processed++)
      {
        OutputWork work;
        lock (_outputGate)
        {
          if (_output.First == null) break;
          work = _output.First.Value;
          _output.RemoveFirst();
        }

        try { work.Run(); }
        catch (Exception error) { LogException("Не удалось отобразить строку протокола.", error); }
        finally
        {
          lock (_outputGate)
          {
            _renderedOutputCount = _historyMessages.Count;
            if (work.Complete == null) _pendingOutputDelta -= work.Append?.Delta ?? 0;
          }
          work.Complete?.Invoke();
        }
      }
    }
    finally
    {
      if (appendBatch != null)
      {
        appendBatch.EndAppendBatch();
        _tailTimer.Stop();
        RequestScrollToEnd();
      }
      _drainingOutput = false;
      lock (_outputGate)
      {
        if (_output.Count == 0)
        {
          _outputTimer.Stop();
          _outputScheduled = false;
        }
      }
    }
  }

  private void UpdateOutputCount()
  {
    lock (_outputGate)
      _renderedOutputCount = _historyMessages.Count;
  }

  private IReadOnlyList<ShowMessageModel> SnapshotOutput()
  {
    var result = _historyMessages.ToList();
    lock (_outputGate)
    {
      foreach (var entry in _output)
      {
        // A waiting operation has not committed yet and may remove or clear a preceding line.
        if (entry.Complete != null) break;
        if (entry.Append is not { } append) continue;
        if (append.ReplacePrevious && result.Count > 0) result.RemoveAt(result.Count - 1);
        result.Add(append.Message);
      }
    }
    return result;
  }
}
