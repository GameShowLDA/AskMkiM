using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Config.Base;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser.Formatter;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser;
using Ask.Engine.ControlCommandAnalyser.Parser.Rm;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;
using Ask.Engine.ControlCommandAnalyser.RmTranslation.Translation;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Rm;

public class RmCommandParserTests : IDisposable
{
  private readonly RmCommandParser parser = new(() => Array.Empty<LegacyRelaySwitchModuleInfo>());

  public RmCommandParserTests()
  {
    ExecutionConfig.SetLegacyCompatibilityMode(false);
    LegacyCompatibilityMapper.SetCompatibilityPointsMap(new());
  }

  [Fact]
  public void Parse_WithMachinePointEnumeration_KeepsTheContactPairs()
  {
    var model = ParseLines(
      "30 РМ X1/1=1.6.1",
      "    K6/1-2 =1.6.[25,31] // comment");

    AssertErrorCodes(model);
    Assert.Equal("1.6.25", model.PointsMap["K6/1"]);
    Assert.Equal("1.6.31", model.PointsMap["K6/2"]);
  }

  [Fact]
  public void Parse_WithScreenshotBracketLists_ResolvesPointsWithoutRewritingSource()
  {
    const string spacedLine = "      s1/[K,L  ] =1.1.87-88";
    var model = ParseLines(
      "30 \u0420\u041c s1/[A,B,C] =1.1.78-80",
      "      s1/[D,E,F] =1.1.81-83",
      "      s1/[G,H,J] =1.1.84-86",
      spacedLine);

    AssertErrorCodes(model);
    Assert.Equal(11, model.PointsMap.Count);
    Assert.True(model.TryGetAddressByKey("s1/K", out var first));
    Assert.True(model.TryGetAddressByKey("s1/L", out var last));
    Assert.Equal("1.1.87", first);
    Assert.Equal("1.1.88", last);
    Assert.Contains("s1/[K,L  ]", model.PointsSourse);

    var (scheme, errors) = PointParser.ParsePoints(
      "*s1/A,s1/B*s1/C,s1/D*s1/E,s1/F*s1/G,s1/H*s1/J,s1/K*s1/K,s1/L*",
      new PrCommandModel(), model);
    Assert.Empty(errors);
    Assert.NotNull(scheme);
    var chains = scheme.GroupModels.SelectMany(group => group.ChainModels).ToArray();
    Assert.Equal(6, chains.Length);
    Assert.Equal(new[] { "1.1.87", "1.1.88" }, chains[^1].PointModels.Select(point => point.ToString()));
  }

  [Fact(DisplayName = "РМ парсер команд: простая точка ОК сопоставляется с точкой АСК")]
  public void Parse_WithFlatExpression_FillsPointsMap()
  {
    var model = ParseLines("30 РМ X1/1=1.2.1");

    AssertErrorCodes(model);
    Assert.Single(model.PointsMap);
    Assert.Equal("1.2.1", model.PointsMap["X1/1"]);
    Assert.Empty(model.SynonymMap);
    Assert.Single(model.Pairs);
  }

  [Fact(DisplayName = "РМ парсер команд: синонимы сохраняются отдельно и используются при поиске адреса")]
  public void Parse_WithSynonymExpression_FillsSynonymMap()
  {
    var model = ParseLines("30 РМ X1/1==S1=1.2.1");

    AssertErrorCodes(model);
    Assert.Equal("1.2.1", model.PointsMap["X1/1"]);
    Assert.Equal("1.2.1", model.SynonymMap["S1"]);
    Assert.True(model.TryGetAddressByKey("S1", out var address));
    Assert.Equal("1.2.1", address);
    Assert.Single(model.GetAllDestinationPoints());
  }

  [Fact(DisplayName = "РМ парсер команд: нумерованные части разбираются в модель")]
  public void Parse_WithNumberedParts_FillsPartsAndPairs()
  {
    var model = ParseLines(
      "30 РМ",
      "* Ч=1",
      "X1/1==S1=1.2.1",
      "*",
      "Ч=2",
      "X2/1=1.4.1",
      "*");

    AssertErrorCodes(model);
    Assert.Equal(2, model.Parts.Count);
    Assert.Equal(new int?[] { 1, 2 }, model.Parts.Select(part => part.PartNumber).ToArray());
    Assert.Equal(new[] { "X1/1", "X2/1" }, model.Pairs.Select(pair => pair.OkPoint).ToArray());
    Assert.Equal(1, model.Pairs[0].PartNumber);
    Assert.Equal(2, model.Pairs[1].PartNumber);
    Assert.Equal("1.2.1", model.SynonymMap["S1"]);
  }

  [Fact(DisplayName = "РМ парсер команд: полное тело команды сохраняется в источнике точек")]
  public void Parse_WithSeveralBodyLines_KeepsFullSource()
  {
    var model = ParseLines(
      "30 РМ X1/1=1.2.1",
      "X2/1=1.4.1");

    AssertErrorCodes(model);
    Assert.Contains("X1/1=1.2.1", model.PointsSourse);
    Assert.Contains("X2/1=1.4.1", model.PointsSourse);
  }

