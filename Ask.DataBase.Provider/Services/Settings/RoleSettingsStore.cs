using System.Text.Json;
using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Context;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ask.DataBase.Provider.Services.Settings;

/// <summary>Stores independent preference sections for each role in the local application database.</summary>
public sealed class RoleSettingsStore
{
  internal const string CreateTableSql = """
    CREATE TABLE IF NOT EXISTS RoleSettings (
      Role INTEGER NOT NULL,
      Section TEXT NOT NULL,
      Payload TEXT NOT NULL,
      PRIMARY KEY (Role, Section)
    )
    """;

  private readonly DbContextOptions<AppDbContext> _options;

  public RoleSettingsStore() : this(new DbContextOptionsBuilder<AppDbContext>().Options) { }

  public RoleSettingsStore(DbContextOptions<AppDbContext> options) => _options = options;

  public async Task<T> GetAsync<T>(RoleType role, CancellationToken token = default) where T : class
  {
    await using var context = new AppDbContext(_options);
    var section = GetSection<T>();
    var json = await context.RoleSettings.AsNoTracking()
      .Where(row => row.Role == role && row.Section == section)
      .Select(row => row.Payload)
      .SingleOrDefaultAsync(token).ConfigureAwait(false);
    var value = json == null ? null : JsonSerializer.Deserialize<T>(json);
    if (value == null)
      throw new InvalidOperationException($"Missing settings for role {role}, section {GetSection<T>()}.");

    if (value is SettingsExecutionDto execution)
    {
      var equipment = await context.Execution.AsNoTracking().OrderBy(x => x.Id)
        .FirstAsync(token).ConfigureAwait(false);
      execution.IdleModeExecution = equipment.IdleModeExecution;
      execution.IsHardwareErrorSimulationMode = equipment.IsHardwareErrorSimulationMode;
      execution.LegacyCompatibilityMode = equipment.LegacyCompatibilityMode;
      execution.DisablePowerCheck = equipment.DisablePowerCheck;
    }

    return value;
  }

  public async Task<T> SaveAsync<T>(RoleType role, T value, CancellationToken token = default) where T : class
  {
    ArgumentNullException.ThrowIfNull(value);
    await using var context = new AppDbContext(_options);
    if (value is not SettingsExecutionDto execution)
    {
      await WriteAsync(context, role, value, overwrite: true, token).ConfigureAwait(false);
      return value;
    }

    // Hardware operation/safety settings belong to the installation, not the operator profile.
    await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
    var equipment = await context.Execution.OrderBy(x => x.Id).FirstAsync(token).ConfigureAwait(false);
    equipment.IdleModeExecution = execution.IdleModeExecution;
    equipment.IsHardwareErrorSimulationMode = execution.IsHardwareErrorSimulationMode;
    equipment.LegacyCompatibilityMode = execution.LegacyCompatibilityMode;
    equipment.DisablePowerCheck = execution.DisablePowerCheck;
    await context.SaveChangesAsync(token).ConfigureAwait(false);
    await WriteAsync(context, role, value, overwrite: true, token).ConfigureAwait(false);
    await transaction.CommitAsync(token).ConfigureAwait(false);
    return value;
  }

  internal async Task InitializeProfilesAsync(CancellationToken token = default)
  {
    await using var context = new AppDbContext(_options);
    // Also handles legacy databases adopted without running individual migrations.
    await context.Database.ExecuteSqlRawAsync(CreateTableSql, token).ConfigureAwait(false);
    await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
    var ui = await context.UserInterface.AsNoTracking().OrderBy(x => x.Id).FirstAsync(token).ConfigureAwait(false);
    var protocol = await context.SettingsProtocol.AsNoTracking().OrderBy(x => x.Id).FirstAsync(token).ConfigureAwait(false);
    var execution = await context.Execution.AsNoTracking().OrderBy(x => x.Id).FirstAsync(token).ConfigureAwait(false);
    var display = await context.DeviceDisplaySettings.AsNoTracking().OrderBy(x => x.Id).FirstAsync(token).ConfigureAwait(false);
    var hotkeys = await context.FileHotKeys.AsNoTracking().OrderBy(x => x.Id).ToListAsync(token).ConfigureAwait(false);

    foreach (var role in Enum.GetValues<RoleType>())
    {
      await WriteAsync(context, role, ui, overwrite: false, token).ConfigureAwait(false);
      await WriteAsync(context, role, protocol, overwrite: false, token).ConfigureAwait(false);
      await WriteAsync(context, role, execution, overwrite: false, token).ConfigureAwait(false);
      await WriteAsync(context, role, display, overwrite: false, token).ConfigureAwait(false);
      await WriteAsync(context, role, hotkeys, overwrite: false, token).ConfigureAwait(false);
    }

    await transaction.CommitAsync(token).ConfigureAwait(false);
  }

  private static Task<int> WriteAsync<T>(
    AppDbContext context, RoleType role, T value, bool overwrite, CancellationToken token) where T : class
  {
    // Never persist equipment configuration in the profile, even as a stale duplicate.
    object payload = value is SettingsExecutionDto execution
      ? new SettingsExecutionDto
      {
        ErroneousMeasurementType = execution.ErroneousMeasurementType,
        StopOnError = execution.StopOnError,
        RepeatMeasurement = execution.RepeatMeasurement
      }
      : value;
    var sql = """
      INSERT INTO RoleSettings (Role, Section, Payload) VALUES ($role, $section, $payload)
      ON CONFLICT (Role, Section)
      """ + (overwrite ? " DO UPDATE SET Payload = excluded.Payload" : " DO NOTHING");
    return context.Database.ExecuteSqlRawAsync(sql, new[]
    {
      new SqliteParameter("$role", (int)role),
      new SqliteParameter("$section", GetSection<T>()),
      new SqliteParameter("$payload", JsonSerializer.Serialize(payload))
    }, token);
  }

  private static string GetSection<T>() => typeof(T) switch
  {
    var type when type == typeof(UserInterfaceDto) => "interface",
    var type when type == typeof(SettingsProtocolDto) => "protocol",
    var type when type == typeof(SettingsExecutionDto) => "execution",
    var type when type == typeof(DeviceDisplaySettingsDto) => "device-display",
    var type when type == typeof(List<FileHotkeyDto>) => "hotkeys",
    _ => throw new NotSupportedException(typeof(T).Name)
  };
}
