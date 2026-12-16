using System.Collections;
using System.IO;
using System.Resources;
using System.Xml;
using Ask.UI.Controls.TextEditorControl;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace Ask.UI.UnitTests.Controls;

public sealed class FinalProtocolHighlightingTests
{
  [Theory]
  [InlineData("Dark", "#FF9CDCFE", "#FF4EC9B0")]
  [InlineData("Light", "#FF1F377F", "#FF2B91AF")]
  public void FinalReportColorsOnlySignatureLabelsAndActualValues(string theme, string signer, string caption)
  {
    using var resources = new ResourceReader(typeof(TextEditorUI).Assembly.GetManifestResourceStream("Ask.UI.g.resources")!);
    var key = $"resources/assets/syntaxhighlighting/{theme}/MKI_RESULT_PROTOCOL.xshd".ToLowerInvariant();
    using var stream = Assert.IsAssignableFrom<Stream>(Assert.Single(resources.Cast<DictionaryEntry>(), entry => (string)entry.Key == key).Value);
    using var xml = XmlReader.Create(stream);
    var highlighting = HighlightingLoader.Load(xml, HighlightingManager.Instance);
    Assert.Equal(signer, highlighting.GetNamedColor("FinalProtocolSigner")!.Foreground!.GetColor(null).ToString());
    Assert.Equal(caption, highlighting.GetNamedColor("FinalProtocolCaption")!.Foreground!.GetColor(null).ToString());

    foreach (var (line, label, value) in new (string, string?, string?)[]
    {
      ("  Исполнитель: ________________ / 123  ", "Исполнитель:", "123"),
      ("Представитель ОТК: __ / Иванов Иван Иванович", "Представитель ОТК:", "Иванов Иван Иванович"),
      ("\tПредставитель заказчика (ВП): __________ / Сидорова А. Б.\t", "Представитель заказчика (ВП):", "Сидорова А. Б."),
      ("Исполнитель: ______ /   ", "Исполнитель:", null),
      ("Исполнитель: ______ / / Иванов", "Исполнитель:", null),
      ("Исполнитель: ______ / Иванов/Петров", "Исполнитель:", null),
      ("Исполнитель: произвольный текст / Иванов", "Исполнитель:", null),
      ("Исполнитель: _____ Иванов", "Исполнитель:", null),
      ("Примечание Исполнитель: ______ / Иванов", null, null),
    })
    {
      var document = new TextDocument(line);
      using var highlighter = new DocumentHighlighter(document, highlighting);
      var sections = highlighter.HighlightLine(1).Sections;
      var labels = sections.Where(section => section.Color.Name == "FinalProtocolCaption").ToArray();
      if (label is null) Assert.Empty(labels);
      else
      {
        var section = Assert.Single(labels);
        Assert.Equal(label, document.GetText(section.Offset, section.Length));
        Assert.Equal(System.Windows.FontWeights.Bold, section.Color.FontWeight);
      }

      var values = sections.Where(section => section.Color.Name == "FinalProtocolSigner").ToArray();
      if (value is null) Assert.Empty(values);
      else
      {
        var section = Assert.Single(values);
        Assert.Equal(value, document.GetText(section.Offset, section.Length));
      }

      Assert.Equal((label == null ? 0 : 1) + (value == null ? 0 : 1), sections.Count);
    }
  }

