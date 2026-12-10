using Ask.Core.Shared.Interfaces.ExecutionInterfaces;

namespace Ask.UI.Features.ProtocolNew.Execution;

/// <summary>
/// Потокобезопасная реализация глобального ограничения на один активный процесс выполнения.
/// </summary>
public sealed class ExecutionRunGuard : IExecutionRunGuard
{
  /// <summary>
  /// Объект синхронизации доступа к глобальному слоту.
  /// </summary>
  private static readonly object SyncRoot = new();

  /// <summary>
  /// Владелец текущего активного слота.
  /// </summary>
  private static object? _activeOwner;

  /// <summary>
  /// Имя текущего активного процесса.
  /// </summary>
  private static string _activeProcessName = string.Empty;

  private static long _lastReleaseTimestamp;

  /// <summary>Состояние занятого контура и время последнего освобождения по Stopwatch.</summary>
  public static (bool IsBusy, long LastReleaseTimestamp) GetActivity()
  {
    lock (SyncRoot) return (_activeOwner != null, _lastReleaseTimestamp);
  }

  internal static bool CanHandleInput(object owner)
  {
    lock (SyncRoot)
      return _activeOwner == null || ReferenceEquals(_activeOwner, owner);
  }

  /// <inheritdoc />
  public bool TryAcquire(string processName, object owner, out string activeProcessName)
  {
    lock (SyncRoot)
    {
      if (_activeOwner != null)
      {
        activeProcessName = _activeProcessName;
        return false;
      }

      _activeOwner = owner;
      _activeProcessName = processName;
      activeProcessName = string.Empty;
    }

    RefreshCommandAvailability();
    return true;
  }

  /// <inheritdoc />
  public void Release(object owner)
  {
    lock (SyncRoot)
    {
      if (!ReferenceEquals(_activeOwner, owner))
      {
        return;
      }

      _lastReleaseTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
      _activeOwner = null;
      _activeProcessName = string.Empty;
    }

    RefreshCommandAvailability();
  }

  private static void RefreshCommandAvailability()
  {
    var dispatcher = System.Windows.Application.Current?.Dispatcher;
    dispatcher?.BeginInvoke(
      System.Windows.Threading.DispatcherPriority.Input,
      (Action)System.Windows.Input.CommandManager.InvalidateRequerySuggested);
  }
}
