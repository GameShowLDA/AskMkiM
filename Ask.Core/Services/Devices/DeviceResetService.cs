using Ask.Core.Services.UI;
using Ask.Core.Services.Errors.Device;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using System.Windows.Media;
using static Ask.LogLib.LoggerUtility;

namespace Ask.Core.Services.Devices;

/// <summary>
/// Сбрасывает заданные устройства по их индивидуальным каналам связи.
/// </summary>
public static class DeviceResetService
{
  /// <summary>
  /// Последовательно сбрасывает уникальные устройства.
  /// </summary>
  /// <param name="devices">Устройства, участвующие в текущей проверке.</param>
  /// <param name="messageService">Сервис вывода сообщений и выбора действия при ошибке.</param>
  /// <param name="cancellationToken">Токен отмены операции.</param>
  /// <param name="showTestCompletionHeader">
  /// Признак вывода заголовка завершения теста перед сбросом.
  /// </param>
  /// <param name="requireSuccessfulReset">Не разрешать продолжение подготовки РМ после неудачного сброса.</param>
  public static async Task ResetDevicesAsync(
    IEnumerable<IDevice?> devices,
    IUserInteractionService? messageService = null,
    CancellationToken cancellationToken = default,
    bool showTestCompletionHeader = false,
    bool requireSuccessfulReset = false)
  {
    ArgumentNullException.ThrowIfNull(devices);
    bool mandatoryFinalization = EquipmentExecutionContext.IsMandatoryFinalization;

    if (showTestCompletionHeader && messageService != null)
    {
      try
      {
        await messageService.AppendEmptyLineAsync();
        await messageService.ShowMessageAsync(
          new ShowMessageModel(
            header: "Завершение теста",
            type: ShowMessageModel.MessageType.Command),
          IsBlockStart: true,
          skipPause: true,
          ignoreOutputValidation: true);
      }
      catch (Exception ex)
      {
        LogException("Ошибка вывода заголовка финального сброса оборудования.", ex);

        if (!mandatoryFinalization)
        {
          throw;
        }
      }
    }

    foreach (var device in GetUniqueDevices(devices))
    {
      bool retry;
      do
      {
        if (!mandatoryFinalization)
        {
          cancellationToken.ThrowIfCancellationRequested();
        }

        retry = false;

        bool reset;
        string? error = null;
        DeviceNoResponseException? noResponse = null;
        try
        {
          reset = await ResetDeviceAsync(device, messageService);
          if (!reset)
          {
            error = $"Сброс не завершён для {GetDeviceLabel(device)}.";
          }
        }
        catch (OperationCanceledException) when (!mandatoryFinalization)
        {
          throw;
        }
        catch (DeviceNoResponseException ex)
        {
          reset = false;
          error = ex.Message;
          noResponse = ex;
          LogException($"Нет ответа при адресном сбросе {GetDeviceLabel(device)}.", ex, isDeviceLog: true);
        }
        catch (Exception ex)
        {
          reset = false;
          error = ex.Message;
          LogException($"Ошибка адресного сброса {GetDeviceLabel(device)}.", ex, isDeviceLog: true);
        }

        try
        {
          if (device is IRelaySwitchModule)
          {

          }
          else
          {
            if (noResponse != null && messageService != null)
            {
              noResponse.Operation = "Сброс устройства";
              await messageService.ShowMessageAsync(noResponse.ToMessage(), SkipStepModeCheck: true, skipPause: true);
            }
            else
              await ShowResultAsync(device, reset, error, messageService);
          }
        }
        catch (Exception ex)
        {
          LogException(
            $"Ошибка вывода результата адресного сброса {GetDeviceLabel(device)}.",
            ex,
            isDeviceLog: true);

          if (!mandatoryFinalization)
          {
            throw;
          }
        }

        if (!reset && requireSuccessfulReset && messageService == null && !mandatoryFinalization)
          throw new InvalidOperationException(error ?? $"Сброс не завершён для {GetDeviceLabel(device)}.");

        if (reset || messageService == null || mandatoryFinalization)
        {
          continue;
        }

        var action = noResponse != null
          ? await messageService.WaitUserActionAsync(deviceTask: true, canContinue: false)
          : await messageService.WaitRetryOrContinueAsync();
        if (action == UserAction.Abort)
          throw new OperationCanceledException(messageService.GetCancellationToken());
        retry = action == UserAction.Retry;
        messageService.ButtonService?.ShowOnlyStopAndFinishButtons();
        if (!retry && requireSuccessfulReset)
          throw new InvalidOperationException(error ?? $"Сброс не завершён для {GetDeviceLabel(device)}.");
      }
      while (retry);
    }
  }

