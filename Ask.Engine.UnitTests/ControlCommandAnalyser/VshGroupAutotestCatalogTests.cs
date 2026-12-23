using Ask.Engine.ControlCommandAnalyser.Testing;
using System.Text.Json;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

public sealed class VshGroupAutotestCatalogTests
{
  public static IEnumerable<object[]> Cases()
  {
    using var stream = typeof(VshGroupAutotestCatalogTests).Assembly
      .GetManifestResourceStream("Ask.Engine.UnitTests.ControlCommandAnalyser.VshGroupAutotestCases.json")!;
    return JsonSerializer.Deserialize<TranslationTestCase[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!
      .Select(item => new object[] { item });
  }

  [Theory]
  [MemberData(nameof(Cases))]
  public void NewVshCasesPassViaTheSameCatalogAsGraphicalAutotests(TranslationTestCase item)
  {
    var observed = TranslationTestCatalog.Run(item, command: "ВШ");
    Assert.True(observed.Status == TranslationTestStatus.Passed,
      $"{item.Name}: {observed.Error}; diagnostics = {JsonSerializer.Serialize(observed.Diagnostics)}, fields = {JsonSerializer.Serialize(observed.TextFields)}");
  }

  [Fact]
  public void ArchiveRoundTripKeepsProfileAndOldExpectations()
  {
    var items = Cases().Select(row => (TranslationTestCase)row[0]).ToArray();
    var old = new TranslationTestCase(Guid.NewGuid(), "Старый профиль", "10 ОК TEST\n30 РМ Х1/1=1.1.1\n40 ВШ 4Ш:1\n90 КЦ",
      [], ExpectedText: [new(1, "Метка", "40"), new(1, "Источник", "Программа"), new(1, "4Ш", "1")]);
    var directory = Directory.CreateTempSubdirectory("ask-vsh-catalog-");
    try
    {
      TranslationTestCatalog.Save(directory.FullName, "ВШ", [old, ..items]);
      var loaded = TranslationTestCatalog.Read(directory.FullName, "ВШ");
      Assert.Equal(items.Length + 1, loaded.Count);
      Assert.Null(loaded[0].VshProfile);
      Assert.Equal(old.ExpectedText, loaded[0].ExpectedText);
      Assert.All(loaded, item => Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(item, command: "ВШ").Status));
      var valid = loaded[1];
      var changed = valid with { ExpectedText = [..valid.ExpectedText!, new(1, "Лишний модуль", "А1В1")] };
      Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(changed, command: "ВШ").Status);
    }
    finally
    {
      directory.Delete(true);
    }
  }
}