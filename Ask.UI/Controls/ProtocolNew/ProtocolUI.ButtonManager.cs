using Ask.Core.Services.App;
using Ask.Core.Services.EventCore.Adapters;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.HotkeysEnums;
using Ask.UI.Features.ProtocolNew.Controls;
using Ask.UI.Features.ProtocolNew.Hotkeys;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Controls.ProtocolNew
{
  public partial class ProtocolUI : IButtonService, IProtocolButtonView
  {
    /// <summary>
    /// Контроллер, централизованно применяющий состояния панели кнопок.
    /// </summary>
    private ProtocolButtonController _buttonController = null!;

    private TaskCompletionSource<bool>? _adminButtonTcs;

    #region Делегаты по нажатию кнопок.

    /// <summary>
    /// Делегат, создающий структуру для отработки нажатий по кнопкам.
    /// </summary>
    /// <param name="sender">Экземпляр кнопки.</param>
    /// <param name="e">Событие кнопки.</param>
    public delegate void PreviewMouseDownEventHandler(object sender, MouseButtonEventArgs e);

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Запустить".
    /// </summary>
    public event PreviewMouseDownEventHandler StartMeasureResistanceButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Повторить".
    /// </summary>
    public event PreviewMouseDownEventHandler ReturnMeasureResistanceButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Остановить".
    /// </summary>
    public event PreviewMouseDownEventHandler PauseButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Поверх(F10)".
    /// </summary>
    public event PreviewMouseDownEventHandler TopLayerButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Вглубь(F11)".
    /// </summary>
    public event PreviewMouseDownEventHandler BottomLayerButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Продолжить".
    /// </summary>
    public event PreviewMouseDownEventHandler NextButtonPreviewMouseDown;

    /// <summary>
    /// Событие возникает при нажатии на кнопку "Завершить".
    /// </summary>
    public event PreviewMouseDownEventHandler ExitButtonPreviewMouseDown;

    #endregion

    #region Свойства, связанное с отображением кнопок.

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Запустить".
    /// </summary>
    public Visibility StartMeasureResistanceButtonVisibility
    {
      get { return Application.Current.Dispatcher.Invoke(() => StartButtonElement.Visibility); }
      set { Application.Current.Dispatcher.Invoke(() => StartButtonElement.Visibility = value); }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Повторить".
    /// </summary>
    public Visibility ReturnMeasureResistanceButtonVisibility
    {
      get { return Application.Current.Dispatcher.Invoke(() => RepeatButtonElement.Visibility); }
      set { Application.Current.Dispatcher.Invoke(() => RepeatButtonElement.Visibility = value); }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Остановить".
    /// </summary>
    public Visibility PauseButtonVisibility
    {
      get
      {
        return Application.Current.Dispatcher.Invoke(() => PauseButtonElement.Visibility);
      }
      set
      {
        Application.Current.Dispatcher.Invoke(() => PauseButtonElement.Visibility = value);
      }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Поверх".
    /// </summary>
    public Visibility StepOverButtonVisibility
    {
      get { return Application.Current.Dispatcher.Invoke(() => StepOverButtonElement.Visibility); }
      set { Application.Current.Dispatcher.Invoke(() => StepOverButtonElement.Visibility = value); }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Вглубь".
    /// </summary>
    public Visibility StepIntoButtonVisibility
    {
      get { return Application.Current.Dispatcher.Invoke(() => StepIntoButtonElement.Visibility); }
      set { Application.Current.Dispatcher.Invoke(() => StepIntoButtonElement.Visibility = value); }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Продолжить".
    /// </summary>
    public Visibility NextButtonVisibility
    {
      get { return Application.Current.Dispatcher.Invoke(() => ContinueButtonElement.Visibility); }
      set { Application.Current.Dispatcher.Invoke(() => ContinueButtonElement.Visibility = value); }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Завершить".
    /// </summary>
    public Visibility ExitButtonVisibility
    {
      get
      {
        return Application.Current.Dispatcher.Invoke(() => StopButtonElement.Visibility);
      }
      set
      {
        Application.Current.Dispatcher.Invoke(() => StopButtonElement.Visibility = value);
      }
    }

    /// <summary>
    /// Получает или устанавливает видимость кнопки "Завершить".
    /// </summary>
    public Visibility ButtonPanelsVisibility
    {
      get
      {
        return Application.Current.Dispatcher.Invoke(() => ButtonPanels.Visibility);
      }
      set
      {
        Application.Current.Dispatcher.Invoke(() => ButtonPanels.Visibility = value);
      }
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.StartVisibility
    {
      get => StartButtonElement.Visibility;
      set => StartButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.PauseVisibility
    {
      get => PauseButtonElement.Visibility;
      set => PauseButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.ContinueVisibility
    {
      get => ContinueButtonElement.Visibility;
      set => ContinueButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.ExitVisibility
    {
      get => StopButtonElement.Visibility;
      set => StopButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.RepeatVisibility
    {
      get => RepeatButtonElement.Visibility;
      set => RepeatButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.StepOverVisibility
    {
      get => StepOverButtonElement.Visibility;
      set => StepOverButtonElement.Visibility = value;
    }

    /// <inheritdoc />
    Visibility IProtocolButtonView.StepIntoVisibility
    {
      get => StepIntoButtonElement.Visibility;
      set => StepIntoButtonElement.Visibility = value;
    }

    bool IProtocolButtonView.RuntimeExecutionSettingsEnabled => _runtimeExecutionSettingsEnabled;

    Visibility IProtocolButtonView.ExecutionSettingsVisibility
    {
      set
      {
        ExecutionSettingsButtonTop.Visibility = value;
        if (value != Visibility.Visible)
        {
          ExecutionSettingsPopup.IsOpen = false;
        }
      }
    }

    #endregion

    #region События кнопок.

    #region События основных кнопок.

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки StartMeasureResistanceButton.
    /// </summary>
    private void StartMeasureResistanceButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Запустить\"");
      LogInput($"Кнопка «Запустить»: isStartPending={_isStartPending}, executorActive={ActionExecutor.IsActive}.");

      if (_isStartPending || ActionExecutor.IsActive)
      {
        LogInput("Кнопка «Запустить»: запуск отклонён, исполнитель уже активен или ожидает запуска.");
        return;
      }

      if (ContentView is Ask.UI.Components.InputField.InputField { ElectricalRangeCommand: not null } input &&
          (!CanStartWithCurrentInputs || !input.HasValidElectricalRange()))
      {
        return;
      }

      StartMeasureResistanceButtonPreviewMouseDown?.Invoke(this, e);
      LogInput("Кнопка «Запустить»: запрос передан подписчикам.");
    }

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки StopButton.
    /// </summary>
    private void StopButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Остановить\"");
      LogInput("Кнопка «Пауза»: запрос передан подписчикам.");

      PauseButtonPreviewMouseDown?.Invoke(this, e);
    }

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки NextButton.
    /// </summary>
    private void NextButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Продолжить\"");
      LogInput($"Кнопка «Продолжить»: breakpointStep={StepControlManager.IsBreakpointStepModeActive}, " +
        $"executorStepMode={ActionExecutor.StepMode}, stepMode={StepControlManager.StepMode}.");

      if (StepControlManager.IsBreakpointStepModeActive)
      {
        StepControlManager.DisableStepMode();
        ShowOnlyStopAndFinishButtons(false);
        ExecutionEventAdapter.ExecutionControlEventAdapter.Raise(ExecutionControlButton.Run);
        return;
      }

      if (ActionExecutor.StepMode || StepControlManager.StepMode)
      {
        StepControlManager.DisableStepMode();
        KeyboardManager.TriggerStep();
      }

      ShowOnlyStopAndFinishButtons(false);

      NextButtonPreviewMouseDown?.Invoke(this, e);
      LogInput("Кнопка «Продолжить»: запрос передан подписчикам.");
    }

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки ExitButton.
    /// </summary>
    private void ExitButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Завершить\"");
      LogInput("Кнопка «Завершить»: запрошено прерывание выполнения.");
      // TODO: добавить событие на отслеживание прерывания команды
      ExecutionEventAdapter.RaiseExecutionInterrupted();
      SetNonVisibleAllButton();
      ExitButtonPreviewMouseDown?.Invoke(this, e);
    }
    /// <summary>
    /// Запускает выполнение по команде горячей клавиши.
    /// </summary>
    private void StartFromHotkey()
    {
      Application.Current.Dispatcher.Invoke(() =>
      {
        StartMeasureResistanceButton_PreviewMouseDown(StartButtonElement, CreateMouseArgs());
      });
    }

    /// <summary>
    /// Приостанавливает выполнение по команде горячей клавиши.
    /// </summary>
    private void PauseFromHotkey() =>
      Application.Current.Dispatcher.Invoke(() =>
        StopButton_PreviewMouseDown(PauseButtonElement, CreateMouseArgs()));

    /// <summary>
    /// Продолжает выполнение по команде горячей клавиши.
    /// </summary>
    private void ContinueFromHotkey() =>
      Application.Current.Dispatcher.Invoke(() =>
        NextButton_PreviewMouseDown(ContinueButtonElement, CreateMouseArgs()));

    /// <summary>
    /// Завершает выполнение по команде горячей клавиши.
    /// </summary>
    private void ExitFromHotkey() =>
      ExitButton_PreviewMouseDown(StopButtonElement, CreateMouseArgs());

    /// <summary>
    /// Повторяет выполнение по команде горячей клавиши.
    /// </summary>
    private void RepeatFromHotkey() =>
      Application.Current.Dispatcher.Invoke(() =>
        ReturnMeasureResistanceButton_PreviewMouseDown(RepeatButtonElement, CreateMouseArgs()));

    /// <summary>
    /// Создаёт аргументы события нажатия левой кнопки мыши.
    /// </summary>
    /// <returns>Аргументы события нажатия левой кнопки мыши.</returns>
    private MouseButtonEventArgs CreateMouseArgs()
    {
      return new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
      {
        RoutedEvent = UIElement.MouseLeftButtonDownEvent
      };
    }
    #endregion

    #region События дополнительных кнопок.

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки ReturnMeasureResistanceButton.
    /// </summary>
    private void ReturnMeasureResistanceButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Повторить\"");
      LogInput("Кнопка «Повторить»: запрос передан подписчикам.");
      ReturnMeasureResistanceButtonPreviewMouseDown?.Invoke(this, e);
    }

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки TopLayer.
    /// </summary>
    private void TopLayer_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Поверх\"");
      LogInput($"Кнопка «Поверх»: continueVisible={ContinueButtonElement.Visibility == Visibility.Visible}, " +
        $"stepMode={StepControlManager.StepMode}, breakpointStep={StepControlManager.IsBreakpointStepModeActive}.");

      if (ContinueButtonElement.Visibility == Visibility.Visible)
      {
        EnterStepModeFromPause(isStepInto: false, e);
        return;
      }

      TopLayerButtonPreviewMouseDown?.Invoke(this, e);
    }

    /// <summary>
    /// Обработчик события PreviewMouseDown для кнопки BottomLayer.
    /// </summary>
    private void BottomLayer_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      LogInformation($"Сработан обработчик события для кнопки \"Вглубь\"");
      LogInput($"Кнопка «Вглубь»: continueVisible={ContinueButtonElement.Visibility == Visibility.Visible}, " +
        $"stepMode={StepControlManager.StepMode}, breakpointStep={StepControlManager.IsBreakpointStepModeActive}.");

      if (ContinueButtonElement.Visibility == Visibility.Visible)
      {
        EnterStepModeFromPause(isStepInto: true, e);
        return;
      }

      BottomLayerButtonPreviewMouseDown?.Invoke(this, e);
    }
    #endregion

    #endregion

    #region Методы.

    /// <summary>
    /// Настраивает обработчики событий для кнопок управления и элементов компонента.
    /// </summary>
    private void SetupButtons()
    {
      _buttonController = new ProtocolButtonController(this);
      SetupEventHandlers();
      ShowOnlyStartButton();
      HideProtocolManager();
    }

    /// <summary>
    /// Настраивает обработчики событий для кнопок управления и элементов компонента.
    /// </summary>
    private void SetupEventHandlers()
    {
      SetEventControls();
      BindExecutionButton(StartButtonTop, StartButton, StartMeasureResistanceButton_PreviewMouseDown);
      BindExecutionButton(StopButtonTop, StopButton, ExitButton_PreviewMouseDown);

      BindExecutionButton(PauseButtonTop, PauseButton, StopButton_PreviewMouseDown);
      BindExecutionButton(ContinueButtonTop, ContinueButton, NextButton_PreviewMouseDown);

      BindExecutionButton(StepOverTop, StepOver, TopLayer_PreviewMouseDown);
      BindExecutionButton(StepIntoTop, StepInto, BottomLayer_PreviewMouseDown);

      BindExecutionButton(RepeatButtonTop, RepeatButton, ReturnMeasureResistanceButton_PreviewMouseDown);
    }

    /// <summary>
    /// Подключает управление мышью: кнопки панели СИ выполняют действие по Click, остальные сохраняют прежнее поведение.
    /// </summary>
    private void BindExecutionButton(Button upperButton, Button sideButton, PreviewMouseDownEventHandler execute)
    {
      foreach (var button in new[] { upperButton, sideButton })
      {
        button.PreviewMouseDown += (sender, args) =>
        {
          if (ReferenceEquals(button, StopButtonTop) || ReferenceEquals(button, StopButton))
          {
            if (args.ChangedButton == MouseButton.Left && args.Timestamp != 0 && ActionExecutor.IsActive && !ActionExecutor.IsStopping)
              LogInput($"[StopTiming] Stop mouse-down reached UI after {unchecked(Environment.TickCount - args.Timestamp)} ms.");
          }

          if (!UseMetrologyExecutionButtonStyle)
          {
            execute(sender, args);
          }
        };

        button.Click += (sender, _) =>
        {
          if (UseMetrologyExecutionButtonStyle)
          {
            execute(sender, CreateMouseArgs());
          }
        };
      }
    }

    /// <summary>
    /// Скрывает все кнопки управления.
    /// </summary>
    public void SetNonVisibleAllButton()
    {
      _buttonController.Apply(ProtocolButtonState.Hidden);
    }

    /// <summary>
    /// Показывает верхние кнопки метрологии во время активной проверки и возвращает панель ввода после неё.
    /// </summary>
    private void UpdateInputPanelForExecution()
    {
      Dispatcher.Invoke(() =>
      {
        if (AutoHideInputPanelDuringExecution && IsTopMenuVisible != ActionExecutor.IsActive)
        {
          SetCurrentValue(IsTopMenuVisibleProperty, ActionExecutor.IsActive);
        }
      });
    }

    /// <summary>
    /// Отображает только кнопку "Старт", скрывая все остальные кнопки.
    /// </summary>
    public void ShowOnlyStartButton()
    {
      StoppingNotice.Visibility = Visibility.Collapsed;
      UpdateInputPanelForExecution();
      _buttonController.Apply(ProtocolButtonState.Ready);
    }

    /// <summary>
    /// Отображает кнопки при выполнении.
    /// </summary>
    /// <param name="stepMode">Режим по шагам.</param>
    public void ShowOnlyStopAndFinishButtons()
    {
      UpdateInputPanelForExecution();
      _buttonController.Apply(ProtocolButtonState.Running, ActionExecutor.StepMode);
    }

    /// <summary>
    /// Отображает кнопки при выполнении.
    /// </summary>
    /// <param name="stepMode">Режим по шагам.</param>
    public void ShowOnlyStopAndFinishButtons(bool stepMode)
    {
      UpdateInputPanelForExecution();
      _buttonController.Apply(ProtocolButtonState.Running, stepMode);
    }

    /// <summary>
    /// Скрывает кнопки режима по шагам.
    /// </summary>
    public void SetNotVisibleStepButton()
    {
      _buttonController.HideStepButtons();
    }

    /// <summary>
    /// Отображает кнопки при паузе.
    /// </summary>
    public void ShowButtonsOnPause(bool repeatVisible = false)
    {
      _buttonController.Apply(ProtocolButtonState.Paused, ActionExecutor.StepMode, repeatVisible);
    }

    /// <summary>
    /// Отображает кнопки при зациклить и повторить.
    /// </summary>
    public void ShowAdditionalFunctionButtons()
    {
      _buttonController.Apply(ProtocolButtonState.AdditionalActions);
    }

    /// <summary>
    /// Отображает действия интерактивной операции с учётом результата последней попытки.
    /// </summary>
    /// <param name="canContinue">
    /// <see langword="true"/>, если последняя попытка завершилась корректно.
    /// В противном случае — <see langword="false"/>.
    /// </param>
    public void ShowInteractiveActionButtons(bool canContinue)
    {
      _buttonController.Apply(
        canContinue
          ? ProtocolButtonState.InteractiveActions
          : ProtocolButtonState.AdditionalActions);
    }

    public void ShowOnlyExitButton()
    {
      _buttonController.Apply(ProtocolButtonState.ExitOnly, ActionExecutor.StepMode);
    }

    public void ShowButtonsOnPause()
    {
      _buttonController.Apply(ProtocolButtonState.Paused, ActionExecutor.StepMode);
    }

    public void UpdateStepButtonsForCurrentState(bool stepModeEnabled)
    {
      _buttonController.UpdateStepMode(
        stepModeEnabled,
        StepControlManager.IsBreakpointStepModeActive);
    }

    /// <summary>
    /// Скрывает элементы управления активным выполнением при сбросе состояния исполнителя.
    /// </summary>
    internal void HideExecutionButtonsAfterReset()
    {
      _buttonController.HideExecutionControls();
    }

    private void EnterStepModeFromPause(bool isStepInto, MouseButtonEventArgs e)
    {
      LogInput($"Переход с паузы к шагу {(isStepInto ? "F11/Вглубь" : "F10/Поверх")}: " +
        $"stepModeBefore={StepControlManager.StepMode}, executorStepModeBefore={ActionExecutor.StepMode}, " +
        $"breakpointStep={StepControlManager.IsBreakpointStepModeActive}.");
      if (StepControlManager.IsBreakpointStepModeActive)
      {
        ShowButtonsOnPause();
        ExecutionEventAdapter.ExecutionControlEventAdapter.Raise(
          isStepInto ? ExecutionControlButton.StepInto : ExecutionControlButton.StepOver);
        LogInput("Пошаговое действие передано обработчику точки останова.");
        return;
      }

      StepControlManager.EnableStepMode(isStepInto);
      if (!isStepInto) StepControlManager.RequestStepOverUntilNextControlCommand();
      NextButtonPreviewMouseDown?.Invoke(this, e);
      KeyboardManager.TriggerStep();
      ShowOnlyStopAndFinishButtons(isStepInto);
      LogInput($"Пошаговое действие обработано: stepModeAfter={StepControlManager.StepMode}, " +
        $"executorStepModeAfter={ActionExecutor.StepMode}, pauseVisible={PauseButtonElement.Visibility == Visibility.Visible}, " +
        $"continueVisible={ContinueButtonElement.Visibility == Visibility.Visible}, " +
        $"stepButtonsVisible={StepIntoButtonElement.Visibility == Visibility.Visible || StepOverButtonElement.Visibility == Visibility.Visible}.");
    }

    public void ShowProtocolManager()
    {
      Application.Current.Dispatcher.Invoke(() =>
      {
        ProtocolManager.Visibility = Visibility.Visible;
        UpdateProtocolManagerLayout();
      });
    }

    public void HideProtocolManager()
    {
      Application.Current.Dispatcher.Invoke(() => ProtocolManager.Visibility = Visibility.Collapsed);
    }

    public void StartTask()
    {
      var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
      {
        RoutedEvent = UIElement.PreviewMouseDownEvent,
        Source = StartButtonElement
      };

      if (UseMetrologyExecutionButtonStyle)
      {
        StartMeasureResistanceButton_PreviewMouseDown(StartButtonElement, args);
        return;
      }

      StartButtonElement.RaiseEvent(args);
    }

    public void StopTask()
    {
      var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
      {
        RoutedEvent = UIElement.PreviewMouseDownEvent,
        Source = StopButtonElement
      };

      if (UseMetrologyExecutionButtonStyle)
      {
        ExitButton_PreviewMouseDown(StopButtonElement, args);
        return;
      }

      StopButtonElement.RaiseEvent(args);
    }

    public void PauseTask()
    {
      var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
      {
        RoutedEvent = UIElement.PreviewMouseDownEvent,
        Source = PauseButtonElement
      };

      if (UseMetrologyExecutionButtonStyle)
      {
        StopButton_PreviewMouseDown(PauseButtonElement, args);
        return;
      }

      PauseButtonElement.RaiseEvent(args);
    }

    public void NextTask()
    {
      var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
      {
        RoutedEvent = UIElement.PreviewMouseDownEvent,
        Source = ContinueButtonElement
      };

      if (UseMetrologyExecutionButtonStyle)
      {
        NextButton_PreviewMouseDown(ContinueButtonElement, args);
        return;
      }

      ContinueButtonElement.RaiseEvent(args);
    }
    #endregion
  }
}