  [Theory]
  [InlineData("Dark", "#FFFF756C", "#FF569CD6", "#FF4EC9B0", "#FF9CDCFE", "#FFFFD702", "#FFDCDCAA", "#FFA9B5C3")]
  [InlineData("Light", "#FFB3262D", "#FF0013FF", "#FF2B91AF", "#FF1F377F", "#FF1F377F", "#FF74531F", "#FF546780")]
  public void FinalReportColorsStructuredDiagnosticTokensWithoutChangingProse(
    string theme, string red, string number, string mnemonic, string point, string separator, string resistance, string docColor)
  {
    using var resources = new ResourceReader(typeof(TextEditorUI).Assembly.GetManifestResourceStream("Ask.UI.g.resources")!);
    var key = $"resources/assets/syntaxhighlighting/{theme}/MKI_RESULT_PROTOCOL.xshd".ToLowerInvariant();
    using var stream = Assert.IsAssignableFrom<Stream>(Assert.Single(resources.Cast<DictionaryEntry>(), entry => (string)entry.Key == key).Value);
    using var xml = XmlReader.Create(stream);
    var highlighting = HighlightingLoader.Load(xml, HighlightingManager.Instance);

    var document = new TextDocument(
      "ERR9 140 ЭТ: *Х1/c55 [1.3.11]**Х1/c6 [1.2.62]* д.б. 7<Ом<13,9: Rизм= 14,39 Ом [БРАК]\n"
      + "DOC 40 КС: *Ш2/7#Ш2/8=Ш2/9* R=0.15 кОм\n"
      + "DOC : запись без заголовка 15 МОм\n"
      + "  Rизм=14,39 Ом\n"
      + "Заключение: ссылка ERR9, [БРАК]\n"
      + "ERR1 110 ЭТ: Х1/a11[1.1.11],Х1/a52[1.1.52] д.б. 0,6<Ом<1: Rизм=0,549 Ом [БРАК]\n"
      + "DOC 40 ЦУ\n"
      + "DOC 40 ЦУ: Текст без подсветки\n"
      + "DOCument 40 ЦУ: Текст");
    using var highlighter = new DocumentHighlighter(document, highlighting);

    (string Text, string Name, string Color)[] Sections(int line) => highlighter.HighlightLine(line).Sections
      .Select(section => (document.GetText(section.Offset, section.Length), section.Color.Name,
        section.Color.Foreground!.GetColor(null).ToString()!)).ToArray();

    Assert.Equal(new[]
    {
      ("ERR9", "Error", red), ("140", "FinalDiagnosticNumber", number), ("ЭТ", "FinalDiagnosticMnemonic", mnemonic),
      ("*", "FinalDiagnosticSeparator", separator), ("Х1/c55 [1.3.11]", "FinalDiagnosticPoint", point),
      ("**", "FinalDiagnosticSeparator", separator), ("Х1/c6 [1.2.62]", "FinalDiagnosticPoint", point),
      ("*", "FinalDiagnosticSeparator", separator), ("7<Ом<13,9", "FinalDiagnosticResistance", resistance),
      ("=", "FinalDiagnosticSeparator", separator), ("14,39 Ом", "FinalDiagnosticResistance", resistance), ("[БРАК]", "Error", red),
    }, Sections(1));
    Assert.Equal(new[]
    {
      ("DOC", "FinalDiagnosticDoc", docColor), ("40", "FinalDiagnosticNumber", number), ("КС", "FinalDiagnosticMnemonic", mnemonic),
      ("*", "FinalDiagnosticSeparator", separator), ("Ш2/7", "FinalDiagnosticPoint", point),
      ("#", "FinalDiagnosticSeparator", separator), ("Ш2/8", "FinalDiagnosticPoint", point),
      ("=", "FinalDiagnosticSeparator", separator), ("Ш2/9", "FinalDiagnosticPoint", point),
      ("*", "FinalDiagnosticSeparator", separator), ("=", "FinalDiagnosticSeparator", separator), ("0.15 кОм", "FinalDiagnosticResistance", resistance),
    }, Sections(2));
    Assert.Equal(new[] { ("DOC", "FinalDiagnosticDoc", docColor), ("15 МОм", "FinalDiagnosticResistance", resistance) }, Sections(3));
    var unit = Assert.Single(Sections(4));
    Assert.Equal(("Ом", "MeasurementUnit"), (unit.Text, unit.Name));
    Assert.DoesNotContain(Sections(5), section => section.Text == "ERR9");
    Assert.Contains(Sections(5), section => section == ("[БРАК]", "Error", red));
    Assert.Equal(new[]
    {
      ("ERR1", "Error", red), ("110", "FinalDiagnosticNumber", number), ("ЭТ", "FinalDiagnosticMnemonic", mnemonic),
      ("Х1/a11[1.1.11]", "FinalDiagnosticPoint", point), ("Х1/a52[1.1.52]", "FinalDiagnosticPoint", point),
      ("0,6<Ом<1", "FinalDiagnosticResistance", resistance), ("=", "FinalDiagnosticSeparator", separator),
      ("0,549 Ом", "FinalDiagnosticResistance", resistance), ("[БРАК]", "Error", red),
    }, Sections(6));
    var docHeader = new[]
    {
      ("DOC", "FinalDiagnosticDoc", docColor), ("40", "FinalDiagnosticNumber", number), ("ЦУ", "FinalDiagnosticMnemonic", mnemonic),
    };
    Assert.Equal(docHeader, Sections(7));
    Assert.Equal(docHeader, Sections(8));
    Assert.Empty(Sections(9));
  }

