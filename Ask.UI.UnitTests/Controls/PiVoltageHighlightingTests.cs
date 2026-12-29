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
  [InlineData("Dark", "1. *1[1.3.1],3[1.3.3],4[1.3.4]", "1,3,4")]
  [InlineData("Light", "1. *1[1.3.1],3[1.3.3],4[1.3.4]", "1,3,4")]
  [InlineData("Dark", "2. *Х1:2[1.3.2]", "Х1:2")]
  [InlineData("Light", "2. *Х1:2[1.3.2]", "Х1:2")]
  public void BusPointLinesUseExistingNumberedChainHighlighting(string theme, string chain, string mnemonics)
  {
    var line = "\t\t" + chain;
    var colors = Colors(Load(theme, "OPKW"), line);
    Assert.Equal("ChainDelimiter", colors[line.IndexOf('*')]);
    foreach (string mnemonic in mnemonics.Split(','))
    {
      int start = line.IndexOf(mnemonic + "[", StringComparison.Ordinal);
      Assert.All(colors.Skip(start).Take(mnemonic.Length), color => Assert.Equal("ChainPoint", color));
    }
  }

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
      string? delimiter = type == "PK" ? "ChainDelimiter" : null;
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
  [InlineData("VshParameter", "#FFDCDCAA")]
  [InlineData("Voltage", "#FFDCDCAA")]
  [InlineData("Time", "#FFDCDCAA")]
  [InlineData("VoltageOptions", "#FFB7B58C")]
  [InlineData("OkParam", "#FF9CDCFE")]
  [InlineData("ChainPoint", "#FF9CDCFE")]
  [InlineData("RmObjectAddress", "#FF9CDCFE")]
  [InlineData("ChainDelimiter", "#FFFFD702")]
  [InlineData("CommandText", "#FFD69D85")]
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
  public void DarkSourceDoesNotApplyRmAddressColorOutsideRm(string line)
  {
    Assert.DoesNotContain("RmObjectAddress", Colors(Load("Dark", "PK"), line));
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
  [InlineData("30 \u0420\u041c \u041a1/1-100=1.6.101-200", "\u041a1/1-100")]
  [InlineData("30 \u0420\u041c X1 = 1.1.62", "X1")]
  [InlineData("30 \u0420\u041c X1:1-3,X2:1-3=1.1.1-6", "X1:1-3,X2:1-3")]
  [InlineData("30 \u0420\u041c X1/[1, 3]=1.1.[1, 3]", "X1/[1, 3]")]
  public void DarkSourceColorsOnlyObjectExpressionInRm(string line, string expression)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int start = line.IndexOf(expression, StringComparison.Ordinal);
    Assert.All(colors.Skip(start).Take(expression.Length), color => Assert.Equal("RmObjectAddress", color));
    Assert.DoesNotContain("RmObjectAddress", colors.Skip(start + expression.Length));
    Assert.Equal("CommandNumber", colors[0]);
    Assert.Equal("Mnemonic", colors[3]);
  }

  [Fact]
  public void DarkSourceHighlightsRmAliasesAndContinuationsButNotMachineAddressesOrPartKeys()
  {
    var doc = new TextDocument("30 \u0420\u041c X1=1.4.1 X2=1.4.2\n   X3 =\n      1.4.3\n   *\u0427=1 X4==XS4=1.4.4*\n40 \u0426\u0423 X1=1.4.1");
    using var highlighter = new DocumentHighlighter(doc, Load("Dark", "PK"));
    for (int line = 1; line <= 5; line++)
    {
      var sections = highlighter.HighlightLine(line).Sections.Where(section => section.Color.Name == "RmObjectAddress");
      Assert.Equal(line switch
      {
        1 => new[] { "X1", "X2" },
        2 => new[] { "X3" },
        4 => new[] { "X4", "XS4" },
        _ => Array.Empty<string>()
      }, sections.Select(section => doc.GetText(section.Offset, section.Length)));
    }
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

  [Theory]
  [InlineData("70 \u0426\u0423 \u041f\u0440\u043e\u0432\u0435\u0440\u0438\u0442\u044c *X1* \u0438 ^40?", "\u041f\u0440\u043e\u0432\u0435\u0440\u0438\u0442\u044c *X1* \u0438 ^40?")]
  [InlineData("70 \u0426\u0423 \u0414 \u0414\u043e\u043a\u0443\u043c\u0435\u043d\u0442", "\u0414\u043e\u043a\u0443\u043c\u0435\u043d\u0442")]
  public void DarkSourceColorsCuMessageButNotItsHeader(string line, string message)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int start = line.IndexOf(message, StringComparison.Ordinal);
    Assert.All(colors.Skip(start), color => Assert.Equal("CommandText", color));
    Assert.Equal("CommandNumber", colors[0]);
    Assert.Equal("Mnemonic", colors[3]);
    if (line.Contains("\u0426\u0423 \u0414", StringComparison.Ordinal))
      Assert.Equal("Mnemonic", colors[6]);
  }

  [Fact]
  public void DarkSourceCuMessageKeepsCommentsAndEndsBeforeTheNextCommand()
  {
    var doc = new TextDocument("70 \u0426\u0423 \u041f\u0435\u0440\u0432\u043e\u0435 \u0441\u043e\u043e\u0431\u0449\u0435\u043d\u0438\u0435\n100 \u041e\u043c \u0432 \u0442\u0435\u043a\u0441\u0442\u0435 { \u043a\u043e\u043c\u043c\u0435\u043d\u0442\u0430\u0440\u0438\u0439 }\n80 \u041f\u0420 \u041e\u043c<10 *X1/1,X1/2*");
    using var highlighter = new DocumentHighlighter(doc, Load("Dark", "PK"));
    var second = highlighter.HighlightLine(2).Sections;
    Assert.Contains(second, s => s.Color.Name == "CommandText");
    Assert.Contains(second, s => s.Color.Name == "Comment");
    var third = highlighter.HighlightLine(3).Sections;
    Assert.DoesNotContain(third, s => s.Color.Name == "CommandText");
    Assert.Contains(third, s => s.Color.Name == "ChainDelimiter");
  }

  [Theory]
  [InlineData("31 \u0412\u0428 2\u0428", "2\u0428")]
  [InlineData("31 \u0412\u0428 *4\u0428:2*", "4\u0428:2")]
  [InlineData("31 \u0412\u0428 \u0414 *\u041a\u0428:1 (\u04101,\u04121: 1, 2 \u04102,\u04122:3 *2,3*)* { \u041a\u0428 }", "\u041a\u0428:1 (\u04101,\u04121: 1, 2 \u04102,\u04122:3 *2,3*)")]
  public void DarkSourceUsesRangeColorForVshParameters(string line, string parameters)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int start = line.IndexOf(parameters, StringComparison.Ordinal);
    Assert.Equal("CommandNumber", colors[0]);
    Assert.Equal("Mnemonic", colors[3]);
    for (int i = start; i < start + parameters.Length; i++)
      Assert.Equal(line[i] == '*' ? "ChainDelimiter" : "VshParameter", colors[i]);
    if (line.Contains(" \u0414 ", StringComparison.Ordinal))
      Assert.Equal("Mnemonic", colors[6]);
    if (line.Contains('{'))
      Assert.All(colors.Skip(line.IndexOf('{')), color => Assert.Equal("Comment", color));
  }

  [Fact]
  public void DarkSourceVshParametersContinueOnNextLineAndStopBeforeNextCommand()
  {
    var doc = new TextDocument("31 \u0412\u0428 *\u041a\u0428:1 (\u04101,\u04121:1\n    \u04102,\u04122:2)*\n40 \u0426\u0423 2\u0428");
    using var highlighter = new DocumentHighlighter(doc, Load("Dark", "PK"));
    Assert.Contains(highlighter.HighlightLine(2).Sections, section => section.Color.Name == "VshParameter");
    var third = highlighter.HighlightLine(3).Sections;
    Assert.DoesNotContain(third, section => section.Color.Name == "VshParameter");
    Assert.Contains(third, section => section.Color.Name == "CommandText");
  }

  [Fact]
  public void DarkSourceSpUsesCuTextColorAcrossLinesButKeepsComments()
  {
    var doc = new TextDocument("20 \u0421\u041f \u0414 test\n  CT6700.108.000 { test }\n30 \u0420\u041c X1=1.1.1");
    using var highlighter = new DocumentHighlighter(doc, Load("Dark", "PK"));
    Assert.Contains(highlighter.HighlightLine(1).Sections, s => s.Color.Name == "CommandText" && doc.GetText(s.Offset, s.Length).Contains("\u0414 test"));
    var second = highlighter.HighlightLine(2).Sections;
    Assert.Contains(second, s => s.Color.Name == "CommandText");
    Assert.Contains(second, s => s.Color.Name == "Comment");
    Assert.DoesNotContain(highlighter.HighlightLine(3).Sections, s => s.Color.Name == "CommandText");
  }

  [Theory]
  [InlineData("  \u041a\u0414=CT6737.000.000\u0420\u042d", "\u041a\u0414=")]
  [InlineData("  \u041a\u0414 CT6737.000.000\u0420\u042d", "\u041a\u0414")]
  [InlineData("  \u0418\u041a = test", "\u0418\u041a =")]
  [InlineData("  \u041e\u041f\u041a=test", "\u041e\u041f\u041a=")]
  [InlineData("  \u0426\u0415\u0425=12", "\u0426\u0415\u0425=")]
  [InlineData("  \u0417\u0410\u041a\u0410\u0417=12", "\u0417\u0410\u041a\u0410\u0417=")]
  [InlineData("  \u041f\u0440\u0438\u043c\u0435\u0447\u0430\u043d\u0438\u0435=test", "\u041f\u0440\u0438\u043c\u0435\u0447\u0430\u043d\u0438\u0435=")]
  public void DarkSourceColorsOkFieldNameSeparatelyFromEqualsAndValue(string line, string token)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    int start = line.IndexOf(token, StringComparison.Ordinal);
    for (int i = start; i < start + token.Length; i++)
    {
      if (line[i] == '=')
        Assert.Equal("ChainDelimiter", colors[i]);
      else if (!char.IsWhiteSpace(line[i]))
        Assert.Equal("OkParam", colors[i]);
    }
    Assert.DoesNotContain("OkParam", colors.Skip(start + token.Length));
  }

  [Theory]
  [InlineData("30 \u0420\u041c X1==XS1=1.1.1")]
  [InlineData("80 \u041f\u0420 R=3.3 \u043a\u041e\u043c *X2/1,X1/21*")]
  [InlineData("40 \u0426\u0423 X=1")]
  public void DarkSourceUsesDelimiterColorForEquals(string line)
  {
    var colors = Colors(Load("Dark", "PK"), line);
    for (int i = 0; i < line.Length; i++)
      if (line[i] == '=')
        Assert.Equal("ChainDelimiter", colors[i]);
  }

  [Fact]
  public void DarkSourceHighlightsOkDescriptionsOnHeaderAndFieldLines()
  {
    var doc = new TextDocument("10 \u041e\u041a CT6737.000.000 * \u0422\u0415\u0421\u0422\n    \u041a\u0414=CT6737.000.000\u0420\u042d * \u0438\u0437\u043c.00 { = }\n30 \u0420\u041c X1=1.1.1");
    using var highlighter = new DocumentHighlighter(doc, Load("Dark", "PK"));
    for (int i = 1; i <= 2; i++)
    {
      var sections = highlighter.HighlightLine(i).Sections;
      Assert.Contains(sections, x => x.Color.Name == "CommandText" && doc.GetText(x.Offset, x.Length).TrimStart('*').Trim() == (i == 1 ? "\u0422\u0415\u0421\u0422" : "\u0438\u0437\u043c.00"));
      Assert.DoesNotContain(sections, x => doc.GetText(x.Offset, x.Length).Contains("CT6737"));
      Assert.Contains(sections, x => x.Color.Name == "ChainDelimiter" && doc.GetText(x.Offset, x.Length) == "*");
    }
    Assert.Contains(highlighter.HighlightLine(2).Sections, x => x.Color.Name == "Comment");
    Assert.DoesNotContain(highlighter.HighlightLine(3).Sections, x => x.Color.Name == "CommandText");
  }

  [Theory]
  [InlineData("Comment", "#FF008000")]
  [InlineData("Mnemonic", "#FF2B91AF")]
  [InlineData("CommandNumber", "#FF0013FF")]
  [InlineData("Time", "#FF74531F")]
  [InlineData("Resistance", "#FF74531F")]
  [InlineData("Voltage", "#FF74531F")]
  [InlineData("VshParameter", "#FF74531F")]
  [InlineData("VoltageOptions", "#FF886E4C")]
  [InlineData("ChainPoint", "#FF1F377F")]
  [InlineData("ChainDelimiter", "#FF1F377F")]
  [InlineData("RmObjectAddress", "#FF1F377F")]
  [InlineData("OkParam", "#FF1F377F")]
  [InlineData("CommandText", "#FF841111")]
  public void LightSourceProgramUsesChosenPalette(string token, string expected)
  {
    var color = Load("Light", "PK").GetNamedColor(token);
    Assert.NotNull(color?.Foreground);
    Assert.Equal(expected, color!.Foreground.GetColor(null)?.ToString());
  }

  [Theory]
  [InlineData("31 \u0412\u0428 2\u0428", "2\u0428", "VshParameter")]
  [InlineData("30 \u0420\u041c X1=1.1.1", "X1", "RmObjectAddress")]
  [InlineData("80 \u042d\u0422 0.01<\u041e\u043c<0.15, 0.15\u041e\u043c *X1/1,X2/1*", "X1/1", "ChainPoint")]
  [InlineData("80 \u042d\u0422 0.01<\u041e\u043c<0.15, 0.15\u041e\u043c *X1/1,X2/1*", "0.15\u041e\u043c", "Resistance")]
  [InlineData("10 \u041e\u041a CT.000 * Example", "Example", "CommandText")]
  [InlineData("20 \u0421\u041f Example", "Example", "CommandText")]
  [InlineData("40 \u0426\u0423 Example", "Example", "CommandText")]
  public void LightSourceUsesSameTokenRulesAsDark(string line, string token, string expected)
  {
    var colors = Colors(Load("Light", "PK"), line);
    int start = line.IndexOf(token, StringComparison.Ordinal);
    Assert.All(colors.Skip(start).Take(token.Length), color => Assert.Equal(expected, color));
  }

  [Theory]
  [InlineData("Dark", "ЦУ")]
  [InlineData("Light", "ЦУ")]
  [InlineData("Dark", "СП")]
  [InlineData("Light", "СП")]
  public void SourceJumpEndsTextSpanAndHighlightsCommandAndLabels(string theme, string previous)
  {
    var document = new TextDocument($"80 {previous} Текст БП 999\n125 БП 80 310 {{ БП 777 }}\n310 КЦ");
    using var highlighter = new DocumentHighlighter(document, Load(theme, "PK"));

    Assert.Contains(highlighter.HighlightLine(1).Sections, section => section.Color.Name == "CommandText");
    var jump = highlighter.HighlightLine(2).Sections;
    Assert.DoesNotContain(jump, section => section.Color.Name == "CommandText");
    Assert.Equal(new[] { "125", "80", "310" }, jump.Where(s => s.Color.Name == "CommandNumber")
      .Select(s => document.GetText(s.Offset, s.Length)));
    Assert.Equal("БП", document.GetText(Assert.Single(jump.Where(s => s.Color.Name == "Mnemonic")).Offset, 2));
    Assert.Contains(jump, section => section.Color.Name == "Comment");
    Assert.Contains(highlighter.HighlightLine(3).Sections, section => section.Color.Name == "Mnemonic");
  }

  [Theory]
  [InlineData("Dark", "PK")]
  [InlineData("Light", "PK")]
  [InlineData("Dark", "OPKW")]
  [InlineData("Light", "OPKW")]
  public void JumpUsesCommandNumberColorsForItsTarget(string theme, string type)
  {
    const string line = "125 БП 310";
    var colors = Colors(Load(theme, type), line);
    Assert.All(colors.Take(3), color => Assert.Equal("CommandNumber", color));
    Assert.All(colors.Skip(4).Take(2), color => Assert.Equal("Mnemonic", color));
    Assert.All(colors.Skip(7), color => Assert.Equal("CommandNumber", color));
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void SourceJumpHighlightsTargetOnContinuationLine(string theme)
  {
    var document = new TextDocument("125 бп\n    310\n400 КЦ");
    using var highlighter = new DocumentHighlighter(document, Load(theme, "PK"));
    var target = Assert.Single(highlighter.HighlightLine(2).Sections);
    Assert.Equal("CommandNumber", target.Color.Name);
    Assert.Equal("310", document.GetText(target.Offset, target.Length));
  }

  [Theory]
  [InlineData("Dark", "ЦУ")]
  [InlineData("Light", "ЦУ")]
  [InlineData("Dark", "СП")]
  [InlineData("Light", "СП")]
  public void SourceColorsOnlyPairedQuotationAndResumesCommandText(string theme, string mnemonic)
  {
    const string quoted = "\"не норма = ^40\"";
    const string apostrophes = "'Блок \"ABC\"'";
    var line = $"80 {mnemonic} При изменении {quoted} {apostrophes} проверить";
    var colors = Colors(Load(theme, "PK"), line);

    foreach (var token in new[] { quoted, apostrophes })
      Assert.All(colors.Skip(line.IndexOf(token, StringComparison.Ordinal)).Take(token.Length),
        color => Assert.Equal("Comment", color));

    Assert.Equal("CommandText", colors[line.IndexOf("При", StringComparison.Ordinal)]);
    Assert.Equal("CommandText", colors[^1]);
    Assert.Equal("Mnemonic", colors[3]);
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void SourceDoesNotCarryAnUnpairedQuoteOntoTheNextLine(string theme)
  {
    var doc = new TextDocument("80 ЦУ Кавычка \" без пары\n    Текст ' без пары\n125 БП 310");
    using var highlighter = new DocumentHighlighter(doc, Load(theme, "PK"));

    for (int i = 1; i <= 2; i++)
      Assert.DoesNotContain(highlighter.HighlightLine(i).Sections, section => section.Color.Name == "Comment");

    var jump = highlighter.HighlightLine(3).Sections;
    Assert.Contains(jump, section => section.Color.Name == "Mnemonic");
    Assert.DoesNotContain(jump, section => section.Color.Name == "CommandText");
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void SourceColorsQuotedAnnotationsWithinPointChains(string theme)
  {
    const string line = "20 ПР *1-100 \"Цепь 1\" *101-200 'Блок \"ABC\". Цепь 2' *";
    var colors = Colors(Load(theme, "PK"), line);

    foreach (var token in new[] { "\"Цепь 1\"", "'Блок \"ABC\". Цепь 2'" })
      Assert.All(colors.Skip(line.IndexOf(token, StringComparison.Ordinal)).Take(token.Length),
        color => Assert.Equal("Comment", color));

    foreach (var token in new[] { "1-100", "101-200" })
      Assert.Equal("ChainPoint", colors[line.IndexOf(token, StringComparison.Ordinal)]);
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void TranslatedDocumentSharesSourceColorsAndKeepsMetadataNeutral(string theme)
  {
    var pk = Load(theme, "PK");
    var opkw = Load(theme, "OPKW");
    foreach (var role in new[] { "CommandNumber", "Mnemonic", "CommandText", "Comment",
      "Resistance", "Voltage", "VoltageOptions", "Time", "ChainPoint", "ChainDelimiter", "RmObjectAddress" })
    {
      Assert.Equal(pk.GetNamedColor(role).Foreground.GetColor(null), opkw.GetNamedColor(role).Foreground.GetColor(null));
    }

    var document = new TextDocument(
      "40 ЦУ\n\tТип сообщения: Information\n\tТекст сообщения:\n\t\tПодключить кабель 100 В!\n\tКомментарии:\n\t\t{ проверка }\n\t\tКомментарий без скобок\n\n80 ЭТ\n\tВерхний порог сопротивления: 0.15 Ом\n\tПроверяемые точки:\n\t\t1. *К1/11[1.6.111],К1/12[1.6.112]#К1/13[1.6.113]\n\n90 РМ\n\tК1/11 = 1.6.111(1.7.111)");
    using var h = new DocumentHighlighter(document, opkw);
    AssertToken(1, "40", "CommandNumber");
    AssertToken(1, "ЦУ", "Mnemonic");
    AssertToken(2, "Тип сообщения: Information", null);
    AssertToken(3, "Текст сообщения:", null);
    AssertToken(4, "Подключить кабель 100 В!", "CommandText");
    AssertToken(5, "Комментарии:", null);
    AssertToken(6, "{ проверка }", "Comment");
    AssertToken(7, "Комментарий без скобок", "Comment");
    AssertToken(9, "ЭТ", "Mnemonic");
    AssertToken(10, "Верхний порог сопротивления:", null);
    AssertToken(10, "0.15 Ом", "Resistance");
    AssertToken(11, "Проверяемые точки:", null);
    AssertToken(12, "1. ", null);
    AssertToken(12, "*", "ChainDelimiter");
    AssertToken(12, "К1/11", "ChainPoint");
    AssertToken(12, "К1/12", "ChainPoint");
    AssertToken(12, "К1/13", "ChainPoint");
    AssertToken(12, "#", "ChainDelimiter");
    AssertToken(12, "[1.6.111]", null);
    AssertToken(15, "К1/11", "RmObjectAddress");
    AssertToken(15, "=", "ChainDelimiter");
    AssertToken(15, "1.6.111(1.7.111)", null);

    void AssertToken(int line, string token, string? role)
    {
      var text = document.GetText(document.GetLineByNumber(line));
      int start = document.GetLineByNumber(line).Offset + text.IndexOf(token, StringComparison.Ordinal);
      Assert.Contains(token, text);
      var sections = h.HighlightLine(line).Sections;
      foreach (int offset in Enumerable.Range(start, token.Length))
        Assert.Equal(role, sections.LastOrDefault(s => s.Offset <= offset && offset < s.Offset + s.Length)?.Color.Name);
    }
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void TranslatedCommandKeysUseMnemonicColorWithoutColoringTheCaption(string theme)
  {
    const string caption = "\tКлючи команды: ";
    var keys = Enum.GetNames<Ask.Core.Shared.Metadata.Enums.TranslationEnums.AlgorithmKey>();
    var definition = Load(theme, "OPKW");
    var line = caption + string.Join(", ", keys);
    var colors = Colors(definition, line);
    Assert.All(colors.Take(caption.Length), color => Assert.Null(color));

    int offset = caption.Length;
    foreach (var key in keys)
    {
      Assert.All(colors.Skip(offset).Take(key.Length), color => Assert.Equal("Mnemonic", color));
      offset += key.Length;
      Assert.All(colors.Skip(offset).Take(2), color => Assert.Null(color));
      offset += 2;
    }

    Assert.Equal("Mnemonic", Colors(definition, "40 ЦУ Д")[^1]);
    Assert.Null(Colors(definition, "\tОписание: ЗР")[^1]);
  }

  [Theory]
  [InlineData("Dark", "∞ Ом")]
  [InlineData("Light", "∞ Ом")]
  [InlineData("Dark", "∞\u00A0Ом")]
  [InlineData("Light", "∞\u00A0Ом")]
  public void TranslatedInfiniteResistanceLimitUsesTheSameColorAsANumber(string theme, string limit)
  {
    const string caption = "\tВерхний порог сопротивления: ";
    var colors = Colors(Load(theme, "OPKW"), caption + limit);
    Assert.All(colors.Take(caption.Length), color => Assert.Null(color));
    Assert.All(colors.Skip(caption.Length), color => Assert.Equal("Resistance", color));
  }

  [Theory]
  [InlineData("Dark", "98<R<104")]
  [InlineData("Light", "98<R<104")]
  [InlineData("Dark", "0,5 Ом < R < 1.25 Ом")]
  [InlineData("Light", "0,5 Ом < Р < 1.25 Ом")]
  public void SourceResistanceRangeWithRUsesResistanceColor(string theme, string range)
  {
    const string prefix = "250 ПР ЗР ";
    var line = prefix + range + " *К1/35,К1/40*";
    var definition = Load(theme, "PK");
    var colors = Colors(definition, line);
    Assert.All(colors.Skip(prefix.Length).Take(range.Length), color => Assert.Equal("Resistance", color));
    Assert.Equal("ChainDelimiter", colors[line.IndexOf('*')]);
    Assert.Equal("ChainPoint", colors[line.IndexOf("К1/35", StringComparison.Ordinal)]);
    Assert.Equal("CommandText", Colors(definition, "40 ЦУ Проверить " + range)[^1]);
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void TranslatedOkAndSpUseSourceTextAndDelimiterRoles(string theme)
  {
    var document = new TextDocument(
      "10 ОК СТ6737.000.000 * ТЕСТ РЕЖИМОВ КОНТРОЛЯ\n" +
      "\tКД=СТ6737.000.000РЭ * изм.00 { комментарий }\n" +
      "20 СП ВСЕГО КАБЕЛЕЙ\n\tСТ6700.108.000\n\tНаборы резисторов: НР-1\n" +
      "30 РМ\n\tК1/11 = 1.6.111\n40 ЦУ\n\tТип сообщения: Information");
    using var h = new DocumentHighlighter(document, Load(theme, "OPKW"));

    AssertRole(1, "10", "CommandNumber");
    AssertRole(1, "ОК", "Mnemonic");
    AssertRole(1, "СТ6737.000.000", null);
    AssertRole(1, "*", "ChainDelimiter");
    AssertRole(1, "ТЕСТ РЕЖИМОВ КОНТРОЛЯ", "CommandText");
    AssertRole(2, "КД", "OkParam");
    AssertRole(2, "=", "ChainDelimiter");
    AssertRole(2, "*", "ChainDelimiter");
    AssertRole(2, "изм.00", "CommandText");
    AssertRole(2, "{ комментарий }", "Comment");
    AssertRole(3, "СП", "Mnemonic");
    AssertRole(3, "ВСЕГО КАБЕЛЕЙ", "CommandText");
    AssertRole(4, "СТ6700.108.000", "CommandText");
    AssertRole(5, "Наборы резисторов: НР-1", "CommandText");
    AssertRole(6, "РМ", "Mnemonic");
    AssertRole(7, "1.6.111", null);
    AssertRole(9, "Тип сообщения: Information", null);

    void AssertRole(int lineNumber, string token, string? role)
    {
      var line = document.GetLineByNumber(lineNumber);
      var text = document.GetText(line);
      int index = text.IndexOf(token, StringComparison.Ordinal);
      Assert.True(index >= 0);
      var sections = h.HighlightLine(lineNumber).Sections;
      for (int offset = line.Offset + index; offset < line.Offset + index + token.Length; offset++)
        Assert.Equal(role, sections.LastOrDefault(s => s.Offset <= offset && offset < s.Offset + s.Length)?.Color.Name);
    }
  }

  [Theory]
  [InlineData("Dark", "PK")]
  [InlineData("Light", "PK")]
  [InlineData("Dark", "OPKW")]
  [InlineData("Light", "OPKW")]
  public void HighlightsJumpTargetsTimesAndResistanceSyntax(string theme, string type)
  {
    var definition = Load(theme, type);

    foreach (var (prefix, target, suffix) in new[]
    {
      ("60 УП ", "70", " // комментарий 80"),
      ("\t60 \tуп\t", "+070", " { комментарий 80 }"),
    })
      AssertToken(prefix, target, suffix, "CommandNumber");

    if (type == "PK")
    {
      var jump = new TextDocument("60 УП\n\t070 // 80\n90 КЦ");
      using var highlighter = new DocumentHighlighter(jump, definition);
      var target = Assert.Single(highlighter.HighlightLine(2).Sections, s => s.Color.Name == "CommandNumber");
      Assert.Equal("070", jump.GetText(target.Offset, target.Length));
      AssertToken("40 ЦУ Проверка ", "R<10 Ом", "", "CommandText");
      AssertToken("40 ПР ", "\"1с\"", "", "Comment");
    }

    foreach (var value in new[] { "1с", "1 с", "1\tС", "0,5с", "0.5 c", "200мс", "200 МС", "200мc", "200ms", "200 MS" })
    {
      AssertToken("65 ПИ 100В,", value, "", "Time");
      AssertToken("\tВремя выдержки: ", value, "", "Time");
    }

    foreach (var value in new[]
    {
      "R<10 Ом", "R > 20МОм", "R<=10Ом", "Р ≥ 2,5 кОм", "10 Ом > R",
      "10Ом<=Р", "98<R<104", "98 Ом < R < 104 Ом", "0,1<Ом<2", "0,1 ≤ Ом < 2",
      "Ом<40", "кОм >= 10", "15<Ом", "20 ≤ МОм", "94 < кОм < 106", "1<нФ<2"
    })
      AssertToken("40 ПР ", value, "", "Resistance");

    AssertToken("40 ПР ", "Р", " = 20 Ом", "Resistance");
    AssertToken("40 ПР Р ", "=", " 20 Ом", "ChainDelimiter");
    AssertToken("40 ПР Р = ", "20 Ом", "", "Resistance");
    AssertToken("40 ПР ", "X1с", "", null);

    void AssertToken(string prefix, string token, string suffix, string? role)
    {
      var colors = Colors(definition, prefix + token + suffix);
      Assert.True(colors.Skip(prefix.Length).Take(token.Length).All(color => color == role),
        $"{theme}/{type}: {prefix}[{token}]{suffix}: expected {role}, got {string.Join(",", colors.Skip(prefix.Length).Take(token.Length))}");
    }
  }

  [Theory]
  [InlineData("Dark")]
  [InlineData("Light")]
  public void VshOutputHighlightsHeaderAndAssignedPairInBothThemes(string theme)
  {
    var definition = Load(theme, "OPKW");
    var header = Colors(definition, "40 ВШ");
    Assert.Equal("CommandNumber", header[0]);
    Assert.Equal("CommandNumber", header[1]);
    Assert.Equal("Mnemonic", header[3]);
    Assert.Equal("Mnemonic", header[4]);
    const string line = "      Модуль 1.1 (1.6): А2В2";
    var colors = Colors(definition, line);
    Assert.All(colors.Take(line.IndexOf("А2В2", StringComparison.Ordinal)), color => Assert.Null(color));
    Assert.All(colors.TakeLast(4), color => Assert.Equal("VshParameter", color));
    Assert.Equal("Voltage", Colors(definition, "   Напряжение: 40 В")[15]);
    const string invalidModule = "      Модуль 1.6: А2В2 ! VSH006: Указан в РМ; разрешён только модуль 1.5.";
    Assert.All(Colors(definition, invalidModule), color => Assert.Equal("ErrorLine", color));
  }

  private static IHighlightingDefinition Load(string theme, string type)
  {
    var assembly = typeof(TextEditorUI).Assembly;
    using var resources = new ResourceReader(assembly.GetManifestResourceStream("Ask.UI.g.resources")!);
    var key = $"resources/assets/syntaxhighlighting/{theme}/MKI_{type}.xshd".ToLowerInvariant();
    var entries = resources.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value);
    using var stream = Assert.IsAssignableFrom<Stream>(entries[key]);
    using var source = type == "OPKW"
      ? Assert.IsAssignableFrom<Stream>(entries[key.Replace("mki_opkw.xshd", "mki_pk.xshd")])
      : null;
    using var withPalette = source is null ? null : SyntaxHighlightingResources.UseSourcePalette(stream, source);
    using var xml = XmlReader.Create(withPalette ?? stream);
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
