using Ask.Core.Services.App;
using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.EventCore.Adapters;
using Ask.Core.Services.EventCore.Events;
using Ask.Core.Services.EventCore.Services;
using Ask.Core.Services.FilesUtility;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using Ask.Core.Shared.Metadata.Enums.HotkeysEnums;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.UI.Features.ProtocolNew.Execution;
using Ask.UI.Features.ProtocolNew.Hotkeys;
using Ask.UI.Features.ProtocolNew.Protocol;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Ask.LogLib.LoggerUtility;

namespace Ask.UI.Controls.ProtocolNew
{
  /// <summary>
  /// Класс управления пользовательским интерфейсом протокола выполнения.
  /// Обеспечивает взаимодействие с пользователем, управление процессами и обработку сообщений.
  /// </summary>
  public partial class ProtocolUI : UserControl, ITextAdapter, IProtocolHotkeyContext, IExecutionCommandJumpGate
  {
    static public event Action<object, KeyEventArgs> AnotherKeyPressed;
    private bool loaded = false;
    public event EventHandler? OpenFileRequested;
    public event EventHandler? OpenFolderRequested;
    public event EventHandler? PrintRequested;

    /// <summary>
    /// Свойство зависимости для заголовка.
    /// Позволяет изменять заголовок через XAML или код.
    /// </summary>
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(ProtocolUI),
            new PropertyMetadata(string.Empty, OnHeaderChanged));

    /// <summary>
    /// Получает или задает текст заголовка.
    /// </summary>
    public string Header
    {
      get => (string)GetValue(HeaderProperty);
      set => SetValue(HeaderProperty, value);
    }

