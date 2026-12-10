using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.EventCore.Events;
using Ask.Core.Services.EventCore.Services;
using Ask.Core.Shared.DTO.Devices.Base;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.BreakdownTester;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Chassis;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Multimeter;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.PowerSourceModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.Rack;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.UninterruptiblePowerSupply;
using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Engine.Static;
using Ask.DataBase.Provider.Context;
using Ask.UI.Infrastructure.Localization;
using Ask.UI.Shared.Components;
using Message;
using Microsoft.EntityFrameworkCore;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UI.Controls.Settings.Execution
{
  /// <summary>
  /// Логика взаимодействия для ExecutionControl.xaml
  /// </summary>
  public partial class ExecutionControl : UserControl
  {
    private bool _isInitialized;
    private bool _isExecutionModelSavedSubscribed;
    private bool _isHardwareErrorSimulationRefreshRunning;
    private int _hardwareErrorSimulationRefreshVersion;

    private sealed record ErroneousMeasurementOption(TypeErroneousMeasurement Value, string Title);

    private readonly List<HardwareErrorSimulationItem> _hardwareErrorSimulationItems = [];

    private sealed class HardwareErrorSimulationItem
    {
      required public DeviceDto Device { get; init; }

      required public SettingsCard Card { get; init; }

      public bool SavedValue { get; set; }
    }

    /// <summary>
    /// Базовая (сохранённая) модель выполнения, считанная при загрузке.
    /// Используется как эталон для сравнения с текущими значениями UI.
    /// </summary>
    private SettingsExecutionDto _baseExecutionModel { get; set; }

    /// <summary>
    /// Глобальный флаг наличия несохранённых изменений в разделе.
    /// <para>True — есть отличия от сохранённой модели; False — всё совпадает.</para>
    /// </summary>
    public bool HasUnsavedChanges { get; private set; }

    public ExecutionControl()
    {
      InitializeComponent();
      Loaded += ExecutionControl_Loaded;
      Unloaded += ExecutionControl_Unloaded;
      EventAggregator.Subscribe<SystemStateEvents.PowerChanged>(e => ChangeVisible(e.IsPowered));
      EventAggregator.Subscribe<SystemStateEvents.DeviceConfigurationChanged>(OnDeviceConfigurationChanged);
      ChangeVisible(SystemStateManager.GetIsActivePower());
    }

    private void ChangeVisible(bool isPowered)
    {
      Dispatcher.Invoke(() =>
      {
        if (isPowered)
        {
          IdleMode.Visibility = Visibility.Collapsed;
        }
        else
        {
          IdleMode.Visibility = Visibility.Visible;
        }
      });
    }

    private void OnDeviceConfigurationChanged(SystemStateEvents.DeviceConfigurationChanged eventData)
    {
      Interlocked.Increment(ref _hardwareErrorSimulationRefreshVersion);
      _ = RefreshHardwareErrorSimulationCardsAsync();
    }

    private async Task RefreshHardwareErrorSimulationCardsAsync()
    {
      if (!Dispatcher.CheckAccess())
      {
        await Dispatcher.InvokeAsync(RefreshHardwareErrorSimulationCardsAsync).Task.Unwrap();
        return;
      }

      await Task.Delay(100);

      if (_isHardwareErrorSimulationRefreshRunning || !IsLoaded)
      {
        return;
      }

      _isHardwareErrorSimulationRefreshRunning = true;
      try
      {
        int loadedVersion;
        do
        {
          loadedVersion = Volatile.Read(ref _hardwareErrorSimulationRefreshVersion);
          await LoadHardwareErrorSimulationCardsAsync(preserveUnsavedValues: true);
        }
        while (loadedVersion != Volatile.Read(ref _hardwareErrorSimulationRefreshVersion) && IsLoaded);

        CheckedChanged(null, false);
      }
      finally
      {
        _isHardwareErrorSimulationRefreshRunning = false;
      }
    }

    private async void ExecutionControl_Loaded(object sender, RoutedEventArgs e)
    {
      _baseExecutionModel = await ExecutionConfig.GetExecitonModel();
      RootSettingsGroup.Visibility = IsRootRole() ? Visibility.Visible : Visibility.Collapsed;
      LoadErroneousMeasurementOptions();
      await LoadHardwareErrorSimulationCardsAsync();
      DefalultData();

      if (!_isInitialized)
      {
        StopInError.CheckedChanged += CheckedChanged;
        RepeatMeasurement.CheckedChanged += CheckedChanged;
        ErroneousMeasurementTypeSelect.ValueChanged += ErroneousMeasurementTypeChanged;
        IdleMode.CheckedChanged += IdleMode_CheckedChanged;

        CompatibilityModeCheckBox.CheckedChanged += CheckedChanged;
        DisablePowerCheck.CheckedChanged += CheckedChanged;
        Success.PreviewMouseDown += Success_PreviewMouseDown;
        Error.PreviewMouseDown += Error_PreviewMouseDown;
        _isInitialized = true;
      }

      if (!_isExecutionModelSavedSubscribed)
      {
        ExecutionConfig.ExecutionModelSaved += OnExecutionModelSaved;
        _isExecutionModelSavedSubscribed = true;
      }

      Error.Visibility = Visibility.Collapsed;
      Success.Visibility = Visibility.Collapsed;
      HasUnsavedChanges = false;
    }

    private void ExecutionControl_Unloaded(object sender, RoutedEventArgs e)
    {
      if (_isExecutionModelSavedSubscribed)
      {
        ExecutionConfig.ExecutionModelSaved -= OnExecutionModelSaved;
        _isExecutionModelSavedSubscribed = false;
      }
    }

    private void OnExecutionModelSaved(SettingsExecutionDto model)
    {
      if (!Dispatcher.CheckAccess())
      {
        Dispatcher.BeginInvoke(() => OnExecutionModelSaved(model));
        return;
      }

      _baseExecutionModel.StopOnError = model.StopOnError;
      _baseExecutionModel.RepeatMeasurement = model.RepeatMeasurement;
      StopInError.IsChecked = model.StopOnError;
      RepeatMeasurement.IsChecked = model.RepeatMeasurement;
      CheckedChanged(null, false);
    }

    /// <summary>
    /// Клик по галочке «сохранить»: сохраняет текущую модель,
    /// перечитывает базу и скрывает индикаторы изменений.
    /// </summary>
    private async void Success_PreviewMouseDown(object sender, MouseButtonEventArgs e) => await SaveData();

    public async Task SaveData()
    {
      var role = Ask.Core.Services.Config.AppSettings.RoleAuthorizationConfig.CurrentRole;
      var settings = GetModel();
      await SaveHardwareErrorSimulationSettingsAsync();
      if (role != Ask.Core.Services.Config.AppSettings.RoleAuthorizationConfig.CurrentRole)
        return;
      await ExecutionConfig.SaveExecutionModel(settings);
      _baseExecutionModel = await ExecutionConfig.GetExecitonModel();

      Error.Visibility = Visibility.Collapsed;
      Success.Visibility = Visibility.Collapsed;
      HasUnsavedChanges = false;
    }

    /// <summary>
    /// Клик по кресту «отменить»: откатывает значения к сохранённой модели
    /// и скрывает индикаторы изменений.
    /// </summary>
    private void Error_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
      DefalultData();

      Error.Visibility = Visibility.Collapsed;
      Success.Visibility = Visibility.Collapsed;
      HasUnsavedChanges = false;
    }

    private void IdleMode_CheckedChanged(object? sender, bool e)
    {
      if (SystemStateManager.GetIsActivePower() && IdleMode.IsChecked)
      {
        MessageBoxCustom.Show("Отключите питание системы для перехода в холостой режим!", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        IdleMode.IsChecked = false;
        return;
      }

      CheckedChanged(sender, e);
    }

    /// <summary>
    /// Унифицированный обработчик изменений любого переключателя.
    /// Сравнивает текущую модель с сохранённой и показывает/скрывает индикаторы.
    /// </summary>
    private void CheckedChanged(object? sender, bool e)
    {
      if (!ProtocolEquals(_baseExecutionModel, GetModel()) || HasHardwareErrorSimulationChanges())
      {
        Error.Visibility = Visibility.Visible;
        Success.Visibility = Visibility.Visible;
        HasUnsavedChanges = true;
      }
      else
      {
        Error.Visibility = Visibility.Collapsed;
        Success.Visibility = Visibility.Collapsed;
        HasUnsavedChanges = false;
      }
    }

    private void ErroneousMeasurementTypeChanged(object? sender, object? e)
    {
      CheckedChanged(sender, false);
    }

    /// <summary>
    /// Формирует модель протокола из текущих значений элементов UI.
    /// </summary>
    private SettingsExecutionDto GetModel()
    {
      var model = new SettingsExecutionDto()
      {
        StopOnError = StopInError.IsChecked,
        RepeatMeasurement = RepeatMeasurement.IsChecked,
        ErroneousMeasurementType = ErroneousMeasurementTypeSelect.SelectedValue is TypeErroneousMeasurement selectedType
          ? selectedType
          : _baseExecutionModel.ErroneousMeasurementType,
        IsHardwareErrorSimulationMode = _baseExecutionModel.IsHardwareErrorSimulationMode,
        IdleModeExecution = IdleMode.IsChecked,
        LegacyCompatibilityMode = CompatibilityModeCheckBox.IsChecked,
        DisablePowerCheck = IsRootRole()
          ? DisablePowerCheck.IsChecked
          : _baseExecutionModel.DisablePowerCheck,
      };
      return model;
    }

    /// <summary>
    /// Сравнивает две модели протокола по всем флагам.
    /// </summary>
    private static bool ProtocolEquals(SettingsExecutionDto a, SettingsExecutionDto b) =>
      a.IdleModeExecution == b.IdleModeExecution &&
      a.ErroneousMeasurementType == b.ErroneousMeasurementType &&
      a.IsHardwareErrorSimulationMode == b.IsHardwareErrorSimulationMode &&
      a.StopOnError == b.StopOnError &&
      a.RepeatMeasurement == b.RepeatMeasurement &&
      a.LegacyCompatibilityMode == b.LegacyCompatibilityMode &&
      a.DisablePowerCheck == b.DisablePowerCheck;

    /// <summary>
    /// Заполняет элементы UI значениями из базовой (сохранённой) модели.
    /// </summary>
    private void DefalultData()
    {
      IdleMode.IsChecked = _baseExecutionModel.IdleModeExecution;
      ErroneousMeasurementTypeSelect.DefaultValue = _baseExecutionModel.ErroneousMeasurementType;
      ErroneousMeasurementTypeSelect.SelectedValue = _baseExecutionModel.ErroneousMeasurementType;
      foreach (var item in _hardwareErrorSimulationItems)
      {
        item.Card.IsChecked = item.SavedValue;
      }

      StopInError.IsChecked = _baseExecutionModel.StopOnError;
      RepeatMeasurement.IsChecked = _baseExecutionModel.RepeatMeasurement;
      CompatibilityModeCheckBox.IsChecked = _baseExecutionModel.LegacyCompatibilityMode;
      DisablePowerCheck.IsChecked = _baseExecutionModel.DisablePowerCheck;
    }

    private void LoadErroneousMeasurementOptions()
    {
      ErroneousMeasurementTypeSelect.ItemsSource = new[]
      {
        new ErroneousMeasurementOption(
          TypeErroneousMeasurement.None,
          LocalizationService.Get("settings.execution.measurementErrorSimulation.none")),
        new ErroneousMeasurementOption(
          TypeErroneousMeasurement.Rnd,
          LocalizationService.Get("settings.execution.measurementErrorSimulation.rnd")),
        new ErroneousMeasurementOption(
          TypeErroneousMeasurement.Low,
          LocalizationService.Get("settings.execution.measurementErrorSimulation.low")),
        new ErroneousMeasurementOption(
          TypeErroneousMeasurement.High,
          LocalizationService.Get("settings.execution.measurementErrorSimulation.high")),
      };
    }

    private async Task LoadHardwareErrorSimulationCardsAsync(bool preserveUnsavedValues = false)
    {
      Dictionary<(Type DeviceType, int Id, int Number), bool> unsavedValues = preserveUnsavedValues
        ? _hardwareErrorSimulationItems
          .Where(item => item.Card.IsChecked != item.SavedValue)
          .ToDictionary(item => GetDeviceCardKey(item.Device), item => item.Card.IsChecked)
        : [];

      await using var context = new AppDbContext();
      var devices = new List<DeviceDto>();

      devices.AddRange(await context.ChassisManagers.AsNoTracking().ToListAsync());
      devices.AddRange(await context.Rack.AsNoTracking().ToListAsync());
      devices.AddRange(await context.RelaySwitchModules.AsNoTracking().ToListAsync());
      devices.AddRange(await context.SwitchingDevices.AsNoTracking().ToListAsync());
      devices.AddRange(await context.PowerSourceModules.AsNoTracking().ToListAsync());
      devices.AddRange(await context.FastMeters.AsNoTracking().ToListAsync());
      devices.AddRange(await context.BreakdownTesters.AsNoTracking().ToListAsync());
      devices.AddRange(await context.UninterruptiblePowerSupplies.AsNoTracking().ToListAsync());

      HardwareErrorSimulationCards.Children.Clear();
      _hardwareErrorSimulationItems.Clear();

      foreach (var device in devices
        .OrderBy(device => device.DeviceType)
        .ThenBy(device => device is AttachableDeviceDto attachable ? attachable.NumberChassis : device.Number)
        .ThenBy(device => device.Number))
      {
        bool savedValue = device.IsHardwareFailureSimulationEnabled;
        bool currentValue = unsavedValues.TryGetValue(GetDeviceCardKey(device), out bool unsavedValue)
          ? unsavedValue
          : savedValue;
        var card = new SettingsCard
        {
          Title = GetDeviceCardTitle(device),
          Description = string.Empty,
          IsChecked = currentValue,
          Width = 260,
          Margin = new Thickness(0, 6, 8, 0),
          VerticalAlignment = VerticalAlignment.Top,
        };

        card.CheckedChanged += CheckedChanged;
        HardwareErrorSimulationCards.Children.Add(card);
        _hardwareErrorSimulationItems.Add(new HardwareErrorSimulationItem
        {
          Device = device,
          Card = card,
          SavedValue = savedValue,
        });
      }

    }

    private async Task SaveHardwareErrorSimulationSettingsAsync()
    {
      var changedItems = _hardwareErrorSimulationItems
        .Where(item => item.Card.IsChecked != item.SavedValue)
        .ToList();

      if (changedItems.Count == 0)
      {
        return;
      }

      await using var context = new AppDbContext();
      foreach (var item in changedItems)
      {
        item.Device.IsHardwareFailureSimulationEnabled = item.Card.IsChecked;
        context.Attach((object)item.Device);
        context.Entry((object)item.Device)
          .Property(nameof(DeviceDto.IsHardwareFailureSimulationEnabled))
          .IsModified = true;
      }

      await context.SaveChangesAsync();
      foreach (var item in changedItems)
      {
        await ApplyHardwareErrorSimulationToRuntimeAsync(item.Device);
      }

      foreach (var item in changedItems)
      {
        item.SavedValue = item.Card.IsChecked;
      }
    }

    private static async Task ApplyHardwareErrorSimulationToRuntimeAsync(DeviceDto device)
    {
      IDevice? runtimeDevice = device.DeviceType switch
      {
        DeviceType.ChassisManager => await GetRuntimeDeviceAsync<IChassisManager>(device.Id),
        DeviceType.Rack => await GetRuntimeDeviceAsync<IRack>(device.Id),
        DeviceType.RelaySwitchModule => await GetRuntimeDeviceAsync<IRelaySwitchModule>(device.Id),
        DeviceType.PowerSourceModule => await GetRuntimeDeviceAsync<IPowerSourceModule>(device.Id),
        DeviceType.SwitchingDevice => await GetRuntimeDeviceAsync<ISwitchingDevice>(device.Id),
        DeviceType.PrecisionMeter or DeviceType.FastMeter => await GetRuntimeDeviceAsync<IMultimeter>(device.Id),
        DeviceType.BreakdownTester => await GetRuntimeDeviceAsync<IBreakdownTester>(device.Id),
        DeviceType.UninterruptiblePowerSupply => await GetRuntimeDeviceAsync<IUninterruptiblePowerSupply>(device.Id),
        _ => null,
      };

      if (runtimeDevice != null)
      {
        runtimeDevice.IsHardwareFailureSimulationEnabled = device.IsHardwareFailureSimulationEnabled;
      }
    }

    private static async Task<IDevice?> GetRuntimeDeviceAsync<TDevice>(int id)
      where TDevice : class, IDevice =>
      await DeviceRuntime.GetByIdAsync<TDevice>(id);

    private bool HasHardwareErrorSimulationChanges() =>
      _hardwareErrorSimulationItems.Any(item => item.Card.IsChecked != item.SavedValue);

    private static (Type DeviceType, int Id, int Number) GetDeviceCardKey(DeviceDto device) =>
      (device.GetType(), device.Id, device.Number);

    private static string GetDeviceCardTitle(DeviceDto device) =>
      device is AttachableDeviceDto attachable
        ? $"{device.Name} ({attachable.NumberChassis}.{device.Number})"
        : $"{device.Name} ({device.Number})";

    /// <summary>
    /// Проверяет, обладает ли текущая сессия ролью Root.
    /// </summary>
    /// <returns><see langword="true"/>, если активна роль Root.</returns>
    private static bool IsRootRole() => RoleAuthorizationConfig.CurrentRole == RoleType.Root;
  }
}
