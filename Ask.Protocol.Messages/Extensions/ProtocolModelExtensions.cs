using Ask.Core.Shared.DTO.Protocol;
using Ask.Protocol.Messages.Models;

namespace Ask.Protocol.Messages.Extensions;

/// <summary>
/// Добавляет результаты выполнения алгоритмов в модель протокола.
/// </summary>
public static class ProtocolModelExtensions
{
  /// <summary>
  /// Добавляет ошибки и информационные сообщения алгоритма к результатам команды.
  /// </summary>
  /// <param name="protocolModel">Модель протокола выполнения программы контроля.</param>
  /// <param name="commandKey">Ключ команды в модели протокола.</param>
  /// <param name="result">Накопленные сообщения результата выполнения алгоритма.</param>
  public static void AddResult(
    this ProtocolModel protocolModel,
    string commandKey,
    AlgorithmExecutionResult result)
  {
    ArgumentNullException.ThrowIfNull(protocolModel);
    ArgumentException.ThrowIfNullOrWhiteSpace(commandKey);
    ArgumentNullException.ThrowIfNull(result);

    foreach (var (message, isError) in result.GetOrderedMessages())
    {
      if (isError) protocolModel.AddError(commandKey, message);
      else protocolModel.AddInformation(commandKey, message);
    }
  }
}
