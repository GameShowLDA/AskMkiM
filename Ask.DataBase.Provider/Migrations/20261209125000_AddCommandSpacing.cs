using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.DataBase.Provider.Migrations;

[DbContext(typeof(Context.AppDbContext))]
[Migration("20261209125000_AddCommandSpacing")]
public sealed class AddCommandSpacing : Migration
{
  protected override void Up(MigrationBuilder migrationBuilder) =>
    migrationBuilder.AddColumn<int>(
      name: "CommandSpacing", table: "UserInterface", type: "INTEGER", nullable: false, defaultValue: 0);

  protected override void Down(MigrationBuilder migrationBuilder) =>
    migrationBuilder.DropColumn(name: "CommandSpacing", table: "UserInterface");
}
