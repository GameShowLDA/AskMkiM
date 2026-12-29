using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Engine.Base.GroupMethod;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Engine.ControlCommandExecutor.BaseStrategies;

namespace Ask.Engine.ControlCommandExecutor.Executors
{
  internal class OtCommandExecutor : CommandExecutorBase, ICommandExecutor
  {
    public string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.OT).DisplayName;

    public async Task ExecuteAsync(CommandExecutionContext context, ProtocolModel protocolModel)
    {
      var command = GetRequiredCommand<OtCommandModel>(context);
      SetActiveLine(context, command);

      var nameCommand = $"{command.CommandNumber} {command.Mnemonic}";
      var message = CommandMessages.FormatSourceLines(command.SourceLines) +
        DeviceManager.RelayModule.BusManager.FormatExplicitPointPlan(command.BusPointsDictionary);

      await CommandMessages.PublishCommandExecutionAsync(context.Console, nameCommand, message);

      await DeviceManager.RelayModule.BusManager.ValidatePointBusOperationsAsync(
        command.BusPointsDictionary, context, prepareForConnect: false);
      foreach (var item in command.BusPointsDictionary.Keys)
      {
        await DisconnectPointsAsync(item, command.BusPointsDictionary[item], context.Console, context.CommandExecutionManager.RelayBuses.IsSelected);
      }

      if (command.Time > 0)
      {
        await DelayAsync(command.Time, command.TimeSource, context.Console);
        await DeviceManager.RelayModule.BusManager.ValidatePointBusOperationsAsync(
          command.BusPointsDictionary, context, prepareForConnect: true);

        foreach (var item in command.BusPointsDictionary.Keys)
        {
          await ConnectPointsAsync(item, command.BusPointsDictionary[item], context.Console, context.CommandExecutionManager.RelayBuses.IsSelected);
        }
      }
    }

    private async Task ConnectPointsAsync(SwitchingBus bus, List<PointModel> pointModels, IUserInteractionService interactionService, bool preserveStructure)
    {
      var uniqueModules = pointModels.Select(p => (p.DeviceNumber, p.ModuleNumber)).Distinct().ToList();

      foreach (var item in uniqueModules)
      {
        var module = GetModuleOrThrow(new PointModel
        {
          DeviceNumber = item.DeviceNumber,
          ModuleNumber = item.ModuleNumber,
          PointNumber = 0
        });
        if (!preserveStructure && !await module.BusManager.ConnectBusAsync(bus, interactionService))
          throw new InvalidOperationException($"Не удалось подключить шину {bus} модуля {item.DeviceNumber}.{item.ModuleNumber}.");
      }

      var pointBus = bus.ToString().StartsWith("A") ? BusPoint.A : BusPoint.B;
      await RelayPointBatchCommutator.ConnectPointsAsync(pointModels, pointBus, interactionService, requireSuccess: true);
    }

    private async Task DisconnectPointsAsync(SwitchingBus bus, List<PointModel> pointModels, IUserInteractionService interactionService, bool preserveStructure)
    {
      var uniqueModules = pointModels.Select(p => (p.DeviceNumber, p.ModuleNumber)).Distinct().ToList();

      var pointBus = bus.ToString().StartsWith("A") ? BusPoint.A : BusPoint.B;
      await RelayPointBatchCommutator.DisconnectPointsAsync(pointModels, pointBus, interactionService, requireSuccess: true);

      foreach (var item in uniqueModules)
      {
        var module = GetModuleOrThrow(new PointModel
        {
          DeviceNumber = item.DeviceNumber,
          ModuleNumber = item.ModuleNumber,
          PointNumber = 0
        });
        if (!preserveStructure && !await module.BusManager.DisconnectBusAsync(bus, interactionService))
          throw new InvalidOperationException($"Не удалось отключить шину {bus} модуля {item.DeviceNumber}.{item.ModuleNumber}.");
      }
    }

    private static Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule.IRelaySwitchModule GetModuleOrThrow(PointModel point)
    {
      return EquipmentService.GetModuleByPoint(point)
        ?? throw new InvalidOperationException(
          $"Модуль коммутации не найден для [{point.DeviceNumber}.{point.ModuleNumber}]. " +
          "Проверьте выполнение РМ и валидацию точек.");
    }

    /// <summary>ОТ хранит числовую часть времени в исходных единицах, поэтому учитываем суффикс.</summary>
    private async Task DelayAsync(double? time, string? timeSource, IUserInteractionService interactionService)
    {
      bool milliseconds = timeSource?.EndsWith("мс", StringComparison.OrdinalIgnoreCase) == true ||
        timeSource?.EndsWith("мc", StringComparison.OrdinalIgnoreCase) == true ||
        timeSource?.EndsWith("ms", StringComparison.OrdinalIgnoreCase) == true;
      double seconds = (time ?? 0) / (milliseconds ? 1000 : 1);
      await ExecutionMessages.PublishDelayBeforeEnablingAsync(seconds, interactionService);
      await interactionService.DelayWithPauseAsync(TimeSpan.FromSeconds(seconds));
    }
  }
}
