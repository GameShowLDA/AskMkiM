using Ask.Core.Services.UI;
using VoltageRange = Ask.Core.Shared.DTO.Devices.Breakdown.VoltageRange;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.DataBase.Engine.Static.Devices;
using Ask.Core.Shared.DTO.Input;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.HotkeysEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static;
using Ask.UI.Features.ProtocolNew.Execution;
using Ask.UI.Features.ProtocolNew.Hotkeys;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Ask.Core.Services.EventCore.Adapters.ExecutionEventAdapter;

namespace Ask.UI.Components.InputField
{
  /// <summary>
  /// Проверяет, что все обязательные поля режима измерения заполнены, не проверяя формат значений.
  /// </summary>
  public sealed class RequiredMeasurementFieldsConverter : System.Windows.Data.IMultiValueConverter
  {
    /// <inheritdoc />
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
      if (parameter is not ValueTuple<MeasurementInputRequirements, MeasurementTypeCommand?> options ||
          values.Length != 7 || options.Item1 == MeasurementInputRequirements.None)
        return false;

      var (required, command) = options;
      var range = values[6] as VoltageRange;
      return !Missing(required, MeasurementInputRequirements.FirstPoint, values[0]) &&
             !Missing(required, MeasurementInputRequirements.LastPoint, values[1]) &&
             (!required.HasFlag(MeasurementInputRequirements.Electrical) ||
               ElectricalRangeHintConverter.IsNumeric(values[2] as string)) &&
             (command is not { } mode ||
               (ElectricalRangeHintConverter.IsValid(mode, values[2] as string) &&
                ModeParameterRangeHintConverter.IsDeviceVoltageValid(mode, range, values[2] as string))) &&
             (!required.HasFlag(MeasurementInputRequirements.Time) ||
               MetrologyTimeLimits.TryParseExecution(values[3] as string, out _)) &&
             (!required.HasFlag(MeasurementInputRequirements.Voltage) ||
               ModeParameterRangeHintConverter.IsIntegerVoltageValid(range, values[4] as string)) &&
             (!required.HasFlag(MeasurementInputRequirements.RampTime) ||
               MetrologyTimeLimits.TryParseRamp(values[5] as string, out _));
    }

