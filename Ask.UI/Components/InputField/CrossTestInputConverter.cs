using Ask.Core.Shared.Metadata.Static;
using System.Globalization;
using System.Windows.Data;

namespace Ask.UI.Components.InputField;

public sealed class CrossTestInputConverter : IMultiValueConverter
{
  public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
  {
    if (targetType == typeof(bool))
      return values.Length == 3 &&
             CrossTestInputFormat.TryParseModule(values[0] as string, out var tested) &&
             CrossTestInputFormat.TryParseModule(values[1] as string, out var tester) && tested != tester &&
             CrossTestInputFormat.IsRangeValid(values[2] as string);

    if (values.Length == 3 && values[0] is true)
      return CrossTestInputFormat.IsRangeValid(values[1] as string) ? string.Empty : values[2] as string ?? string.Empty;

    if (values.Length != 5 || values[0] is not true)
      return string.Empty;

    if (!CrossTestInputFormat.TryParseModule(values[1] as string, out var address))
      return values[3] as string ?? string.Empty;

    return CrossTestInputFormat.TryParseModule(values[2] as string, out var other) && address == other
      ? values[4] as string ?? string.Empty : string.Empty;
  }

  public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}
