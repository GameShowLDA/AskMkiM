using System.Collections;
using System.IO;
using System.Resources;
using System.Xml;
using Ask.UI.Controls.TextEditorControl;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace Ask.UI.UnitTests.Controls;

public sealed class PiVoltageHighlightingTests
{
  [Theory]
  [InlineData("Dark", "PK", "70 ПИ R>20МОм,100В,С 438В(372В,250В,100В)  *^40*")]
  [InlineData("Light", "PK", "70 ПИ R>20МОм,100В,С 438В (372,0В, 0,25кВ)  *^40*")]
  [InlineData("Dark", "OPKW", "    Напряжение: 438В(372В, 250В, 100В)")]
  [InlineData("Light", "OPKW", "    Напряжение: 438В(372В)")]
  public void HighlightsAlternativesAndParenthesesInTheirOwnColor(string theme, string type, string line)
  {
    var highlighting = Load(theme, type);
    var actual = Colors(highlighting, line);
    int start = line.IndexOf('(');
    int end = line.IndexOf(')', start);

    Assert.All(actual.Skip(start).Take(end - start + 1), color => Assert.Equal("VoltageOptions", color));
    Assert.Equal("Voltage", actual[line.IndexOf("438", StringComparison.Ordinal)]);

  }

  [Theory]
  [InlineData("Dark", "PK", "40 ПР Ом<10, ЗР *X1:1-11(2)*")]
  [InlineData("Light", "PK", "70 ПИ 438В(372В")]
  [InlineData("Dark", "OPKW", "    X1 = 1.4.1(1.4.301)")]
  [InlineData("Light", "OPKW", "    { Напряжение: 438В(372В) }")]
  public void DoesNotTreatOtherParenthesesAsVoltageOptionDelimiters(string theme, string type, string line)
  {
    var colors = Colors(Load(theme, type), line);
    for (int i = 0; i < line.Length; i++)
      if (line[i] is '(' or ')')
        Assert.NotEqual("VoltageOptions", colors[i]);
  }

  [Theory]
  [InlineData("Dark", "PK")]
  [InlineData("Light", "PK")]
  [InlineData("Dark", "OPKW")]
  [InlineData("Light", "OPKW")]
  public void HighlightsReferencesLikeCommandNumbersWithoutColoringDelimiters(string theme, string type)
  {
    const string line = "70 \u041f\u0418 *^40*^45*X1:1*";
    var colors = Colors(Load(theme, type), line);
    Assert.Equal("CommandNumber", colors[0]);

    foreach (string reference in new[] { "^40", "^45" })
    {
      int start = line.IndexOf(reference, StringComparison.Ordinal);
      Assert.All(colors.Skip(start).Take(reference.Length), color => Assert.Equal(colors[0], color));
      Assert.Null(colors[start - 1]);
      Assert.Null(colors[start + reference.Length]);
    }

    Assert.NotEqual("CommandNumber", colors[line.IndexOf("X1", StringComparison.Ordinal) + 1]);
  }

  private static IHighlightingDefinition Load(string theme, string type)
  {
    var assembly = typeof(TextEditorUI).Assembly;
    using var resources = new ResourceReader(assembly.GetManifestResourceStream("Ask.UI.g.resources")!);
    var key = $"resources/assets/syntaxhighlighting/{theme}/MKI_{type}.xshd".ToLowerInvariant();
    var entries = resources.Cast<DictionaryEntry>();
    using var stream = Assert.IsAssignableFrom<Stream>(entries.Single(entry => Equals(entry.Key, key)).Value);
    using var xml = XmlReader.Create(stream);
    return HighlightingLoader.Load(xml, HighlightingManager.Instance);
  }

  private static string?[] Colors(IHighlightingDefinition highlighting, string line)
  {
    var document = new TextDocument(line);
    using var highlighter = new DocumentHighlighter(document, highlighting);
    var colors = new string?[line.Length];
    foreach (var section in highlighter.HighlightLine(1).Sections)
      Array.Fill(colors, section.Color.Name, section.Offset, section.Length);
    return colors;
  }
}
