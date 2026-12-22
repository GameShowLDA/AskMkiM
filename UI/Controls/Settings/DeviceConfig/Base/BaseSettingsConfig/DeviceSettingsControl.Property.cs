using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Device.Communication.Com.Configuration;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace UI.Controls.Settings.DeviceConfig.Base.BaseSettingsConfig
{
  /// <summary>
  /// Частичный класс управления настройками устройства.
  /// </summary>
  public partial class DeviceSettingsControl
  {
    private TextBox? _acwPpuDividerCoefficientPercentTextBox;
    private TextBox? _dcwPpuDividerCoefficientPercentTextBox;
    private TextBox? _systemInsulationResistanceGOhmTextBox;

    /// <summary>
    /// Экземпляр головного устройства.
    /// </summary>
    private IHeadUnit _headUnit;

    /// <summary>
    /// Словарь соответствия моделей устройств и их типов.
    /// </summary>
    public Dictionary<string, Type> DeviceModelMap { get; set; }

    /// <summary>
    /// Событие сохранения настроек устройства.
    /// </summary>
    public event EventHandler SaveEvent;

    /// <summary>
    /// Событие запроса на закрытие окна настроек.
    /// </summary>
    public event EventHandler RequestClose;

    /// <summary>
    /// Получает или задает название устройства в заголовке окна.
    /// </summary>
    public string NameDevice
    {
      get => Header.Text;
      set => Header.Text = $"Настройка устройства: \"{value}\"";
    }

    /// <summary>
    /// Получает номер шасси.
    /// </summary>
    public int NumberChassis => _headUnit?.Number ?? -1;

    /// <summary>
    /// Получает выбранные для устройства пары структурных шин.
    /// </summary>
    public Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs SelectedSupportedBusPairs
    {
      get
      {
        if (BusTypeSelectionBox.Visibility == Visibility.Visible &&
            BusTypeSelectionBox.SelectedItem is Ask.Core.Shared.Metadata.Enums.DeviceEnums.SwitchingBusNew bus)
        {
          return Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairsExtensions.ThroughBus(bus);
        }

        var result = Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.None;
        if (BusPairAB1CheckBox.IsChecked == true) result |= Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB1;
        if (BusPairAB2CheckBox.IsChecked == true) result |= Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB2;
        if (BusPairAB3CheckBox.IsChecked == true) result |= Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB3;
        if (BusPairAB4CheckBox.IsChecked == true) result |= Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB4;
        return result;
      }
    }

    /// <summary>
    /// Устанавливает выбранные пары структурных шин.
    /// </summary>
    public void SetSupportedBusPairs(Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs pairs)
    {
      BusPairAB1CheckBox.IsChecked = (pairs & Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB1) != 0;
      BusPairAB2CheckBox.IsChecked = (pairs & Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB2) != 0;
      BusPairAB3CheckBox.IsChecked = (pairs & Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB3) != 0;
      BusPairAB4CheckBox.IsChecked = (pairs & Ask.Core.Shared.Metadata.Enums.DeviceEnums.SupportedBusPairs.AB4) != 0;
    }

    /// <summary>
    /// Свойство для добавления дополнительных настроек из других элементов управления.
    /// </summary>
    public UIElement AdditionalSettings
    {
      get => (UIElement)GetValue(AdditionalSettingsProperty);
      set => SetValue(AdditionalSettingsProperty, value);
    }

    /// <summary>
    /// Свойство зависимости для хранения дополнительных настроек.
    /// </summary>
    public static readonly DependencyProperty AdditionalSettingsProperty =
        DependencyProperty.Register(
            "AdditionalSettings",
            typeof(UIElement),
            typeof(DeviceSettingsControl),
            new PropertyMetadata(null, OnAdditionalSettingsChanged));

    /// <summary>
    /// Получает значение первой части IP-адреса.
    /// </summary>
    public int IpPart1Value => int.TryParse(IpPart1.Text, out int ipValue) ? ipValue : -1;

    /// <summary>
    /// Получает значение второй части IP-адреса.
    /// </summary>
    public int IpPart2Value => int.TryParse(IpPart2.Text, out int ipValue) ? ipValue : -1;

    /// <summary>
    /// Получает значение третьей части IP-адреса.
    /// </summary>
    public int IpPart3Value => int.TryParse(IpPart3.Text, out int ipValue) ? ipValue : -1;

    /// <summary>
    /// Получает значение четвертой части IP-адреса.
    /// </summary>
    public int IpPart4Value => int.TryParse(IpPart4.Text, out int ipValue) ? ipValue : -1;

    /// <summary>
    /// Получает выбранные пользователем параметры COM-порта.
    /// </summary>
    /// <returns>Параметры последовательного порта.</returns>
    public SerialPortCustom GetComSettings() => COMContainer.CreateSettings();

    /// <summary>
    /// Gets USB connection details selected or resolved by UI.
    /// </summary>
    public string UsbConnectionDetails => _usbConnectionDetails;

    /// <summary>
    /// Получает номер устройства.
    /// </summary>
    public int NumberDevice => int.TryParse(DeviceNumberTextBox.Text, out int number) ? number : -1;

    /// <summary>
    /// Количество точек модуля коммутации реле.
    /// </summary>
    public int RelayPointCount =>
      int.TryParse(RelayPointCountTextBox.Text, out int pointCount) ? pointCount : -1;

    /// <summary>
    /// Задаёт количество точек модуля коммутации реле.
    /// </summary>
    /// <param name="pointCount">Количество точек.</param>
    public void SetRelayPointCount(int pointCount)
    {
      RelayPointCountTextBox.Text = pointCount.ToString(CultureInfo.InvariantCulture);
    }

    public double GetResistance()
    {
      if (ResistanceTextBox == null)
        return 0;

      var text = ResistanceTextBox.Text?.Trim();

      if (string.IsNullOrEmpty(text))
        return 0;

      text = text.Replace(',', '.');

      if (text.EndsWith("."))
      {
        text += "0";
        ResistanceTextBox.Text = text;
      }

      return double.Parse(
        text,
        CultureInfo.InvariantCulture
      );
    }

    public double GetCapacitance()
    {
      if (CapacitanceTextBox == null)
        return 0;

      var text = CapacitanceTextBox.Text?.Trim();

      if (string.IsNullOrEmpty(text))
        return 0;

      text = text.Replace(',', '.');

      if (text.EndsWith("."))
      {
        text += "0";
        CapacitanceTextBox.Text = text;
      }

      return double.Parse(
        text,
        CultureInfo.InvariantCulture
      );
    }

    public void SetPpuDividerCoefficientPercent(double acwValue, double dcwValue)
    {
      _acwPpuDividerCoefficientPercentTextBox ??= new TextBox();
      _dcwPpuDividerCoefficientPercentTextBox ??= new TextBox();
      SetPpuDividerCoefficientText(_acwPpuDividerCoefficientPercentTextBox, acwValue);
      SetPpuDividerCoefficientText(_dcwPpuDividerCoefficientPercentTextBox, dcwValue);
    }

    public double GetAcwPpuDividerCoefficientPercent()
    {
      return GetPpuDividerCoefficientPercent(_acwPpuDividerCoefficientPercentTextBox);
    }

    public double GetDcwPpuDividerCoefficientPercent()
    {
      return GetPpuDividerCoefficientPercent(_dcwPpuDividerCoefficientPercentTextBox);
    }

    public void SetSystemInsulationResistanceGOhm(int value)
    {
      _systemInsulationResistanceGOhmTextBox ??= new TextBox();
      _systemInsulationResistanceGOhmTextBox.Text = (value is >= 1 and <= 60 ? value : 60)
        .ToString(CultureInfo.InvariantCulture);
    }

    public int GetSystemInsulationResistanceGOhm()
    {
      return int.TryParse(
        _systemInsulationResistanceGOhmTextBox?.Text,
        NumberStyles.Integer,
        CultureInfo.InvariantCulture,
        out int value)
          ? value
          : -1;
    }

    private static void SetPpuDividerCoefficientText(TextBox textBox, double value)
    {
      textBox.Text = (value > 0 ? value : 100d).ToString(CultureInfo.InvariantCulture);
    }

    private static double GetPpuDividerCoefficientPercent(TextBox? textBox)
    {
      if (textBox == null)
        return 100d;

      var text = textBox.Text?.Trim();

      if (string.IsNullOrEmpty(text))
        return 100d;

      text = text.Replace(',', '.');

      if (text.EndsWith("."))
      {
        text += "0";
        textBox.Text = text;
      }

      return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
        ? value
        : -1d;
    }
  }
}
