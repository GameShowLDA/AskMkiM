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
  public void StoredBusType_EnforcesEveryRequestedMode(int supported, int requested)
  {
    using var connection = new SqliteConnection("Data Source=:memory:");
    connection.Open();
    var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
    using var context = new AppDbContext(options);
    context.Database.EnsureCreated();
    context.ChassisManagers.Add(new ChassisManagerDto { Number = 1, Name = "Тестовое шасси" });
    var module = Module(1, 6, 4);
    context.RelaySwitchModules.Add(module);
    context.SaveChanges();
    module.BusType = (SwitchingBusNew)supported;
    context.SaveChanges();
    context.ChangeTracker.Clear();

    var inventory = BusInventory.Read(context);
    Assert.Equal((SwitchingBusNew)supported, Assert.Single(inventory.Modules!).BusType);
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
    Assert.Contains("Модуль 1.6", error.Description);
    for (int pair = 1; pair <= 4; pair++)
      Assert.Equal(pair > supported && pair <= requested, error.Description.Contains($"А{pair}/В{pair}"));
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
      [Module(1, 6, 4), Module(2, 6, 1), Module(1, 7, 1, rack: 3)]);
    Assert.Empty(Parse(inventory, "8Ш:1").Errors);
    var errors = Parse(inventory, "8Ш").Errors;
    Assert.Single(errors);
    Assert.Contains("3.7", errors[0].Description);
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
    var inventory = new BusInventory([1], [], [Module(1, 6, 2)]);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(inventory);
    const string source = "10 ОК TEST\n30 РМ Х1/1=1.6.1\n40 ВШ 8Ш\n90 КЦ";
    var diagnostic = Assert.Single(analyzer.AnalyzeSource(source),
      d => d.Code == nameof(ErrorCode.Vsh_UnsupportedModuleBusPairs));
    Assert.False(diagnostic.IsWarning);
    Assert.Equal(3, diagnostic.LineNumber);
    Assert.Contains("А3/В3", diagnostic.Description);
    Assert.Contains("А4/В4", diagnostic.Description);
    var result = analyzer.BuildTranslation(source);
    Assert.Contains(result.Models.OfType<VshCommandModel>().Single().Errors,
      e => e.Code == ErrorCode.Vsh_UnsupportedModuleBusPairs);
  }
}
