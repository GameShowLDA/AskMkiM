using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Configuration;
using Ask.DataBase.Provider.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace Ask.DataBase.Provider.Services;

/// <summary>SQLite storage for version-independent layout payloads, scoped to a workspace and role.</summary>
public sealed class UiLayoutStorage
{
  // A row with a NULL layout is an explicit reset, not a missing row eligible for legacy import.
  internal const string CreateTableSql = """
    CREATE TABLE IF NOT EXISTS UiLayouts (
      Workspace TEXT NOT NULL,
      Role INTEGER NOT NULL,
      LayoutJson BLOB NULL,
      DisplayXml BLOB NULL,
      PRIMARY KEY (Workspace, Role)
    );
    """;

  private readonly string _databasePath;

  public UiLayoutStorage() : this(DbPathResolver.Resolve()) { }

  public UiLayoutStorage(string databasePath) => _databasePath = databasePath;

  public UiLayoutData? Read(string workspace, RoleType role)
  {
    using var context = CreateContext();
    var row = context.UiLayouts.AsNoTracking().SingleOrDefault(x => x.Workspace == workspace && x.Role == role);
    return row == null ? null : new UiLayoutData(row.LayoutJson, row.DisplayXml);
  }

  public void Save(string workspace, RoleType role, UiLayoutData layout) =>
    Write(workspace, role, layout, onlyIfMissing: false);

  public bool TryImport(string workspace, RoleType role, UiLayoutData layout) =>
    Write(workspace, role, layout, onlyIfMissing: true);

  public void Reset(string workspace, RoleType role) => Save(workspace, role, new UiLayoutData(null, null));

  internal static async Task EnsureSchemaAsync(string databasePath, CancellationToken cancellationToken = default)
  {
    await using var connection = CreateConnection(databasePath);
    await connection.OpenAsync(cancellationToken);
    await using var command = connection.CreateCommand();
    command.CommandText = CreateTableSql;
    await command.ExecuteNonQueryAsync(cancellationToken);
  }

  private bool Write(string workspace, RoleType role, UiLayoutData layout, bool onlyIfMissing)
  {
    using var context = CreateContext();
    var sql = """
      INSERT INTO UiLayouts (Workspace, Role, LayoutJson, DisplayXml)
      VALUES ($workspace, $role, $layout, $display)
      ON CONFLICT (Workspace, Role)
      """ + (onlyIfMissing
      ? " DO NOTHING;"
      : " DO UPDATE SET LayoutJson = excluded.LayoutJson, DisplayXml = excluded.DisplayXml;");
    return context.Database.ExecuteSqlRaw(sql,
      new SqliteParameter("$workspace", workspace),
      new SqliteParameter("$role", (int)role),
      new SqliteParameter("$layout", SqliteType.Blob) { Value = (object?)layout.LayoutJson ?? DBNull.Value },
      new SqliteParameter("$display", SqliteType.Blob) { Value = (object?)layout.DisplayXml ?? DBNull.Value }) == 1;
  }

  private AppDbContext CreateContext() => new(
    new DbContextOptionsBuilder<AppDbContext>().UseSqlite(BuildConnectionString(_databasePath)).Options);

  private static SqliteConnection CreateConnection(string databasePath) =>
    new(BuildConnectionString(databasePath));

  private static string BuildConnectionString(string databasePath) =>
    new SqliteConnectionStringBuilder
    {
      DataSource = databasePath,
      Mode = SqliteOpenMode.ReadWrite,
      DefaultTimeout = 1,
    }.ToString();
}

public sealed record UiLayoutData(byte[]? LayoutJson, byte[]? DisplayXml);
