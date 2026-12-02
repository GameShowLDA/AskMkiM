using Ask.Core.Shared.Metadata.Enums.UiEnums;
using System.IO;
using System.Windows;

namespace Ask.UI.Controls.TextEditorControl;

/// <summary>Загружает XSHD для темы редактора.</summary>
public static class SyntaxHighlightingResources
{
  public static Stream? Open(ThemeMode theme, string fileName)
  {
    string folder = theme == ThemeMode.Light ? "Light" : "Dark";

    return OpenFromFolder(folder, fileName)
      ?? (folder == "Dark" ? null : OpenFromFolder("Dark", fileName));
  }

  private static Stream? OpenFromFolder(string folder, string fileName)
  {
    var uri = new Uri(
      $"pack://application:,,,/Ask.UI;component/Resources/Assets/SyntaxHighlighting/{folder}/{fileName}",
      UriKind.Absolute);
    try
    {
      return Application.GetResourceStream(uri)?.Stream;
    }
    catch (IOException)
    {
      return null;
    }
  }
}