  private static IEnumerable<IDevice> GetUniqueDevices(IEnumerable<IDevice?> devices)
  {
    return devices
      .Where(static device => device?.ConnectableManager != null)
      .Cast<IDevice>()
      .DistinctBy(static device => (
        device.DeviceType,
        device is IAttachableDevice attachable ? attachable.NumberChassis : 0,
        device.Number,
        device.ConnectionDetails));
  }

  private static async Task<bool> ResetDeviceAsync(
    IDevice device,
    IUserInteractionService? messageService)
  {
    if (device is IRelaySwitchModule relayModule)
    {
      bool disconnected = false;
      bool busesDisconnected = false;
      try
      {
        disconnected = await relayModule.PointManager.DisconnectingAllPoint(messageService);
      }
      finally
      {
        busesDisconnected = await DisconnectActiveBusesAsync(relayModule, messageService);
      }

      if (!disconnected)
      {
        LogError(
          $"{GetDeviceLabel(device)}: не удалось физически отключить все точки МКР перед адресным сбросом.",
          isDeviceLog: true);
      }

      return disconnected && busesDisconnected;
    }

    return await device.ConnectableManager.ResetAsync();
  }

  /// <summary>
  /// Отключает шины МКР, которые отмечены подключёнными в текущем состоянии устройства.
  /// </summary>
  /// <param name="relayModule">Модуль МКР.</param>
  /// <param name="messageService">Сервис вывода сообщений и выбора действия при ошибке.</param>
  /// <returns>
  /// <see langword="true"/>, если все активные шины отключены или активных шин нет;
  /// иначе <see langword="false"/>.
  /// </returns>
  private static async Task<bool> DisconnectActiveBusesAsync(
    IRelaySwitchModule relayModule,
    IUserInteractionService? messageService)
  {
    bool success = true;
    var activeBuses = relayModule.BusManager
      .GetConnectedBuses()
      .Select(static connection => connection.Bus)
      .ToArray();

    foreach (var bus in activeBuses)
    {
      try
      {
        if (!await relayModule.BusManager.DisconnectBusAsync(bus, messageService))
        {
          success = false;
        }
      }
      catch (Exception ex)
      {
        success = false;
        LogException($"Ошибка отключения активной шины {bus} у {GetDeviceLabel(relayModule)}.", ex, isDeviceLog: true);
      }
    }

    return success;
  }

  private static async Task ShowResultAsync(
    IDevice device,
    bool reset,
    string? error,
    IUserInteractionService? messageService)
  {
    string label = GetDeviceLabel(device);
    string logResult = reset
      ? "Сброс выполнен успешно."
      : string.IsNullOrWhiteSpace(error)
        ? "Сброс не выполнен."
        : $"Сброс не выполнен: {error}";

    if (reset)
    {
      LogInformation($"{label}: {logResult}", isDeviceLog: true);
    }
    else
    {
      LogError($"{label}: {logResult}", isDeviceLog: true);
    }

    if (messageService == null)
    {
      return;
    }

    await messageService.ShowMessageAsync(
      new ShowMessageModel(
        header: label,
        message: "Сброс устройства",
        messageColor: reset ? Colors.SeaGreen : Colors.IndianRed,
        type: reset
          ? ShowMessageModel.MessageType.Success
          : ShowMessageModel.MessageType.Error)
      {
        IsDeviceMessage = true,
        IndentLevel = 1,
      },
      skipPause: true);
  }

  private static string GetDeviceLabel(IDevice device)
  {
    return device is IAttachableDevice attachable
      ? $"{device.Name}({attachable.NumberChassis}.{device.Number})"
      : $"{device.Name}({device.Number})";
  }
}