  [Fact(DisplayName = "РМ парсер команд: ошибка машинного диапазона сохраняет точный исходный фрагмент")]
  public void Parse_WithInvalidMachineRange_SelectsMachineExpression()
  {
    var model = ParseLines("30 РМ К1/1-100=1.8.101-1.6.200");

    var error = Assert.Single(model.Errors);
    Assert.Equal("1.8.101-1.6.200", error.SourceFragment);
    Assert.DoesNotContain("InvalidRange", error.Description);
  }

  [Fact(DisplayName = "РМ парсер команд: разные длины диапазонов сохраняют диапазон ОК как исходный фрагмент")]
  public void Parse_WithRangeLengthMismatch_SelectsObjectExpression()
  {
    var model = ParseLines("30 РМ К1/1-102=1.8.101-200");

    var error = Assert.Single(model.Errors);
    Assert.Equal("К1/1-102", error.SourceFragment);
    Assert.DoesNotContain("RangeLengthMismatch", error.Description);
  }

  [Fact(DisplayName = "РМ парсер команд: диапазоны разворачиваются в словари модели")]
  public void Parse_WithExpandedExpression_FillsAllMapsInOrder()
  {
    var model = ParseLines("30 РМ A1-A3==S1-S3=1.2.1-1.2.3");

    AssertErrorCodes(model);
    Assert.Equal(new[] { "A1", "A2", "A3" }, model.PointsMap.Keys.ToArray());
    Assert.Equal(new[] { "S1", "S2", "S3" }, model.SynonymMap.Keys.ToArray());
    Assert.Equal(new[] { "1.2.1", "1.2.2", "1.2.3" }, model.PointsMap.Values.ToArray());
  }

  [Fact(DisplayName = "РМ и ПР: кириллическое перечисление контактов в скобках доступно как латинские точки")]
  public void Parse_WithBracketedCyrillicContacts_ProvidesPointsForPrLookup()
  {
    var model = ParseLines("30 РМ s2/[А,В,С]=1.2.74-76");

    AssertErrorCodes(model);
    Assert.Equal(3, model.PointsMap.Count);
    Assert.True(model.TryGetAddressByKey("s2/A", out var first));
    Assert.True(model.TryGetAddressByKey("s2/B", out var second));
    Assert.True(model.TryGetAddressByKey("s2/C", out var third));
    Assert.Equal("1.2.74", first);
    Assert.Equal("1.2.75", second);
    Assert.Equal("1.2.76", third);
  }

  [Fact(DisplayName = "РМ: отрицательный шаг после пробела уменьшает координату точки")]
  public void Parse_WithSeparatedNegativeStep_ExpandsDescendingCoordinate()
  {
    var model = ParseLines("30 РМ С7/2-1 (-1) =1.3.59-60");

    AssertErrorCodes(model);
    Assert.Equal(new[] { "С7/2", "С7/1" }, model.PointsMap.Keys.ToArray());
    Assert.Equal(new[] { "1.3.59", "1.3.60" }, model.PointsMap.Values.ToArray());
  }

  [Fact(DisplayName = "РМ: пробел перед концом машинного диапазона не разрывает сопоставление")]
  public void Parse_WithSeparatedMachineRangeEnd_ExpandsMachineAddresses()
  {
    var model = ParseLines("30 РМ Х1/1-45=1.2.1 -45");

    AssertErrorCodes(model);
    Assert.Equal(45, model.PointsMap.Count);
    Assert.Equal("1.2.1", model.PointsMap["Х1/1"]);
    Assert.Equal("1.2.45", model.PointsMap["Х1/45"]);
  }

  [Fact(DisplayName = "РМ парсер команд: дублирование точки ОК даёт ошибку")]
  public void Parse_WithDuplicateOkPoint_AddsErrorAndKeepsFirstMapping()
  {
    var model = ParseLines(
      "30 РМ X1/1=1.2.1",
      "X1/1=1.2.2");

    AssertErrorCodes(model, ErrorCode.Rm_CannotParseExpression);
    Assert.Single(model.PointsMap);
    Assert.Equal("1.2.1", model.PointsMap["X1/1"]);
  }

  [Fact(DisplayName = "РМ парсер команд: дублирование синонима даёт ошибку")]
  public void Parse_WithDuplicateSynonym_AddsError()
  {
    var model = ParseLines(
      "30 РМ X1/1==S1=1.2.1",
      "X2/1==S1=1.2.2");

    AssertErrorCodes(model, ErrorCode.Rm_CannotParseExpression);
    Assert.Equal("1.2.1", model.SynonymMap["S1"]);
    Assert.Equal(2, model.PointsMap.Count);
  }

