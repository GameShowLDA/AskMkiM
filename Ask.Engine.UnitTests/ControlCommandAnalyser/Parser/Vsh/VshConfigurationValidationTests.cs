using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.ChassisManager;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.DataBase.Provider.Context;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandAnalyser.Parser.Vsh;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Vsh;

public sealed class VshConfigurationValidationTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void FormatterShowsAssignedPairAndLegacyAddressWhenRequested(bool legacy)
  {
    RelaySwitchModuleDto module6 = Module(1, 6, 4);
    RelaySwitchModuleDto module9 = Module(1, 9, 4);
    RelaySwitchModuleDto module15 = Module(1, 15, 4);
    module6.PointCount = module9.PointCount = module15.PointCount = 100;
    var inventory = new BusInventory([1], [], [module15, module9, module6]);
    var model = Parse(inventory, "4Ш");
    var lines = Ask.Engine.ControlCommandAnalyser.Formatter.VshCommandFormatter
      .FormatRackAssignments(model, legacy).ToArray();
    Assert.Equal(new[]
    {
      "\tСтруктура стойки коммутации:",
      "\t\tСтойка 1 (4Ш):",
      legacy ? "\t\t\tМодуль 1.1 (1.6): А1В1" : "\t\t\tМодуль 1.6: А1В1",
      legacy ? "\t\t\tМодуль 1.2 (1.9): А2В2" : "\t\t\tМодуль 1.9: А2В2",
      legacy ? "\t\t\tМодуль 1.3 (1.15): А1В1" : "\t\t\tМодуль 1.15: А1В1"
    }, lines);
  }

  [Fact]
  public void LegacyOutputUsesActualPointRangesForModulesNotAlignedToOldBlocks()
  {
    var module6 = Module(1, 6, 4);
    var module9 = Module(1, 9, 4);
    module6.PointCount = 350;
    module9.PointCount = 100;
    var model = Parse(new BusInventory([1], [], [module9, module6]), "4Ш");
    var lines = Ask.Engine.ControlCommandAnalyser.Formatter.VshCommandFormatter
      .FormatRackAssignments(model, true).ToArray();
    Assert.Contains("\t\t\tМодуль 1.1.1–1.4.50 (1.6): А1В1", lines);
    Assert.Contains("\t\t\tМодуль 1.4.51–1.5.50 (1.9): А2В2", lines);
  }

  [Theory]
  [InlineData(true, "А2В2")]
  [InlineData(false, "А1В1")]
  public void TranslationOutputUsesAssignmentsForExplicitAndAutomaticallyInsertedVsh(bool explicitVsh, string secondPair)
  {
    var first = Module(1, 6, 4);
    var second = Module(1, 9, 4);
    first.PointCount = second.PointCount = 100;
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(new BusInventory([1], [], [second, first]));
    string source = "10 ОК TEST\n30 РМ Х1/1=1.6.1\n" + (explicitVsh ? "40 ВШ 4Ш\n" : "") + "90 КЦ";
    var result = analyzer.BuildTranslation(source);
    Assert.Contains("А1В1", result.FormattedText);
    Assert.Contains(secondPair, result.FormattedText);
    Assert.Contains("1.6", result.FormattedText);
    Assert.Equal(explicitVsh, result.FormattedText.Contains("Модуль 1.9:"));
    Assert.DoesNotContain("Модули не найдены", result.FormattedText);
    var vsh = Assert.Single(result.Models.OfType<VshCommandModel>());
    Assert.Equal(explicitVsh ? 2 : 1, vsh.ModuleAssignments.Count);
  }

  [Theory]
  [InlineData(2, "11")]
  [InlineData(4, "1212")]
  [InlineData(6, "123")]
  [InlineData(8, "1234")]
  public void TranslationStartsAtMinimumRealRmModuleAndIgnoresEarlierModules(int mode, string pairs)
  {
    var inventory = new BusInventory([1], [], [Module(1, 15, 4), Module(1, 4, 0),
      Module(1, 9, 4), Module(1, 5, 0), Module(1, 12, 4), Module(1, 6, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    // Минимальный адрес должен определять начало независимо от порядка записи.
    string additionalPoint = mode is 2 or 4 ? $"Х1/1=1.{(mode == 2 ? 15 : 12)}.1\n  " : "";
    string source = $"10 ОК TEST\n30 РМ {additionalPoint}Х1/2=1.6.1\n40 ВШ {mode}Ш:1\n90 КЦ";
    var diagnostics = analyzer.AnalyzeSource(source);
    Assert.DoesNotContain(diagnostics, d => d.Code == nameof(ErrorCode.Vsh_UnsupportedModuleBusPairs));
    var result = analyzer.BuildTranslation(source);
    var vsh = Assert.Single(result.Models.OfType<VshCommandModel>());
    Assert.Empty(vsh.Errors);
    Assert.Equal(6, vsh.WorkplaceStarts![1]);
    int[] expected = mode switch { 2 => [6, 15], 6 => [6, 9, 12], _ => [6, 9, 12, 15] };
    Assert.Equal(expected, vsh.ModuleAssignments.Select(m => m.Number).ToArray());
    Assert.Equal(pairs, string.Concat(vsh.ModuleAssignments.Select(m => (int)m.Pair)));
    Assert.DoesNotContain("Модуль 1.4:", result.FormattedText);
    Assert.DoesNotContain("Модуль 1.5:", result.FormattedText);
  }

  [Fact]
  public void TranslationFindsDifferentStartsInRacksAndSkipsRackWithoutRmPoints()
  {
    var inventory = new BusInventory([1], [3, 4], [Module(1, 4, 0), Module(1, 6, 1),
      Module(1, 9, 2), Module(2, 2, 0, 3), Module(2, 5, 1, 3), Module(2, 8, 2, 3),
      Module(3, 7, 0, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    var result = analyzer.BuildTranslation("10 ОК TEST\n30 РМ Х1/1=1.6.1\n  Х1/2=2.5.1\n40 ВШ 4Ш\n90 КЦ");
    var vsh = Assert.Single(result.Models.OfType<VshCommandModel>());
    Assert.Empty(vsh.Errors);
    Assert.Equal(6, vsh.WorkplaceStarts![1]);
    Assert.Equal(5, vsh.WorkplaceStarts[3]);
    Assert.False(vsh.WorkplaceStarts.ContainsKey(4));
    Assert.Equal(new[] { 6, 9, 5, 8 }, vsh.ModuleAssignments.Select(m => m.Number).ToArray());
    Assert.Equal(new[] { SwitchingBusNew.AB1, SwitchingBusNew.AB2, SwitchingBusNew.AB1, SwitchingBusNew.AB2 },
      vsh.ModuleAssignments.Select(m => m.Pair));
    Assert.DoesNotContain("Стойка 4", result.FormattedText);
  }

  [Theory]
  [InlineData(2, 5, true)]
  [InlineData(2, 6, true)]
  [InlineData(4, 6, false)]
  [InlineData(4, 7, true)]
  [InlineData(6, 6, false)]
  [InlineData(6, 7, false)]
  [InlineData(6, 8, true)]
  [InlineData(8, 6, false)]
  [InlineData(8, 7, false)]
  [InlineData(8, 8, false)]
  [InlineData(8, 9, true)]
  public void RmMayReferenceOnlyGroupLeader(int mode, int number, bool allowed)
  {
    var inventory = new BusInventory([1], [], Enumerable.Range(5, 8)
      .Reverse().Select(n => Module(1, n, 4)).Append(Module(1, 2, 0)).ToArray());
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    // 6Ш needs a complete second group when using module 8.
    var point = number == 5 ? 2 : 1;
    string address = $"1.{number}.{point}";
    string source = $"10 ОК TEST\n30 РМ Х1/1=1.5.1\n{{comment}}\n  Х1/2 = {address}\n40 ВШ {mode}Ш:1\n90 КЦ";
    var diagnostics = analyzer.AnalyzeSource(source);
    var result = analyzer.BuildTranslation(source);
    var errors = result.Models.OfType<RmCommandModel>().Single().Errors
      .Where(error => error.Code == ErrorCode.Vsh_AuxiliaryModuleInRm).ToArray();
    if (allowed)
    {
      Assert.Empty(errors);
      Assert.DoesNotContain(diagnostics, d => d.Code == nameof(ErrorCode.Vsh_AuxiliaryModuleInRm));
      return;
    }

    var error = Assert.Single(errors);
    Assert.True(CriticalTranslationErrorClassifier.IsCriticalStructural(error));
    Assert.Contains(address, error.Description);
    Assert.Equal(4, error.SourceLineNumber);
    var diagnostic = Assert.Single(diagnostics, d => d.Code == nameof(ErrorCode.Vsh_AuxiliaryModuleInRm));
    Assert.Equal(4, diagnostic.LineNumber);
    Assert.False(diagnostic.IsWarning);
    Assert.Equal(address, source.Substring(diagnostic.Offset, diagnostic.Length));
  }

  [Theory]
  [InlineData(2, 1, false)]
  [InlineData(4, 1, true)]
  [InlineData(4, 2, false)]
  [InlineData(6, 2, true)]
  [InlineData(6, 3, false)]
  [InlineData(8, 3, true)]
  [InlineData(8, 4, false)]
  public void UsedGroupRequiresEnoughConfiguredModules(int mode, int count, bool fails)
  {
    var inventory = new BusInventory([1], [], Enumerable.Range(0, count)
      .Select(n => Module(1, 5 + n * 3, 4)).Append(Module(1, 2, 4)).ToArray());
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    string source = $"10 ОК TEST\n30 РМ Х1/1=1.5.1\n40 ВШ {mode}Ш:1\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var errors = result.Models.OfType<VshCommandModel>().Single().Errors
      .Where(e => e.Code == ErrorCode.Vsh_IncompleteModuleGroup).ToArray();
    var diagnostics = analyzer.AnalyzeSource(source).Where(d => d.Code == nameof(ErrorCode.Vsh_IncompleteModuleGroup)).ToArray();
    if (!fails)
    {
      Assert.Empty(errors);
      Assert.Empty(diagnostics);
      return;
    }

    var error = Assert.Single(errors);
    Assert.True(CriticalTranslationErrorClassifier.IsCriticalStructural(error));
    Assert.Contains($"требуется {mode / 2} модулей", error.Description);
    Assert.Contains($"доступно {count}", error.Description);
    Assert.Equal(3, Assert.Single(diagnostics).LineNumber);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void TrailingIncompleteGroupFailsOnlyIfReferenced(bool useTail)
  {
    var inventory = new BusInventory([1], [], [Module(1, 5, 4), Module(1, 6, 4),
      Module(1, 7, 4), Module(1, 8, 4), Module(1, 9, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    string source = "10 ОК TEST\n30 РМ Х1/1=1.5.1\n" +
      (useTail ? "  Х1/2=1.9.1\n" : "") + "40 ВШ 8Ш\n90 КЦ";
    var vsh = analyzer.BuildTranslation(source).Models.OfType<VshCommandModel>().Single();
    Assert.Equal(useTail, vsh.Errors.Any(e => e.Code == ErrorCode.Vsh_IncompleteModuleGroup));
    Assert.Equal(useTail, vsh.ModuleAssignments.Any(m => m.Number == 9));
  }

  [Fact]
  public void InvalidRmRangeIsReportedOnceForItsModuleAndUnderlinedPrecisely()
  {
    var inventory = new BusInventory([1], [], [Module(1, 5, 4), Module(1, 6, 4),
      Module(1, 7, 4), Module(1, 8, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string range = "1.6.1-2";
    string source = $"10 ОК TEST\n30 РМ Х1/1 = 1.5.1\n  Х1/2-3 = {range}\n40 ВШ 4Ш\n90 КЦ";
    var diagnostic = Assert.Single(analyzer.AnalyzeSource(source), d => d.Code == nameof(ErrorCode.Vsh_AuxiliaryModuleInRm));
    Assert.Equal(3, diagnostic.LineNumber);
    Assert.Equal(range, source.Substring(diagnostic.Offset, diagnostic.Length));
  }

  [Fact]
  public void SeparateRacksStartSeparateGroupsWithNonConsecutivePhysicalNumbers()
  {
    var inventory = new BusInventory([1], [3], [Module(1, 5, 4), Module(1, 9, 4),
      Module(1, 15, 4), Module(1, 17, 4), Module(2, 2, 4, 3), Module(2, 7, 4, 3)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.5.1\n  Х1/2=1.15.1\n  Х1/3=2.2.1\n  Х1/4=2.7.1\n40 ВШ 4Ш\n90 КЦ";
    var diagnostic = Assert.Single(analyzer.AnalyzeSource(source), d => d.Code == nameof(ErrorCode.Vsh_AuxiliaryModuleInRm));
    Assert.Equal(5, diagnostic.LineNumber);
    Assert.Contains("группы 2.2", diagnostic.Description);
  }

  [Fact]
  public void CompatibilityCheckUsesRealAddressButReportsBoth()
  {
    var inventory = new BusInventory([1], [], [Module(1, 6, 4), Module(1, 9, 4), Module(1, 15, 4), Module(1, 18, 4)]);
    var rm = new RmCommandModel
    {
      CommandNumber = "30", StartLineNumber = 2,
      PointsMap = new() { ["Х1/1"] = "1.6.1", ["Х1/2"] = "1.9.1" },
      Pairs = [new() { OkPoint = "Х1/1", AskInput = "1.6.1", LegacyAskInput = "1.1.1", SourceLineNumber = 2 },
        new() { OkPoint = "Х1/2", AskInput = "1.9.1", LegacyAskInput = "1.2.1", SourceLineNumber = 3 }]
    };
    var vsh = (VshCommandModel)new VshCommandParser { Inventory = inventory }
      .Parse("40", "ВШ", 4, ["40 ВШ 4Ш"], rm.GetAllDestinationPoints());
    Ask.Engine.ControlCommandAnalyser.Validation.VshRmGroupValidator.Validate(vsh, rm);
    var error = Assert.Single(rm.Errors);
    Assert.Equal("1.2.1", error.SourceFragment);
    Assert.Contains("1.2.1 (1.9.1)", error.Description);
    Assert.Contains("группы 1.6", error.Description);
  }

  [Fact]
  public void TranslationDisplaysAuxiliaryErrorOnOnlyTheOffendingModule()
  {
    var inventory = new BusInventory([1], [], [Module(1, 5, 4), Module(1, 6, 4),
      Module(1, 7, 4), Module(1, 8, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.5.1\n  Х1/2=1.6.1\n  Х1/3=1.7.1\n  Х1/4=1.6.2\n40 ВШ 4Ш:1\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var lines = result.FormattedText.Split('\n').Where(line => line.TrimStart().StartsWith("Модуль ")).ToArray();
    Assert.Equal(4, lines.Length);
    Assert.Contains("Модуль 1.6: А2В2 ! VSH006: Указан в РМ; разрешён только модуль 1.5.", lines[1]);
    Assert.DoesNotContain("!", lines[0]);
    Assert.DoesNotContain("!", lines[2]);
    Assert.DoesNotContain("!", lines[3]);
    Assert.Equal(1, lines[1].Split("VSH006").Length - 1);
    Assert.Equal(2, result.Models.OfType<RmCommandModel>().Single().Errors.Count(e => e.Code == ErrorCode.Vsh_AuxiliaryModuleInRm));
    Assert.Empty(result.Models.OfType<VshCommandModel>().Single().Errors);
  }

  [Fact]
  public void TranslationDisplaysIncompleteGroupAndUnsupportedPairBesideTheirModules()
  {
    var inventory = new BusInventory([1], [], [Module(1, 5, 4), Module(1, 6, 1), Module(1, 7, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    var result = analyzer.BuildTranslation("10 ОК TEST\n30 РМ Х1/1=1.5.1\n40 ВШ 8Ш\n90 КЦ");
    var lines = result.FormattedText.Split('\n').Where(line => line.TrimStart().StartsWith("Модуль ")).ToArray();
    Assert.Contains("Модуль 1.5: А1В1 ! VSH007: Неполная группа: 3 из 4 модулей.", lines[0]);
    Assert.Contains("Модуль 1.6: А2В2 ! VSH005: Не поддерживает пару А2В2.", lines[1]);
    Assert.DoesNotContain("!", lines[2]);
    Assert.Equal(2, result.Models.OfType<VshCommandModel>().Single().Errors.Count);
  }

  [Fact]
  public void SixBusWithOneRmLeaderOmitsUnusedNextGroup()
  {
    var inventory = new BusInventory([1], [], [Module(1, 8, 0), Module(1, 7, 3),
      Module(1, 6, 2), Module(1, 5, 1)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.5.1\n40 ВШ 6Ш:1\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var vsh = Assert.Single(result.Models.OfType<VshCommandModel>());
    Assert.Empty(vsh.Errors);
    Assert.Equal(new[] { 5, 6, 7 }, vsh.ModuleAssignments.Select(m => m.Number));
    Assert.DoesNotContain("Модуль 1.8:", result.FormattedText);
    Assert.DoesNotContain(analyzer.AnalyzeSource(source), d => !d.IsWarning);
  }

  [Fact]
  public void SkipsEntireUnusedMiddleGroupWithoutChangingLaterPairAssignments()
  {
    var inventory = new BusInventory([1], [], [Module(1, 5, 1), Module(1, 6, 2),
      Module(1, 7, 0), Module(1, 8, 0), Module(1, 9, 1), Module(1, 10, 2)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.5.1\n  Х1/2=1.9.1\n40 ВШ 4Ш:1\n90 КЦ";
    var result = analyzer.BuildTranslation(source);
    var vsh = Assert.Single(result.Models.OfType<VshCommandModel>());
    Assert.Empty(vsh.Errors);
    Assert.Equal(new[] { 5, 6, 9, 10 }, vsh.ModuleAssignments.Select(m => m.Number));
    Assert.Equal("1212", string.Concat(vsh.ModuleAssignments.Select(m => (int)m.Pair)));
    Assert.DoesNotContain("Модуль 1.7:", result.FormattedText);
    Assert.DoesNotContain("Модуль 1.8:", result.FormattedText);
  }

  public static IEnumerable<object[]> Modes()
  {
    for (int supported = 1; supported <= 4; supported++)
      for (int requested = 1; requested <= 4; requested++)
        yield return new object[] { supported, requested };
  }

  private static RelaySwitchModuleDto Module(int chassis, int number, int supported, int rack = 0) =>
    new() { NumberChassis = chassis, NumberRack = rack, Number = number,
      BusType = (SwitchingBusNew)supported, Name = "Тестовый модуль" };

  private static VshCommandModel Parse(BusInventory inventory, string body) =>
    Assert.IsType<VshCommandModel>(new VshCommandParser { Inventory = inventory }
      .Parse("40", "ВШ", 3, [$"40 ВШ {body}"]));

  /// <summary>
  /// Проверяет все сочетания четырёх режимов и четырёх пределов BusType,
  /// сохранённых и повторно считанных из настоящей изолированной SQLite БД.
  /// </summary>
  [Theory]
  [MemberData(nameof(Modes))]
  public void StoredBusType_EnforcesAssignedPair(int supported, int requested)
  {
    using var connection = new SqliteConnection("Data Source=:memory:");
    connection.Open();
    var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
    using var context = new AppDbContext(options);
    context.Database.EnsureCreated();
    context.ChassisManagers.Add(new ChassisManagerDto { Number = 1, Name = "Тестовое шасси" });
    var module = Module(1, requested * 3 + 3, 4);
    for (int i = 1; i < requested; i++)
      context.RelaySwitchModules.Add(Module(1, i * 3 + 3, 4));
    context.RelaySwitchModules.Add(module);
    context.SaveChanges();
    module.BusType = (SwitchingBusNew)supported;
    context.SaveChanges();
    context.ChangeTracker.Clear();

    var inventory = BusInventory.Read(context);
    Assert.Equal((SwitchingBusNew)supported, inventory.Modules!.Single(m => m.Number == module.Number).BusType);
    var model = Parse(inventory, $"{requested * 2}Ш");
    if (requested <= supported)
    {
      Assert.Empty(model.Errors);
      return;
    }

    var error = Assert.Single(model.Errors);
    Assert.Equal(ErrorCode.Vsh_UnsupportedModuleBusPairs, error.Code);
    Assert.True(CriticalTranslationErrorClassifier.IsCriticalStructural(error));
    Assert.Equal(3, error.SourceLineNumber);
    Assert.Equal($"{requested * 2}Ш", error.SourceFragment);
    Assert.Contains($"Модуль 1.{module.Number}", error.Description);
    for (int pair = 1; pair <= 4; pair++)
      Assert.Equal(pair == requested, error.Description.Contains($"А{pair}/В{pair}"));
  }

  [Fact]
  public void MixedModules_ReportsEachIncompatibleModuleNotAggregateSupport()
  {
    var inventory = new BusInventory([1], [3],
      [Module(1, 6, 4), Module(1, 9, 1), Module(1, 15, 2), Module(1, 7, 1, rack: 3)]);
    var model = Parse(inventory, "*8Ш:1*2Ш:3*");
    Assert.Equal(2, model.Errors.Count);
    Assert.Contains(model.Errors, e => e.Description.Contains("1.9") && e.Description.Contains("А2/В2"));
    Assert.Contains(model.Errors, e => e.Description.Contains("1.15") && e.Description.Contains("А3/В3"));
    Assert.All(model.Errors, e => Assert.Equal("8Ш:1", e.SourceFragment));
  }

  [Fact]
  public void ExplicitStand_DoesNotValidateUnselectedStand()
  {
    var inventory = new BusInventory([1, 2], [3],
      [Module(1, 6, 4), Module(2, 6, 1), Module(3, 7, 1, rack: 3), Module(3, 9, 1, rack: 3)]);
    Assert.Empty(Parse(inventory, "8Ш:1").Errors);
    var errors = Parse(inventory, "8Ш").Errors;
    Assert.Contains("3.9", Assert.Single(errors).Description);
  }

  [Theory]
  [InlineData(2)]
  [InlineData(4)]
  [InlineData(6)]
  [InlineData(8)]
  public void FirstModuleRequiresOnlyFirstPairRegardlessOfMode(int mode)
  {
    var inventory = new BusInventory([1], [], [Module(1, 15, 1)]);
    Assert.Empty(Parse(inventory, $"{mode}Ш").Errors);
  }

  [Fact]
  public void DifferentRacksRestartCycleAndSortByModuleNumber()
  {
    var inventory = new BusInventory([1], [3],
      [Module(2, 15, 1, rack: 3), Module(1, 9, 2), Module(1, 15, 1),
       Module(1, 6, 1), Module(2, 6, 1, rack: 3)]);
    var error = Assert.Single(Parse(inventory, "4Ш").Errors);
    Assert.Contains("3.15", error.Description);
    Assert.Contains("А2/В2", error.Description);
  }

  [Fact]
  public void InvalidStoredBusType_FailsInsteadOfSilentlyAccepting()
  {
    var inventory = new BusInventory([1], [], [Module(1, 6, 0)]);
    var error = Assert.Single(Parse(inventory, "2Ш").Errors);
    Assert.Contains("А1/В1", error.Description);
  }

  [Fact]
  public void EditorAnalysisAndTranslation_RejectSameIncompatibleMode()
  {
    var inventory = new BusInventory([1], [], [Module(1, 15, 2), Module(1, 6, 4), Module(1, 9, 4)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.6.1\n40 ВШ 8Ш\n90 КЦ";
    var diagnostic = Assert.Single(analyzer.AnalyzeSource(source),
      d => d.Code == nameof(ErrorCode.Vsh_UnsupportedModuleBusPairs));
    Assert.False(diagnostic.IsWarning);
    Assert.Equal(3, diagnostic.LineNumber);
    Assert.Contains("А3/В3", diagnostic.Description);
    Assert.DoesNotContain("А4/В4", diagnostic.Description);
    var result = analyzer.BuildTranslation(source);
    Assert.Contains(result.Models.OfType<VshCommandModel>().Single().Errors,
      e => e.Code == ErrorCode.Vsh_UnsupportedModuleBusPairs);
  }
}