    private static bool Missing(MeasurementInputRequirements required, MeasurementInputRequirements field, object value) =>
      required.HasFlag(field) && (value is not string text || string.IsNullOrWhiteSpace(text));


    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) =>
      throw new NotSupportedException();
  }

  /// <summary>
  /// Преобразует результат проверки введённого значения в локализованную подсказку.
  /// </summary>
  public sealed class ElectricalRangeHintConverter : System.Windows.Data.IMultiValueConverter
  {
    /// <summary>Проверяет число в том же формате, который использует исполнитель.</summary>
    internal static bool IsNumeric(string? text) =>
      double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value);

    internal static bool IsValid(MeasurementTypeCommand command, string? text) =>
      double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
      MeasurementErrorDefaults.IsInConfiguredRange(command, value);

    /// <inheritdoc />
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
      if (values.Length < 5 || values[3] is not true || values[1] is not string template)
        return string.Empty;

      if (values[0] is not MeasurementTypeCommand command)
        return values.Length > 8 && !IsNumeric(values[4] as string)
          ? values[8] as string ?? string.Empty
          : string.Empty;

      if (IsValid(command, values[4] as string))
      {
        var range = values.Length > 7 ? values[5] as VoltageRange : null;
        if (range == null || ModeParameterRangeHintConverter.IsDeviceVoltageValid(command, range, values[4] as string))
          return string.Empty;

        var voltageTemplate = values[range.Exceptions.Any(range.IsAllowed) ? 7 : 6] as string;
        return voltageTemplate == null ? string.Empty :
          ModeParameterRangeHintConverter.FormatVoltageRange(range, voltageTemplate, culture);
      }

      var ranges = MeasurementErrorDefaults.GetDefaultsFor(command)?.Ranges;
      if (ranges is null || ranges.Count == 0)
      {
        return string.Empty;
      }

      var displayRanges = string.Join("; ", ranges.Select(range =>
        range.MaxValue is double max
          ? $"{range.MinValue.ToString("G", culture)}\u2013{max.ToString("G", culture)}"
          : $"\u2265 {range.MinValue.ToString("G", culture)}"));
      var unit = (values[2] as string)?.Trim().TrimStart(',').Trim();
      return string.Format(culture, template, displayRanges, unit).TrimEnd();
    }

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
      throw new NotSupportedException();
  }

  /// <summary>
  /// Логика взаимодействия для InputField.xaml.
  /// </summary>
  public partial class InputField : UserControl, IInputFieldAccessor, IInputHighlightService
  {
    /// <summary>
    /// Идентифицирует свойство заполненности обязательных полей режима измерения.
    /// </summary>
    public static readonly DependencyProperty HasCompleteMeasurementInputProperty =
      DependencyProperty.Register(nameof(HasCompleteMeasurementInput), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    /// <summary>
    /// Получает или задаёт признак того, что обязательные поля режима содержат непустой текст.
    /// </summary>
    public bool HasCompleteMeasurementInput
    {
      get => (bool)GetValue(HasCompleteMeasurementInputProperty);
      set => SetValue(HasCompleteMeasurementInputProperty, value);
    }

    /// <summary>
    /// Идентифицирует набор обязательных полей текущего режима.
    /// </summary>
    public static readonly DependencyProperty RequiredMeasurementFieldsProperty =
      DependencyProperty.Register(nameof(RequiredMeasurementFields), typeof(MeasurementInputRequirements), typeof(InputField),
        new PropertyMetadata(MeasurementInputRequirements.None, OnRequiredMeasurementFieldsChanged));

    /// <summary>
    /// Получает или задаёт набор полей, обязательных для запуска измерения.
    /// </summary>
    public MeasurementInputRequirements RequiredMeasurementFields
    {
      get => (MeasurementInputRequirements)GetValue(RequiredMeasurementFieldsProperty);
      set => SetValue(RequiredMeasurementFieldsProperty, value);
    }

    /// <summary>
    /// Переподключает проверку при изменении набора обязательных полей.
    /// </summary>
    private static void OnRequiredMeasurementFieldsChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
      var input = (InputField)target;
      if (input.FirstPointTextBox != null)
      {
        input.BindMeasurementInputCompleteness();
        input.RefreshVoltageRange();
      }
    }

    /// <summary>Задаёт необязательную проверку электрического параметра по диапазонам команды.</summary>
    public static readonly DependencyProperty ElectricalRangeCommandProperty =
      DependencyProperty.Register(nameof(ElectricalRangeCommand), typeof(MeasurementTypeCommand?), typeof(InputField),
        new PropertyMetadata(null, OnRequiredMeasurementFieldsChanged));

    /// <summary>Получает или задаёт команду, чьи диапазоны проверяются перед запуском.</summary>
    public MeasurementTypeCommand? ElectricalRangeCommand
    {
      get => (MeasurementTypeCommand?)GetValue(ElectricalRangeCommandProperty);
      set => SetValue(ElectricalRangeCommandProperty, value);
    }

    /// <summary>Проверяет текущее значение, не полагаясь на состояние привязки кнопки.</summary>
    internal bool HasValidElectricalRange() =>
      ElectricalRangeCommand is not { } command ||
      (ElectricalRangeHintConverter.IsValid(command, ElectricalParameter) &&
       ModeParameterRangeHintConverter.IsDeviceVoltageValid(command, ConfiguredVoltageRange, ElectricalParameter));

    public static readonly DependencyProperty VoltageRangeCommandProperty =
      DependencyProperty.Register(nameof(VoltageRangeCommand), typeof(MeasurementTypeCommand?), typeof(InputField),
        new PropertyMetadata(null, (sender, _) => ((InputField)sender).RefreshVoltageRange()));

    public MeasurementTypeCommand? VoltageRangeCommand
    {
      get => (MeasurementTypeCommand?)GetValue(VoltageRangeCommandProperty);
      set => SetValue(VoltageRangeCommandProperty, value);
    }

    private static readonly DependencyPropertyKey ConfiguredVoltageRangePropertyKey =
      DependencyProperty.RegisterReadOnly(nameof(ConfiguredVoltageRange), typeof(VoltageRange), typeof(InputField),
        new PropertyMetadata(null));

    public static readonly DependencyProperty ConfiguredVoltageRangeProperty =
      ConfiguredVoltageRangePropertyKey.DependencyProperty;

    public VoltageRange? ConfiguredVoltageRange => (VoltageRange?)GetValue(ConfiguredVoltageRangeProperty);

    private static readonly DependencyProperty VoltageRangePointProperty =
      DependencyProperty.Register("VoltageRangePoint", typeof(string), typeof(InputField),
        new PropertyMetadata(null, (sender, _) => ((InputField)sender).RefreshVoltageRange()));

    private (int Chassis, MeasurementTypeCommand Command)? _voltageRangeRequest;
    private int _voltageRangeVersion;

    private async void RefreshVoltageRange()
    {
      var command = VoltageRangeCommand ?? ElectricalRangeCommand;
      (int Chassis, MeasurementTypeCommand Command)? request = null;
      if (IsLoaded && command is MeasurementTypeCommand.SI or MeasurementTypeCommand.PI_ACW or MeasurementTypeCommand.PI_DCW &&
          PointModel.ParsePointString(FirstPoint) is { DeviceNumber: > 0 } point)
        request = (point.DeviceNumber, command.Value);

      if (request == _voltageRangeRequest)
        return;

      _voltageRangeRequest = request;
      var version = ++_voltageRangeVersion;
      SetValue(ConfiguredVoltageRangePropertyKey, null);
      if (request is not { } target)
        return;

      try
      {
        var testers = await BreakdownTesters.GetDevicesByNumberChassisAsync(target.Chassis);
        if (version != _voltageRangeVersion)
          return;

        var tester = testers.FirstOrDefault();
        var range = target.Command switch
        {
          MeasurementTypeCommand.SI => tester?.IrManger.VoltageRange,
          MeasurementTypeCommand.PI_ACW => tester?.AcwManger.VoltageRange,
          MeasurementTypeCommand.PI_DCW => tester?.DcwManger.VoltageRange,
          _ => null,
        };
        SetValue(ConfiguredVoltageRangePropertyKey, range?.Clone());
      }
      catch (Exception ex)
      {
        // A missing configuration must not substitute limits for a different device.
        System.Diagnostics.Debug.WriteLine(ex);
      }
    }

    #region Свойства отображения элементов.

    public static readonly DependencyProperty UseModeParameterCardProperty =
      DependencyProperty.Register(nameof(UseModeParameterCard), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    public bool UseModeParameterCard
    {
      get => (bool)GetValue(UseModeParameterCardProperty);
      set => SetValue(UseModeParameterCardProperty, value);
    }

    public static readonly DependencyProperty UseMeasurementPointCardsProperty =
      DependencyProperty.Register(nameof(UseMeasurementPointCards), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    public bool UseMeasurementPointCards
    {
      get => (bool)GetValue(UseMeasurementPointCardsProperty);
      set => SetValue(UseMeasurementPointCardsProperty, value);
    }

    /// <summary>
    /// Свойство зависимости, определяющее, отображается ли поле времени.
    /// </summary>
    public static readonly DependencyProperty IsTimeVisibleProperty =
        DependencyProperty.Register(nameof(IsTimeVisible), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    /// <summary>
    /// Свойство зависимости, определяющее, отображается ли поле напряжения.
    /// </summary>
    public static readonly DependencyProperty IsVoltageVisibleProperty =
        DependencyProperty.Register(nameof(IsVoltageVisible), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    /// <summary>
    /// Свойство зависимости, определяющее, отображается ли поле времени нарастания.
    /// </summary>
    public static readonly DependencyProperty IsTimeRampVisibleProperty =
        DependencyProperty.Register(nameof(IsTimeRampVisible), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    /// <summary>
    /// Свойство зависимости, определяющее, отображается ли выбор шины.
    /// </summary>
    public static readonly DependencyProperty IsBusVisibleProperty =
        DependencyProperty.Register(nameof(IsBusVisible), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    /// <summary>
    /// Свойство зависимости для единицы измерения, отображаемой рядом с полем ввода.
    /// </summary>
    public static readonly DependencyProperty UnitElectricalProperty =
        DependencyProperty.Register(nameof(UnitElectrical), typeof(string), typeof(InputField), new PropertyMetadata(string.Empty));

    /// <summary>
    /// Свойство зависимости, определяющее, отображается ли BusSelector (AB1..AB4).
    /// </summary>
    public static readonly DependencyProperty IsBusGroupVisibleProperty =
        DependencyProperty.Register(nameof(IsBusGroupVisible), typeof(bool), typeof(InputField), new PropertyMetadata(false));

    public static readonly DependencyProperty IsModuleInputModeProperty =
    DependencyProperty.Register(
        nameof(IsModuleInputMode),
        typeof(bool),
        typeof(InputField),
        new PropertyMetadata(false, OnModeChanged));

    public bool IsModuleInputMode
    {
      get => (bool)GetValue(IsModuleInputModeProperty);
      set => SetValue(IsModuleInputModeProperty, value);
    }

    /// <summary>
    /// Показывает или скрывает поле времени.
    /// </summary>
    public bool IsTimeVisible
    {
      get => (bool)GetValue(IsTimeVisibleProperty);
      set => SetValue(IsTimeVisibleProperty, value);
    }

    /// <summary>
    /// Показывает или скрывает поле напряжения.
    /// </summary>
    public bool IsVoltageVisible
    {
      get => (bool)GetValue(IsVoltageVisibleProperty);
      set => SetValue(IsVoltageVisibleProperty, value);
    }

    /// <summary>
    /// Показывает или скрывает поле времени нарастания.
    /// </summary>
    public bool IsTimeRampVisible
    {
      get => (bool)GetValue(IsTimeRampVisibleProperty);
      set => SetValue(IsTimeRampVisibleProperty, value);
    }

    /// <summary>
    /// Показывает или скрывает поле времени нарастания.
    /// </summary>
    public bool IsBusVisible
    {
      get => (bool)GetValue(IsBusVisibleProperty);
      set => SetValue(IsBusVisibleProperty, value);
    }

    /// <summary>
    /// Устанавливает единицу измерения электрического параметра.
    /// </summary>
    public string UnitElectrical
    {
      get => (string)GetValue(UnitElectricalProperty);
      set => SetValue(UnitElectricalProperty, value);
    }

    /// <summary>
    /// Показывает или скрывает BusSelector (AB1..AB4).
    /// </summary>
    public bool IsBusGroupVisible
    {
      get => (bool)GetValue(IsBusGroupVisibleProperty);
      set => SetValue(IsBusGroupVisibleProperty, value);
    }

    #endregion

    #region Св-ва получения данных

    /// <summary>
    /// Первая точка.
    /// </summary>
    public string FirstPoint => FirstPointTextBox.Text;

    /// <summary>
    /// Вторая точка.
    /// </summary>
    public string SecondPoint => LastPointTextBox.Text;

    /// <summary>
    /// Электрический параметр.
    /// </summary>
    public string ElectricalParameter => ElectricalTextBox.Text;

    /// <summary>
    /// Время выполнения теста.
    /// </summary>
    public string Time => TimeTextBox.Text;

    /// <summary>
    /// Время нарастания напряжения.
    /// </summary>
    public string TimeRamp => TimeRampTextBox.Text;

    /// <summary>
    /// Напряжение.
    /// </summary>
    public string Voltage => VoltageTextBox.Text;

    /// <summary>
    /// Получает или задаёт номер проверяемого устройства в формате a.b.
    /// </summary>
    public string TestedNumber => TestedNumberBox.Text;

    /// <summary>
    /// Получает или задаёт номер проверяющего устройства в формате a.b.
    /// </summary>
    public string TesterNumber => TesterNumberBox.Text;

    /// <summary>
    /// Получает или задаёт диапазон проверки в формате списка чисел и диапазонов (например, "1-3,5").
    /// </summary>
    public string TestRange => TestRangeBox.Text;

    /// <summary>
    /// Только геттер для получения активной шины.
    /// </summary>
    public BusPoint ActiveBus => BusSelector.SelectedBus;

    private void BusSegment_Click(object sender, RoutedEventArgs e)
    {
      if (sender is RadioButton { Tag: BusPoint bus } && !BusSelector.IsExecuting)
        BusSelector.SetCurrentValue(Controls.BusInput.SelectedBusProperty, bus);
    }

    private void BusGroupSegment_Click(object sender, RoutedEventArgs e)
    {
      if (sender is RadioButton { Tag: SwitchingBusNew busGroup } && !BusGroupSelector.IsExecuting)
        BusGroupSelector.SetCurrentValue(Controls.BusInput.SelectedBusGroupProperty, busGroup);
    }

    /// <summary>
    /// Активная группа шин (AB1..AB4).
    /// </summary>
    public SwitchingBusNew ActiveBusGroup => BusGroupSelector.SelectedBusGroup;

    #endregion

    /// <summary>
    /// Инициализирует новый экземпляр класса <see cref="InputField"/>.
    /// </summary>
    public InputField()
    {
      InitializeComponent();
      BindMeasurementInputCompleteness();

      SetBinding(VoltageRangePointProperty, new System.Windows.Data.Binding("Text") { Source = FirstPointTextBox });
      Loaded += (sender, args) =>
      {
        SubscribeToValidationEvents();
        RefreshVoltageRange();
      };
      Unloaded += InputField_Unloaded;

      SetBaseData();
    }

    /// <summary>
    /// Отслеживает заполненность обязательных полей после создания элементов формы.
    /// </summary>
    private void BindMeasurementInputCompleteness()
    {
      if (IsModuleInputMode)
      {
        var moduleBinding = new System.Windows.Data.MultiBinding
        {
          Mode = System.Windows.Data.BindingMode.OneWay,
          Converter = new CrossTestInputConverter(),
        };
        foreach (var source in new[] { TestedNumberBox, TesterNumberBox, TestRangeBox })
          moduleBinding.Bindings.Add(new System.Windows.Data.Binding("Text") { Source = source });
        SetBinding(HasCompleteMeasurementInputProperty, moduleBinding);
        return;
      }

      var binding = new System.Windows.Data.MultiBinding
      {
        Mode = System.Windows.Data.BindingMode.OneWay,
        Converter = new RequiredMeasurementFieldsConverter(),
        ConverterParameter = (RequiredMeasurementFields, ElectricalRangeCommand),
      };

      FrameworkElement[] fields =
        [FirstPointTextBox, LastPointTextBox, ElectricalTextBox, TimeTextBox, VoltageTextBox, TimeRampTextBox];
      foreach (var field in fields)
        binding.Bindings.Add(new System.Windows.Data.Binding("Text") { Source = field });

      binding.Bindings.Add(new System.Windows.Data.Binding(nameof(ConfiguredVoltageRange)) { Source = this });

      SetBinding(HasCompleteMeasurementInputProperty, binding);
    }

    private void SetBaseData()
    {
      var data = MeasurementTestData.GetData();

      if (data.FirstPoint != null)
      {
        FirstPointTextBox.Text = data.FirstPoint.ToString();
      }

      if (data.SecondPoint != null)
      {
        LastPointTextBox.Text = data.SecondPoint.ToString();
      }

      if (data.Param != 0)
      {
        ElectricalTextBox.Text = data.Param.ToString();
      }

      if (data.Time != 0)
      {
        TimeTextBox.Text = data.Time.ToString();
      }

      if (data.RampTime != 0)
      {
        TimeRampTextBox.Text = data.RampTime.ToString();
      }

      if (data.Voltage != 0)
      {
        VoltageTextBox.Text = data.Voltage.ToString();
      }

      if (data.ActiveBus != default)
      {
        BusSelector.SelectedBus = data.ActiveBus;
      }

      if (data.ActivePairBus != default)
      {
        BusGroupSelector.SelectedBusGroup = data.ActivePairBus;
      }

      if (!string.IsNullOrEmpty(data.TestedNumber))
      {
        TestedNumberBox.Text = data.TestedNumber;
      }

      if (!string.IsNullOrEmpty(data.TesterNumber))
      {
        TesterNumberBox.Text = data.TesterNumber;
      }

      if (!string.IsNullOrEmpty(data.TestRange))
      {
        TestRangeBox.Text = data.TestRange;
      }
    }

    /// <summary>
    /// Подписка на глобальные события валидации.
    /// </summary>
    private void SubscribeToValidationEvents()
    {
      InputValidationEvents.OnInvalidFirstPoint += HighlightFirstTextBox;
      InputValidationEvents.OnInvalidSecondPoint += HighlightSecondTextBox;
      InputValidationEvents.OnInvalidElectricalParameter += HighlightElectricalTextBox;
      InputValidationEvents.OnDuplicatePoints += HighlightBothPoints;
      ActionExecutor.StartProcessing += ActionExecutor_StartProcessing;
    }

    private void InputField_Unloaded(object sender, RoutedEventArgs e)
    {
      ++_voltageRangeVersion;
      _voltageRangeRequest = null;
      SetValue(ConfiguredVoltageRangePropertyKey, null);
      InputValidationEvents.OnInvalidFirstPoint -= HighlightFirstTextBox;
      InputValidationEvents.OnInvalidSecondPoint -= HighlightSecondTextBox;
      InputValidationEvents.OnInvalidElectricalParameter -= HighlightElectricalTextBox;
      InputValidationEvents.OnDuplicatePoints -= HighlightBothPoints;
      ActionExecutor.StartProcessing -= ActionExecutor_StartProcessing;
    }

    /// <summary>
    /// Обрабатывает начало и окончание выполнения шага.
    /// Переключает режим отображения между полями ввода и сводной информацией,
    /// а также формирует текст заголовков с текущими значениями.
    /// </summary>
    /// <param name="obj">
    /// Флаг выполнения шага: true — шаг выполняется, false — режим редактирования.
    /// </param>
    private void ActionExecutor_StartProcessing(bool obj)
    {
      FirstPointTextBox.IsExecuting = obj;
      LastPointTextBox.IsExecuting = obj;
      TimeTextBox.IsExecuting = obj;
      TimeRampTextBox.IsExecuting = obj;
      ElectricalTextBox.IsExecuting = obj;
      VoltageTextBox.IsExecuting = obj;
      BusSelector.IsExecuting = obj;
      BusGroupSelector.IsExecuting = obj;
      TestedNumberBox.IsExecuting = obj;
      TesterNumberBox.IsExecuting = obj;
      TestRangeBox.IsExecuting = obj;
    }

    /// <summary>
    /// Подсветка поля первой точки.
    /// </summary>
    private void HighlightFirstTextBox() =>
      FirstPointTextBox.DataError();

    /// <summary>
    /// Подсветка поля второй точки.
    /// </summary>
    private void HighlightSecondTextBox() =>
      LastPointTextBox.DataError();

    /// <summary>
    /// Подсветка поля параметра.
    /// </summary>
    private void HighlightElectricalTextBox() =>
      ElectricalTextBox.DataError();

    /// <summary>
    /// Подсветка обоих точек при совпадении.
    /// </summary>
    private void HighlightBothPoints()
    {
      FirstPointTextBox.DataError();
      LastPointTextBox.DataError();
    }

    /// <summary>
    /// Обрабатывает изменение режима ввода.
    /// Переключает отображение между режимом модульного ввода
    /// и режимом параметров шага.
    /// </summary>
    /// <param name="d">Объект, для которого изменилось свойство.</param>
    /// <param name="e">Данные изменения свойства.</param>
    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
      var control = (InputField)d;

      bool isModuleInput = (bool)e.NewValue;

      control.TestInputGrid.Visibility = isModuleInput
          ? Visibility.Visible
          : Visibility.Collapsed;

      control.TestStepParametersGrid.Visibility = isModuleInput
          ? Visibility.Collapsed
          : Visibility.Visible;

      control.BindMeasurementInputCompleteness();
    }

    /// <summary>
    /// Возвращает основные значения ввода в зависимости от активного режима.
    /// В режиме модульного ввода возвращает номера устройств и диапазон,
    /// в обычном режиме — точки и электрический параметр.
    /// </summary>
    /// <returns>
    /// Кортеж строковых значений, соответствующих текущему режиму ввода.
    /// </returns>
    public (string First, string Second, string Parameter) GetValues()
    {
      return InvokeSafe(() =>
          !IsModuleInputMode
              ? (FirstPoint, SecondPoint, ElectricalParameter)
              : (TestedNumber, TesterNumber, TestRange)
      );
    }

    /// <inheritdoc />
    public InputValidationResult ValidatePoints()
    {
      return InvokeSafe(() =>
      {
        var errors = new[]
        {
          FirstPointTextBox.Validate(),
          LastPointTextBox.Validate()
        }
        .Where(error => error != null)
        .Cast<Ask.Core.Services.Errors.Models.ErrorItem>();

        return new InputValidationResult(errors);
      });
    }

    /// <inheritdoc />
    public InputValidationResult ValidateElectricalParameters()
    {
      return InvokeSafe(() =>
      {
        if (IsModuleInputMode)
          return new InputValidationResult(Array.Empty<Ask.Core.Services.Errors.Models.ErrorItem>());

        var errors = new List<Ask.Core.Services.Errors.Models.ErrorItem>();
        var parameterError = ElectricalTextBox.Validate();
        if (parameterError != null)
          errors.Add(parameterError);

        if (IsVoltageVisible)
        {
          var voltageError = VoltageTextBox.Validate();
          if (voltageError != null)
            errors.Add(voltageError);
        }

        return new InputValidationResult(errors);
      });
    }

    /// <inheritdoc />
    public InputValidationResult ValidateTimeParameters()
    {
      return InvokeSafe(() =>
      {
        if (IsModuleInputMode)
          return new InputValidationResult(Array.Empty<Ask.Core.Services.Errors.Models.ErrorItem>());

        var errors = new List<Ask.Core.Services.Errors.Models.ErrorItem>();
        if (IsTimeVisible)
        {
          var timeError = TimeTextBox.Validate();
          if (timeError != null)
            errors.Add(timeError);
        }

        if (IsTimeRampVisible)
        {
          var rampError = TimeRampTextBox.Validate();
          if (rampError != null)
            errors.Add(rampError);
        }

        return new InputValidationResult(errors);
      });
    }

    /// <summary>
    /// Возвращает значение времени выполнения теста.
    /// </summary>
    /// <returns>Строковое представление времени.</returns>
    public string GetTime() => InvokeSafe(() => Time);

    /// <summary>
    /// Возвращает значение времени нарастания,
    /// приводя разделитель дробной части к локальному формату.
    /// </summary>
    /// <returns>Строковое представление времени нарастания.</returns>
    public string GetTimeRamp() => InvokeSafe(() => TimeRamp.Replace('.', ','));

    /// <summary>
    /// Возвращает значение напряжения.
    /// </summary>
    /// <returns>Строковое представление напряжения.</returns>
    public string GetVoltage() => InvokeSafe(() => Voltage);

    /// <summary>
    /// Возвращает текущую активную шину.
    /// </summary>
    /// <returns>Значение активной шины.</returns>
    public BusPoint GetBus() => InvokeSafe(() => ActiveBus);

    /// <summary>
    /// Возвращает выбранную группу шин для парного подключения.
    /// </summary>
    /// <returns>Выбранная группа шин.</returns>
    public SwitchingBusNew GetPairBus() => InvokeSafe(() => ActiveBusGroup);

    /// <summary>
    /// Подсвечивает поле номера проверяемого устройства как содержащее ошибку.
    /// </summary>
    public void HighlightTestedNumber() => TestedNumberBox.DataError();

    /// <summary>
    /// Подсвечивает поле номера проверяющего устройства как содержащее ошибку.
    /// </summary>
    public void HighlightTesterNumber() => TesterNumberBox.DataError();

    /// <summary>
    /// Подсвечивает поле диапазона проверки как содержащее ошибку.
    /// </summary>
    public void HighlightTestRange() => TestRangeBox.DataError();

    /// <summary>
    /// Безопасно выполняет функцию в UI-потоке.
    /// Если вызов производится не из UI-потока,
    /// выполнение маршалится через Dispatcher.
    /// </summary>
    /// <typeparam name="T">Тип возвращаемого значения.</typeparam>
    /// <param name="func">Функция для выполнения.</param>
    /// <returns>Результат выполнения функции.</returns>
    private T InvokeSafe<T>(Func<T> func)
    {
      if (Dispatcher.CheckAccess())
        return func();

      return Dispatcher.Invoke(func);
    }

  }
}