  [Fact(DisplayName = "РМ парсер команд: пост-анализатор не дублирует объединённую ошибку машинного диапазона")]
  public void Parse_WithDuplicateMachineRange_PostAnalyzerDoesNotDuplicateErrors()
  {
    var rm = ParseLines(
      "30 РМ X1/1-5=1.1.1-5 X2/1-5=1.1.3-7");
    var semanticError = Assert.Single(rm.Errors);
    Assert.Contains("1.1.3-1.1.5", semanticError.Description);
    var models = new List<BaseCommandModel>
    {
      new OkCommandModel { CommandNumber = "10", StartLineNumber = 10 },
      rm,
      new KscCommandModel { CommandNumber = "40", StartLineNumber = 40 }
    };

    CommandPostAnalyzer.Analyze(models);

    Assert.DoesNotContain(
      rm.Errors,
      error => error.Code == ErrorCode.Gen_DuplicateDestination);
    Assert.Single(rm.Errors);
  }

  [Fact(DisplayName = "РМ парсер команд: некорректный формат точки АСК даёт ошибку")]
  public void Parse_WithInvalidAskPoint_AddsErrorAndDoesNotMapPair()
  {
    var model = ParseLines("30 РМ X1/1=bad");

    AssertErrorCodes(model, ErrorCode.Rm_CannotParseExpression);
    Assert.Empty(model.PointsMap);
    Assert.Empty(model.Pairs);
  }

  [Fact(DisplayName = "РМ парсер команд: отсутствие номера части после разделителя даёт ошибку")]
  public void Parse_WithPartSeparatorWithoutNumber_AddsError()
  {
    var model = ParseLines(
      "30 РМ",
      "*",
      "X1/1=1.2.1",
      "*");

    AssertErrorCodes(model, ErrorCode.Rm_CannotParseExpression);
    Assert.Equal("1.2.1", model.PointsMap["X1/1"]);
  }

  [Fact(DisplayName = "РМ форматтер: части и синонимы сохраняются при форматировании")]
  public void Format_WithPartsAndSynonyms_OutputsStructuredCommand()
  {
    var model = ParseLines(
      "30 РМ",
      "* Ч=1",
      "X1/1==S1=1.2.1",
      "*",
      "Ч=2",
      "X2/1=1.4.1");

    AssertErrorCodes(model);
    var lines = new RmCommandFormatter().Format(model).ToArray();

    Assert.Contains("30 РМ", lines);
    Assert.Contains("\t* Ч=1", lines);
    Assert.Contains("\tX1/1 == S1 = 1.2.1", lines);
    Assert.Contains("\t* Ч=2", lines);
    Assert.Contains("\tX2/1 = 1.4.1", lines);
  }

  [Fact(DisplayName = "РМ форматтер: в режиме совместимости выводит старый и реальный адрес")]
  public void Format_WithLegacyCompatibilityMode_OutputsLegacyAndRealAddress()
  {
    ExecutionConfig.SetLegacyCompatibilityMode(true);
    var model = new RmCommandModel
    {
      CommandNumber = "10",
      Pairs =
      {
        new RmPairModel
        {
          OkPoint = "хр1/1",
          AskInput = "1.2.1",
          LegacyAskInput = "1.1.1"
        }
      },
      PointsMap =
      {
        ["хр1/1"] = "1.2.1"
      }
    };
    model.Parts.Add(new RmPartModel { Pairs = { model.Pairs[0] } });

    var lines = new RmCommandFormatter().Format(model).ToArray();

    Assert.Contains("\tхр1/1 = 1.1.1(1.2.1)", lines);
  }

  [Fact(DisplayName = "РМ парсер: режим совместимости сохраняет преобразованную точку и обратное соответствие")]
  public void Parse_WithLegacyCompatibilityMode_SavesMappedPointAndReverseMapping()
  {
    ExecutionConfig.SetLegacyCompatibilityMode(true);
    var legacyParser = new RmCommandParser(() => new[]
    {
      new LegacyRelaySwitchModuleInfo(2, 350, 1),
      new LegacyRelaySwitchModuleInfo(4, 350, 1)
    });

    var model = Assert.IsType<RmCommandModel>(legacyParser.Parse(
      "30",
      "РМ",
      30,
      new List<string> { "30 РМ X1/1=1.1.1" }));

    AssertErrorCodes(model);
    Assert.Equal("1.2.1", model.PointsMap["X1/1"]);
    Assert.Equal("1.1.1", LegacyCompatibilityMapper.GetCompatibilityPointByRealAddress("1.2.1"));
  }

  public void Dispose()
  {
    ExecutionConfig.SetLegacyCompatibilityMode(false);
  }

  private RmCommandModel ParseLines(params string[] lines)
  {
    return Assert.IsType<RmCommandModel>(parser.Parse("30", "РМ", 30, lines.ToList()));
  }

  private static void AssertErrorCodes(RmCommandModel model, params ErrorCode[] expectedCodes)
  {
    var actualCodes = model.Errors
      .Select(error => error.Code!.Value)
      .OrderBy(code => code.ToString())
      .ToArray();

    var expected = expectedCodes
      .OrderBy(code => code.ToString())
      .ToArray();

    Assert.Equal(expected, actualCodes);
  }
}
