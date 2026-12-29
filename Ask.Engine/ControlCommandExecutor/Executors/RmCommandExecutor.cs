using Ask.Core.Services.EventCore.Adapters;
using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Static.Messages;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandExecutor.Execution;

namespace Ask.Engine.ControlCommandExecutor.Executors
{
  internal class RmCommandExecutor : CommandExecutorBase, ICommandExecutor
  {
    private readonly Func<IReadOnlyList<RelaySwitchModuleDto>> loadConfiguration;
    private readonly EquipmentService.EquipmentLookup lookup;

    public RmCommandExecutor() : this(() => BusInventory.ReadFromConfiguration().Modules ?? [],
      EquipmentService.EquipmentLookup.Default) { }

    /// <summary>Позволяет выполнить РМ и подготовку ВШ с изолированными источниками конфигурации.</summary>
    internal RmCommandExecutor(Func<IReadOnlyList<RelaySwitchModuleDto>> loadConfiguration, EquipmentService.EquipmentLookup lookup)
    {
      this.loadConfiguration = loadConfiguration;
      this.lookup = lookup;
    }
    public string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.RM).DisplayName;

    public async Task ExecuteAsync(CommandExecutionContext context, ProtocolModel protocolModel)
    {

      var command = GetRequiredCommand<RmCommandModel>(context);
      SetActiveLine(context, command);

      var nameCommand = $"{command.CommandNumber} {command.Mnemonic}";
      var message = CommandMessages.FormatSourceLines(command.SourceLines);

      await CommandMessages.PublishCommandExecutionAsync(context.Console, nameCommand, message);

      var points = command.GetAllDestinationPoints();

      List<PointModel> pointsModel = PointModel.ConvertToPointModels(points);
      var currentProgram = context.CommandExecutionManager.CommandsToExecute;
      var followingCommands = currentProgram.SkipWhile(model => !ReferenceEquals(model, command))
        .Skip(1).TakeWhile(model => model is not RmCommandModel).ToArray();
      var vshModels = followingCommands.OfType<VshCommandModel>().Where(vsh => vsh.HasModuleInventory).ToArray();
      if (vshModels.Length > 0)
      {
        var configuration = loadConfiguration();
        foreach (var vsh in vshModels)
          RelayBusSelection.ValidateTranslatedPlan(vsh, configuration);
      }
      var requiredModules = vshModels.SelectMany(vsh => vsh.ModuleAssignments)
        .Distinct().ToArray();
      var explicitPoints = followingCommands.SelectMany(model => model switch
      {
        PtCommandModel pt => pt.BusPointsDictionary.Values.SelectMany(list => list),
        OtCommandModel ot => ot.BusPointsDictionary.Values.SelectMany(list => list),
        _ => Enumerable.Empty<PointModel>(),
      }).Distinct().ToArray();

      await EquipmentService.AnalyzePoints(pointsModel, command.PointsMap, context.Console,
        requiredModules, explicitPoints, lookup);

      var unique = context.GetUniqueMeasurementDevices();

      List<IAttachableDevice> devices = new();
      if (EquipmentService.ValidRelayModules != null)
      {
        devices.AddRange(EquipmentService.ValidRelayModules);
      }

      if (EquipmentService.ValidSwitchingDevice != null)
      {
        devices.Add(EquipmentService.ValidSwitchingDevice);
      }

      if (unique.Contains(MeasurementDevice.Multimeter))
      {
        var meter = await EquipmentService.GetFastMeterOrThrow(context.Console);
        await meter.ConnectableManager.InitializeAsync(context.Console);
        devices.Add(meter);
      }

      if (unique.Contains(MeasurementDevice.BreakdownTester))
      {
        var breakDown = await EquipmentService.GetBreakdownTesterOrThrow(context.Console);
        await breakDown.ConnectableManager.InitializeAsync(context.Console);
        devices.Add(breakDown);
      }

      ExecutionEventAdapter.RaiseDevicesChanged(devices);
    }
  }
}
