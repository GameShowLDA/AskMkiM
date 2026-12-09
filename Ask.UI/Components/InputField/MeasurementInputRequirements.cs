using System;

namespace Ask.UI.Components.InputField
{
  /// <summary>
  /// Определяет поля, которые нужно заполнить перед запуском измерения.
  /// </summary>
  [Flags]
  public enum MeasurementInputRequirements
  {
    /// <summary>Список обязательных полей не настроен.</summary>
    None = 0,

    /// <summary>Начальная точка.</summary>
    FirstPoint = 1 << 0,

    /// <summary>Конечная точка.</summary>
    LastPoint = 1 << 1,

    /// <summary>Электрический параметр.</summary>
    Electrical = 1 << 2,

    /// <summary>Время выполнения.</summary>
    Time = 1 << 3,

    /// <summary>Напряжение.</summary>
    Voltage = 1 << 4,

    /// <summary>Время нарастания.</summary>
    RampTime = 1 << 5,
  }
}
