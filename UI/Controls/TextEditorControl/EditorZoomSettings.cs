using System.Globalization;
using System.Text.Json;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services;

namespace UI.Controls.TextEditorControl;

internal sealed class EditorZoomSettings(UiLayoutStorage storage)
{
  internal const string Workspace = "control-program-editor-zoom";
  internal const double DefaultPercent = 100;
  internal const double MinPercent = 20;
  internal const double MaxPercent = 400;

  internal static bool IsValid(double value) => value is >= MinPercent and <= MaxPercent;

  internal static bool TryParse(string text, out double percent)
  {
    var number = text.Trim();
    if (number.EndsWith('%'))
      number = number[..^1].TrimEnd();

    const NumberStyles style = NumberStyles.AllowDecimalPoint;
    return (double.TryParse(number, style, CultureInfo.CurrentCulture, out percent)
         || double.TryParse(number, style, CultureInfo.InvariantCulture, out percent))
      && IsValid(percent);
  }

  internal double Read(RoleType role)
  {
    if (storage.Read(Workspace, role)?.LayoutJson is not { Length: > 0 } bytes)
      return DefaultPercent;

    try
    {
      var percent = JsonSerializer.Deserialize<double>(bytes);
      return IsValid(percent) ? percent : DefaultPercent;
    }
    catch (JsonException)
    {
      return DefaultPercent;
    }
  }

  internal void Save(RoleType role, double percent)
  {
    if (IsValid(percent))
      storage.Save(Workspace, role, new UiLayoutData(JsonSerializer.SerializeToUtf8Bytes(percent), null));
  }
}