    /// <summary>
    /// Обработчик изменения заголовка, чтобы обновлять TextBlock.
    /// </summary>
    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
      if (d is ProtocolUI control)
      {
        control.header.Text = e.NewValue as string;
        control.headerFile.Text = e.NewValue as string;
        control.FileName.Text = e.NewValue as string;
        control.UpdateInspectionProtocolTitle();
      }
    }

    /// <summary>
    /// Свойство зависимости для установки динамического контента.
    /// Позволяет добавить стандартный элемент (Button, TextBlock и т. д.) или UserControl.
    /// </summary>
    public static readonly DependencyProperty ContentViewProperty =
        DependencyProperty.Register(
            nameof(ContentView),
            typeof(FrameworkElement),
            typeof(ProtocolUI),
            new PropertyMetadata(null));

    /// <summary>
    /// Получает или задает контент (стандартный элемент или UserControl).
    /// </summary>
    public FrameworkElement ContentView
    {
      get => (FrameworkElement)GetValue(ContentViewProperty);
      set => SetValue(ContentViewProperty, value);
    }

    public static readonly DependencyProperty InputPanelContentMarginProperty =
      DependencyProperty.Register(nameof(InputPanelContentMargin), typeof(Thickness), typeof(ProtocolUI),
        new PropertyMetadata(new Thickness(20, 10, 20, 10)));

    public Thickness InputPanelContentMargin
    {
      get => (Thickness)GetValue(InputPanelContentMarginProperty);
      set => SetValue(InputPanelContentMarginProperty, value);
    }

    /// <summary>
    /// Идентифицирует свойство отображения табло режима выполнения.
    /// </summary>
    public static readonly DependencyProperty ShowExecutionModeBannerProperty =
      DependencyProperty.Register(nameof(ShowExecutionModeBanner), typeof(bool), typeof(ProtocolUI), new PropertyMetadata(false));

    /// <summary>
    /// Получает или задает значение, показывающее, нужно ли выводить табло режима выполнения внизу панели.
    /// </summary>
    public bool ShowExecutionModeBanner
    {
      get => (bool)GetValue(ShowExecutionModeBannerProperty);
      set => SetValue(ShowExecutionModeBannerProperty, value);
    }

    /// <summary>
    /// Идентифицирует свойство оформления кнопок выполнения для режима СИ.
    /// </summary>
    public static readonly DependencyProperty UseMetrologyExecutionButtonStyleProperty =
      DependencyProperty.Register(nameof(UseMetrologyExecutionButtonStyle), typeof(bool), typeof(ProtocolUI), new PropertyMetadata(false));

    /// <summary>
    /// Получает или задает значение, определяющее, применять ли оформление кнопок выполнения режима СИ.
    /// </summary>
    public bool UseMetrologyExecutionButtonStyle
    {
      get => (bool)GetValue(UseMetrologyExecutionButtonStyleProperty);
      set => SetValue(UseMetrologyExecutionButtonStyleProperty, value);
    }

    /// <summary>
    /// Идентифицирует свойство доступности запуска по заполненности формы.
    /// </summary>
    public static readonly DependencyProperty CanStartWithCurrentInputsProperty =
      DependencyProperty.Register(nameof(CanStartWithCurrentInputs), typeof(bool), typeof(ProtocolUI), new PropertyMetadata(true));

    /// <summary>
    /// Определяет свойство, ограничивающее набор верхних кнопок для метрологических режимов.
    /// </summary>
    public static readonly DependencyProperty IsMetrologyPanelProperty =
      DependencyProperty.Register(nameof(IsMetrologyPanel), typeof(bool), typeof(ProtocolUI), new PropertyMetadata(false));

    /// <summary>
    /// Показывает, что панель относится к метрологическому режиму.
    /// </summary>
    public bool IsMetrologyPanel
    {
      get => (bool)GetValue(IsMetrologyPanelProperty);
      set => SetValue(IsMetrologyPanelProperty, value);
    }

    /// <summary>
    /// Получает или задаёт признак заполненности обязательных полей для запуска.
    /// </summary>
    public bool CanStartWithCurrentInputs
    {
      get => (bool)GetValue(CanStartWithCurrentInputsProperty);
      set => SetValue(CanStartWithCurrentInputsProperty, value);
    }

    public static readonly DependencyProperty AutoHideInputPanelDuringExecutionProperty =
      DependencyProperty.Register(nameof(AutoHideInputPanelDuringExecution), typeof(bool),
        typeof(ProtocolUI), new PropertyMetadata(false));

    public bool AutoHideInputPanelDuringExecution
    {
      get => (bool)GetValue(AutoHideInputPanelDuringExecutionProperty);
      set => SetValue(AutoHideInputPanelDuringExecutionProperty, value);
    }

    public static readonly DependencyProperty InputPanelMaxWidthProperty =
      DependencyProperty.Register(nameof(InputPanelMaxWidth), typeof(double), typeof(ProtocolUI), new PropertyMetadata(400d));

    public double InputPanelMaxWidth
    {
      get => (double)GetValue(InputPanelMaxWidthProperty);
      set => SetValue(InputPanelMaxWidthProperty, value);
    }

    public static readonly DependencyProperty IsTopMenuVisibleProperty =
            DependencyProperty.Register(
                nameof(IsTopMenuVisible),
                typeof(bool),
                typeof(ProtocolUI),
                new PropertyMetadata(false));

    public bool IsTopMenuVisible
    {
      get => (bool)GetValue(IsTopMenuVisibleProperty);
      set => SetValue(IsTopMenuVisibleProperty, value);
    }

    public Visibility ErrorListBoxVerticalVisibility
    {
      get => ErrorListBoxVertical.Visibility;
      set
      {
        ErrorListBoxVertical.Visibility = value;
        SeparatorError.Visibility = value;
      }
    }

    /// <summary>
    /// Команда для установки динамического контента из XAML.
    /// </summary>
    public ICommand SetContentCommand { get; }

    /// <summary>
    /// Коллекция элементов, используемых в протоколе.
    /// </summary>
    public ObservableCollection<object> Items { get; }

    private Window _attachedWindow;

    /// <summary>
    /// Контроллер маршрутизации горячих клавиш в команды исполнительного интерфейса.
    /// </summary>
    private ProtocolHotkeyController _hotkeyController = null!;

    private Action<ExecutionEvents.ControlButtonPressed> _controlButtonHandler;
    private Action<ExecutionEvents.StepByStepModeChanged> _stepByStepModeChangedHandler;
    private bool _eventSubscriptionsAttached;
    private bool _runtimeExecutionSettingsEnabled;
    private bool _isUpdatingRuntimeExecutionSettings;

    /// <summary>
    /// Конструктор по умолчанию для элемента ProtocolSelfCheck.
    /// Инициализирует компоненты и устанавливает обработчики событий PreviewMouseDown для кнопок.
    /// </summary>
    public ProtocolUI() : this(false)
    {
    }

    public ProtocolUI(bool isTopMenuVisible)
    {
      IsTopMenuVisible = isTopMenuVisible;
      Items = new ObservableCollection<object>();
      ActionExecutor = ActionExecutor.CreateInstance(this);
      _controlButtonHandler = OnControlButtonPressed;
      _stepByStepModeChangedHandler = e => EventAggregator_StepByStepModeChanged(e.IsEnabled);
      InitializeInternal();
      Loaded += OnLoaded;
      Unloaded += OnUnloaded;
    }

    private void EventAggregator_StepByStepModeChanged(bool obj)
    {
      LogInput($"Событие пошагового режима: enabled={obj}.");
      ActionExecutor.StepMode = obj;
      UpdateStepButtonsForCurrentState(obj);
    }

    private void InitializeInternal()
    {
      if (loaded)
        return;

      loaded = true;
      InitializeComponent();
      ProtocolManager.SizeChanged += ProtocolManager_SizeChanged;
      InspectionProtocolPanel.SizeChanged += ProtocolManager_SizeChanged;
      InspectionProtocolSplitter.IsVisibleChanged += ProtocolManager_IsVisibleChanged;
      _protocolStorage = new ProtocolStorageService();
      _inspectionProtocolAreaController = new InspectionProtocolAreaController(_protocolStorage, this);
      inspectionProtocolTextBox.SetFileType(FileType.InspectionProtocol);
      inspectionProtocolTextBox.WordWrap = true;
      ClearInspectionProtocol();
      this.DataContext = this;

      RepeatButtonElement.Visibility = Visibility.Collapsed;

      SetupButtons();
      _hotkeyController = new ProtocolHotkeyController(this);
      _entryOutputService = new ProtocolEntryOutputService(this);
      _postOutputController = new ProtocolPostOutputController(this);

      this.Loaded += (s, e) =>
      {
        AttachEventSubscriptions();

        ErrorListBoxVertical.ItemDoubleClicked -= ErrorListBoxVertical_ErrorItemDoubleClicked;
        ErrorListBoxVertical.ItemDoubleClicked += ErrorListBoxVertical_ErrorItemDoubleClicked;
        _attachedWindow = Window.GetWindow(this);
        if (_attachedWindow != null)
        {
          _attachedWindow.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnGlobalKeyDown), true);
        }

      };

      this.Unloaded += (s, e) =>
      {
        if (_attachedWindow != null)
        {
          _attachedWindow.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnGlobalKeyDown));
        }

      };

      ButtonService = this;
    }

    private static readonly DependencyPropertyKey IsIdleExecutionModePropertyKey =
      DependencyProperty.RegisterReadOnly(nameof(IsIdleExecutionMode), typeof(bool), typeof(ProtocolUI),
        new PropertyMetadata(false));

    public static readonly DependencyProperty IsIdleExecutionModeProperty = IsIdleExecutionModePropertyKey.DependencyProperty;

    public bool IsIdleExecutionMode => (bool)GetValue(IsIdleExecutionModeProperty);

    private void UpdateExecutionMode(object? sender, bool isIdle)
    {
      if (Dispatcher.CheckAccess())
        SetValue(IsIdleExecutionModePropertyKey, isIdle);
      else
        Dispatcher.BeginInvoke(new Action(() => SetValue(IsIdleExecutionModePropertyKey, ExecutionConfig.GetIsIdleModeEnabled())));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
      ExecutionConfig.IdleModeChange -= UpdateExecutionMode;
      ExecutionConfig.IdleModeChange += UpdateExecutionMode;
      UpdateExecutionMode(null, ExecutionConfig.GetIsIdleModeEnabled());
      AttachEventSubscriptions();
      InitializeDockedProtocolWorkspace();
      UpdateProtocolManagerLayout();
    }

    private void ProtocolManager_SizeChanged(object sender, SizeChangedEventArgs e)
    {
      UpdateProtocolManagerLayout();
    }

    private void ProtocolManager_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
      UpdateProtocolManagerLayout();
    }

    private void UpdateProtocolManagerLayout()
    {
      if (_dockedProtocolWorkspace != null)
      {
        UpdateDockedProtocolManagerLayout();
        return;
      }

      if (ProtocolManager.Visibility != Visibility.Visible
          || InspectionProtocolManager.Visibility != Visibility.Visible
          || InspectionProtocolSplitter.Visibility != Visibility.Visible)
      {
        SetProtocolManagerColumnWidth(ExecutionProtocolManagerColumn, new GridLength(1, GridUnitType.Star));
        SetProtocolManagerColumnWidth(ProtocolManagerSplitterColumn, new GridLength(0));
        SetProtocolManagerColumnWidth(InspectionProtocolManagerColumn, new GridLength(0));
        return;
      }

      double splitterLeft = InspectionProtocolSplitter
        .TranslatePoint(new Point(0, 0), ProtocolManager)
        .X;
      double inspectionLeft = InspectionProtocolPanel
        .TranslatePoint(new Point(0, 0), ProtocolManager)
        .X;

      if (!double.IsFinite(splitterLeft)
          || !double.IsFinite(inspectionLeft)
          || splitterLeft <= 0
          || inspectionLeft <= splitterLeft)
      {
        return;
      }

      SetProtocolManagerColumnWidth(ExecutionProtocolManagerColumn, new GridLength(splitterLeft));
      SetProtocolManagerColumnWidth(
        ProtocolManagerSplitterColumn,
        new GridLength(inspectionLeft - splitterLeft));
      SetProtocolManagerColumnWidth(InspectionProtocolManagerColumn, new GridLength(1, GridUnitType.Star));
    }

    private static void SetProtocolManagerColumnWidth(ColumnDefinition column, GridLength width)
    {
      bool isSameValue = column.Width.GridUnitType == width.GridUnitType
                         && Math.Abs(column.Width.Value - width.Value) < 0.1;
      if (!isSameValue)
      {
        column.Width = width;
      }
    }

    private void AttachEventSubscriptions()
    {
      if (_eventSubscriptionsAttached)
      {
        return;
      }

      EventAggregator.Subscribe(_controlButtonHandler);
      EventAggregator.Subscribe(_stepByStepModeChangedHandler);
      ActionExecutor.StepMode = StepControlManager.StepMode;
      _eventSubscriptionsAttached = true;
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Handled || ActionExecutor.IsStopping
        || !Ask.UI.Features.ProtocolNew.Execution.ExecutionRunGuard.CanHandleInput(ActionExecutor)) return;

      // The active run owns Esc even when its controls are hidden or disabled during a transition.
      if ((!IsVisible || !IsEnabled) && !(e.Key == Key.Escape && ActionExecutor.IsActive)) return;

      _hotkeyController.HandleKeyDown(sender, e);
    }

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanStart => CanStartWithCurrentInputs && StartButtonElement.Visibility == Visibility.Visible;

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanPause => PauseButtonElement.Visibility == Visibility.Visible;

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanContinue => ContinueButtonElement.Visibility == Visibility.Visible;

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanExit => ActionExecutor.IsActive && !ActionExecutor.IsStopping;

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanRepeat => RepeatButtonElement.Visibility == Visibility.Visible;

    /// <inheritdoc />
    bool IProtocolHotkeyContext.CanJumpToCommand =>
      !_isRetryOrContinueInteraction
      && ContinueButtonElement.Visibility == Visibility.Visible;

    /// <inheritdoc />
    void IProtocolHotkeyContext.Start() => StartFromHotkey();

    /// <inheritdoc />
    void IProtocolHotkeyContext.RunOrPause() => HandleRunOrPause();

    /// <inheritdoc />
    void IProtocolHotkeyContext.Step(bool isStepInto) => HandleStepModeStart(isStepInto);

    /// <inheritdoc />
    void IProtocolHotkeyContext.Pause() => PauseFromHotkey();

    /// <inheritdoc />
    void IProtocolHotkeyContext.Continue() => ContinueFromHotkey();

    /// <inheritdoc />
    void IProtocolHotkeyContext.Exit() => ExitFromHotkey();

    /// <inheritdoc />
    void IProtocolHotkeyContext.Repeat() => RepeatFromHotkey();

    /// <inheritdoc />
    void IProtocolHotkeyContext.JumpToCommand()
    {
      if (!KeyboardManager.TryHandleBreakpointF4()) RequestCommandJump();
    }

    /// <inheritdoc />
    bool IExecutionCommandJumpGate.IsExecutionPaused => ActionExecutor.IsPaused;

    /// <inheritdoc />
    void IExecutionCommandJumpGate.InterruptPauseForCommandJump() =>
      ActionExecutor.InterruptPauseForCommandJump();

    /// <inheritdoc />
    void IExecutionCommandJumpGate.InterruptCurrentCommand()
    {
      bool wasAtBreakpoint = StepControlManager.IsBreakpointStepModeActive;
      ActionExecutor.InterruptCurrentCommand();
      if (wasAtBreakpoint)
      {
        ExecutionEventAdapter.ExecutionControlEventAdapter.Raise(ExecutionControlButton.Run);
      }

      _userActionTcs?.TrySetResult(Ask.Core.Shared.Metadata.Enums.UiEnums.UserAction.Continue);
      ShowOnlyStopAndFinishButtons(false);
    }

    /// <inheritdoc />
    Task IExecutionCommandJumpGate.PauseBeforeNextCommandAsync() => PauseAsync();

    /// <inheritdoc />
    void IProtocolHotkeyContext.NotifyOtherKey(object sender, KeyEventArgs e) =>
      AnotherKeyPressed?.Invoke(sender, e);

    public string GetText()
    {
      return protocolTextBox.GetText();
    }

    public void MenuButtonVisibility(bool visibility)
    {
      MenuButton.Visibility = visibility ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Показывает или скрывает настройки выполнения программы контроля.
    /// </summary>
    /// <param name="isEnabled">Признак включения runtime-настроек выполнения.</param>
    public void SetRuntimeExecutionSettingsEnabled(bool isEnabled)
    {
      _runtimeExecutionSettingsEnabled = isEnabled;
      _buttonController.UpdateRuntimeExecutionSettingsVisibility();
    }

    private void ExecutionSettingsButtonTop_Click(object sender, RoutedEventArgs e)
    {
      _isUpdatingRuntimeExecutionSettings = true;
      try
      {
        RepeatMeasurementToggle.IsChecked = ExecutionConfig.GetIsRepeatMeasurementEnabled();
        StopOnErrorToggle.IsChecked = ExecutionConfig.GetStopOnErrorEnabled();
      }
      finally
      {
        _isUpdatingRuntimeExecutionSettings = false;
      }

      ExecutionSettingsPopup.IsOpen = !ExecutionSettingsPopup.IsOpen;
    }

    private async void ExecutionSetting_Changed(object sender, RoutedEventArgs e)
    {
      if (_isUpdatingRuntimeExecutionSettings
        || !IsInitialized
        || RepeatMeasurementToggle == null
        || StopOnErrorToggle == null)
      {
        return;
      }

      ExecutionConfig.SetRepeatMeasurement(RepeatMeasurementToggle.IsChecked == true);
      ExecutionConfig.SetStopOnError(StopOnErrorToggle.IsChecked == true);
      await ExecutionConfig.SaveExecutionModel(ExecutionConfig.GetExecutionModelSnapshot());
    }

    public IReadOnlyList<ShowMessageModel> GetShowMessageModels()
    {
      return protocolTextBox.GetMessagesSnapshot();
    }

    /// <summary>
    /// Переключает левую панель и верхнюю панель управления, сохраняя состояние кнопок.
    /// </summary>
    private void ArrowButton_Click(object sender, RoutedEventArgs e)
    {
      if (AutoHideInputPanelDuringExecution)
      {
        return;
      }

      var showTopMenu = ReferenceEquals(sender, ArrowButton);
      if (showTopMenu == IsTopMenuVisible)
      {
        return;
      }

      var currentButtons = new[]
      {
        StartButtonElement, PauseButtonElement, ContinueButtonElement, StopButtonElement,
        RepeatButtonElement, StepOverButtonElement, StepIntoButtonElement
      };
      var targetButtons = showTopMenu
        ? new[] { StartButtonTop, PauseButtonTop, ContinueButtonTop, StopButtonTop, RepeatButtonTop, StepOverTop, StepIntoTop }
        : new[] { StartButton, PauseButton, ContinueButton, StopButton, RepeatButton, StepOver, StepInto };

      for (var index = 0; index < currentButtons.Length; index++)
      {
        targetButtons[index].Visibility = currentButtons[index].Visibility;
      }

      RestoreSidePanelButton.Visibility = showTopMenu ? Visibility.Visible : Visibility.Collapsed;
      SetCurrentValue(IsTopMenuVisibleProperty, showTopMenu);
    }

    private void CommandJumpButtonTop_Click(object sender, RoutedEventArgs e) => RequestCommandJump();

    private void SkipCommandButtonTop_Click(object sender, RoutedEventArgs e) => RequestNextCommand();

    private async void RequestCommandJump()
    {
      if (StepControlManager.IsBreakpointStepModeActive && StepControlManager.BreakpointCommandInfo != null)
      {
        ExecutionEventAdapter.RaiseBreakpointF4Pressed(StepControlManager.BreakpointCommandInfo);
        return;
      }

      try
      {
        await CommandExecutionManager.RequestPausedCommandJumpAsync();
      }
      catch (Exception exception)
      {
        LogException("Ошибка перехода к выбранной команде", exception);
      }
    }

    private async void RequestNextCommand()
    {
      try
      {
        await CommandExecutionManager.RequestNextCommandAsync();
      }
      catch (Exception exception)
      {
        LogException("Ошибка перехода к следующей команде", exception);
      }
    }

    private void OnControlButtonPressed(ExecutionEvents.ControlButtonPressed e)
    {
      LogInput($"Событие управления точкой останова: button={e.Button}, " +
        $"stepMode={StepControlManager.StepMode}, breakpointStep={StepControlManager.IsBreakpointStepModeActive}.");
      // Эти события публикуются только в breakpoint-flow.
      // Здесь нельзя повторно звать обычные обработчики F5/F10/F11,
      // потому что они снова публикуют те же ControlButtonPressed
      // и приводят к рекурсии/ложной паузе.
      switch (e.Button)
      {
        case ExecutionControlButton.Run:
          ShowOnlyStopAndFinishButtons(false);
          break;

        case ExecutionControlButton.StepOver:
          ShowOnlyStopAndFinishButtons(false);
          break;

        case ExecutionControlButton.StepInto:
          ShowOnlyStopAndFinishButtons(true);
          break;
      }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
      UnloadDockedProtocolWorkspace();
      ExecutionConfig.IdleModeChange -= UpdateExecutionMode;
      if (!_eventSubscriptionsAttached)
      {
        return;
      }

      EventAggregator.Unsubscribe(_controlButtonHandler);
      EventAggregator.Unsubscribe(_stepByStepModeChangedHandler);
      _eventSubscriptionsAttached = false;
    }

    /// <summary>
    /// Обрабатывает запуск, продолжение или паузу выполнения
    /// в зависимости от текущего состояния UI.
    /// </summary>
    private void HandleRunOrPause()
    {
      if (StartButtonElement.Visibility == Visibility.Visible)
      {
        if (CanStartWithCurrentInputs)
        {
          StartFromHotkey();
        }

        return;
      }

      // Приоритет у текущего отображаемого состояния:
      // если видна "Продолжить" — продолжаем,
      // если видна "Пауза" — ставим на паузу (в т.ч. во время F10-run).
      if (ContinueButtonElement.Visibility == Visibility.Visible)
      {
        ContinueFromHotkey();
      }
      else if (PauseButtonElement.Visibility == Visibility.Visible)
      {
        PauseFromHotkey();
      }
    }

    /// <summary>
    /// Обрабатывает запуск выполнения в пошаговом режиме
    /// (F10 / F11), если доступен старт.
    /// </summary>
    private void HandleStepModeStart(bool isStepInto)
    {
      if (StartButtonElement.Visibility == Visibility.Visible)
      {
        return;
      }

      if (ContinueButtonElement.Visibility == Visibility.Visible)
      {
        if (isStepInto)
        {
          BottomLayer_PreviewMouseDown(StepIntoButtonElement, CreateMouseArgs());
        }
        else
        {
          TopLayer_PreviewMouseDown(StepOverButtonElement, CreateMouseArgs());
        }
      }
    }

    private void OpenFileButton_Click(object sender, RoutedEventArgs e)
    {
      if (OpenFileRequested != null)
      {
        OpenFileRequested.Invoke(this, EventArgs.Empty);
        return;
      }

      OpenLatestProtocolInEditor();
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
      if (OpenFolderRequested != null)
      {
        OpenFolderRequested.Invoke(this, EventArgs.Empty);
        return;
      }

      OpenLatestProtocolFolder();
    }

    public string? InspectionProtocolFilePath => _protocolStorage.ResolveLatestInspectionProtocolPath();

    private void ExportExecutionPdfButton_Click(object sender, RoutedEventArgs e)
    {
      var path = _protocolStorage.ResolveLatestExecutionProtocolPath();
      var text = string.Join(Environment.NewLine,
        GetShowMessageModels().Select(Ask.Core.Services.Protocols.ExecutionProtocolLineFormatter.Format));
      if (!string.IsNullOrWhiteSpace(text))
        EventAggregator.Publish(new FileInteractionEvents.ExportProtocolPdf(path ?? "Протокол.asktrace", text));
    }

    private void ExportInspectionPdfButton_Click(object sender, RoutedEventArgs e)
    {
      if (!string.IsNullOrWhiteSpace(_protocolStorage.InspectionProtocolText))
        EventAggregator.Publish(new FileInteractionEvents.ExportProtocolPdf(
          InspectionProtocolFilePath ?? "Протокол.askresult", _protocolStorage.InspectionProtocolText));
    }

    private void OpenInspectionFileButton_Click(object sender, RoutedEventArgs e)
      => OpenInspectionProtocolInEditor();

    /// <summary>
    /// Открывает последний итоговый протокол в редакторе.
    /// </summary>
    public void OpenInspectionProtocolInEditor()
    {
      try
      {
        OpenProtocolInEditor(_protocolStorage.ResolveLatestInspectionProtocolPath());
      }
      catch (Exception ex)
      {
        LogException("Ошибка при открытии протокола проверки в редакторе", ex);
      }
    }

    private void OpenInspectionFolderButton_Click(object sender, RoutedEventArgs e)
      => OpenInspectionProtocolFolder();

    /// <summary>
    /// Открывает папку последнего итогового протокола.
    /// </summary>
    public void OpenInspectionProtocolFolder()
    {
      try
      {
        OpenProtocolFolder(_protocolStorage.ResolveLatestInspectionProtocolPath());
      }
      catch (Exception ex)
      {
        LogException("Ошибка при открытии папки протокола проверки", ex);
      }
    }

    private void PrintInspectionButton_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        PrintUtility.PrintProtocol(_protocolStorage.InspectionProtocolText);
      }
      catch (Exception ex)
      {
        LogException("Ошибка печати протокола проверки", ex);
      }
    }

    private void PrintButton_Click(object sender, RoutedEventArgs e)
    {
      if (PrintRequested != null)
      {
        PrintRequested.Invoke(this, EventArgs.Empty);
        return;
      }

      try
      {
        PrintUtility.PrintProtocol(GetShowMessageModels());
      }
      catch (Exception ex)
      {
        LogException("Ошибка печати протокола", ex);
      }
    }

    private void OpenLatestProtocolInEditor()
    {
      try
      {
        OpenProtocolInEditor(ResolveLatestProtocolPath());
      }
      catch (Exception ex)
      {
        LogException("Ошибка при открытии протокола в редакторе", ex);
      }
    }

    private void OpenLatestProtocolFolder()
    {
      try
      {
        OpenProtocolFolder(ResolveLatestProtocolPath());
      }
      catch (Exception ex)
      {
        LogException("Ошибка при открытии папки протоколов", ex);
      }
    }

    private string? ResolveLatestProtocolPath()
    {
      return _protocolStorage.ResolveLatestExecutionProtocolPath();
    }

    private static void OpenProtocolInEditor(string? protocolPath)
    {
      if (!string.IsNullOrWhiteSpace(protocolPath))
      {
        FileInteractionEventAdapter.RaiseOpenFileInEditorAgain(protocolPath);
      }
    }

    private void OpenProtocolFolder(string? protocolPath)
    {
      if (!string.IsNullOrWhiteSpace(protocolPath) && File.Exists(protocolPath))
      {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Path.GetFullPath(protocolPath)}\"")
        {
          UseShellExecute = true
        });
        return;
      }

      var historyDirectory = _protocolStorage.GetHistoryDirectory();
      Directory.CreateDirectory(historyDirectory);

      Process.Start(new ProcessStartInfo("explorer.exe", $"\"{historyDirectory}\"")
      {
        UseShellExecute = true
      });
    }

    private void UpdateInspectionProtocolTitle()
    {
      if (InspectionFileName == null)
      {
        return;
      }

      InspectionFileName.Text = $"Протокол проверки {Header} от {DateTime.Now:dd.MM.yyyy}";
    }
  }
}
