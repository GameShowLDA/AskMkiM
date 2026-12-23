using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static.Messages;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;

namespace Ask.Engine.ControlCommandExecutor.Executors
{
  internal class CkCommandExecutor : CommandExecutorBase, ICommandExecutor
  {
    public string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.CK).DisplayName;

    public async Task ExecuteAsync(CommandExecutionContext context, ProtocolModel protocolModel)
    {
      var command = GetRequiredCommand<CkCommandModel>(context);
      string nameCommand = $"{command.CommandNumber} {command.Mnemonic}";
      var message = CommandMessages.FormatSourceLines(command.SourceLines);
      SetActiveLine(context, command);

      await CommandMessages.PublishCommandExecutionAsync(context.Console, nameCommand, message);

      var relayModules = EquipmentService.ValidRelayModules;
      var selection = context.CommandExecutionManager.RelayBuses;
      if (selection.IsSelected)
      {
        foreach (var module in relayModules)
        {
          var selected = selection.SelectedLines(module);
          if (selected.Any(bus => bus is >= SwitchingBus.A1 and <= SwitchingBus.A4 && command.BusList.Contains(bus)))
            await module.PointManager.DisconnectingAllPointFromBusA(context.Console);
          if (selected.Any(bus => bus is >= SwitchingBus.B1 and <= SwitchingBus.B4 && command.BusList.Contains(bus)))
            await module.PointManager.DisconnectingAllPointFromBusB(context.Console);
        }
        return;
      }

      if (context.CommandExecutionManager.CommandsToExecute.Any(model => model is VshCommandModel))
        throw new InvalidOperationException("Структура шин не задана: необходимо выполнить ВШ.");

      foreach (var realysModule in relayModules)
      {
        BusConverter.TrySplitAbBus(realysModule.BusType, out SwitchingBus busA, out SwitchingBus busB);
        if (command.BusList.Contains(busA))
        {
          await realysModule.PointManager.DisconnectingAllPointFromBusA(context.Console);
        }
        if (command.BusList.Contains(busB))
        {
          await realysModule.PointManager.DisconnectingAllPointFromBusB(context.Console);
        }
      }
    }
  }
}
