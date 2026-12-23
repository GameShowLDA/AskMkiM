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
    /// Ошибка: в команде ВШ не указана структура шин.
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
        Description = "В команде ВШ не указана структура шин. Укажите 2Ш, 4Ш, 6Ш или 8Ш."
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
    /// Ошибка: модуль не поддерживает назначенную пару шин выбранной структуры.
    /// </summary>
    public static ErrorItem UnsupportedModuleBusPairs(
      int startLineNumber, string command, string structure, string module, string missingPairs, string sourceFragment,
      [CallerMemberName] string callerName = "",
      [CallerFilePath] string callerFile = "",
      [CallerLineNumber] int callerLine = 0) => new()
      {
        SourceLineNumber = startLineNumber,
        Command = command,
        Code = ErrorCode.Vsh_UnsupportedModuleBusPairs,
        SourceFragment = sourceFragment,
        DebugInfo = $"{Path.GetFileName(callerFile)} → {callerName} (строка {callerLine})",
        Description = $"Модуль {module} не поддерживает шины {missingPairs}, необходимые для структуры {structure}."
      };

    /// <summary>Ошибка: адрес РМ принадлежит вспомогательному модулю группы ВШ.</summary>
    public static ErrorItem AuxiliaryModuleInRm(int line, string command, string address,
      string module, string leader, int pair, string? sourceFragment) => new()
    {
      SourceLineNumber = line,
      Command = command,
      Code = ErrorCode.Vsh_AuxiliaryModuleInRm,
      SourceFragment = sourceFragment,
      Description = $"Адрес РМ {address} относится к вспомогательному модулю {module} (А{pair}В{pair}) группы {leader}. В РМ разрешён только первый модуль группы."
    };

    /// <summary>Ошибка: в используемой группе ВШ не хватает модулей.</summary>
    public static ErrorItem IncompleteModuleGroup(int line, string command, int stand, string leader,
      int expected, int actual, string sourceFragment) => new()
    {
      SourceLineNumber = line,
      Command = command,
      Code = ErrorCode.Vsh_IncompleteModuleGroup,
      SourceFragment = sourceFragment,
      Description = $"Стойка {stand}, группа модуля {leader}: для {expected * 2}Ш требуется {expected} модулей, в конфигурации доступно {actual}."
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
  }
}
