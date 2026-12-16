using System.IO;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Initialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.Engine.UnitTests.DataBase;

public sealed class RetiredMkiStorageTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RemovesOnlyRetiredIntegrationFromExistingDatabase(bool useMigration)
  {
    using var db = new TempDatabase();
    await using var context = db.CreateContext();
    await context.Database.EnsureCreatedAsync();
    Assert.DoesNotContain(context.Model.GetEntityTypes(), entity => entity.GetTableName() == "LegacyMkiHardwareProfiles");

    await context.Database.ExecuteSqlRawAsync("""
      CREATE TABLE "LegacyMkiHardwareProfiles" ("Id" INTEGER PRIMARY KEY, "Payload" TEXT);
      INSERT INTO "LegacyMkiHardwareProfiles" VALUES (1, 'obsolete');
      INSERT INTO "FileHotKeys" ("ActionName", "KeyCombination", "Description", "IsEnabled")
      VALUES ('runaskmki', 'Ctrl+Shift+F5', 'obsolete', 1), ('Build', 'Ctrl+B', 'Keep', 1);
      """);
    if (useMigration)
    {
      var sql = context.GetService<IMigrator>().GenerateScript(
        "20261210110000_AddRoleSettings", "20261210160000_RemoveRetiredMkiIntegration",
        MigrationsSqlGenerationOptions.NoTransactions);
      Assert.Contains("DROP TABLE IF EXISTS", sql);
      Assert.Contains("DELETE FROM", sql);
      await context.Database.ExecuteSqlRawAsync(
        sql[..sql.IndexOf("INSERT INTO \"__EFMigrationsHistory\"", StringComparison.Ordinal)]);
    }
    else
    {
      await DatabaseInitializationService.RemoveRetiredMkiStorageAsync(db.Path, CancellationToken.None);
      await DatabaseInitializationService.RemoveRetiredMkiStorageAsync(db.Path, CancellationToken.None);
    }

    await context.Database.OpenConnectionAsync();
    await using var command = context.Database.GetDbConnection().CreateCommand();
    command.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='LegacyMkiHardwareProfiles';";
    Assert.Equal(0L, await command.ExecuteScalarAsync());
    var remaining = await context.FileHotKeys.SingleAsync();
    Assert.Equal("Build", remaining.ActionName);
    Assert.Equal("Ctrl+B", remaining.KeyCombination);
  }

  private sealed class TempDatabase : IDisposable
  {
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("ask-retired-mki-");
    public string Path => System.IO.Path.Combine(_directory.FullName, "app.db");
    public AppDbContext CreateContext() =>
      new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={Path}").Options);
    public void Dispose()
    {
      SqliteConnection.ClearAllPools();
      _directory.Delete(recursive: true);
    }
  }
}
