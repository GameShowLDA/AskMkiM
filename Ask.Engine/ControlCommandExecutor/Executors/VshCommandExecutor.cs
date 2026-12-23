using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static.Messages;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandExecutor.Execution;

namespace Ask.Engine.ControlCommandExecutor.Executors
{
  internal class VshCommandExecutor : CommandExecutorBase, ICommandExecutor
  {
    private readonly Func<IReadOnlyList<RelaySwitchModuleDto>> loadConfiguration;

    public VshCommandExecutor() : this(() => BusInventory.ReadFromConfiguration().Modules ?? []) { }

    /// <summary>Позволяет проверить полный исполнитель с изолированной конфигурацией.</summary>
    internal VshCommandExecutor(Func<IReadOnlyList<RelaySwitchModuleDto>> loadConfiguration)
    {
      this.loadConfiguration = loadConfiguration;
    }

    public string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.VSH).DisplayName;

    public async Task ExecuteAsync(CommandExecutionContext context, ProtocolModel protocolModel)
    {
      var command = GetRequiredCommand<VshCommandModel>(context);
      var nameCommand = $"{command.CommandNumber} {command.Mnemonic}";
      var message = CommandMessages.FormatSourceLines(command.SourceLines);
      SetActiveLine(context, command);

      await CommandMessages.PublishCommandExecutionAsync(context.Console, nameCommand, message);

      var rsm = EquipmentService.ValidRelayModules
        ?? throw new InvalidOperationException("ВШ: модули коммутации не инициализированы.");
      await context.CommandExecutionManager.RelayBuses.ApplyAsync(command, rsm, context.Console, loadConfiguration());
    }
  }
}
