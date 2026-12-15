using Ask.Core.Shared.DTO.Protocol;

namespace Ask.Protocol.Messages.Models;

/// <summary>
/// Содержит накопленные сообщения об ошибках и информационные сообщения алгоритма проверки.
/// </summary>
public sealed class AlgorithmExecutionResult
{
  private readonly List<(ShowMessageModel Message, bool IsError)> _orderedMessages = new();

  /// <summary>
  /// Создаёт пустой результат выполнения алгоритма.
  /// </summary>
  public AlgorithmExecutionResult()
    : this(new List<ShowMessageModel>(), new List<ShowMessageModel>())
  {
  }

  /// <summary>
  /// Сообщения об ошибках алгоритма.
  /// </summary>
  public List<ShowMessageModel> Errors { get; }

  /// <summary>
  /// Информационные сообщения алгоритма.
  /// </summary>
  public List<ShowMessageModel> Info { get; }

  /// <summary>
  /// Создаёт результат алгоритма из заданных коллекций сообщений.
  /// </summary>
  /// <param name="errors">Сообщения об ошибках алгоритма.</param>
  /// <param name="info">Информационные сообщения алгоритма.</param>
  public AlgorithmExecutionResult(
    List<ShowMessageModel> errors,
    List<ShowMessageModel> info)
  {
    ArgumentNullException.ThrowIfNull(errors);
    ArgumentNullException.ThrowIfNull(info);

    Errors = errors;
    Info = info;
    _orderedMessages.AddRange(errors.Select(message => (message, true)));
    _orderedMessages.AddRange(info.Select(message => (message, false)));
  }

  /// <summary>
  /// Добавляет сообщения другого результата алгоритма.
  /// </summary>
  /// <param name="other">Добавляемый результат алгоритма.</param>
  public void AddRange(AlgorithmExecutionResult? other)
  {
    if (other == null)
    {
      return;
    }

    foreach (var (message, isError) in other.GetOrderedMessages())
    {
      if (isError) AddError(message);
      else AddInformation(message);
    }
  }

  public void AddError(ShowMessageModel message)
  {
    Errors.Add(message);
    _orderedMessages.Add((message, true));
  }

  public void AddInformation(ShowMessageModel message)
  {
    Info.Add(message);
    _orderedMessages.Add((message, false));
  }

  internal (ShowMessageModel Message, bool IsError)[] GetOrderedMessages()
  {
    var legacy = Errors.Select(message => (Message: message, IsError: true))
      .Concat(Info.Select(message => (Message: message, IsError: false))).ToArray();
    var remaining = legacy.GroupBy(entry => entry).ToDictionary(group => group.Key, group => group.Count());
    var ordered = new List<(ShowMessageModel, bool)>(legacy.Length);
    foreach (var entry in _orderedMessages)
    {
      if (!remaining.TryGetValue(entry, out int count) || count == 0) continue;
      remaining[entry] = count - 1;
      ordered.Add(entry);
    }
    foreach (var entry in legacy)
    {
      if (remaining[entry] <= 0) continue;
      remaining[entry]--;
      ordered.Add(entry);
    }
    return ordered.ToArray();
  }

  /// <summary>
  /// Создаёт результат, содержащий только сообщения об ошибках.
  /// </summary>
  /// <param name="errors">Сообщения об ошибках алгоритма.</param>
  /// <returns>Результат алгоритма без информационных сообщений.</returns>
  public static AlgorithmExecutionResult FromErrors(List<ShowMessageModel> errors)
  {
    ArgumentNullException.ThrowIfNull(errors);
    return new AlgorithmExecutionResult(errors, new List<ShowMessageModel>());
  }
}
