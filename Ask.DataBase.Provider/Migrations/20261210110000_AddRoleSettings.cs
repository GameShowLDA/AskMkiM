using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services.Settings;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.DataBase.Provider.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210110000_AddRoleSettings")]
public sealed class AddRoleSettings : Migration
{
  protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(RoleSettingsStore.CreateTableSql);
  protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("RoleSettings");
}
