using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.DataBase.Engine.Mapping.Device;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Initialization;
using Ask.Device.Runtime.Device;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Text.Json;

namespace Ask.Engine.UnitTests.DataBase;

public sealed class RelayBusTypeStorageTests
{
  [Theory]
  [InlineData(SwitchingBusNew.AB1, 1)]
  [InlineData(SwitchingBusNew.AB2, 3)]
  [InlineData(SwitchingBusNew.AB3, 7)]
  [InlineData(SwitchingBusNew.AB4, 15)]
  public void RelayConfiguration_UsesOnlyBusType(SwitchingBusNew busType, int expected)
  {
    var device = new ModuleRelayControl { BusType = busType };
    Assert.Equal((SupportedBusPairs)expected, device.SupportedBusPairs);
    var dto = RelaySwitchModuleMapper.ToDto(device);
    Assert.Equal(busType, dto.BusType);
    Assert.DoesNotContain("SupportedBusPairs", JsonSerializer.Serialize(dto));
    var rebuilt = new ModuleRelayControl();
    RelaySwitchModuleMapper.ApplyDto(rebuilt, dto);
    Assert.Equal(busType, rebuilt.BusType);
    Assert.Equal((SupportedBusPairs)expected, rebuilt.SupportedBusPairs);
  }

  [Fact]
  public void LegacyJson_UsesBusTypeEvenWhenOldFlagsDisagree()
  {
    var dto = JsonSerializer.Deserialize<RelaySwitchModuleDto>(
      """{"BusType":1,"SupportedBusPairs":2,"PointCount":350}""")!;
    Assert.Equal(SwitchingBusNew.AB1, dto.BusType);
    var device = new ModuleRelayControl();
    RelaySwitchModuleMapper.ApplyDto(device, dto);
    Assert.Equal(SupportedBusPairs.AB1, device.SupportedBusPairs);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ExistingDatabase_DropsDuplicateAndPreservesBusType(bool useMigration)
  {
    string path = Path.GetTempFileName();
    try
    {
      var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite($"Data Source={path}").Options;
      await using var context = new AppDbContext(options);
      await context.Database.EnsureCreatedAsync();
      Assert.Null(context.Model.FindEntityType(typeof(RelaySwitchModuleDto))!
        .FindProperty("SupportedBusPairs"));
      Assert.NotNull(context.Model.FindEntityType(typeof(Ask.Core.Shared.DTO.Devices.PowerSupply.PowerSupplyDto))!
        .FindProperty("SupportedBusPairs"));

      foreach (var bus in Enum.GetValues<SwitchingBusNew>())
        context.RelaySwitchModules.Add(new RelaySwitchModuleDto
        {
          Name = "Test", Number = (int)bus, NumberChassis = 1, BusType = bus,
          PointCount = 350, ConnectionDetails = "192.0.2.1",
        });
      await context.SaveChangesAsync();
      await context.Database.ExecuteSqlRawAsync("""
        ALTER TABLE "RelaySwitchModules" ADD COLUMN "SupportedBusPairs" INTEGER NOT NULL DEFAULT 2;
        """);

      if (useMigration)
      {
        var sql = context.GetService<IMigrator>().GenerateScript(
          "20261210160000_RemoveRetiredMkiIntegration",
          "20261222100000_RemoveRelaySupportedBusPairs",
          MigrationsSqlGenerationOptions.NoTransactions);
        await context.Database.ExecuteSqlRawAsync(
          sql[..sql.IndexOf("INSERT INTO \"__EFMigrationsHistory\"", StringComparison.Ordinal)]);
      }
      else
      {
        await DatabaseInitializationService.EnsureSupportedBusPairsColumnsAsync(path,
          new DatabaseInitializationReport(), null, CancellationToken.None);
      }

      // A compatibility check on every launch must not restore the deleted column.
      await DatabaseInitializationService.EnsureSupportedBusPairsColumnsAsync(path,
        new DatabaseInitializationReport(), null, CancellationToken.None);
      await context.Database.OpenConnectionAsync();
      await using var check = context.Database.GetDbConnection().CreateCommand();
      check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('RelaySwitchModules') WHERE name='SupportedBusPairs'";
      Assert.Equal(0L, await check.ExecuteScalarAsync());
      context.ChangeTracker.Clear();
      Assert.Equal(Enum.GetValues<SwitchingBusNew>(),
        await context.RelaySwitchModules.OrderBy(x => x.Number).Select(x => x.BusType).ToArrayAsync());
    }
    finally
    {
      SqliteConnection.ClearAllPools();
      File.Delete(path);
    }
  }
}
