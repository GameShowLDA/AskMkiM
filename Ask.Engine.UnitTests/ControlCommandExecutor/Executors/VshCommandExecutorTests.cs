using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule.Capabilities;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Engine.ControlCommandExecutor.Executors;
using Moq;
using System.Reflection;

namespace Ask.Engine.UnitTests.ControlCommandExecutor.Executors;

public sealed class VshCommandExecutorTests
{
  private sealed class FakeModule
  {
    public Mock<IRelaySwitchModule> Device { get; } = new();
    public Mock<IBusManager> Bus { get; } = new();
    public Mock<IPointManager> Points { get; } = new();
    public HashSet<SwitchingBus> Connected { get; } = [];
    public List<(bool Connect, SwitchingBus Bus)> Writes { get; } = [];
    public FakeModule(int chassis, int number, SwitchingBusNew supported)
    {
      Device.SetupGet(x => x.NumberChassis).Returns(chassis);
      Device.SetupGet(x => x.Number).Returns(number);
      Device.SetupProperty(x => x.BusType, supported);
      Device.SetupGet(x => x.BusManager).Returns(Bus.Object);
      Device.SetupGet(x => x.PointManager).Returns(Points.Object);
      Device.Setup(x => x.Convert()).Returns(() => Dto());
      Bus.Setup(x => x.GetConnectedBuses()).Returns(() =>
        Connected.Select(b => new BusConnectionInfo(b, true)).ToArray());
      Bus.Setup(x => x.ConnectBusAsync(It.IsAny<SwitchingBus>(), It.IsAny<IUserInteractionService>()))
        .ReturnsAsync((SwitchingBus bus, IUserInteractionService? _) => { Writes.Add((true, bus)); Connected.Add(bus); return true; });
      Bus.Setup(x => x.DisconnectBusAsync(It.IsAny<SwitchingBus>(), It.IsAny<IUserInteractionService>()))
        .ReturnsAsync((SwitchingBus bus, IUserInteractionService? _) => { Writes.Add((false, bus)); Connected.Remove(bus); return true; });
      Points.Setup(x => x.GetConnectedPoints()).Returns(Array.Empty<PointConnectionInfo>());
      Points.Setup(x => x.ConnectRelayAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
      Points.Setup(x => x.DisconnectRelayAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
    }
    public RelaySwitchModuleDto Dto() => new()
    {
      Number = Device.Object.Number, NumberChassis = Device.Object.NumberChassis, BusType = Device.Object.BusType
    };
  }

  private static VshCommandModel Command(BusStructureEnum.Type mode, int stand = 1) =>
    new() { CommandNumber = "40", SourceLines = ["40 ВШ"], BusStructure = new() { [mode] = [stand] } };

  private static Mock<IUserInteractionService> ConsoleMock()
  {
    var mock = new Mock<IUserInteractionService>();
    mock.Setup(x => x.GetCancellationToken()).Returns(CancellationToken.None);
    mock.Setup(x => x.ShowMessageAsync(It.IsAny<ShowMessageModel>(), It.IsAny<bool>(), It.IsAny<bool>(),
      It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>())).Returns(Task.CompletedTask);
    mock.Setup(x => x.AppendEmptyLineAsync(It.IsAny<int>())).Returns(Task.CompletedTask);
    mock.Setup(x => x.MoveToLineAsync(It.IsAny<int>())).Returns(Task.CompletedTask);
    mock.As<IExecutionPauseGate>().Setup(x => x.DelayAsync(It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
      .Returns(Task.CompletedTask);
    return mock;
  }

  [Theory]
  [InlineData(BusStructureEnum.Type.Bus2, 2)]
  [InlineData(BusStructureEnum.Type.Bus4, 4)]
  [InlineData(BusStructureEnum.Type.Bus6, 6)]
  [InlineData(BusStructureEnum.Type.Bus8, 8)]
  public async Task SelectedMode_ConnectsOnlyItsLinesAndDoesNotRepeatWrites(BusStructureEnum.Type mode, int count)
  {
    var module = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var state = new RelayBusSelection();
    var console = ConsoleMock().Object;
    var command = Command(mode);
    await state.ApplyAsync(command, [module.Device.Object], console);
    Assert.Equal(count, module.Writes.Count);
    Assert.All(module.Writes, w => Assert.True(w.Connect));
    Assert.Equal(count, module.Connected.Count);
    Assert.Contains(SwitchingBus.A1, module.Connected);
    Assert.Contains(SwitchingBus.B1, module.Connected);
    if (count < 8)
      Assert.DoesNotContain(SwitchingBus.A4, module.Connected);

    await state.EnsureAsync([module.Device.Object], console);
    await state.ApplyAsync(command, [module.Device.Object], console);
    Assert.Equal(count, module.Writes.Count);
  }

  [Fact]
  public async Task IncompatibleLaterModuleAndStaleConfiguration_AreRejectedBeforeAnyWrite()
  {
    var first = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var later = new FakeModule(1, 9, SwitchingBusNew.AB4);
    var stale = later.Dto();
    stale.BusType = SwitchingBusNew.AB2;
    var state = new RelayBusSelection();
    var error = await Assert.ThrowsAsync<InputValidationException>(() => state.ApplyAsync(
      Command(BusStructureEnum.Type.Bus8), [first.Device.Object, later.Device.Object], ConsoleMock().Object,
      [first.Dto(), stale]));
    Assert.Equal(ErrorCode.Vsh_UnsupportedModuleBusPairs, error.Code);
    Assert.Contains("1.9", error.Description);
    Assert.Contains("А3/В3", error.Description);
    Assert.Contains("А4/В4", error.Description);
    Assert.Empty(first.Writes);
    Assert.Empty(later.Writes);
    Assert.False(state.IsSelected);

    later.Device.Object.BusType = SwitchingBusNew.AB2;
    await Assert.ThrowsAsync<InputValidationException>(() => state.ApplyAsync(
      Command(BusStructureEnum.Type.Bus8), [first.Device.Object, later.Device.Object], ConsoleMock().Object));
    Assert.Empty(first.Writes);
    Assert.Empty(later.Writes);
  }

  [Fact]
  public async Task DifferentStandsAndModeReduction_DoNotActivateUnselectedLines()
  {
    var first = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var second = new FakeModule(2, 9, SwitchingBusNew.AB4);
    var state = new RelayBusSelection();
    var command = Command(BusStructureEnum.Type.Bus4);
    command.BusStructure[BusStructureEnum.Type.Bus8] = [2];
    var modules = new[]{first.Device.Object, second.Device.Object};
    await state.ApplyAsync(command, modules, ConsoleMock().Object);
    Assert.Equal(4, first.Connected.Count);
    Assert.Equal(8, second.Connected.Count);
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus2), modules, ConsoleMock().Object);
    Assert.Equal(new[]{SwitchingBus.A1, SwitchingBus.B1}, first.Connected.Order().ToArray());
    Assert.Empty(second.Connected);
    await Assert.ThrowsAsync<InvalidOperationException>(() => state.EnsureAsync([second.Device.Object], ConsoleMock().Object));
  }

  [Fact]
  public async Task RestoresOnlySelectedLinesAfterResetAndRejectsUnexpectedState()
  {
    var module = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var state = new RelayBusSelection();
    var console = ConsoleMock().Object;
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus4), [module.Device.Object], console);
    module.Writes.Clear();
    module.Connected.Clear(); // fake general reset event
    await state.EnsureAsync([module.Device.Object], console);
    Assert.Equal(4, module.Writes.Count);
    Assert.DoesNotContain(module.Writes, w => w.Bus is SwitchingBus.A3 or SwitchingBus.A4 or SwitchingBus.B3 or SwitchingBus.B4);
    module.Connected.Add(SwitchingBus.A4);
    module.Writes.Clear();
    await Assert.ThrowsAsync<InvalidOperationException>(() => state.EnsureAsync([module.Device.Object], console));
    Assert.Empty(module.Writes);
  }

