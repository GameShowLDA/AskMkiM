using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.EventCore.Events;
using Ask.Core.Services.EventCore.Services;
using Ask.Engine.ControlCommandAnalyser;
using Ask.UI.Controls.TextEditorControl.Diagnostics;
using System.Windows;

namespace Ask.UI.Controls.ErrorList;

/// <summary>Rechecks a visible source issue table independently of underline preferences.</summary>
public sealed class LiveIssueTableController
{
  private readonly FrameworkElement _host;
  private readonly Func<string?> _getText;
  private readonly Action<IReadOnlyList<IDisplayIssue>> _apply;
  private readonly Func<string, CancellationToken, IReadOnlyList<IDisplayIssue>> _analyze;
  private CancellationTokenSource? _pending;
  private bool _subscribed;

  public LiveIssueTableController(FrameworkElement host, Func<string?> getText,
    Action<IReadOnlyList<IDisplayIssue>> apply)
    : this(host, getText, apply, (text, token) => new CommandTranslationManager().AnalyzeSourceIssues(text, token)) { }

  internal LiveIssueTableController(FrameworkElement host, Func<string?> getText,
    Action<IReadOnlyList<IDisplayIssue>> apply,
    Func<string, CancellationToken, IReadOnlyList<IDisplayIssue>> analyze)
  {
    _host = host;
    _getText = getText;
    _apply = apply;
    _analyze = analyze;
    host.Loaded += OnLoaded;
    host.Unloaded += OnUnloaded;
    host.IsVisibleChanged += (_, _) => Refresh();
    if (host.IsLoaded)
    {
      Subscribe();
      Refresh();
    }
  }

  public void Refresh()
  {
    _pending?.Cancel();
    _pending = null;
    if (!_host.IsLoaded || !_host.IsVisible) return;
    var cancellation = new CancellationTokenSource();
    _pending = cancellation;
    _ = AnalyzeAsync(cancellation);
  }

  private async Task AnalyzeAsync(CancellationTokenSource cancellation)
  {
    var token = cancellation.Token;
    try
    {
      await Task.Delay(400, token);
      var text = _getText();
      if (text == null) return;
      var issues = await Task.Run(async () =>
      {
        await LiveDiagnosticsController.AnalysisGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
          token.ThrowIfCancellationRequested();
          return _analyze(text, token);
        }
        finally { LiveDiagnosticsController.AnalysisGate.Release(); }
      }, token);
      if (!token.IsCancellationRequested && ReferenceEquals(_pending, cancellation)
        && _host.IsLoaded && _host.IsVisible && text == _getText())
        _apply(issues);
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    catch (Exception ex)
    {
      Ask.LogLib.LoggerUtility.LogWarning($"Ошибка фоновой проверки таблицы: {ex.Message}");
      if (!token.IsCancellationRequested && ReferenceEquals(_pending, cancellation))
        _apply(new IDisplayIssue[] { new WarningItem
        {
          Description = "Не удалось проверить текст. Выполните трансляцию для подробной диагностики.",
          SourceLineNumber = 1,
        } });
    }
    finally
    {
      if (ReferenceEquals(_pending, cancellation)) _pending = null;
      cancellation.Dispose();
    }
  }

  private void OnEnvironmentChanged()
  {
    if (_host.Dispatcher.CheckAccess()) Refresh();
    else _host.Dispatcher.InvokeAsync(() =>
    {
      if (_host.IsLoaded) Refresh();
    });
  }

  private void OnDevicesChanged(SystemStateEvents.DeviceConfigurationChanged _) => OnEnvironmentChanged();
  private void OnCompatibilityChanged(SystemStateEvents.LegacyCompatibilityModeChanged _) => OnEnvironmentChanged();

  private void Subscribe()
  {
    if (_subscribed) return;
    EventAggregator.Subscribe<SystemStateEvents.DeviceConfigurationChanged>(OnDevicesChanged);
    EventAggregator.Subscribe<SystemStateEvents.LegacyCompatibilityModeChanged>(OnCompatibilityChanged);
    _subscribed = true;
  }

  private void OnLoaded(object sender, RoutedEventArgs e)
  {
    Subscribe();
    Refresh();
  }

  private void OnUnloaded(object sender, RoutedEventArgs e)
  {
    _pending?.Cancel();
    _pending = null;
    EventAggregator.Unsubscribe<SystemStateEvents.DeviceConfigurationChanged>(OnDevicesChanged);
    EventAggregator.Unsubscribe<SystemStateEvents.LegacyCompatibilityModeChanged>(OnCompatibilityChanged);
    _subscribed = false;
  }
}
