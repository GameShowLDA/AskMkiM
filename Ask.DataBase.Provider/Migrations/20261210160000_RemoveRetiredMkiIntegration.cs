using Ask.DataBase.Provider.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.DataBase.Provider.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210160000_RemoveRetiredMkiIntegration")]
public sealed class RemoveRetiredMkiIntegration : Migration
{
  internal const string DropProfilesSql = """DROP TABLE IF EXISTS "LegacyMkiHardwareProfiles";""";
  internal const string DeleteHotkeySql = """DELETE FROM "FileHotKeys" WHERE "ActionName" = 'RunAskMki' COLLATE NOCASE;""";

  protected override void Up(MigrationBuilder migrationBuilder)
  {
    migrationBuilder.Sql(DropProfilesSql);
    migrationBuilder.Sql(DeleteHotkeySql);
  }

  // Recreate the old schema on downgrade; deleted profile data is not reconstructed.
  protected override void Down(MigrationBuilder migrationBuilder)
  {
    migrationBuilder.Sql(LegacyMkiHardwareProfileStorageSql.CreateTableSql);
    migrationBuilder.Sql(LegacyMkiHardwareProfileStorageSql.CreateIndexSql);
  }
}
