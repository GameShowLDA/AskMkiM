using Ask.Core.Shared.Interfaces.UiInterfaces;
using System.Windows;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Features.ProtocolNew.Controls;

/// <summary>
/// Централизованно применяет состояния панели управления выполнением к кнопкам <c>ProtocolUI</c>.
/// </summary>
internal sealed class ProtocolButtonController
{
  /// <summary>
  /// Представление, содержащее реальные WPF-кнопки.
  /// </summary>
  private readonly IProtocolButtonView _view;

  private ProtocolButtonState _currentState = ProtocolButtonState.Hidden;

  /// <summary>
  /// Инициализирует контроллер указанным представлением кнопок.
  /// </summary>
  /// <param name="view">Минимальное представление видимости кнопок.</param>
  public ProtocolButtonController(IProtocolButtonView view)
  {
    _view = view;
  }

  /// <summary>
  /// Применяет указанное состояние панели управления.
  /// </summary>
  /// <param name="state">Целевое состояние панели.</param>
  /// <param name="stepMode">Нужно ли показывать пошаговые кнопки в поддерживающем их состоянии.</param>
  /// <param name="repeatVisible">Нужно ли показывать повтор во время паузы.</param>
  public void Apply(ProtocolButtonState state, bool stepMode = false, bool repeatVisible = false)
  {
    Application.Current.Dispatcher.Invoke(() =>
    {
      HideAllCore();

      switch (state)
      {
        case ProtocolButtonState.Hidden:
          break;

        case ProtocolButtonState.Ready:
          _view.StartVisibility = Visibility.Visible;
          break;

        case ProtocolButtonState.Running:
          _view.PauseVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          SetStepButtons(stepMode);
          break;

        case ProtocolButtonState.Paused:
          _view.ContinueVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          _view.RepeatVisibility = repeatVisible ? Visibility.Visible : Visibility.Collapsed;
          SetStepButtons(visible: true);
          break;

        case ProtocolButtonState.AdditionalActions:
          _view.RepeatVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          break;

        case ProtocolButtonState.InteractiveActions:
          _view.RepeatVisibility = Visibility.Visible;
          _view.ContinueVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          break;

        case ProtocolButtonState.RetryOrContinue:
          _view.RepeatVisibility = Visibility.Visible;
          _view.ContinueVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          break;

        case ProtocolButtonState.CuConfirmationPending:
          _view.ContinueVisibility = Visibility.Visible;
          _view.ExitVisibility = Visibility.Visible;
          break;

        case ProtocolButtonState.ExitOnly:
          _view.ExitVisibility = Visibility.Visible;
          SetStepButtons(stepMode);
          break;

        default:
          throw new ArgumentOutOfRangeException(nameof(state), state, "Неизвестное состояние панели кнопок.");
      }

      _currentState = state;
      UpdateRuntimeExecutionSettingsVisibility();

      LogInput($"Состояние панели управления применено: state={state}, stepMode={stepMode}, " +
        $"start={_view.StartVisibility}, pause={_view.PauseVisibility}, continue={_view.ContinueVisibility}, " +
        $"exit={_view.ExitVisibility}, repeat={_view.RepeatVisibility}, " +
        $"stepOver={_view.StepOverVisibility}, stepInto={_view.StepIntoVisibility}.");
    });
  }

  /// <summary>
  /// Обновляет только пошаговые кнопки с учётом текущего состояния основной панели.
  /// </summary>
  /// <param name="stepModeEnabled">Текущее состояние пошагового режима.</param>
  /// <param name="breakpointPauseActive">Находится ли выполнение на паузе точки останова.</param>
  public void UpdateStepMode(bool stepModeEnabled, bool breakpointPauseActive)
  {
    Application.Current.Dispatcher.Invoke(() =>
    {
      if (_currentState == ProtocolButtonState.CuConfirmationPending)
      {
        return;
      }

      if (breakpointPauseActive)
      {
        Apply(ProtocolButtonState.Paused, stepModeEnabled, repeatVisible: false);
        return;
      }

      if (_view.ContinueVisibility == Visibility.Visible)
      {
        Apply(
          ProtocolButtonState.Paused,
          stepModeEnabled,
          _view.RepeatVisibility == Visibility.Visible);
        return;
      }

      if (_view.PauseVisibility == Visibility.Visible)
      {
        Apply(ProtocolButtonState.Running, stepModeEnabled);
        return;
      }

      SetStepButtons(visible: false);
      LogInput($"Обновление пошаговых кнопок без активной панели: stepMode={stepModeEnabled}, " +
        $"breakpointStep={breakpointPauseActive}, stepOver={_view.StepOverVisibility}, stepInto={_view.StepIntoVisibility}.");
    });
  }

  /// <summary>
  /// Скрывает только кнопки пошагового управления.
  /// </summary>
  public void HideStepButtons()
  {
    Application.Current.Dispatcher.Invoke(() => SetStepButtons(visible: false));
  }

  /// <summary>
  /// Скрывает кнопки, относящиеся к активному или приостановленному выполнению, не меняя остальные элементы.
  /// </summary>
  public void HideExecutionControls()
  {
    Application.Current.Dispatcher.Invoke(() =>
    {
      _view.PauseVisibility = Visibility.Collapsed;
      _view.ContinueVisibility = Visibility.Collapsed;
      _view.ExitVisibility = Visibility.Collapsed;
      SetStepButtons(visible: false);
      _currentState = _view.StartVisibility == Visibility.Visible
        ? ProtocolButtonState.Ready
        : ProtocolButtonState.Hidden;
      UpdateRuntimeExecutionSettingsVisibility();
    });
  }

  /// <summary>
  /// Обновляет видимость настроек выполнения с учётом текущего состояния панели.
  /// </summary>
  public void UpdateRuntimeExecutionSettingsVisibility()
  {
    Application.Current.Dispatcher.Invoke(() =>
    {
      _view.ExecutionSettingsVisibility =
        ShouldShowRuntimeExecutionSettings(_view.RuntimeExecutionSettingsEnabled, _currentState)
          ? Visibility.Visible
          : Visibility.Collapsed;
    });
  }

  public static bool ShouldShowRuntimeExecutionSettings(bool enabled, ProtocolButtonState state)
  {
    return enabled && (state is ProtocolButtonState.Ready or ProtocolButtonState.Paused);
  }

  /// <summary>
  /// Скрывает все кнопки без повторного переключения Dispatcher.
  /// </summary>
  private void HideAllCore()
  {
    _view.StartVisibility = Visibility.Collapsed;
    _view.PauseVisibility = Visibility.Collapsed;
    _view.ContinueVisibility = Visibility.Collapsed;
    _view.ExitVisibility = Visibility.Collapsed;
    _view.RepeatVisibility = Visibility.Collapsed;
    SetStepButtons(visible: false);
  }

  /// <summary>
  /// Одновременно изменяет видимость обеих кнопок пошагового управления.
  /// </summary>
  /// <param name="visible">Признак требуемой видимости.</param>
  private void SetStepButtons(bool visible)
  {
    var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    _view.StepOverVisibility = visibility;
    _view.StepIntoVisibility = visibility;
  }
}
