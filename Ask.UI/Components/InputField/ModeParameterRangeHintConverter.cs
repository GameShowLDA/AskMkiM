using Ask.Core.Shared.DTO.Devices.Breakdown;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static;
using Ask.UI.Components.InputField.Controls;
using System.Globalization;
using System.Windows.Data;

namespace Ask.UI.Components.InputField;

public sealed class ModeParameterRangeHintConverter : IMultiValueConverter
{
  internal static bool IsIntegerVoltageValid(VoltageRange? range, string? text) =>
    int.TryParse(text, out var voltage) && (range == null || range.IsAllowed(voltage));

  internal static bool IsDeviceVoltageValid(MeasurementTypeCommand mode, VoltageRange? range, string? text) =>
    range == null || mode is not (MeasurementTypeCommand.PI_ACW or MeasurementTypeCommand.PI_DCW) ||
    (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var voltage) && range.IsAllowed(voltage));

  internal static string FormatVoltageRange(VoltageRange range, string template, CultureInfo culture)
  {
    var exceptions = range.Exceptions.Where(range.IsAllowed).Distinct().Order().ToArray();
    return string.Format(culture, template, range.MinVoltage, range.MaxVoltage, range.Step,
      string.Join(", ", exceptions.Select(value => value.ToString("G", culture))));
  }

  public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
  {
    if (values.Length < 4 || values[0] is not true || values[2] is not string template)
      return string.Empty;

    var text = values[1] as string;
    if (values[3] is TimeInputRole timeRole)
    {
      return timeRole == TimeInputRole.ExecutionTime
        ? MetrologyTimeLimits.TryParseExecution(text, out _) ? string.Empty :
          string.Format(culture, template, MetrologyTimeLimits.MinExecution, MetrologyTimeLimits.MaxExecution)
        : MetrologyTimeLimits.TryParseRamp(text, out _) ? string.Empty :
          string.Format(culture, template, MetrologyTimeLimits.MinRamp, MetrologyTimeLimits.MaxRamp);
    }

    if (values.Length != 6)
      return string.Empty;

    var range = values[3] as VoltageRange;
    if (IsIntegerVoltageValid(range, text))
      return string.Empty;

    if (range == null)
      return template;

    var rangeTemplate = values[range.Exceptions.Any(range.IsAllowed) ? 5 : 4] as string;
    return rangeTemplate == null ? string.Empty : FormatVoltageRange(range, rangeTemplate, culture);
  }

  public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}
