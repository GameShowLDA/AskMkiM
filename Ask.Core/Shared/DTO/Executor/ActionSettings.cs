using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using System.Windows.Controls;
using static Ask.Core.Shared.Metadata.Static.DelegateManager;

namespace Ask.Core.Shared.DTO.Executor
{
  /// <summary>
  /// Настройки выполнения действия.
  /// </summary>
  public sealed class ActionSettings
  {
    /// <summary>
    /// Делегат запуска.
    /// </summary>
    public required StartDelegate StartDelegate { get; init; }

    /// <summary>
    /// Делегат остановки.
    /// </summary>
    public StopDelegate? StopDelegate { get; init; }

    /// <summary>
    /// Делегат возврата.
    /// </summary>
    public ReturnDelegate? ReturnDelegate { get; init; }

    /// <summary>
    /// Делегат предварительных действий.
    /// </summary>
    public PreActionDelegate? PreActionDelegate { get; init; }

    /// <summary>
    /// Действие после сброса оборудования и до формирования итогового протокола.
    /// </summary>
    public Func<Task>? AfterEquipmentResetDelegate { get; set; }

    /// <summary>
    /// Выполнять проверку питания.
    /// </summary>
    public bool CheckPower { get; init; } = true;

    /// <summary>
    /// Тип выполняемой проверки.
    /// </summary>
    public CheckType CheckType { get; init; } = CheckType.None;

    /// <summary>
    /// Режим выполнения.
    /// </summary>
    public string Mode { get; set; }

    /// <summary>
    /// Автоматически добавлять сообщения об ошибках выполнения в итоговое заключение.
    /// </summary>
    public bool AccumulateErrorMessages { get; init; }

    /// <summary>
    /// Имя запускаемого процесса.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Операция получения имени запускаемого процесса перед началом выполнения.
    /// </summary>
    public Func<string?>? NameProvider { get; init; }

    /// <summary>
    /// Время начала выполнения.
    /// </summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>Дата и время фактического начала выполнения.</summary>
    public DateTime StartedAt { get; set; }

    /// <summary>Текст исходной программы контроля, использованной при запуске.</summary>
    public string? ControlProgramSource { get; set; }

    /// <summary>Обозначение объекта контроля из команды ОК.</summary>
    public string? ControlObjectCode { get; set; }

    /// <summary>Наименование объекта контроля из команды ОК.</summary>
    public string? ControlObjectName { get; set; }

    /// <summary>
    /// Время, затраченное на выполнение теста.
    /// </summary>
    public TimeSpan ExecutionDuration { get; set; }

    /// <summary>
    /// Результаты выполненных тестов.
    /// </summary>
    public List<DeviceExecutionResult> DeviceResults { get; } = [];

    /// <summary>
    /// Ошибки, сформированные во время выполнения действия.
    /// </summary>
    public List<string> ExecutionErrors { get; } = new();

    /// <summary>
    /// Подтверждённые входные параметры текущего выполнения.
    /// </summary>
    public List<string> InputParameters { get; } = new();

  }
}
