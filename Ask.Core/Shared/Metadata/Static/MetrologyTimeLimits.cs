using System.Globalization;

namespace Ask.Core.Shared.Metadata.Static;

public static class MetrologyTimeLimits
{
  public const int MinExecution = 1;
  public const int MaxExecution = 60;
  public const double MinRamp = 0.1;
  public const double MaxRamp = 10;

  public static bool TryParseExecution(string? text, out int value) =>
    int.TryParse(text, out value) && value is >= MinExecution and <= MaxExecution;

  public static bool TryParseRamp(string? text, out double value) =>
    double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
    value is >= MinRamp and <= MaxRamp;
}
