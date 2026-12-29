using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.PowerSupply;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule.Capabilities;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.PowerSupply.Capabilities;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice.Capabilities;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Engine.ControlCommandExecutor.Executors;
using Moq;
using System.Globalization;

namespace Ask.Engine.UnitTests.ControlCommandExecutor.Executors;

public sealed class ViCommandExecutorTests : IDisposable
{
  [Fact]
  public async Task ExecuteAsync_ConfigureAndConnect_SwitchesOnlyWithoutOutputVoltage()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(operations);
    var command = CreateCommand(ViOperation.ConfigureAndConnect);
    command.Voltage = 24m;
    command.Current = 0.4m;
    command.PositiveBus = SwitchingBus.A2;
    command.NegativeBus = SwitchingBus.B2;

    await ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object);

    Assert.Equal(
      ["source:init", "switch:init", "output:off", "current:0.4", "voltage:24", "pint:connect:AB2:delay", "output:on", "mode:ConstantVoltage"],
      operations);
  }

  [Fact]
  public async Task ExecuteAsync_ConfigureWithoutBuses_DisconnectsPintAndEnablesOutput()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(
      operations,
      [new DeviceConnectionInfo(SwitchingBusNew.AB3, "ПИНТ")]);
    var command = CreateCommand(ViOperation.ConfigureWithoutBuses);
    command.Voltage = 12m;
    command.Current = 0.1m;

    await ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object);

    Assert.Equal(
      ["source:init", "switch:init", "output:off", "current:0.1", "voltage:12", "pint:disconnect:AB3:delay", "output:on"],
      operations);
  }

  [Fact]
  public async Task ExecuteAsync_DisconnectAndRelease_TurnsOutputOffAndResetsSetpoints()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(
      operations,
      [new DeviceConnectionInfo(SwitchingBusNew.AB2, "ПИНТ")],
      minimumVoltage: 0.1m,
      minimumCurrent: 0.01m);
    var command = CreateCommand(ViOperation.DisconnectAndRelease);

    await ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object);

    Assert.Equal(
      ["source:init", "switch:init", "output:off", "pint:disconnect:AB2:delay", "voltage:0.1", "current:0.01"],
      operations);
  }

  [Fact]
  public async Task ExecuteAsync_ConnectionFailure_DoesNotEnableOutput()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(operations, pintConnectionResult: false);
    var command = CreateCommand(ViOperation.ConfigureAndConnect);
    command.Voltage = 24m;
    command.Current = 0.4m;
    command.PositiveBus = SwitchingBus.A2;
    command.NegativeBus = SwitchingBus.B2;

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object));

    Assert.DoesNotContain("output:on", operations);
  }

  [Fact]
  public async Task ExecuteAsync_CurrentRegulation_DisablesOutputAndDisconnectsPint()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(
      operations,
      [new DeviceConnectionInfo(SwitchingBusNew.AB2, "ПИНТ")],
      regulationMode: PowerSupplyRegulationMode.ConstantCurrent);
    var command = CreateCommand(ViOperation.ConfigureAndConnect);
    command.Voltage = 24m;
    command.Current = 0.4m;
    command.PositiveBus = SwitchingBus.A2;
    command.NegativeBus = SwitchingBus.B2;

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object));

    Assert.Equal("output:off", operations[^2]);
    Assert.Equal("pint:disconnect:AB2:delay", operations[^1]);
  }

  [Fact]
  public async Task ExecuteAsync_WithFastCondition_SkipsPintSwitchingDelay()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(operations);
    var command = CreateCommand(ViOperation.ConfigureAndConnect);
    command.AlgorithmKey.Add("Б");
    command.Voltage = 24m;
    command.Current = 0.4m;
    command.PositiveBus = SwitchingBus.A2;
    command.NegativeBus = SwitchingBus.B2;

    await ExecuteAsync(command, equipment.PowerSupply.Object, equipment.SwitchingDevice.Object);

    Assert.Contains("pint:connect:AB2:no-delay", operations);
  }

  [Fact]
  public async Task ExecuteAsync_BusPairWithoutRelayModule_RejectsConnection()
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(operations);
    var command = CreateCommand(ViOperation.ConfigureAndConnect);
    command.Voltage = 24m;
    command.Current = 0.4m;
    command.PositiveBus = SwitchingBus.A2;
    command.NegativeBus = SwitchingBus.B2;

    await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteAsync(
      command,
      equipment.PowerSupply.Object,
      equipment.SwitchingDevice.Object,
      SupportedBusPairs.AB3));

    Assert.Empty(operations);
  }

  [Theory]
  [InlineData("active")]
  [InlineData("reset")]
  [InlineData("unsupported")]
  [InlineData("not-executed")]
  public async Task ExecuteAsync_ActiveRackPairAndHardwareCapabilitiesAreCheckedBeforeSourceInitialization(string scenario)
  {
    var operations = new List<string>();
    var equipment = CreateEquipment(operations);
    var firstLines = new HashSet<SwitchingBus>();
    var secondLines = new HashSet<SwitchingBus>();
    IRelaySwitchModule FakeModule(int chassis, int number, HashSet<SwitchingBus> connected)
    {
      var module = new Mock<IRelaySwitchModule>();
      var bus = new Mock<IBusManager>();
      var points = new Mock<IPointManager>();
      module.SetupGet(m => m.NumberChassis).Returns(chassis);
      module.SetupGet(m => m.Number).Returns(number);
      module.SetupProperty(m => m.BusType, SwitchingBusNew.AB2);
      module.SetupProperty(m => m.PointCount, 100);
      module.Setup(m => m.Convert()).Returns(() => new RelaySwitchModuleDto { NumberChassis = chassis,
        Number = number, NumberRack = 5, PointCount = 100, BusType = SwitchingBusNew.AB2 });
      module.SetupGet(m => m.BusManager).Returns(bus.Object);
      module.SetupGet(m => m.PointManager).Returns(points.Object);
      points.Setup(p => p.GetConnectedPoints()).Returns(Array.Empty<PointConnectionInfo>());
      bus.Setup(b => b.GetConnectedBuses()).Returns(() => connected.Select(line => new BusConnectionInfo(line, true)).ToArray());
      bus.Setup(b => b.ConnectBusAsync(It.IsAny<SwitchingBus>(), It.IsAny<IUserInteractionService>()))
        .ReturnsAsync((SwitchingBus line, IUserInteractionService? _) => { connected.Add(line); return true; });
      return module.Object;
    }

    var leader = FakeModule(2, 1, firstLines);
    var auxiliary = FakeModule(3, 2, secondLines);
    var modules = new[] { leader, auxiliary };
    var configuration = modules.Select(module => module.Convert()).ToArray();
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([2, 3], [5], configuration), supplies:
      [new(1, 17, 2, 0m, 150m, .1m, 0m, 5m, .001m)]);
    var translation = analyzer.BuildTranslation("10 ОК TEST\n30 РМ 1=2.1.1\n40 ВШ 4Ш:5\n50 ВИ *1,24В,400мА,+A2,-B2*\n90 КЦ");
    Assert.All(translation.Models, model => Assert.Empty(model.Errors));
    var vi = Assert.Single(translation.Models.OfType<ViCommandModel>());
    var vsh = Assert.Single(translation.Models.OfType<VshCommandModel>());
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var previous = property.GetValue(null);
    setter.Invoke(null, [modules.ToList()]);
    try
    {
      var interaction = new Mock<IUserInteractionService>();
      interaction.Setup(service => service.GetCancellationToken()).Returns(CancellationToken.None);
      interaction.Setup(service => service.ShowMessageAsync(It.IsAny<ShowMessageModel>(), It.IsAny<bool>(),
        It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
        .Returns(Task.CompletedTask);
      var editor = new Mock<ITextEditorAdapter>().Object;
      var manager = new CommandExecutionManager(interaction.Object, editor, translation.Models, null);
      if (scenario != "not-executed")
        await manager.RelayBuses.ApplyAsync(vsh, modules, interaction.Object, configuration);
      if (scenario == "reset")
        secondLines.Clear();
      var executor = new ViCommandExecutor(
        (_, _, _) => Task.FromResult<IPowerSupply?>(equipment.PowerSupply.Object),
        (_, _) => Task.FromResult<ISwitchingDevice?>(equipment.SwitchingDevice.Object),
        (_, _) => Task.FromResult(scenario == "unsupported" ? SupportedBusPairs.AB1 : SupportedBusPairs.All));
      var context = new CommandExecutionContext(manager, vi, interaction.Object, editor, "");
      if (scenario == "active")
      {
        await executor.ExecuteAsync(context, new ProtocolModel());
        Assert.Contains("output:on", operations);
        Assert.Contains("pint:connect:AB2:delay", operations);
        Assert.True(secondLines.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
      }
      else
      {
        await Assert.ThrowsAsync<InvalidOperationException>(() => executor.ExecuteAsync(context, new ProtocolModel()));
        Assert.Empty(operations);
      }
    }
    finally { setter.Invoke(null, [previous]); }
  }

  public void Dispose() => EquipmentService.ClearUsedDevices();

  private static async Task ExecuteAsync(
    ViCommandModel command,
    IPowerSupply powerSupply,
    ISwitchingDevice switchingDevice,
    SupportedBusPairs modulePairs = SupportedBusPairs.All)
  {
    var interaction = new Mock<IUserInteractionService>();
    interaction.Setup(service => service.GetCancellationToken()).Returns(CancellationToken.None);
    interaction.Setup(service => service.ShowMessageAsync(
        It.IsAny<ShowMessageModel>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<bool>(),
        It.IsAny<string>(),
        It.IsAny<string>(),
        It.IsAny<int>()))
      .Returns(Task.CompletedTask);
    var editor = new Mock<ITextEditorAdapter>();
    var manager = new CommandExecutionManager(interaction.Object, editor.Object, [command], null);
    var context = new CommandExecutionContext(manager, command, interaction.Object, editor.Object, string.Empty);
    var executor = new ViCommandExecutor(
      (_, _, _) => Task.FromResult<IPowerSupply?>(powerSupply),
      (_, _) => Task.FromResult<ISwitchingDevice?>(switchingDevice),
      (_, _) => Task.FromResult(modulePairs));

    await executor.ExecuteAsync(context, new ProtocolModel());
  }

  private static ViCommandModel CreateCommand(ViOperation operation) => new()
  {
    CommandNumber = "10",
    SourceLines = ["10 ВИ *1*"],
    PowerSupplyNumber = 1,
    PowerSupplyDeviceNumber = 17,
    PowerSupplyChassisNumber = 2,
    Operation = operation
  };

  private static EquipmentMocks CreateEquipment(
    List<string> operations,
    IReadOnlyList<DeviceConnectionInfo>? connections = null,
    decimal minimumVoltage = 0m,
    decimal minimumCurrent = 0m,
    bool pintConnectionResult = true,
    PowerSupplyRegulationMode regulationMode = PowerSupplyRegulationMode.ConstantVoltage)
  {
    var sourceConnectable = new Mock<IConnectable>();
    sourceConnectable
      .Setup(manager => manager.InitializeAsync(It.IsAny<IUserInteractionService>()))
      .Callback(() => operations.Add("source:init"))
      .ReturnsAsync((true, string.Empty));
    var switchConnectable = new Mock<IConnectable>();
    switchConnectable
      .Setup(manager => manager.InitializeAsync(It.IsAny<IUserInteractionService>()))
      .Callback(() => operations.Add("switch:init"))
      .ReturnsAsync((true, string.Empty));

    var output = new Mock<IOutputManager>();
    output.Setup(manager => manager.SetOutputStateAsync(
        It.IsAny<bool>(), It.IsAny<CancellationToken>(), It.IsAny<IUserInteractionService>()))
      .Callback<bool, CancellationToken, IUserInteractionService?>((enabled, _, _) =>
        operations.Add(enabled ? "output:on" : "output:off"))
      .Returns(Task.CompletedTask);
    output.Setup(manager => manager.GetRegulationModeAsync(
        It.IsAny<CancellationToken>(), It.IsAny<IUserInteractionService>()))
      .Callback(() => operations.Add($"mode:{regulationMode}"))
      .ReturnsAsync(regulationMode);
    var voltage = new Mock<IVoltageManager>();
    voltage.SetupProperty(manager => manager.MinVoltage, minimumVoltage);
    voltage.Setup(manager => manager.SetVoltageAsync(
        It.IsAny<decimal>(), It.IsAny<CancellationToken>(), It.IsAny<IUserInteractionService>()))
      .Callback<decimal, CancellationToken, IUserInteractionService?>((value, _, _) =>
        operations.Add($"voltage:{value.ToString(CultureInfo.InvariantCulture)}"))
      .Returns(Task.CompletedTask);
    var current = new Mock<ICurrentManager>();
    current.SetupProperty(manager => manager.MinCurrent, minimumCurrent);
    current.Setup(manager => manager.SetCurrentAsync(
        It.IsAny<decimal>(), It.IsAny<CancellationToken>(), It.IsAny<IUserInteractionService>()))
      .Callback<decimal, CancellationToken, IUserInteractionService?>((value, _, _) =>
        operations.Add($"current:{value.ToString(CultureInfo.InvariantCulture)}"))
      .Returns(Task.CompletedTask);

    var connector = new Mock<IConnectorDeviceBusCommutation>();
    connector.Setup(manager => manager.GetConnectedDevices())
      .Returns(connections ?? Array.Empty<DeviceConnectionInfo>());
    connector.Setup(manager => manager.ConnectPINT(
        It.IsAny<SwitchingBusNew>(), It.IsAny<IUserInteractionService>(), It.IsAny<bool>()))
      .Callback<SwitchingBusNew, IUserInteractionService?, bool>((bus, _, skipDelay) =>
        operations.Add($"pint:connect:{bus}:{(skipDelay ? "no-delay" : "delay")}"))
      .ReturnsAsync(pintConnectionResult);
    connector.Setup(manager => manager.DisconnectPINT(
        It.IsAny<SwitchingBusNew>(), It.IsAny<IUserInteractionService>(), It.IsAny<bool>()))
      .Callback<SwitchingBusNew, IUserInteractionService?, bool>((bus, _, skipDelay) =>
        operations.Add($"pint:disconnect:{bus}:{(skipDelay ? "no-delay" : "delay")}"))
      .ReturnsAsync(true);

    var powerSupply = new Mock<IPowerSupply>();
    powerSupply.SetupProperty(device => device.Number, 1);
    powerSupply.SetupProperty(device => device.NumberChassis, 2);
    powerSupply.SetupProperty(device => device.ConnectionDetails, "source");
    powerSupply.SetupGet(device => device.SupportedBusPairs)
      .Returns(SupportedBusPairs.AB2 | SupportedBusPairs.AB3 | SupportedBusPairs.AB4);
    powerSupply.SetupGet(device => device.ConnectableManager).Returns(sourceConnectable.Object);
    powerSupply.SetupGet(device => device.OutputManager).Returns(output.Object);
    powerSupply.SetupGet(device => device.VoltageManager).Returns(voltage.Object);
    powerSupply.SetupGet(device => device.CurrentManager).Returns(current.Object);

    var switchingDevice = new Mock<ISwitchingDevice>();
    switchingDevice.SetupProperty(device => device.Number, 1);
    switchingDevice.SetupProperty(device => device.NumberChassis, 2);
    switchingDevice.SetupProperty(device => device.ConnectionDetails, "switch");
    switchingDevice.SetupProperty(device => device.SupportedBusPairs, SupportedBusPairs.All);
    switchingDevice.SetupGet(device => device.ConnectableManager).Returns(switchConnectable.Object);
    switchingDevice.SetupGet(device => device.ConnectorManager).Returns(connector.Object);

    return new EquipmentMocks(powerSupply, switchingDevice);
  }

  private sealed record EquipmentMocks(
    Mock<IPowerSupply> PowerSupply,
    Mock<ISwitchingDevice> SwitchingDevice);
}
