using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using System.Windows.Controls;

namespace Ask.Core.Shared.Interfaces.UiInterfaces
{
  /// <summary>
  /// Интерфейс для отображения сообщений пользователю и управления действиями, доступными при ошибках.
  /// </summary>
  public interface IUserInteractionService : IMessageOutputService
  {
    IButtonService ButtonService { get; set; }

    /// <summary>
    /// Асинхронно ожидает выбора пользователя (повторить, продолжить, завершить) после сообщения.
    /// </summary>
    /// <param name="loop">Признак обязательного интерактивного режима.</param>
    /// <param name="deviceTask">Признак аппаратной операции.</param>
    /// <param name="canContinue">Признак доступности продолжения после последней попытки.</param>
    /// <returns>Выбранное пользователем действие.</returns>
    Task<UserAction> WaitUserActionAsync(
      bool loop = false,
      bool deviceTask = false,
      bool canContinue = true);

    /// <summary>
    /// Ожидает выбора между повтором операции и переходом к следующей операции.
    /// </summary>
    /// <returns>Выбранное пользователем действие.</returns>
    Task<UserAction> WaitRetryOrContinueAsync() =>
      WaitUserActionAsync(loop: true, deviceTask: true, canContinue: true);

    /// <summary>
    /// Запрашивает повтор команды программы контроля после обнаружения ошибок.
    /// </summary>
    /// <param name="errorCount">Количество ошибок текущей попытки команды.</param>
    /// <param name="commandNumber">Номер выполненной команды программы контроля.</param>
    /// <param name="mnemonic">Мнемоника выполненной команды.</param>
    /// <returns>Действие, выбранное оператором.</returns>
    Task<UserAction> ConfirmControlProgramCommandRetryAsync(int errorCount, string commandNumber, string mnemonic) =>
      WaitUserActionAsync();

    /// <summary>
    /// Ожидает продолжения или завершения после отрицательного ответа на ЦУ.
    /// В интерфейсе выполнения повтор измерения для этого ожидания не предлагается.
    /// </summary>
    Task<UserAction> WaitForCuResumeAsync() =>
      WaitUserActionAsync(loop: true, deviceTask: true, canContinue: true);

    CancellationToken GetCancellationToken();

    void AddError(ErrorItem errorItem);

    UserControl GetControl();
  }
}
