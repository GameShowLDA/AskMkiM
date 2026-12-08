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
      string? delimiter = theme == "Dark" && type == "PK" ? "ChainDelimiter" : null;
      Assert.Equal(delimiter, colors[start - 1]);
      Assert.Equal(delimiter, colors[start + reference.Length]);
    }

    Assert.NotEqual("CommandNumber", colors[line.IndexOf("X1", StringComparison.Ordinal) + 1]);
  }

  [Theory]
  [InlineData("Comment", "#FF57A64A")]
  [InlineData("Mnemonic", "#FF4EC9B0")]
  [InlineData("CommandNumber", "#FF569CD6")]
  [InlineData("Resistance", "#FFDCDCAA")]
  [InlineData("Voltage", "#FFDCDCAA")]
  [InlineData("Time", "#FFDCDCAA")]
  [InlineData("VoltageOptions", "#FFB7B58C")]
  [InlineData("OkParam", "#FFCE9178")]
  [InlineData("ChainPoint", "#FF9CDCFE")]
  [InlineData("ChainDelimiter", "#FFFFD702")]
  public void DarkSourceProgramUsesChosenPalette(string token, string expected)
  {
    var color = Load("Dark", "PK").GetNamedColor(token);
    Assert.NotNull(color?.Foreground);
    Assert.Equal(expected, color!.Foreground.GetColor(null)?.ToString());
  }

  [Theory]
  [InlineData("80 ПР R=3.3 кОм+-7% *X2/1,X1/21*", "X2/1", "X1/21")]
  [InlineData("    *^40*X1:1-11(2)#Корпус*", "X1:1-11", "Корпус")]
  public void DarkSourceSeparatesChainPointsLinksAndDelimiters(string line, string first, string second)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    foreach (var point in new[] { first, second })
    {
      int start = line.IndexOf(point, StringComparison.Ordinal);
      Assert.All(colors.Skip(start).Take(point.Length), color => Assert.Equal("ChainPoint", color));
    }

    int reference = line.IndexOf("^40", StringComparison.Ordinal);
    if (reference >= 0)
      Assert.All(colors.Skip(reference).Take(3), color => Assert.Equal("CommandNumber", color));

    foreach (int index in Enumerable.Range(line.IndexOf('*'), line.Length - line.IndexOf('*')))
      if (line[index] is '*' or '#')
        Assert.Equal("ChainDelimiter", colors[index]);
      else if (line[index] == ',')
        Assert.Null(colors[index]);
  }

  [Theory]
  [InlineData("10 ОК ТЕСТ * Описание")]
  [InlineData("20 СП Изделие * Особое")]
  [InlineData("70 ЦУ Текст *X2/1*")]
  public void DarkSourceLeavesOrdinaryTextAndRmUnchanged(string line)
  {
    Assert.DoesNotContain("ChainPoint", Colors(Load("Dark", "PK"), line));
  }

  [Fact]
  public void DarkSourceContinuesAChainOnTheNextLineAndStopsAtTheNextCommand()
  {
    var document = new TextDocument("80 ПР Ом<10 *X1/1,\n   X1/2* { Точка X1/3 }\n90 ЦУ Текст");
    using var highlighter = new DocumentHighlighter(document, Load("Dark", "PK"));
    var second = highlighter.HighlightLine(2).Sections;
    Assert.Contains(second, section => section.Color.Name == "ChainPoint" && section.Length == 4);
    Assert.DoesNotContain(highlighter.HighlightLine(3).Sections, section => section.Color.Name == "ChainPoint");
  }

  [Theory]
  [InlineData("30 \u0420\u041c \u041a1/1-100=1.6.101-200", "1.6.101-200")]
  [InlineData("30 \u0420\u041c X1=1.1.62", "1.1.62")]
  [InlineData("30 \u0420\u041c X1/1-30=1.1.1-1.1.30", "1.1.1-1.1.30")]
  [InlineData("30 \u0420\u041c 301-310==XS1:1-10=1.6.2-20(2)", "1.6.2-20(2)")]
  [InlineData("30 \u0420\u041c X1:1-150==\u0421\u04231.X2:1-100,\u0421\u04231.X3:1-50==1.1.1-100,1.2.1-50", "1.1.1-100,1.2.1-50")]
  [InlineData("30 \u0420\u041c K6/1-2 = 1.6.[25, 31]", "1.6.[25, 31]")]
  [InlineData("30 \u0420\u041c X1=1.[1-11(2)].1-100", "1.[1-11(2)].1-100")]
  [InlineData("30 \u0420\u041c X1=[1,2].[4,5].1-5", "[1,2].[4,5].1-5")]
  public void DarkSourceColorsOnlyMachineExpressionInRm(string line, string expression)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int start = line.IndexOf(expression, StringComparison.Ordinal);
    Assert.All(colors.Skip(start).Take(expression.Length), color => Assert.Equal("ChainPoint", color));
    Assert.DoesNotContain("ChainPoint", colors.Take(start));
    Assert.Equal("CommandNumber", colors[0]);
    Assert.Equal("Mnemonic", colors[3]);
  }

  [Fact]
  public void DarkSourceHighlightsRmContinuationsAndStopsAtTheNextCommand()
  {
    var document = new TextDocument("30 \u0420\u041c X1=1.4.1 X2=1.4.2\n   X3 =\n      1.4.3\n   *\u0427=1 X4=1.4.4*\n40 \u0426\u0423 \u041f\u0440\u0438\u043c\u0435\u0440 X1=1.4.1");
    using var highlighter = new DocumentHighlighter(document, Load("Dark", "PK"));
    for (int line = 1; line <= 4; line++)
    {
      var sections = highlighter.HighlightLine(line).Sections.Where(section => section.Color.Name == "ChainPoint");
      Assert.Equal(line switch
      {
        1 => new[] { "1.4.1", "1.4.2" },
        3 => new[] { "1.4.3" },
        4 => new[] { "1.4.4" },
        _ => Array.Empty<string>()
      }, sections.Select(section => document.GetText(section.Offset, section.Length)));
    }
    Assert.DoesNotContain(highlighter.HighlightLine(5).Sections, section => section.Color.Name == "ChainPoint");
  }

  [Theory]
  [InlineData("80 \u042d\u0422 0.01<\u041e\u043c<0.15, 0.15\u041e\u043c *\u041a1/11,\u041a1/12*", "0.15\u041e\u043c")]
  [InlineData("235 \u042d\u0422 0.5\u041e\u043c, 0.5<\u041e\u043c<1.0 *\u04251,\u04252*", "0.5\u041e\u043c")]
  [InlineData("80 \u042d\u0422 0,15 \u041e\u043c, 0.01<\u041e\u043c<0.15 *\u04251,\u04252*", "0,15 \u041e\u043c")]
  [InlineData("80 \u042d\u0422 0.01<\u041e\u043c<0.15, 0,00015 \u043a\u041e\u043c *\u04251,\u04252*", "0,00015 \u043a\u041e\u043c")]
  public void DarkSourceUsesRangeColorForInitialEhtResistance(string line, string cableResistance)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int offset = line.IndexOf(cableResistance, StringComparison.Ordinal);
    Assert.All(colors.Skip(offset).Take(cableResistance.Length), color => Assert.Equal("Resistance", color));
    Assert.Equal("Resistance", colors[line.IndexOf('<')]);
  }

  [Fact]
  public void DarkSourceDoesNotHighlightInitialEhtResistanceInInstructionText()
  {
    Assert.DoesNotContain("Resistance", Colors(Load("Dark", "PK"), "70 \u0426\u0423 \u041d\u043e\u043c\u0438\u043d\u0430\u043b 0.15\u041e\u043c"));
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
