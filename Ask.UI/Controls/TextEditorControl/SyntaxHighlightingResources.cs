using Ask.Core.Shared.Metadata.Enums.UiEnums;
using System.IO;
using System.Windows;
using System.Xml.Linq;

namespace Ask.UI.Controls.TextEditorControl;

/// <summary>Загружает XSHD для темы редактора.</summary>
public static class SyntaxHighlightingResources
{
  public static Stream? Open(ThemeMode theme, string fileName)
  {
    string folder = theme == ThemeMode.Light ? "Light" : "Dark";

    var definition = OpenForTheme(folder, fileName);
    if (definition is null || fileName != "MKI_OPKW.xshd")
      return definition;

    using (definition)
    using (var source = OpenForTheme(folder, "MKI_PK.xshd"))
      return source is null ? null : UseSourcePalette(definition, source);
  }

  // PK/PKW owns the shared colors; OPKW only defines colors unique to its format.
  internal static Stream UseSourcePalette(Stream translatedDefinition, Stream sourceDefinition)
  {
    var translated = XDocument.Load(translatedDefinition);
    var source = XDocument.Load(sourceDefinition);
    XName color = source.Root!.Name.Namespace + "Color";
    translated.Root!.AddFirst(source.Root.Elements(color).Select(element => new XElement(element)));
    var result = new MemoryStream();
    translated.Save(result);
    result.Position = 0;
    return result;
  }

  private static Stream? OpenForTheme(string folder, string fileName)
    => OpenFromFolder(folder, fileName)
      ?? (folder == "Dark" ? null : OpenFromFolder("Dark", fileName));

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
