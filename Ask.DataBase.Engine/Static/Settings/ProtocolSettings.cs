using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Settings;
using Ask.DataBase.Engine.Mapping;
using Ask.DataBase.Provider.Services.Settings;

namespace Ask.DataBase.Engine.Static.Settings;

/// <summary>
/// Статический фасад для чтения и сохранения настроек протокола через новую БД.
/// </summary>
public static class ProtocolSettings
{
  private static readonly SettingsProtocolDtoService Service = new();
  private static readonly RoleSettingsStore RoleStore = new();

  /// <summary>
  /// Возвращает сохранённые настройки протокола в виде доменной модели.
  /// </summary>
  public static async Task<SettingsProtocolDto?> GetAsync(CancellationToken cancellationToken = default)
  {
    if (RoleAuthorizationConfig.CurrentRole is { } role)
      return await RoleStore.GetAsync<SettingsProtocolDto>(role, cancellationToken).ConfigureAwait(false);
    var dto = await Service.GetProtocolAsync(cancellationToken);
    return dto == null ? null : ReflectionMapper.Map<SettingsProtocolDto, SettingsProtocolDto>(dto);
  }

  /// <summary>
  /// Сохраняет настройки протокола и возвращает актуальную доменную модель.
  /// </summary>
  public static async Task<SettingsProtocolDto> SaveAsync(
    SettingsProtocolDto model,
    CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(model);
    if (RoleAuthorizationConfig.CurrentRole is { } role)
      return await RoleStore.SaveAsync(role, model, cancellationToken).ConfigureAwait(false);

    var dto = ReflectionMapper.Map<SettingsProtocolDto, SettingsProtocolDto>(model);
    var saved = await Service.SaveProtocolAsync(dto, cancellationToken);
    return ReflectionMapper.Map<SettingsProtocolDto, SettingsProtocolDto>(saved);
  }
}
