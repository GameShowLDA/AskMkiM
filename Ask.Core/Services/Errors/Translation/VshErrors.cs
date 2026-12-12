using Ask.Core.Services.Errors.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace Ask.Core.Services.Errors.Translation
{
  public class VshErrors
  {
    /// <summary>
    /// Ошибка: в команде ВШ указана неверная структура стойки коммутации.
    /// </summary>
    public static ErrorItem InvalidVshBusStructure(
      int startLineNumber, string command, string numberStructure, string sourceFragment,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_InvalidVshBusStructure,
        SourceFragment = sourceFragment,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = $"В команде ВШ указана неверная структура стойки коммутации. Допускается только {numberStructure}."
      };

    /// <summary>
    /// Ошибка: в команде ВШ не указана структура стойки коммутации в конфигурации.
    /// </summary>
    public static ErrorItem NoneVshBusStructure(int startLineNumber, string command,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_NoneVshBusStructure,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = "Системная ошибка: в конфигурации не указана структура стройки коммутации. Проверьте конфигурацию."
      };

    /// <summary>
    /// Ошибка: в команде ВШ указана дублирующаяся структура стойки коммутации в конфигурации.
    /// </summary>
    public static ErrorItem DuplicateStand(int startLineNumber, string command, int standNumber,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_DuplicateStand,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = $"Системная ошибка: стойка {standNumber} указана в структуре шин более одного раза. Проверьте конфигурацию."
      };

    /// <summary>
    /// Ошибка: в команде ВШ указан неверный номер стойки коммутации в конфигурации.
    /// </summary>
    public static ErrorItem InvalidRackNumber(
      int startLineNumber, string command, int rackNumber, string sourceFragment,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_InvalidRackNumber,
        SourceFragment = sourceFragment,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = $"Стойка {rackNumber} отсутствует в конфигурации системы."
      };

    /// <summary>
    /// Ошибка: одна цепь соединяет несколько блоков одной стойки коммутации.
    /// </summary>
    public static ErrorItem BlocksFromSameRack(
      int startLineNumber,
      string command,
      int rackNumber,
      IEnumerable<int> blockNumbers,
      string sourceFragment,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_BlocksFromSameRack,
        SourceFragment = sourceFragment,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = $"В цепи подключения указаны блоки {string.Join(", ", blockNumbers)} одной стойки коммутации {rackNumber}."
      };
  }
}
