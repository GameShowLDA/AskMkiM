using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.DataBase.Provider.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210100000_AddUiLayouts")]
public sealed class AddUiLayouts : Migration
{
  protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(UiLayoutStorage.CreateTableSql);

  protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("UiLayouts");
}
