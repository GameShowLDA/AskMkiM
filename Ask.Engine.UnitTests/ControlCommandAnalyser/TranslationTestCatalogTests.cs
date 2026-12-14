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
    const string source = "10 ОК RMTEST * Автотест РМ\n20 СП Подключение\n30 РМ X1/1-2=1.2.11-12\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "Разворачивание двух точек", source, [new("Gen_VshCommandAddedAutomatically", 3, true)],
      [new("X1/1", "1.2.11"), new("X1/2", "1.2.12")]);
    TranslationTestCatalog.Save(_root, "РМ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "РМ"));
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "РМ").Status);
    var wrong = roundTrip with { ExpectedRmPairs = [new("X1/1", "1.2.11"), new("X1/2", "1.2.13")] };
    var result = TranslationTestCatalog.Run(wrong, command: "РМ");
    Assert.Equal(roundTrip.Expected, TranslationTestCatalog.ToExpected(result.Diagnostics));
    Assert.Equal(TranslationTestStatus.Mismatch, result.Status);
  }

  [Fact]
  public void RejectsArchiveWithManifestForAnotherCommand()
  {
    TranslationTestCatalog.Save(_root, "БП", []);
    File.Copy(Path.Combine(_root, "БП.apktt"), Path.Combine(_root, "РМ.apktt"));
    Assert.Throws<InvalidDataException>(() => TranslationTestCatalog.Read(_root, "РМ"));
  }

  [Fact]
  public void SiSnapshotRoundTripsAndDetectsChangedValueWithoutNewDiagnostics()
  {
    const string source = "10 ОК SITEST * Автотест СИ\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n40 СИ 125В, 20<МОм, 2с *Х1/1*Х1/2*\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "СИ: модель", source,
      [new("Gen_VshCommandAddedAutomatically", 3, true)],
      ExpectedSi: [new(125, 20, 2, "", "Х1/1 | Х1/2")]);
    TranslationTestCatalog.Save(_root, "СИ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "СИ"));
    Assert.Equal(item.ExpectedSi, roundTrip.ExpectedSi);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "СИ").Status);
    var wrong = roundTrip with { ExpectedSi = [new(100, 20, 2, "", "Х1/1 | Х1/2")] };
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(wrong, command: "СИ").Status);
  }

  [Fact]
  public void SiRejectionExpectationRequiresErrorAtSpecifiedLine()
  {
    const string source = "10 ОК SITEST * Автотест СИ\n20 СП Подключение\n30 РМ Х1/1-2=1.2.1-2\n40 СИ 126В, 20<МОм, 2с *Х1/1*Х1/2*\n90 КЦ\n";
    var item = new TranslationTestCase(Guid.NewGuid(), "СИ: профиль", source, ExpectedErrorLine: 4);
    TranslationTestCatalog.Save(_root, "СИ", [item]);
    var roundTrip = Assert.Single(TranslationTestCatalog.Read(_root, "СИ"));
    Assert.Equal(4, roundTrip.ExpectedErrorLine);
    Assert.Equal(TranslationTestStatus.Passed, TranslationTestCatalog.Run(roundTrip, command: "СИ").Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(roundTrip with { ExpectedErrorLine = 3 }, command: "СИ").Status);
    Assert.Equal(TranslationTestStatus.Mismatch, TranslationTestCatalog.Run(roundTrip with { Source = source.Replace("126В", "125В") }, command: "СИ").Status);
  }

  public void Dispose() => Directory.Delete(_root, recursive: true);
}
