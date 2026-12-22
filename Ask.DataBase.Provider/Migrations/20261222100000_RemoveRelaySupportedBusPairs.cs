using Ask.DataBase.Provider.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.DataBase.Provider.Migrations;

/// <summary>
/// Удаляет дублирующую настройку МКР, сохраняя исходный BusType.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222100000_RemoveRelaySupportedBusPairs")]
public sealed class RemoveRelaySupportedBusPairs : Migration
{
  internal const string DropColumnSql = """ALTER TABLE "RelaySwitchModules" DROP COLUMN "SupportedBusPairs";""";

  protected override void Up(MigrationBuilder migrationBuilder)
  {
    migrationBuilder.Sql(DropColumnSql);
  }

  protected override void Down(MigrationBuilder migrationBuilder)
  {
    migrationBuilder.AddColumn<int>("SupportedBusPairs", "RelaySwitchModules",
      type: "INTEGER", nullable: false, defaultValue: 1);
    migrationBuilder.Sql("""
      UPDATE "RelaySwitchModules"
      SET "SupportedBusPairs" = CASE "BusType"
        WHEN 1 THEN 1
        WHEN 2 THEN 2
        WHEN 3 THEN 4
        WHEN 4 THEN 8
        ELSE 0
      END;
      """);
  }
}
