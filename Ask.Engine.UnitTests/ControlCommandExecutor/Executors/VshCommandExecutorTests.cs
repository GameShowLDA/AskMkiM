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
    private readonly int rack;
    public FakeModule(int chassis, int number, SwitchingBusNew supported, int rack = 0)
    {
      this.rack = rack;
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
      Number = Device.Object.Number, NumberChassis = Device.Object.NumberChassis, NumberRack = rack, BusType = Device.Object.BusType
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
  [InlineData(BusStructureEnum.Type.Bus2, "1111111111")]
  [InlineData(BusStructureEnum.Type.Bus4, "1212121212")]
  [InlineData(BusStructureEnum.Type.Bus6, "1231231231")]
  [InlineData(BusStructureEnum.Type.Bus8, "1234123412")]
  public async Task SelectedMode_AssignsTenModulesBySortedNumberAndDoesNotRepeatWrites(
    BusStructureEnum.Type mode, string expected)
  {
    int[] numbers = [6, 9, 12, 15, 18, 20, 22, 25, 27, 31];
    var sorted = numbers.Select(n => new FakeModule(1, n, SwitchingBusNew.AB4)).ToArray();
    var modules = sorted.Reverse().Select(m => m.Device.Object).ToArray();
    var inventory = sorted.Reverse().Select(m => m.Dto()).ToArray();
    var console = ConsoleMock().Object;
    var state = new RelayBusSelection();
    await state.ApplyAsync(Command(mode), modules, console, inventory);
    for (int i = 0; i < sorted.Length; i++)
    {
      var pair = (SwitchingBusNew)(expected[i] - '0');
      Ask.Core.Services.Extensions.BusConverter.TrySplitAbBus(pair, out var a, out var b);
      Assert.True(sorted[i].Connected.SetEquals([a, b]));
      Assert.Equal(2, sorted[i].Writes.Count);
      Assert.All(sorted[i].Writes, w => Assert.True(w.Connect));
    }

    await state.EnsureAsync(modules, console);
    await state.ApplyAsync(Command(mode), modules, console, inventory);
    Assert.All(sorted, m => Assert.Equal(2, m.Writes.Count));
  }

  [Fact]
  public async Task StartsAtFirstReferencedModuleIndependentlyInEachRack()
  {
    var onlyUsedInFirst = new FakeModule(1, 15, SwitchingBusNew.AB1);
    var rackSecond = new FakeModule(2, 9, SwitchingBusNew.AB2, rack: 3);
    var rackFirst = new FakeModule(2, 6, SwitchingBusNew.AB1, rack: 3);
    var config = new[] { onlyUsedInFirst.Dto(), rackSecond.Dto(), rackFirst.Dto(),
      new FakeModule(1, 6, (SwitchingBusNew)0).Dto(),
      new FakeModule(1, 9, SwitchingBusNew.AB2).Dto(),
      new FakeModule(1, 12, SwitchingBusNew.AB3).Dto() };
    var state = new RelayBusSelection();
    var command = Command(BusStructureEnum.Type.Bus4);
    command.BusStructure[BusStructureEnum.Type.Bus4].Add(3);
    await state.ApplyAsync(command, [rackSecond.Device.Object, onlyUsedInFirst.Device.Object, rackFirst.Device.Object],
      ConsoleMock().Object, config);
    Assert.True(onlyUsedInFirst.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
    Assert.True(rackFirst.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
    Assert.True(rackSecond.Connected.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
  }

  [Fact]
  public async Task SkipsEarlierModulesButKeepsUnusedModulesInsideWorkplace()
  {
    var before4 = new FakeModule(1, 4, (SwitchingBusNew)0);
    var before5 = new FakeModule(1, 5, (SwitchingBusNew)0);
    var first = new FakeModule(1, 6, SwitchingBusNew.AB1);
    var middle = new FakeModule(1, 9, SwitchingBusNew.AB2);
    var unused = new FakeModule(1, 12, SwitchingBusNew.AB3);
    var last = new FakeModule(1, 15, SwitchingBusNew.AB4);
    var config = new[] { before4, last, before5, unused, middle, first }.Select(m => m.Dto()).ToArray();
    var state = new RelayBusSelection();
    var command = Command(BusStructureEnum.Type.Bus8);
    command.WorkplaceStarts = new Dictionary<int, int> { [1] = 6 };
    await state.ApplyAsync(command, [last.Device.Object, first.Device.Object, middle.Device.Object],
      ConsoleMock().Object, config);
    Assert.Empty(before4.Writes);
    Assert.Empty(before5.Writes);
    Assert.Empty(unused.Writes);
    Assert.True(first.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
    Assert.True(middle.Connected.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
    Assert.True(last.Connected.SetEquals([SwitchingBus.A4, SwitchingBus.B4]));
    Assert.Empty(state.SelectedLines(before4.Device.Object));

    var stale = Command(BusStructureEnum.Type.Bus8);
    stale.WorkplaceStarts = new Dictionary<int, int> { [1] = 9 };
    var untouched = new RelayBusSelection();
    first.Writes.Clear();
    await Assert.ThrowsAsync<InvalidOperationException>(() => untouched.ApplyAsync(
      stale, [first.Device.Object, middle.Device.Object, last.Device.Object], ConsoleMock().Object, config));
    Assert.Empty(first.Writes);
  }

  [Fact]
  public async Task IncompatibleLaterModuleAndStaleConfiguration_AreRejectedBeforeAnyWrite()
  {
    var first = new FakeModule(1, 6, SwitchingBusNew.AB4);
    var later = new FakeModule(1, 9, SwitchingBusNew.AB4);
    var stale = later.Dto();
    stale.BusType = SwitchingBusNew.AB1;
    var state = new RelayBusSelection();
    var error = await Assert.ThrowsAsync<InputValidationException>(() => state.ApplyAsync(
      Command(BusStructureEnum.Type.Bus8), [first.Device.Object, later.Device.Object], ConsoleMock().Object,
      [first.Dto(), stale]));
    Assert.Equal(ErrorCode.Vsh_UnsupportedModuleBusPairs, error.Code);
    Assert.Contains("1.9", error.Description);
    Assert.Contains("А2/В2", error.Description);
    Assert.DoesNotContain("А3/В3", error.Description);
    Assert.Empty(first.Writes);
    Assert.Empty(later.Writes);
    Assert.False(state.IsSelected);

    later.Device.Object.BusType = SwitchingBusNew.AB1;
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
    Assert.Equal(2, first.Connected.Count);
    Assert.Equal(2, second.Connected.Count);
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus2), modules, ConsoleMock().Object);
    Assert.Equal(new[]{SwitchingBus.A1, SwitchingBus.B1}, first.Connected.Order().ToArray());
    Assert.Empty(second.Connected);
    await Assert.ThrowsAsync<InvalidOperationException>(() => state.EnsureAsync([second.Device.Object], ConsoleMock().Object));
  }

  [Fact]
  public async Task ModeChangeRejectsConnectedPointsAndChangesOnlyAffectedModule()
  {
    var modules = new[] { 6, 9, 12, 15 }.Select(n => new FakeModule(1, n, SwitchingBusNew.AB4)).ToArray();
    var runtime = modules.Select(m => m.Device.Object).ToArray();
    var state = new RelayBusSelection();
    var console = ConsoleMock().Object;
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus8), runtime, console);
    foreach (var m in modules) m.Writes.Clear();
    var last = modules[3];
    last.Points.Setup(x => x.GetConnectedPoints()).Returns(new[] { new PointConnectionInfo(1, BusPoint.A) });
    await Assert.ThrowsAsync<InvalidOperationException>(() => state.ApplyAsync(
      Command(BusStructureEnum.Type.Bus6), runtime, console));
    Assert.All(modules, m => Assert.Empty(m.Writes));
    Assert.True(last.Connected.SetEquals([SwitchingBus.A4, SwitchingBus.B4]));
    Assert.True(state.IsSelected);

    last.Points.Setup(x => x.GetConnectedPoints()).Returns(Array.Empty<PointConnectionInfo>());
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus6), runtime, console);
    Assert.All(modules.Take(3), m => Assert.Empty(m.Writes));
    Assert.Equal(4, last.Writes.Count);
    Assert.All(last.Writes.Take(2), write => Assert.False(write.Connect));
    Assert.All(last.Writes.Skip(2), write => Assert.True(write.Connect));
    Assert.True(last.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
  }

  [Fact]
  public async Task RestoresOnlySelectedLinesAfterResetAndRejectsUnexpectedState()
  {
    var module = new FakeModule(1, 9, SwitchingBusNew.AB4);
    var first = new FakeModule(1, 6, SwitchingBusNew.AB1);
    var configuration = new[] { first.Dto(), module.Dto() };
    var state = new RelayBusSelection();
    var console = ConsoleMock().Object;
    await state.ApplyAsync(Command(BusStructureEnum.Type.Bus4), [first.Device.Object, module.Device.Object], console, configuration);
    module.Writes.Clear();
    module.Connected.Clear(); // fake general reset event
    await state.EnsureAsync([module.Device.Object], console);
    Assert.Equal(2, module.Writes.Count);
    Assert.True(module.Connected.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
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
        BusPointsDictionary = new() { [SwitchingBus.A1] = [new PointModel { DeviceNumber=1, ModuleNumber=6, PointNumber=1 }] } };
      var ot = new OtCommandModel { CommandNumber = "60", SourceLines = ["60 ОТ"], Time = .01,
        BusPointsDictionary = new() { [SwitchingBus.A1] = [new PointModel { DeviceNumber=1, ModuleNumber=6, PointNumber=1 }] } };
      var manager = new CommandExecutionManager(mock.Object, editor, [vsh, pt, ot], null);
      var protocol = new ProtocolModel();
      await new VshCommandExecutor(() => [new FakeModule(1, 3, SwitchingBusNew.AB1).Dto(), module.Dto()]).ExecuteAsync(
        new CommandExecutionContext(manager, vsh, mock.Object, editor, ""), protocol);
      Assert.Equal(2, module.Writes.Count);
      module.Writes.Clear();

      await new PtCommandExecutor().ExecuteAsync(new CommandExecutionContext(manager, pt, mock.Object, editor, ""), protocol);
      await new OtCommandExecutor().ExecuteAsync(new CommandExecutionContext(manager, ot, mock.Object, editor, ""), protocol);
      Assert.Empty(module.Writes);
      Assert.Equal(2, module.Connected.Count);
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
