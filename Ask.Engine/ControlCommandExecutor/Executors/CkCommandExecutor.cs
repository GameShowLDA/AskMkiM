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

      var relayModules = EquipmentService.ValidRelayModules
        ?? throw new InvalidOperationException("СК: модули коммутации не инициализированы.");
      var selection = context.CommandExecutionManager.RelayBuses;
      if (!selection.IsSelected && context.CommandExecutionManager.CommandsToExecute.Any(model => model is VshCommandModel))
        throw new InvalidOperationException("Структура шин не задана: необходимо выполнить ВШ.");

      bool explicitList = !string.IsNullOrWhiteSpace(command.PointsSourse) || command.BusList.Count is > 0 and < 8;
      var available = relayModules.Select(module =>
      {
        IReadOnlyList<SwitchingBus> lines;
        if (selection.IsSelected)
          lines = selection.SelectedLines(module);
        else if (BusConverter.TrySplitAbBus(module.BusType, out var a, out var b))
          lines = new[] { a, b };
        else
          lines = Array.Empty<SwitchingBus>();
        return (Module: module, Lines: lines);
      }).ToArray();
      if (explicitList && command.BusList.Any(bus => !available.Any(item => item.Lines.Contains(bus))))
        throw new InvalidOperationException("СК: одна или несколько шин отсутствуют в активной структуре ВШ.");

      var plan = available.Select(item => (item.Module,
        Lines: item.Lines.Where(bus => !explicitList || command.BusList.Contains(bus)).ToArray()))
        .Where(item => item.Lines.Length > 0).ToArray();
      if (selection.IsSelected)
      {
        selection.ValidateResetTargets(explicitList ? command.BusList : Enum.GetValues<SwitchingBus>()
          .Where(bus => bus is >= SwitchingBus.A1 and <= SwitchingBus.B4), relayModules);
        selection.ValidateCurrentStructure(plan.Select(item => item.Module));
      }

      foreach (var item in plan)
      {
        if (item.Lines.Any(bus => bus is >= SwitchingBus.A1 and <= SwitchingBus.A4) &&
            !await item.Module.PointManager.DisconnectingAllPointFromBusA(context.Console))
          throw new InvalidOperationException($"СК: не удалось отключить точки от шины A модуля {item.Module.NumberChassis}.{item.Module.Number}.");
        if (item.Lines.Any(bus => bus is >= SwitchingBus.B1 and <= SwitchingBus.B4) &&
            !await item.Module.PointManager.DisconnectingAllPointFromBusB(context.Console))
          throw new InvalidOperationException($"СК: не удалось отключить точки от шины B модуля {item.Module.NumberChassis}.{item.Module.Number}.");
      }
    }
  }
}