  [Theory]
  [InlineData("Dark", "#FF4EC9B0", "#FFFFD702")]
  [InlineData("Light", "#FF2B91AF", "#FF1F377F")]
  public void FinalReportUsesAccentForRequestedTextOnly(string theme, string color, string timeColor)
  {
    using var resources = new ResourceReader(typeof(TextEditorUI).Assembly.GetManifestResourceStream("Ask.UI.g.resources")!);
    var key = $"resources/assets/syntaxhighlighting/{theme}/MKI_RESULT_PROTOCOL.xshd".ToLowerInvariant();
    var entry = Assert.Single(resources.Cast<DictionaryEntry>(), entry => (string)entry.Key == key);
    using var stream = Assert.IsAssignableFrom<Stream>(entry.Value);
    using var xml = XmlReader.Create(stream);
    var highlighting = HighlightingLoader.Load(xml, HighlightingManager.Instance);
    Assert.Equal(color, highlighting.GetNamedColor("FinalProtocolAccent")!.Foreground!.GetColor(null).ToString());

    Assert.Equal(color, highlighting.GetNamedColor("FinalProtocolCaption")!.Foreground!.GetColor(null).ToString());
    Assert.Equal(System.Windows.FontWeights.Bold, highlighting.GetNamedColor("FinalProtocolCaption")!.FontWeight);

    Assert.Equal(timeColor, highlighting.GetNamedColor("FinalProtocolTime")!.Foreground!.GetColor(null).ToString());

    foreach (var (line, expected) in new (string, string?)[]
    {
      ("Протокол(Холостой режим) от 15.12.2026", "Холостой режим"),
      ("проверки электромонтажа изделия ДКВГ.123 Зав.N 1", "ДКВГ.123 Зав.N 1"),
      ("проверки электрических параметров сборочной единицы ИЖУВ.010 Зав.N 7", "ИЖУВ.010 Зав.N 7"),
      ("Оборудование: система АСК-МКИ-М", "АСК-МКИ-М"),
      (@"Программа проверки: проверка.pkw (D:\Programs\проверка.pkw)", @"проверка.pkw (D:\Programs\проверка.pkw)"),
      ("Программа проверки: архив.pkw", "архив.pkw"),
      ("  Начало проверки: 15:12:43:75", "Начало проверки:"),
      ("  Завершение проверки: 15:13:43:75", "Завершение проверки:"),
      ("  Время выполнения: 00:01:00:00", "Время выполнения:"),
      ("Обрывов: не обнаружено", "не обнаружено"),
      ("Замыканий: не обнаружено  ", "не обнаружено"),
      ("Нарушений изоляции: не обнаружено", "не обнаружено"),
      ("Заключение: Выполнение протокола прервано", "Заключение:"),
      ("ERR1 40 КС: Обрыв [БРАК]", null),
      ("    Исполнитель: ________________ / Тест", "Исполнитель:"),
      ("Протокол \"Проверка\" от 15.12.2026", null),
      ("Нарушений изоляции: обнаружено", null),
    })
    {
      var document = new TextDocument(line);
      using var highlighter = new DocumentHighlighter(document, highlighting);
      var sections = highlighter.HighlightLine(1).Sections;
      var time = sections.Where(section => section.Color.Name == "FinalProtocolTime").ToArray();
      var expectedTime = line.TrimStart() switch
      {
        var s when s.StartsWith("Протокол(", StringComparison.Ordinal) => "15.12.2026",
        var s when s.StartsWith("Начало проверки:", StringComparison.Ordinal) => "15:12:43:75",
        var s when s.StartsWith("Завершение проверки:", StringComparison.Ordinal) => "15:13:43:75",
        var s when s.StartsWith("Время выполнения:", StringComparison.Ordinal) => "00:01:00:00",
        _ => null
      };
      if (expectedTime is null)
        Assert.Empty(time);
      else
      {
        var section = Assert.Single(time);
        Assert.Equal(expectedTime, document.GetText(section.Offset, section.Length));
      }

      var accent = sections.Where(section => section.Color.Name is "FinalProtocolAccent" or "FinalProtocolCaption").ToArray();
      if (expected is null)
        Assert.Empty(accent);
      else
      {
        var section = Assert.Single(accent);
        Assert.Equal(expected, document.GetText(section.Offset, section.Length));
      }
      if (line.StartsWith("ERR1", StringComparison.Ordinal))
        Assert.Contains(sections, section => section.Color.Name == "Error"
          && document.GetText(section.Offset, section.Length) == "[БРАК]");
      if (line.StartsWith("Протокол \"", StringComparison.Ordinal))
        Assert.Contains(sections, section => section.Color.Name == "ProtocolMain"
          && document.GetText(section.Offset, section.Length) == "Проверка");
    }
  }
}
