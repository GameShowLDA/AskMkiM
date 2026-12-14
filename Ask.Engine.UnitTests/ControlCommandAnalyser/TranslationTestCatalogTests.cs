using Ask.Engine.ControlCommandAnalyser.Testing;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

public sealed class TranslationTestCatalogTests : IDisposable
{
  private readonly string _root = Directory.CreateTempSubdirectory("ask-apktt-").FullName;

  [Fact]
  public void PreservesSourceAndExpectationSeparatelyFromNormalArchives()
  {
    var test = new TranslationTestCase(Guid.NewGuid(), "Две метки", "125 БП 80 310",
      [new("Bp_MultipleTargetLabels", 1, false)]);
    TranslationTestCatalog.Save(_root, "БП", [test]);
    Assert.True(File.Exists(Path.Combine(_root, "БП.apktt")));
    Assert.False(File.Exists(Path.Combine(_root, "БП.apkw")));
    var actual = Assert.Single(TranslationTestCatalog.Read(_root, "БП"));
    Assert.Equal(test.Id, actual.Id);
    Assert.Equal(test.Source, actual.Source);
    Assert.Equal(test.Expected, actual.Expected);
    Assert.Empty(TranslationTestCatalog.Read(_root, "РМ"));
    Assert.Throws<ArgumentException>(() => TranslationTestCatalog.Read(_root, "../БП"));
  }

  [Fact]
  public void AnalysisIsNotACompletedTestWithoutAnExpectation()
  {
    var test = new TranslationTestCase(Guid.NewGuid(), "БП", "125 БП 80 310");
    var result = TranslationTestCatalog.Run(test);
    Assert.Equal(TranslationTestStatus.NoExpectation, result.Status);
    Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "Bp_MultipleTargetLabels");
    var expected = TranslationTestCatalog.ToExpected(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(test with { Expected = expected }).Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(test with { Expected = [] }).Status);
  }

  [Fact]
  public void RmTestRejectsIncorrectAddressEvenWithUnchangedDiagnostics()
  {
    const string source = "10 ОК RMTEST * Автотест РМ\n20 СП Подключение\n30 РМ X1/1-2=1.2.11-12\n40 ВШ 2Ш\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "Разворачивание двух точек", source, [],
      [new("X1/1", "1.2.11"), new("X1/2", "1.2.12")]);
    TranslationTestCatalog.Save(_root, "РМ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "РМ"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "РМ").Status);
    var wrong = roundTrip with { ExpectedRmPairs = [new("X1/1", "1.2.11"), new("X1/2", "1.2.13")] };
    var result = TranslationTestCatalog.Run(wrong, command: "РМ");
    Assert.Empty(result.Diagnostics);
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Fact]
  public void RejectsArchiveWithManifestForAnotherCommand()
  {
    TranslationTestCatalog.Save(_root, "БП", []);
    File.Copy(Path.Combine(_root, "БП.apktt"), Path.Combine(_root, "РМ.apktt"));
    Assert.Throws<InvalidDataException>(() => TranslationTestCatalog.Read(_root, "РМ"));
  }

  public void Dispose() => Directory.Delete(_root, recursive: true);
}