  [Fact]
  public async Task TimedPtAndOt_PreserveVshStructureAndRejectOutsideBus()
  {
    var module = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { module.Device.Object }]);
    try
    {
      var mock = ConsoleMock();
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus4);
      var pt = new PtCommandModel { CommandNumber = "50", SourceLines = ["50 ПТ"], Time = .01,
        BusPointsDictionary = new() { [SwitchingBus.A2] = [new PointModel { DeviceNumber=1, ModuleNumber=6, PointNumber=1 }] } };
      var ot = new OtCommandModel { CommandNumber = "60", SourceLines = ["60 ОТ"], Time = .01,
        BusPointsDictionary = new() { [SwitchingBus.A2] = [new PointModel { DeviceNumber=1, ModuleNumber=6, PointNumber=1 }] } };
      var manager = new CommandExecutionManager(mock.Object, editor, [vsh, pt, ot], null);
      var protocol = new ProtocolModel();
      await new VshCommandExecutor(() => [module.Dto()]).ExecuteAsync(
        new CommandExecutionContext(manager, vsh, mock.Object, editor, ""), protocol);
      Assert.Equal(4, module.Writes.Count);
      module.Writes.Clear();

      await new PtCommandExecutor().ExecuteAsync(new CommandExecutionContext(manager, pt, mock.Object, editor, ""), protocol);
      await new OtCommandExecutor().ExecuteAsync(new CommandExecutionContext(manager, ot, mock.Object, editor, ""), protocol);
      Assert.Empty(module.Writes);
      Assert.Equal(4, module.Connected.Count);
      module.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>()), Times.Exactly(2));
      module.Points.Verify(p => p.DisconnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>()), Times.Exactly(2));

      pt.BusPointsDictionary = new() { [SwitchingBus.A4] = [new PointModel { DeviceNumber=1, ModuleNumber=6, PointNumber=1 }] };
      await Assert.ThrowsAsync<InvalidOperationException>(() => new PtCommandExecutor().ExecuteAsync(
        new CommandExecutionContext(manager, pt, mock.Object, editor, ""), protocol));
      Assert.Empty(module.Writes);
      module.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>()), Times.Exactly(2));
    }
    finally { setter.Invoke(null, [saved]); }
  }
}
