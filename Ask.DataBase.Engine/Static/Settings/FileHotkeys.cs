using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Settings;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Services.Settings;

namespace Ask.DataBase.Engine.Static.Settings;

/// <summary>Hotkeys scoped to the authenticated operator role.</summary>
public static class FileHotkeys
{
  private static readonly FileHotkeyDtoService Service = new();
  private static readonly RoleSettingsStore RoleStore = new();
  private static readonly SemaphoreSlim Changes = new(1);

  public static Task<List<FileHotkeyDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
    RoleAuthorizationConfig.CurrentRole is { } role
      ? RoleStore.GetAsync<List<FileHotkeyDto>>(role, cancellationToken)
      : Service.GetAllAsync(cancellationToken);

  public static async Task<List<FileHotkeyDto>> GetEnabledAsync(CancellationToken cancellationToken = default) =>
    (await GetAllAsync(cancellationToken).ConfigureAwait(false)).Where(x => x.IsEnabled).ToList();

  public static Task<FileHotkeyDto> CreateAsync(FileHotkeyDto dto, CancellationToken cancellationToken = default) =>
    RoleAuthorizationConfig.CurrentRole is { } role
      ? EditAsync(role, entries =>
      {
        var copy = Copy(dto, entries.Count == 0 ? 1 : entries.Max(x => x.Id) + 1);
        entries.Add(copy);
        return copy;
      }, cancellationToken)
      : Service.CreateAsync(dto, cancellationToken);

  public static Task<FileHotkeyDto> UpdateAsync(FileHotkeyDto dto, CancellationToken cancellationToken = default) =>
    RoleAuthorizationConfig.CurrentRole is { } role
      ? EditAsync(role, entries =>
      {
        var index = entries.FindIndex(x => x.Id == dto.Id);
        if (index < 0)
          throw new KeyNotFoundException($"Unknown hotkey {dto.Id} for {role}.");
        return entries[index] = Copy(dto, dto.Id);
      }, cancellationToken)
      : Service.UpdateAsync(dto, cancellationToken);

  public static async Task DeleteAsync(FileHotkeyDto dto, CancellationToken cancellationToken = default) =>
    _ = await DeleteByIdAsync(dto.Id, cancellationToken).ConfigureAwait(false);

  public static Task<bool> DeleteByIdAsync(int id, CancellationToken cancellationToken = default) =>
    RoleAuthorizationConfig.CurrentRole is { } role
      ? EditAsync(role, entries => entries.RemoveAll(x => x.Id == id) != 0, cancellationToken)
      : Service.DeleteByIdAsync(id, cancellationToken);

  private static async Task<T> EditAsync<T>(
    RoleType role, Func<List<FileHotkeyDto>, T> edit, CancellationToken cancellationToken)
  {
    await Changes.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      var entries = await RoleStore.GetAsync<List<FileHotkeyDto>>(role, cancellationToken).ConfigureAwait(false);
      var result = edit(entries);
      await RoleStore.SaveAsync(role, entries, cancellationToken).ConfigureAwait(false);
      return result;
    }
    finally
    {
      Changes.Release();
    }
  }

  private static FileHotkeyDto Copy(FileHotkeyDto dto, int id) => new()
  {
    Id = id,
    ActionName = dto.ActionName,
    KeyCombination = dto.KeyCombination,
    IsEnabled = dto.IsEnabled,
    Description = dto.Description
  };
}
