using Ask.Core.Shared.DTO.Devices.Breakdown;
using Ask.Core.Shared.DTO.Settings;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace UI.Controls.AdminPanel;

/// <summary>Поле EF-модели, доступное в таблице редактора.</summary>
internal sealed record DatabaseTableField(string Name, Type FieldType, bool ReadOnly);

/// <summary>Текстовое представление бинарных полей сохранённой раскладки.</summary>
internal sealed class DatabaseLayoutRow(UiLayoutDto row)
{
  private byte[]? _layout = row.LayoutJson;
  private byte[]? _display = row.DisplayXml;

  public string Workspace => row.Workspace;
  public Ask.Core.Shared.Metadata.Enums.RoleEnums.RoleType Role => row.Role;
  public string? LayoutJson { get; set; } = Decode(row.LayoutJson);
  public string? DisplayXml { get; set; } = Decode(row.DisplayXml);

  public void Apply()
  {
    row.LayoutJson = Map(LayoutJson, _layout, "LayoutJson", DatabaseEditValidation.ValidateLayoutJson);
    row.DisplayXml = Map(DisplayXml, _display, "DisplayXml", DatabaseEditValidation.ValidateLayoutXml);
  }

  public void AcceptChanges()
  {
    _layout = row.LayoutJson;
    _display = row.DisplayXml;
  }

  private byte[]? Map(string? text, byte[]? original, string field, Action<string> validate)
  {
    if (text == Decode(original))
      return original;
    if (string.IsNullOrWhiteSpace(text))
      return null;
    try { validate(text); }
    catch (ValidationException ex) { throw new ValidationException($"{Workspace} / {Role}: {field}. {ex.Message}", ex); }
    return Encoding.UTF8.GetBytes(text);
  }

  private static string? Decode(byte[]? bytes)
  {
    if (bytes == null)
      return null;
    using var stream = new MemoryStream(bytes, writable: false);
    using var reader = new StreamReader(stream, Encoding.UTF8);
    return reader.ReadToEnd();
  }
}

/// <summary>Проверяет данные редактора до записи в базу.</summary>
internal static class DatabaseEditValidation
{
  public static void Validate(EntityEntry entry)
  {
    Validator.ValidateObject(entry.Entity, new ValidationContext(entry.Entity), validateAllProperties: true);
    foreach (var p in entry.Properties.Where(p => p.IsModified))
    {
      var value = p.CurrentValue;
      if (value == null && !p.Metadata.IsNullable)
        throw new ValidationException($"Поле «{p.Metadata.Name}» не может быть пустым.");
      if (value is double d && !double.IsFinite(d) || value is float f && !float.IsFinite(f))
        throw new ValidationException($"Поле «{p.Metadata.Name}»: введите конечное число.");
      if (value is VoltageRange range)
        ValidateVoltageRange(range);
      if (entry.Entity is RoleSettingsDto role && p.Metadata.Name == nameof(RoleSettingsDto.Payload))
        ValidateRolePayload(role);
    }
  }

  public static void ValidateRolePayload(RoleSettingsDto row)
  {
    var type = row.Section switch
    {
      "interface" => typeof(UserInterfaceDto),
      "protocol" => typeof(SettingsProtocolDto),
      "execution" => typeof(SettingsExecutionDto),
      "device-display" => typeof(DeviceDisplaySettingsDto),
      "hotkeys" => typeof(List<FileHotkeyDto>),
      _ => null
    };

    try
    {
      using var json = JsonDocument.Parse(row.Payload);
      if (type != null && JsonSerializer.Deserialize(row.Payload, type) == null ||
          type == null && json.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        throw new JsonException();
    }
    catch (JsonException ex)
    {
      throw new ValidationException($"{row.Role} / {row.Section}: у Payload неверный JSON или тип поля.", ex);
    }
  }

  public static void ValidateLayoutJson(string text)
  {
    try
    {
      using var json = JsonDocument.Parse(text);
      if (json.RootElement.ValueKind != JsonValueKind.Object)
        throw new JsonException();
    }
    catch (JsonException ex) { throw new ValidationException("Ожидается объект JSON.", ex); }
  }

  public static void ValidateLayoutXml(string text)
  {
    try
    {
      using var reader = XmlReader.Create(new StringReader(text),
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
      while (reader.Read()) { }
    }
    catch (XmlException ex) { throw new ValidationException($"Некорректный XML (строка {ex.LineNumber}).", ex); }
  }

  public static void ValidateVoltageRange(VoltageRange range)
  {
    if (!double.IsFinite(range.MinVoltage) || !double.IsFinite(range.MaxVoltage) ||
        !double.IsFinite(range.Step) || range.MinVoltage < 0 || range.MaxVoltage < range.MinVoltage ||
        range.Step <= 0 || range.Exceptions == null ||
        range.Exceptions.Any(x => !double.IsFinite(x) || x < range.MinVoltage || x > range.MaxVoltage))
      throw new ValidationException("Диапазон напряжений: проверьте границы, положительный шаг и значения исключений.");
  }
}
