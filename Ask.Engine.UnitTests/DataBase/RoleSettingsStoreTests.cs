using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ask.Engine.UnitTests.DataBase;

public sealed class RoleSettingsStoreTests : IAsyncLifetime
{
  private readonly SqliteConnection _connection = new("Data Source=:memory:");
  private DbContextOptions<AppDbContext> _options = null!;
  private RoleSettingsStore _store = null!;

  public async Task InitializeAsync()
  {
    await _connection.OpenAsync();
    _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
    await using var context = new AppDbContext(_options);
    await context.Database.EnsureCreatedAsync();
    context.UserInterface.Add(new UserInterfaceDto
    {
      Language = "en", Theme = ThemeMode.Light, CommandSpacing = 2,
      AdministratorAutoLockMinutes = 10, DeveloperAutoLockMinutes = 2
    });
    context.SettingsProtocol.Add(new SettingsProtocolDto { PrintFontSize = 19 });
    context.Execution.Add(new SettingsExecutionDto { StopOnError = true, LegacyCompatibilityMode = true });
    context.DeviceDisplaySettings.Add(new DeviceDisplaySettingsDto { ShowDelayMessages = false });
    context.FileHotKeys.Add(new FileHotkeyDto { ActionName = "Open", KeyCombination = "Ctrl+O", IsEnabled = true });
    await context.SaveChangesAsync();
    const string migration = "20261210110000_AddRoleSettings";
    await context.Database.ExecuteSqlRawAsync("""
      CREATE TABLE "__EFMigrationsHistory" (MigrationId TEXT PRIMARY KEY, ProductVersion TEXT NOT NULL)
      """);
    foreach (var previous in context.Database.GetMigrations().TakeWhile(id => id != migration))
    {
      await context.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO "__EFMigrationsHistory" VALUES ({previous}, '9.0.4')
        """);
    }

    await context.GetService<IMigrator>().MigrateAsync(migration);
    Assert.Contains(migration, await context.Database.GetAppliedMigrationsAsync());
    _store = new RoleSettingsStore(_options);
    await _store.InitializeProfilesAsync();
  }

  public async Task DisposeAsync() => await _connection.DisposeAsync();

  [Theory]
  [InlineData(RoleType.Administrator)]
  [InlineData(RoleType.Adjuster)]
  [InlineData(RoleType.Developer)]
  [InlineData(RoleType.Root)]
  public async Task Upgrade_PreservesExistingValuesForEveryRole(RoleType role)
  {
    var ui = await _store.GetAsync<UserInterfaceDto>(role);
    Assert.Equal("en", ui.Language);
    Assert.Equal(ThemeMode.Light, ui.Theme);
    Assert.Equal(2, ui.CommandSpacing);
    Assert.Equal(10, ui.AdministratorAutoLockMinutes);
    Assert.Equal(2, ui.DeveloperAutoLockMinutes);
    Assert.Equal(19d, (await _store.GetAsync<SettingsProtocolDto>(role)).PrintFontSize);
    Assert.False((await _store.GetAsync<DeviceDisplaySettingsDto>(role)).ShowDelayMessages);
    Assert.True((await _store.GetAsync<SettingsExecutionDto>(role)).StopOnError);
    Assert.Equal("Ctrl+O", Assert.Single(await _store.GetAsync<List<FileHotkeyDto>>(role)).KeyCombination);
  }

  [Fact]
  public async Task SavingOneRole_DoesNotTouchOtherRolesOrReseedItOnRestart()
  {
    var role = RoleType.Developer;
    var other = RoleType.Root;
    var ui = await _store.GetAsync<UserInterfaceDto>(role);
    ui.Theme = ThemeMode.Dark;
    await _store.SaveAsync(role, ui);
    await _store.SaveAsync(role, new SettingsProtocolDto { PrintFontSize = 23 });
    await _store.SaveAsync(role, new DeviceDisplaySettingsDto { ShowDelayMessages = true });
    await _store.SaveAsync(role, new List<FileHotkeyDto>());
    await _store.InitializeProfilesAsync();

    Assert.Equal(ThemeMode.Dark, (await _store.GetAsync<UserInterfaceDto>(role)).Theme);
    Assert.Equal(ThemeMode.Light, (await _store.GetAsync<UserInterfaceDto>(other)).Theme);
    Assert.Equal(23d, (await _store.GetAsync<SettingsProtocolDto>(role)).PrintFontSize);
    Assert.Equal(19d, (await _store.GetAsync<SettingsProtocolDto>(other)).PrintFontSize);
    Assert.True((await _store.GetAsync<DeviceDisplaySettingsDto>(role)).ShowDelayMessages);
    Assert.False((await _store.GetAsync<DeviceDisplaySettingsDto>(other)).ShowDelayMessages);
    Assert.Empty(await _store.GetAsync<List<FileHotkeyDto>>(role));
    Assert.Single(await _store.GetAsync<List<FileHotkeyDto>>(other));
  }

  [Fact]
  public async Task EquipmentFlags_RemainSharedWhileExecutionPreferencesAreIsolated()
  {
    var root = await _store.GetAsync<SettingsExecutionDto>(RoleType.Root);
    root.StopOnError = false;
    root.RepeatMeasurement = true;
    root.LegacyCompatibilityMode = false;
    root.DisablePowerCheck = true;
    root.IdleModeExecution = true;
    await _store.SaveAsync(RoleType.Root, root);

    var developer = await _store.GetAsync<SettingsExecutionDto>(RoleType.Developer);
    Assert.True(developer.StopOnError);
    Assert.False(developer.RepeatMeasurement);
    Assert.False(developer.LegacyCompatibilityMode);
    Assert.True(developer.DisablePowerCheck);
    Assert.True(developer.IdleModeExecution);

    var reopened = await _store.GetAsync<SettingsExecutionDto>(RoleType.Root);
    Assert.False(reopened.StopOnError);
    Assert.True(reopened.RepeatMeasurement);
    await using var context = new AppDbContext(_options);
    var installation = await context.Execution.SingleAsync();
    Assert.True(installation.StopOnError);
    Assert.True(installation.DisablePowerCheck);
  }
}
