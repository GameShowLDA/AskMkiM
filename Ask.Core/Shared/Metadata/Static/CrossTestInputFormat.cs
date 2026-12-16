using System.Globalization;

namespace Ask.Core.Shared.Metadata.Static;

public static class CrossTestInputFormat
{
  public const int MaxPoint = 350;

  public static bool TryParseModule(string? text, out (int Chassis, int Module) address)
  {
    address = default;
    var parts = text?.Split('.');
    if (parts is not { Length: 2 } ||
        !TryParsePositive(parts[0], out var chassis) || !TryParsePositive(parts[1], out var module))
      return false;

    address = (chassis, module);
    return true;
  }

  public static bool IsRangeValid(string? text) => TryValidateRange(text, out _);

  public static bool TryValidateRange(string? text, out string invalidSegment)
  {
    invalidSegment = string.Empty;
    if (string.IsNullOrWhiteSpace(text))
      return false;

    foreach (var segment in text.Split(','))
    {
      var parts = segment.Trim().Split('-');
      if (parts.Length is < 1 or > 2 || !TryParsePositive(parts[0], out var first) || first > MaxPoint ||
          (parts.Length == 2 && (!TryParsePositive(parts[1], out var last) || last > MaxPoint || last <= first)))
      {
        invalidSegment = segment.Trim();
        return false;
      }
    }
    return true;
  }

  private static bool TryParsePositive(string text, out int value) =>
    int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;
}
